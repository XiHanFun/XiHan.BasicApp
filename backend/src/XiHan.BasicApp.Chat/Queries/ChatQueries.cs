// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Domain.Services;
using XiHan.BasicApp.Chat.Operations.ChatConversations;
using XiHan.BasicApp.Chat.Operations.ChatMessages;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Queries;

/// <summary>
/// 聊天的查询（作用域）
/// </summary>
/// <remarks>
/// 只看调用方所在一侧，会话里的内容只给成员看。历史按会话内序号取，一次 1 到 100 条、多取一条判断还有没有更早的；
/// 搜索匹配正文与附件、不含已撤回的，一次 1 到 50 条、按时间倒序、不带回应：会话内的按序号翻页，跨会话的在调用方所在的全部会话里找、按偏移翻页
/// 图片与文件的汇总取会话里未撤回的图片消息或文件消息，最近的在前；看一个人的资料只给聊天里本来就看得到的那些，另带两个人都在的群
/// 会话列表的单聊对端、会话成员与选人候选都带此刻的在线状态（任一 Hub 上有连接即在线），之后的变化由推送补
/// </remarks>
/// <param name="store">按侧读写聊天表</param>
/// <param name="presence">在线状态</param>
public sealed class ChatQueries(ChatStore store, IRealtimePresence presence)
{
    private const int DefaultHistoryTake = 30;
    private const int DefaultSearchTake = 20;
    private const int DefaultMediaTake = 30;
    private const int DefaultUserLimit = 50;

    /// <summary>
    /// 我的会话（置顶优先，再按最后消息时间倒序）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <returns>会话列表，每项带我在会话里的未读数、置顶与免打扰等状态</returns>
    public async Task<ChatConversationsResponse> MineAsync(InvocationContext context, ChatCaller caller)
    {
        var cancellationToken = context.CancellationToken;
        var mine = await store.Members(caller.Side).Where(m => m.UserId == caller.UserId).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (mine.Count == 0)
        {
            return new ChatConversationsResponse([]);
        }

        // 我的成员行带出会话，一次查回来再按主键对上
        var conversationIds = mine.Select(static m => m.ConversationId).Distinct().ToList();
        var conversations = (await store.Conversations(caller.Side).Where(c => conversationIds.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(static c => c.Id);

        // 单聊：一次查成员、一次查用户，解析对端
        var singleIds = conversations.Values.Where(static c => c.Type == ChatConversationType.Single).Select(static c => c.Id).ToList();
        var peers = singleIds.Count == 0
            ? []
            : await store.Members(caller.Side).Where(m => singleIds.Contains(m.ConversationId) && m.UserId != caller.UserId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var peerUsers = await store.UsersAsync([.. peers.Select(static m => m.UserId)], cancellationToken).ConfigureAwait(false);
        var peerOf = peers.GroupBy(static m => m.ConversationId).ToDictionary(static g => g.Key, static g => g.First().UserId);
        var online = await presence.ConnectedUsersAsync(caller.Side, [.. peerOf.Values.Distinct()], cancellationToken).ConfigureAwait(false);

        var items = new List<ChatConversationListItem>(mine.Count);
        foreach (var member in mine)
        {
            // 会话已经不在（解散了）的不列
            if (!conversations.TryGetValue(member.ConversationId, out var conversation))
            {
                continue;
            }

            // 单聊没有自己的名称与头像，显示对端的
            var single = conversation.Type == ChatConversationType.Single;
            var peerId = single && peerOf.TryGetValue(conversation.Id, out var id) ? id : (Guid?)null;
            var peer = peerId is { } p ? peerUsers.GetValueOrDefault(p) : null;
            items.Add(new ChatConversationListItem(
                conversation.Id,
                conversation.Type,
                single ? peer?.UserName ?? string.Empty : conversation.Name ?? string.Empty,
                single ? peer?.AvatarFileId?.ToString() : conversation.Avatar,
                peerId,
                conversation.DepartmentId,
                conversation.AssistantId,
                conversation.MemberCount,
                member.Role,
                member.UnreadCount,
                member.IsMuted,
                member.IsPinned,
                // 隐藏只管到当时的那条消息，之后来了新消息就重新出现
                member.HiddenUpToSeq is { } hiddenUpTo && conversation.LastSeq <= hiddenUpTo,
                member.IsSilenced,
                conversation.Announcement,
                conversation.Description,
                conversation.LastMessageAt,
                conversation.LastMessagePreview,
                conversation.LastSeq,
                peerId is { } who && online.Contains(who)));
        }

        return new ChatConversationsResponse([.. items
            .OrderByDescending(static i => i.IsPinned)
            .ThenByDescending(static i => i.LastMessageAt ?? DateTimeOffset.MinValue)
            .ThenByDescending(static i => i.ConversationId)]);
    }

    /// <summary>
    /// 消息历史
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">会话与条数，另可给定位的消息或往前翻的起点</param>
    /// <returns>一页消息（由早到晚）与还有没有更早的；不是成员、消息不在这个会话里即失败</returns>
    public async Task<Result<ChatMessagePageResponse>> HistoryAsync(InvocationContext context, ChatCaller caller, ChatMessageHistoryRequest request)
    {
        // 会话里的内容只给成员看
        var member = await store.RequireMemberAsync(caller.Side, request.ConversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        var take = request.Take ?? DefaultHistoryTake;
        var conversationId = request.ConversationId;
        var messages = store.Messages(caller.Side).Where(m => m.ConversationId == conversationId);
        if (request.AroundMessageId is { } aroundId)
        {
            // 定位：以目标消息为中心取前后各半页（搜索命中跳转），前面多取一条判断还有没有更早的
            var around = await SeqOfAsync(caller.Side, conversationId, aroundId, context.CancellationToken).ConfigureAwait(false);
            if (!around.TryGetValue(out var center))
            {
                return around.Error!;
            }

            var half = Math.Max(1, take / 2);
            var older = await messages.Clone().Where(m => m.Seq < center).OrderBy(m => m.Seq, OrderByType.Desc).Take(half + 1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
            var newer = await messages.Clone().Where(m => m.Seq >= center).OrderBy(m => m.Seq, OrderByType.Asc).Take(half).ToListAsync(context.CancellationToken).ConfigureAwait(false);
            var hasOlder = older.Count > half;
            var page = older.Take(half).Reverse().Concat(newer).ToList();
            return new ChatMessagePageResponse(await WithReactionsAsync(caller.Side, page, context.CancellationToken).ConfigureAwait(false), hasOlder);
        }

        // 往前翻：只取这条消息之前的；不给就从最新的开始
        if (request.BeforeMessageId is { } beforeId)
        {
            var before = await SeqOfAsync(caller.Side, conversationId, beforeId, context.CancellationToken).ConfigureAwait(false);
            if (!before.TryGetValue(out var cursor))
            {
                return before.Error!;
            }

            messages = messages.Where(m => m.Seq < cursor);
        }

        // 倒着取最近的一页，多取一条判断还有没有更早的，再排回由早到晚
        var rows = await messages.OrderBy(m => m.Seq, OrderByType.Desc).Take(take + 1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var hasMore = rows.Count > take;
        var ordered = rows.Take(take).OrderBy(static m => m.Seq).ToList();
        return new ChatMessagePageResponse(await WithReactionsAsync(caller.Side, ordered, context.CancellationToken).ConfigureAwait(false), hasMore);
    }

    /// <summary>
    /// 会话内搜索
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">会话、关键字、条数与往前翻的起点</param>
    /// <returns>一页命中的消息（由晚到早）与后面还有没有；不是成员即失败，没有关键字为空页</returns>
    public async Task<Result<ChatMessagePageResponse>> SearchAsync(InvocationContext context, ChatCaller caller, ChatMessageSearchRequest request)
    {
        // 会话里的内容只给成员看
        var member = await store.RequireMemberAsync(caller.Side, request.ConversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        var keyword = request.Keyword?.Trim();
        if (string.IsNullOrEmpty(keyword))
        {
            return new ChatMessagePageResponse([], false);
        }

        var take = request.Take ?? DefaultSearchTake;
        var conversationId = request.ConversationId;
        // 通话记录与聊天记录的正文是 JSON，不参与搜索
        var query = store.Messages(caller.Side).Where(m => m.ConversationId == conversationId && !m.IsRecalled && m.Type != ChatMessageType.Call && m.Type != ChatMessageType.Record && ((m.Content != null && m.Content.Contains(keyword)) || (m.Attachments != null && m.Attachments.Contains(keyword))));
        // 往前翻：只在这条消息之前找
        if (request.BeforeMessageId is { } beforeId)
        {
            var before = await SeqOfAsync(caller.Side, conversationId, beforeId, context.CancellationToken).ConfigureAwait(false);
            if (!before.TryGetValue(out var cursor))
            {
                return before.Error!;
            }

            query = query.Where(m => m.Seq < cursor);
        }

        // 多取一条判断后面还有没有
        var rows = await query.OrderBy(m => m.Seq, OrderByType.Desc).Take(take + 1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return new ChatMessagePageResponse([.. rows.Take(take).Select(static m => ChatStore.ItemOf(m))], rows.Count > take);
    }

    /// <summary>
    /// 跨会话搜索：在调用方所在的全部会话里找
    /// </summary>
    /// <remarks>
    /// 结果跨着会话，没有共同的序号可作游标，按偏移翻页；翻页之间来了新消息会错开一两条，再搜一次即可
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">关键字、跳过的条数与条数</param>
    /// <returns>一页命中的消息（由晚到早）与后面还有没有；没有关键字为空页</returns>
    public async Task<ChatMessagePageResponse> SearchAllAsync(InvocationContext context, ChatCaller caller, ChatMessageSearchAllRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var keyword = request.Keyword?.Trim();
        if (string.IsNullOrEmpty(keyword))
        {
            return new ChatMessagePageResponse([], false);
        }

        var cancellationToken = context.CancellationToken;
        var userId = caller.UserId;
        // 只在自己还在的会话里找，一个会话都没有就不用查消息
        var conversationIds = await store.Members(caller.Side).Where(m => m.UserId == userId).Select(static m => m.ConversationId).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (conversationIds.Count == 0)
        {
            return new ChatMessagePageResponse([], false);
        }

        var take = request.Take ?? DefaultSearchTake;
        // 通话记录与聊天记录的正文是 JSON，不参与搜索
        var rows = await store.Messages(caller.Side)
            .Where(m => conversationIds.Contains(m.ConversationId) && !m.IsRecalled && m.Type != ChatMessageType.Call && m.Type != ChatMessageType.Record && ((m.Content != null && m.Content.Contains(keyword)) || (m.Attachments != null && m.Attachments.Contains(keyword))))
            .OrderBy(m => m.CreatedAt, OrderByType.Desc)
            .OrderBy(m => m.Id, OrderByType.Desc)
            .Skip(request.Skip ?? 0)
            .Take(take + 1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new ChatMessagePageResponse([.. rows.Take(take).Select(static m => ChatStore.ItemOf(m))], rows.Count > take);
    }

    /// <summary>
    /// 会话里的图片或文件（最近的在前）
    /// </summary>
    /// <remarks>
    /// 取未撤回的图片消息或文件消息；聊天记录里套着的附件不在这里
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">会话、取图片还是文件、条数与往前翻的起点</param>
    /// <returns>一页消息与还有没有更早的；不是成员、起点不在这个会话里即失败</returns>
    public async Task<Result<ChatMessagePageResponse>> MediaAsync(InvocationContext context, ChatCaller caller, ChatMessageMediaRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var cancellationToken = context.CancellationToken;
        // 会话里的内容只给成员看
        var member = await store.RequireMemberAsync(caller.Side, request.ConversationId, caller.UserId, cancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        var conversationId = request.ConversationId;
        var type = request.Kind == ChatMediaKind.Image ? ChatMessageType.Image : ChatMessageType.File;
        var query = store.Messages(caller.Side).Where(m => m.ConversationId == conversationId && !m.IsRecalled && m.Type == type);
        // 往前翻：只取这条消息之前的
        if (request.BeforeMessageId is { } beforeId)
        {
            var before = await SeqOfAsync(caller.Side, conversationId, beforeId, cancellationToken).ConfigureAwait(false);
            if (!before.TryGetValue(out var cursor))
            {
                return before.Error!;
            }

            query = query.Where(m => m.Seq < cursor);
        }

        // 多取一条判断还有没有更早的
        var take = request.Take ?? DefaultMediaTake;
        var rows = await query.OrderBy(m => m.Seq, OrderByType.Desc).Take(take + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ChatMessagePageResponse([.. rows.Take(take).Select(static m => ChatStore.ItemOf(m))], rows.Count > take);
    }

    /// <summary>
    /// 聊天里看一个人的资料
    /// </summary>
    /// <remarks>
    /// 那个人须属于当前一侧；共同的群是两个人都在的群聊与部门群，按群名排
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="userId">要看的人</param>
    /// <returns>资料、主部门、在线状态与共同的群；那个人不存在或不在这一侧即失败</returns>
    public async Task<Result<ChatUserProfileResponse>> UserProfileAsync(InvocationContext context, ChatCaller caller, Guid userId)
    {
        var cancellationToken = context.CancellationToken;
        var found = await store.RequireUsersInSideAsync(caller.Side, [userId], cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var users))
        {
            return found.Error!;
        }

        var user = users[userId];
        var departments = await PrimaryDepartmentNamesAsync(context, [userId]).ConfigureAwait(false);
        var online = await presence.ConnectedUsersAsync(caller.Side, [userId], cancellationToken).ConfigureAwait(false);
        List<SysChatConversation> common = [];
        // 看别人时找两个人都在的群；看自己没有「共同」可言，留空
        if (userId != caller.UserId)
        {
            var me = caller.UserId;
            var mine = await store.Members(caller.Side).Where(m => m.UserId == me).Select(static m => m.ConversationId).ToListAsync(cancellationToken).ConfigureAwait(false);
            var shared = mine.Count == 0
                ? []
                : await store.Members(caller.Side).Where(m => m.UserId == userId && mine.Contains(m.ConversationId)).Select(static m => m.ConversationId).ToListAsync(cancellationToken).ConfigureAwait(false);
            // 两个人都在的会话里只留群，单聊与助手会话不算
            if (shared.Count > 0)
            {
                common = await store.Conversations(caller.Side)
                    .Where(c => shared.Contains(c.Id) && (c.Type == ChatConversationType.Group || c.Type == ChatConversationType.Department))
                    .OrderBy(c => c.Name)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        return new ChatUserProfileResponse(
            user.Id,
            user.UserName,
            user.DisplayName,
            user.AvatarFileId,
            departments.GetValueOrDefault(userId),
            online.Contains(userId),
            [.. common.Select(static c => new ChatCommonGroup(c.Id, c.Type, c.Name ?? string.Empty, c.Avatar, c.MemberCount))]);
    }

    /// <summary>
    /// 会话里置顶的消息（最近置顶的在前）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <returns>置顶的消息；不是成员即失败</returns>
    public async Task<Result<ChatMessagesResponse>> PinnedAsync(InvocationContext context, ChatCaller caller, Guid conversationId)
    {
        // 会话里的内容只给成员看
        var member = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        var rows = await store.Messages(caller.Side).Where(m => m.ConversationId == conversationId && m.IsPinned).OrderBy(m => m.PinnedAt, OrderByType.Desc).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return new ChatMessagesResponse([.. rows.Select(static m => ChatStore.ItemOf(m))]);
    }

    /// <summary>
    /// 会话成员（按角色再按入会时间）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <returns>成员，带在线状态；不是成员即失败</returns>
    public async Task<Result<ChatMembersResponse>> MembersAsync(InvocationContext context, ChatCaller caller, Guid conversationId)
    {
        // 成员名单也只给成员看
        var member = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        return new ChatMembersResponse(await MemberItemsAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// 会话成员的条目（聊天审计也用）
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成员条目，带在线状态</returns>
    public async Task<IReadOnlyList<ChatMemberItem>> MemberItemsAsync(string side, Guid conversationId, CancellationToken cancellationToken)
        => await MemberItemsAsync(side, await store.MembersAsync(side, conversationId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 这些成员行的条目（按角色再按入会时间）
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="members">成员行，可以是解散时留下的</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成员条目，带在线状态</returns>
    public async Task<IReadOnlyList<ChatMemberItem>> MemberItemsAsync(string side, IReadOnlyList<SysChatConversationMember> members, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(members);
        var users = await store.UsersAsync([.. members.Select(static m => m.UserId)], cancellationToken).ConfigureAwait(false);
        var online = await presence.ConnectedUsersAsync(side, [.. members.Select(static m => m.UserId)], cancellationToken).ConfigureAwait(false);
        return [.. members
            .OrderBy(static m => m.Role)
            .ThenBy(static m => m.JoinedAt)
            .Select(m =>
            {
                var user = users.GetValueOrDefault(m.UserId);
                return new ChatMemberItem(m.UserId, user?.UserName, user?.DisplayName, m.Role, m.IsSilenced, m.JoinedAt, user?.AvatarFileId, online.Contains(m.UserId));
            })];
    }

    /// <summary>
    /// 成员的已读位（群的已读回执）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <returns>每个成员读到的消息与序号；不是成员即失败</returns>
    public async Task<Result<ChatReadPositionsResponse>> ReadPositionsAsync(InvocationContext context, ChatCaller caller, Guid conversationId)
    {
        // 已读回执只给成员看
        var member = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        var members = await store.MembersAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        return new ChatReadPositionsResponse([.. members.Select(static m => new ChatReadPosition(m.UserId, m.LastReadMessageId, m.LastReadSeq))]);
    }

    /// <summary>
    /// 当前一侧启用的部门树（平台没有部门）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>部门树，同级按排序号</returns>
    public static async Task<ChatDepartmentTreeResponse> DepartmentTreeAsync(InvocationContext context)
    {
        var departments = await (await TenantScopedQuery.ForAsync<SysDepartment>(context).ConfigureAwait(false)).Where(d => d.Status == OrganizationStatus.Active).OrderBy(d => d.Order).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var ids = departments.Select(static d => d.Id).ToHashSet();
        // 上级停用或不在的部门当顶层，免得连同下级一起丢掉
        var children = departments.ToLookup(d => d.ParentId is { } parent && ids.Contains(parent) ? parent : Guid.Empty);
        return new ChatDepartmentTreeResponse(Build(Guid.Empty));

        // 从顶层起逐层往下拼子部门
        IReadOnlyList<ChatDepartmentNode> Build(Guid parent) => [.. children[parent].Select(d => new ChatDepartmentNode(d.Id, d.Name, Build(d.Id)))];
    }

    /// <summary>
    /// 选人：当前一侧的正常账号
    /// </summary>
    /// <remarks>
    /// 平台是注册在平台的账号，租户是注册在本租户的用户与租户成员；按显示名排序、多取一条判断后面还有没有
    /// 按部门筛选取部门自身与全部下级里任职的人；用户在平台库、任职在租户库，不能联表，先取任职的用户再按主键筛，主部门的名称也按主键批量补
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">关键字（登录名或显示名）、部门、跳过的条数与条数</param>
    /// <returns>一页用户，带主部门与在线状态，以及后面还有没有</returns>
    public async Task<ChatUserOptionsResponse> UserOptionsAsync(InvocationContext context, ChatCaller caller, ChatUserOptionsRequest request)
    {
        var cancellationToken = context.CancellationToken;
        // 当前一侧的人：注册在这一侧的，加上租户成员
        var members = (await store.TenantMembersAsync(caller.Side, cancellationToken).ConfigureAwait(false)).ToList();
        var side = caller.Side;
        var query = (await TenantScopedQuery.ForAsync<SysUser>(context).ConfigureAwait(false)).Where(u => u.Status == UserStatus.Active && (u.HomeTenantId == side || members.Contains(u.Id)));
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(u => u.UserName.Contains(keyword) || u.DisplayName.Contains(keyword));
        }

        // 按部门筛：先取任职的用户主键再收窄，一个人都没有就不用往下查
        if (request.DepartmentId is { } departmentId)
        {
            var staff = await DepartmentStaffAsync(context, departmentId).ConfigureAwait(false);
            if (staff.Count == 0)
            {
                return new ChatUserOptionsResponse([], false);
            }

            query = query.Where(u => staff.Contains(u.Id));
        }

        // 多取一条判断后面还有没有，再给这一页补主部门与在线状态
        var limit = request.Limit ?? DefaultUserLimit;
        var users = await query.OrderBy(u => u.DisplayName).OrderBy(u => u.Id).Skip(request.Skip ?? 0).Take(limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        var page = users.Take(limit).ToList();
        List<Guid> pageIds = [.. page.Select(static u => u.Id)];
        var departments = await PrimaryDepartmentNamesAsync(context, pageIds).ConfigureAwait(false);
        var online = await presence.ConnectedUsersAsync(side, pageIds, cancellationToken).ConfigureAwait(false);
        return new ChatUserOptionsResponse([.. page.Select(u => new ChatUserOption(u.Id, u.UserName, u.DisplayName, u.AvatarFileId, departments.GetValueOrDefault(u.Id), online.Contains(u.Id)))], users.Count > limit);
    }

    /// <summary>
    /// 部门自身与全部下级里任职的用户
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="departmentId">部门</param>
    /// <returns>去重后的用户主键，部门不在或没人为空</returns>
    private static async Task<List<Guid>> DepartmentStaffAsync(InvocationContext context, Guid departmentId)
    {
        // 闭包表带深度 0 的自身行，一次取到部门自身与全部下级
        var subtree = await (await TenantScopedQuery.ForAsync<SysDepartmentHierarchy>(context).ConfigureAwait(false)).Where(h => h.AncestorId == departmentId).Select(static h => h.DescendantId).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return subtree.Count == 0
            ? []
            : [.. (await (await TenantScopedQuery.ForAsync<SysUserDepartment>(context).ConfigureAwait(false)).Where(m => subtree.Contains(m.DepartmentId)).Select(static m => m.UserId).ToListAsync(context.CancellationToken).ConfigureAwait(false)).Distinct()];
    }

    /// <summary>
    /// 一批用户的主部门名称
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="userIds">用户主键</param>
    /// <returns>按用户索引的部门名称，没有主部门的不在里面</returns>
    private static async Task<Dictionary<Guid, string>> PrimaryDepartmentNamesAsync(InvocationContext context, List<Guid> userIds)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        // 先取主任职，再按部门主键一次取回名称
        var primary = await (await TenantScopedQuery.ForAsync<SysUserDepartment>(context).ConfigureAwait(false)).Where(m => userIds.Contains(m.UserId) && m.IsPrimary).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        if (primary.Count == 0)
        {
            return [];
        }

        var departmentIds = primary.Select(static m => m.DepartmentId).Distinct().ToList();
        var names = (await (await TenantScopedQuery.ForAsync<SysDepartment>(context).ConfigureAwait(false)).Where(d => departmentIds.Contains(d.Id)).ToListAsync(context.CancellationToken).ConfigureAwait(false)).ToDictionary(static d => d.Id, static d => d.Name);
        var result = new Dictionary<Guid, string>(primary.Count);
        foreach (var membership in primary)
        {
            // 部门已经不在的当作没有主部门
            if (names.TryGetValue(membership.DepartmentId, out var name))
            {
                result[membership.UserId] = name;
            }
        }

        return result;
    }

    /// <summary>
    /// 取一条消息的序号，当翻页的游标
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="messageId">消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>会话内序号；消息不存在或不在这个会话里即失败</returns>
    private async Task<Result<long>> SeqOfAsync(string side, Guid conversationId, Guid messageId, CancellationToken cancellationToken)
    {
        var message = await store.MessageAsync(side, messageId, cancellationToken).ConfigureAwait(false);
        return message is not null && message.ConversationId == conversationId
            ? message.Seq
            : Error.NotFound(ChatErrors.MessageNotFound, ChatMessages.MessageNotFound, MessageArguments.Of(("id", messageId)));
    }

    /// <summary>
    /// 消息条目，带上表情回应
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="messages">消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>消息条目，顺序不变</returns>
    private async Task<IReadOnlyList<ChatMessageItem>> WithReactionsAsync(string side, IReadOnlyList<SysChatMessage> messages, CancellationToken cancellationToken)
    {
        var reactions = await store.ReactionsAsync(side, [.. messages.Select(static m => m.Id)], cancellationToken).ConfigureAwait(false);
        return [.. messages.Select(m => ChatStore.ItemOf(m, reactions[m.Id]))];
    }
}
