// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Operations.ChatConversations;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Assistants;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Domain.Services;

/// <summary>
/// 会话与群治理（作用域）
/// </summary>
/// <remarks>
/// 单聊按两人唯一；建群含群主至少两人、发起人为群主；部门群只有本部门的成员能进、打开时补齐部门成员，群主就是部门负责人、没有管理员，名称随部门（方案 H3）；
/// 群治理里改信息与禁言在群聊与部门群都行，加人、移出、转让群主、设管理员与解散只在群聊；群聊的群主不能退群或被移出，只能转让或解散。治理产生的系统提示与会话变更在提交之后推给成员
/// 平台没有部门（部门是租户库实体），部门群只在租户一侧
/// </remarks>
/// <param name="store">按侧读写聊天表</param>
/// <param name="departments">部门仓储</param>
/// <param name="messages">消息服务（系统提示）</param>
/// <param name="calls">通话（解散时收场）</param>
/// <param name="texts">系统提示文案</param>
/// <param name="push">推送</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源</param>
/// <param name="presence">在线状态</param>
public sealed class ChatConversationService(
    ChatStore store,
    IRepository<SysDepartment, Guid> departments,
    ChatMessageService messages,
    ChatCallService calls,
    ChatTexts texts,
    ChatPush push,
    IIdGenerator<Guid> ids,
    TimeProvider clock,
    IRealtimePresence presence)
{
    /// <summary>
    /// 打开单聊，没有即建
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="peerUserId">对方</param>
    /// <returns>会话与是否新建，对方是自己、不存在或不在这一侧为失败</returns>
    public async Task<Result<ChatConversationOpenResponse>> OpenSingleAsync(InvocationContext context, ChatCaller caller, Guid peerUserId)
    {
        if (peerUserId == caller.UserId)
        {
            return Error.Validation(ChatErrors.SelfConversation, ChatMessages.SelfConversation);
        }

        // 同一对用户只有一个单聊：先按唯一键找，有就直接打开
        var pairKey = ChatRules.PairKeyOf(caller.UserId, peerUserId);
        var existing = await store.Conversations(caller.Side).Where(c => c.PairKey == pairKey).Take(1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        if (existing.Count > 0)
        {
            return OpenedOf(existing[0], created: false);
        }

        // 没有才建：两个人都得属于这一侧，否则对方看不到这个会话
        var people = await store.RequireUsersInSideAsync(caller.Side, [caller.UserId, peerUserId], context.CancellationToken).ConfigureAwait(false);
        if (people.IsFailure)
        {
            return people.Error!;
        }

        var conversation = new SysChatConversation { Id = ids.NewId(), TenantId = caller.Side, Type = ChatConversationType.Single, PairKey = pairKey, MemberCount = 2 };
        await store.Rows.InsertAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        await AddMemberRowsAsync(caller.Side, conversation.Id, [caller.UserId, peerUserId], ownerUserId: null, context.CancellationToken).ConfigureAwait(false);
        return OpenedOf(conversation, created: true);
    }

    /// <summary>
    /// 打开与助手的会话，没有即建
    /// </summary>
    /// <remarks>
    /// 只有本人一个成员
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="assistant">助手</param>
    /// <returns>会话与是否新建</returns>
    public async Task<Result<(SysChatConversation Conversation, bool Created)>> OpenAssistantAsync(InvocationContext context, ChatCaller caller, ChatAssistantInfo assistant)
    {
        // 一个用户对一个助手只有一个会话，有就直接打开
        var pairKey = ChatRules.AssistantPairKeyOf(assistant.Id, caller.UserId);
        var existing = await store.Conversations(caller.Side).Where(c => c.PairKey == pairKey).Take(1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        if (existing.Count > 0)
        {
            return (existing[0], false);
        }

        // 名字与头像存的是建会话时的样子
        var conversation = new SysChatConversation { Id = ids.NewId(), TenantId = caller.Side, Type = ChatConversationType.Assistant, Name = assistant.Name, Avatar = assistant.Avatar, AssistantId = assistant.Id, PairKey = pairKey, MemberCount = 1 };
        await store.Rows.InsertAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        await AddMemberRowsAsync(caller.Side, conversation.Id, [caller.UserId], ownerUserId: null, context.CancellationToken).ConfigureAwait(false);
        return (conversation, true);
    }

    /// <summary>
    /// 建群：发起人为群主，追加建群提示
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="name">群名</param>
    /// <param name="memberUserIds">邀请的成员，发起人不用写进来</param>
    /// <returns>新群，不到两个人或有人不在这一侧为失败</returns>
    public async Task<Result<ChatConversationOpenResponse>> CreateGroupAsync(InvocationContext context, ChatCaller caller, string name, IReadOnlyList<Guid> memberUserIds)
    {
        // 发起人自动算进去，去掉空值与重复的之后至少要两个人
        var memberIds = memberUserIds.Where(static id => id != Guid.Empty).Append(caller.UserId).Distinct().ToList();
        if (memberIds.Count < 2)
        {
            return Error.Validation(ChatErrors.GroupTooSmall, ChatMessages.GroupTooSmall, MessageArguments.Of(("min", 2)));
        }

        var people = await store.RequireUsersInSideAsync(caller.Side, memberIds, context.CancellationToken).ConfigureAwait(false);
        if (!people.TryGetValue(out var users))
        {
            return people.Error!;
        }

        // 写会话与成员行，再追加一条建群提示
        var conversation = new SysChatConversation { Id = ids.NewId(), TenantId = caller.Side, Type = ChatConversationType.Group, Name = name.Trim(), OwnerUserId = caller.UserId, MemberCount = memberIds.Count };
        await store.Rows.InsertAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        await AddMemberRowsAsync(caller.Side, conversation.Id, memberIds, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        var text = texts.Render(context, ChatMessages.SystemGroupCreated, ("name", users[caller.UserId].UserName));
        var system = await messages.AppendSystemAsync(context, caller.Side, conversation.Id, text, text, senderUserId: null, senderName: null).ConfigureAwait(false);
        if (!system.TryGetValue(out var appended))
        {
            return system.Error!;
        }

        // 先推会话变更，再推建群提示，都在提交之后发出
        await push.ChangedAsync(caller.Side, conversation.Id, ChatRealtimeMethods.ChangeTypes.Created, memberIds, context.CancellationToken).ConfigureAwait(false);
        await push.MessageAsync(caller.Side, ChatStore.ItemOf(appended.Message), appended.Conversation, memberIds, context.CancellationToken).ConfigureAwait(false);
        return OpenedOf(appended.Conversation, created: true);
    }

    /// <summary>
    /// 打开部门群，没有即建，并把部门现有的成员补进群、名称与群主对齐到部门
    /// </summary>
    /// <remarks>
    /// 只有本部门的成员能进；离开部门的成员保留会话历史、不在这里移除（移除随部门归属事件）
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="departmentId">部门</param>
    /// <returns>部门群与是否新建，部门不存在或调用方不在部门里为失败</returns>
    public async Task<Result<ChatConversationOpenResponse>> OpenDepartmentAsync(InvocationContext context, ChatCaller caller, Guid departmentId)
    {
        if (!(await departments.FindAsync(departmentId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var department))
        {
            return Error.NotFound(ChatErrors.DepartmentNotFound, ChatMessages.DepartmentNotFound, MessageArguments.Of(("id", departmentId)));
        }

        // 部门现有的成员有两个用处：判断调用方能不能进，以及补齐群成员
        var departmentUsers = (await (await TenantScopedQuery.ForAsync<SysUserDepartment>(context).ConfigureAwait(false)).Where(m => m.DepartmentId == departmentId).Select(static m => m.UserId).ToListAsync(context.CancellationToken).ConfigureAwait(false)).Distinct().ToList();
        if (!departmentUsers.Contains(caller.UserId))
        {
            return Error.Denied(ChatErrors.NotInDepartment, ChatMessages.NotInDepartment);
        }

        // 还没有部门群就建一个，名称随部门
        var conversation = await DepartmentConversationAsync(caller.Side, departmentId, context.CancellationToken).ConfigureAwait(false);
        var created = conversation is null;
        if (conversation is null)
        {
            conversation = new SysChatConversation { Id = ids.NewId(), TenantId = caller.Side, Type = ChatConversationType.Department, Name = department.Name, DepartmentId = departmentId };
            await store.Rows.InsertAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        }

        // 只补还不在群里的部门成员
        var existing = (await store.MemberIdsAsync(caller.Side, conversation.Id, context.CancellationToken).ConfigureAwait(false)).ToHashSet();
        var missing = departmentUsers.Where(id => !existing.Contains(id)).ToList();
        if (missing.Count > 0)
        {
            var people = await store.RequireUsersInSideAsync(caller.Side, missing, context.CancellationToken).ConfigureAwait(false);
            if (people.IsFailure)
            {
                return people.Error!;
            }

            await AddMemberRowsAsync(caller.Side, conversation.Id, missing, ownerUserId: null, context.CancellationToken).ConfigureAwait(false);
        }

        // 新建或补过人才重算成员数，平常打开不写库
        if (created || missing.Count > 0)
        {
            var recounted = await RecountAsync(caller.Side, conversation.Id, context.CancellationToken).ConfigureAwait(false);
            if (!recounted.TryGetValue(out conversation))
            {
                return recounted.Error!;
            }
        }

        // 新建或补过人、漏了部门的变更事件时才去加锁对齐名称与群主，平常打开不写库
        if (created || missing.Count > 0 || conversation.Name != department.Name || conversation.OwnerUserId != OwnerOf(department, existing))
        {
            var aligned = await AlignDepartmentAsync(caller.Side, conversation.Id, context.CancellationToken).ConfigureAwait(false);
            if (!aligned.TryGetValue(out var alignment))
            {
                return aligned.Error!;
            }

            conversation = alignment.Conversation;
            // 已有的群里还有别人开着，告诉他们重取；刚建的群没人开着，不用推
            if (alignment.Changed && !created)
            {
                await push.ChangedAsync(caller.Side, conversation.Id, ChatRealtimeMethods.ChangeTypes.InfoChanged, [.. existing, .. missing], context.CancellationToken).ConfigureAwait(false);
            }
        }

        return OpenedOf(conversation, created);
    }

    /// <summary>
    /// 把部门群的名称与群主对齐到部门现在的资料
    /// </summary>
    /// <remarks>
    /// 名称就是部门的名称；群主是部门负责人，没设负责人、或他不在群里（不在这个部门）就没有群主
    /// 当上群主的人一并解除禁言：群主不能被禁言，留着就没人能替他解除了。原来就对得上时什么都不写，重复调用没有副作用
    /// </remarks>
    /// <param name="side">侧（租户 ID）</param>
    /// <param name="conversationId">部门群</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>对齐之后的会话与这次有没有改动，会话不存在为失败</returns>
    public async Task<Result<DepartmentAlignment>> AlignDepartmentAsync(string side, Guid conversationId, CancellationToken cancellationToken)
    {
        // 先锁住会话行，再读部门与成员：换负责人与他进出部门的消息可能同时在处理，后拿到锁的那个看得到前一个写下的
        var found = await store.LockedConversationAsync(side, conversationId, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        // 部门已经删了就保持原样：删之前成员都已移出，群里没有人了
        if (conversation.DepartmentId is not { } departmentId || !(await departments.FindAsync(departmentId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var department))
        {
            return new DepartmentAlignment(conversation, false);
        }

        var members = await store.MembersAsync(side, conversationId, cancellationToken).ConfigureAwait(false);
        var owner = OwnerOf(department, members.Select(static m => m.UserId).ToHashSet());
        // 不再是负责人的退回普通成员，只写角色这一列
        var demoted = members.Where(m => m.Role == ChatMemberRole.Owner && m.UserId != owner).ToList();
        demoted.ForEach(static m => m.Role = ChatMemberRole.Member);
        await store.Rows.UpdateColumnsAsync(demoted, [nameof(SysChatConversationMember.Role)], cancellationToken).ConfigureAwait(false);
        // 负责人当上群主
        var promoted = members.Where(m => m.Role != ChatMemberRole.Owner && m.UserId == owner).ToList();
        promoted.ForEach(static m => (m.Role, m.IsSilenced) = (ChatMemberRole.Owner, false));
        await store.Rows.UpdateColumnsAsync(promoted, [nameof(SysChatConversationMember.Role), nameof(SysChatConversationMember.IsSilenced)], cancellationToken).ConfigureAwait(false);

        var changed = demoted.Count > 0 || promoted.Count > 0;
        // 会话行上的名称与群主有一个对不上才写
        if (conversation.Name != department.Name || conversation.OwnerUserId != owner)
        {
            conversation.Name = department.Name;
            conversation.OwnerUserId = owner;
            await store.Rows.UpdateAsync(conversation, cancellationToken).ConfigureAwait(false);
            changed = true;
        }

        return new DepartmentAlignment(conversation, changed);
    }

    /// <summary>
    /// 部门群该由谁当群主
    /// </summary>
    /// <param name="department">部门</param>
    /// <param name="memberIds">群成员</param>
    /// <returns>部门负责人；没设或他不在群里为空</returns>
    private static Guid? OwnerOf(SysDepartment department, HashSet<Guid> memberIds)
        => department.LeaderUserId is { } leader && memberIds.Contains(leader) ? leader : null;

    /// <summary>
    /// 加群成员（群主或管理员，只在群聊）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="userIds">要加的用户</param>
    /// <returns>请求里的用户都在群里时成功（已在群里的也算成功）</returns>
    public async Task<Result<BatchResult>> AddMembersAsync(InvocationContext context, ChatCaller caller, Guid conversationId, IReadOnlyList<Guid> userIds)
    {
        var governed = await GroupForManagerAsync(context, caller, conversationId).ConfigureAwait(false);
        if (governed.IsFailure)
        {
            return governed.Error!;
        }

        var existing = (await store.MemberIdsAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false)).ToHashSet();
        var requested = userIds.Where(static id => id != Guid.Empty).Distinct().ToList();
        var missing = requested.Where(id => !existing.Contains(id)).ToList();
        // 要加的人都已经在群里：照样成功，只推一次变更，不写提示
        if (missing.Count == 0)
        {
            await push.ChangedAsync(caller.Side, conversationId, ChatRealtimeMethods.ChangeTypes.MemberAdded, existing, context.CancellationToken).ConfigureAwait(false);
            return new BatchResult(requested, []);
        }

        // 新成员须属于这一侧；操作人一起查出来，提示里要写他的名字
        var people = await store.RequireUsersInSideAsync(caller.Side, [.. missing, caller.UserId], context.CancellationToken).ConfigureAwait(false);
        if (!people.TryGetValue(out var users))
        {
            return people.Error!;
        }

        // 写成员行，再写邀请提示、更新成员数，推给原有成员与新成员
        await AddMemberRowsAsync(caller.Side, conversationId, missing, ownerUserId: null, context.CancellationToken).ConfigureAwait(false);
        var text = texts.Render(context, ChatMessages.SystemMembersInvited, ("operator", users[caller.UserId].UserName), ("names", texts.Names(context, [.. missing.Select(id => users[id].UserName)])));
        var recipients = existing.Concat(missing).ToList();
        var announced = await AnnounceAsync(context, caller, conversationId, text, ChatRealtimeMethods.ChangeTypes.MemberAdded, recipients, recipients.Count).ConfigureAwait(false);
        return announced.IsFailure ? announced.Error! : new BatchResult(requested, []);
    }

    /// <summary>
    /// 移出群成员（群主或管理员，只在群聊）：逐个成功或失败
    /// </summary>
    /// <remarks>
    /// 不是成员、群主、自己（自己用退群）逐项失败；移出的人一并写一条系统提示，剩下的成员收到会话变更与提示，被移出的人只收会话变更
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="userIds">要移出的用户</param>
    /// <returns>移出的与逐项失败的，一个都没移出也是成功；会话不能治理为失败</returns>
    public async Task<Result<BatchResult>> RemoveMembersAsync(InvocationContext context, ChatCaller caller, Guid conversationId, IReadOnlyList<Guid> userIds)
    {
        var governed = await GroupForManagerAsync(context, caller, conversationId).ConfigureAwait(false);
        if (!governed.TryGetValue(out var conversation))
        {
            return governed.Error!;
        }

        var current = (await store.MembersAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static m => m.UserId);
        var removed = new List<SysChatConversationMember>();
        var failed = new List<BatchFailure>();
        // 逐个判断：自己要走退群，不是成员的与群主移不了，记失败，不影响其余的人
        foreach (var userId in userIds.Distinct())
        {
            if (userId == caller.UserId)
            {
                failed.Add(new BatchFailure(userId, ChatErrors.SelfTarget, ChatMessages.SelfTarget.L()));
            }
            else if (!current.TryGetValue(userId, out var member))
            {
                failed.Add(new BatchFailure(userId, ChatErrors.NotMember, ChatMessages.NotMember.L()));
            }
            else if (conversation.OwnerUserId == userId)
            {
                failed.Add(new BatchFailure(userId, ChatErrors.OwnerCannotLeave, ChatMessages.OwnerCannotLeave.L()));
            }
            else
            {
                removed.Add(member);
            }
        }

        // 没有人被移出，不写提示也不推送
        if (removed.Count == 0)
        {
            return new BatchResult([], failed);
        }

        foreach (var member in removed)
        {
            await store.Rows.SoftDeleteAsync(member, context.CancellationToken).ConfigureAwait(false);
        }

        // 一次移出几个人只写一条提示，推给留下的成员
        var users = await store.UsersAsync([caller.UserId, .. removed.Select(static m => m.UserId)], context.CancellationToken).ConfigureAwait(false);
        var text = texts.Render(context, ChatMessages.SystemMembersRemoved, ("operator", users.GetValueOrDefault(caller.UserId)?.UserName), ("names", texts.Names(context, [.. removed.Select(m => users.GetValueOrDefault(m.UserId)?.UserName)])));
        var removedIds = removed.Select(static m => m.UserId).ToList();
        var remaining = current.Keys.Except(removedIds).ToList();
        var announced = await AnnounceAsync(context, caller, conversationId, text, ChatRealtimeMethods.ChangeTypes.MemberRemoved, remaining, remaining.Count).ConfigureAwait(false);
        if (announced.IsFailure)
        {
            return announced.Error!;
        }

        // 被移出的人另推一种变更，端上据此把会话拿掉
        await push.ChangedAsync(caller.Side, conversationId, ChatRealtimeMethods.ChangeTypes.Removed, removedIds, context.CancellationToken).ConfigureAwait(false);
        return new BatchResult(removedIds, failed);
    }

    /// <summary>
    /// 退群（只在群聊，群主须先转让）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <returns>不是群聊、调用方是群主或不是成员为失败</returns>
    public async Task<Result> LeaveAsync(InvocationContext context, ChatCaller caller, Guid conversationId)
    {
        var found = await store.ConversationAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        // 只有群聊能退；群主要先转让，群里不能没有群主
        if (conversation.Type != ChatConversationType.Group)
        {
            return Error.Validation(ChatErrors.GroupOnly, ChatMessages.GroupOnly);
        }

        if (conversation.OwnerUserId == caller.UserId)
        {
            return Error.Validation(ChatErrors.OwnerCannotLeave, ChatMessages.OwnerCannotLeave);
        }

        var member = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!member.TryGetValue(out var leaving))
        {
            return member.Error!;
        }

        // 软删除自己的成员行，下面取到的成员就只剩留下的人
        await store.Rows.SoftDeleteAsync(leaving, context.CancellationToken).ConfigureAwait(false);
        var users = await store.UsersAsync([caller.UserId], context.CancellationToken).ConfigureAwait(false);
        var text = texts.Render(context, ChatMessages.SystemMemberLeft, ("name", users.GetValueOrDefault(caller.UserId)?.UserName));
        var remaining = await store.MemberIdsAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        var announced = await AnnounceAsync(context, caller, conversationId, text, ChatRealtimeMethods.ChangeTypes.MemberRemoved, remaining, remaining.Count).ConfigureAwait(false);
        if (announced.IsFailure)
        {
            return announced.Error!;
        }

        // 本人的各端另推「已退群」，把会话拿掉
        await push.ChangedAsync(caller.Side, conversationId, ChatRealtimeMethods.ChangeTypes.Left, [caller.UserId], context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 改群信息
    /// </summary>
    /// <remarks>
    /// 群主或管理员；部门群不能改名，公告变了追加以操作人身份发出的公告
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">要改的内容：没给的字段不改，公告、描述与头像给空白即清空</param>
    /// <returns>单聊、调用方不是群主或管理员、改部门群的名称、头像不合要求为失败</returns>
    public async Task<Result> UpdateInfoAsync(InvocationContext context, ChatCaller caller, UpdateConversationInfoRequest request)
    {
        var found = await store.LockedConversationAsync(caller.Side, request.ConversationId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        if (conversation.Type == ChatConversationType.Single)
        {
            return Error.Validation(ChatErrors.SingleUnsupported, ChatMessages.SingleUnsupported);
        }

        var manager = await store.RequireManagerAsync(caller.Side, conversation.Id, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (manager.IsFailure)
        {
            return manager.Error!;
        }

        // 名称空白即不改；部门群的名称随部门，不能改
        if (!string.IsNullOrWhiteSpace(request.ConversationName))
        {
            if (conversation.Type == ChatConversationType.Department)
            {
                return Error.Validation(ChatErrors.DepartmentNameLocked, ChatMessages.DepartmentNameLocked);
            }

            conversation.Name = request.ConversationName.Trim();
        }

        // 记下公告变没变，变了才另发一条公告消息
        var announcementChanged = false;
        if (request.Announcement is not null)
        {
            var announcement = Texts.Trimmed(request.Announcement, 2000);
            announcementChanged = !string.Equals(conversation.Announcement, announcement, StringComparison.Ordinal);
            conversation.Announcement = announcement;
        }

        if (request.Description is not null)
        {
            conversation.Description = Texts.Trimmed(request.Description, 500);
        }

        if (request.Avatar is not null)
        {
            var avatar = Texts.Trimmed(request.Avatar, 500);
            if (Guid.TryParse(avatar, out var avatarFileId))
            {
                // 文件主键统一存小写连字符形式，换地址时按它与会话头像比对
                avatar = avatarFileId.ToString();
            }

            // 换成文件头像时，文件须是调用方自己在聊天里上传的
            var checkedAvatar = await messages.EnsureAvatarAsync(context, caller, conversation.Avatar, avatar).ConfigureAwait(false);
            if (checkedAvatar.IsFailure)
            {
                return checkedAvatar.Error!;
            }

            conversation.Avatar = avatar;
        }

        // 先存会话、推会话变更；公告换了新内容再发公告消息，清空的不发
        await store.Rows.UpdateAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        var recipients = await store.MemberIdsAsync(caller.Side, conversation.Id, context.CancellationToken).ConfigureAwait(false);
        await push.ChangedAsync(caller.Side, conversation.Id, ChatRealtimeMethods.ChangeTypes.InfoChanged, recipients, context.CancellationToken).ConfigureAwait(false);
        if (announcementChanged && conversation.Announcement is { } text)
        {
            // 公告以操作人的身份进消息流（前端渲染为带发布人的公告卡片），正文是公告全文
            var users = await store.UsersAsync([caller.UserId], context.CancellationToken).ConfigureAwait(false);
            var preview = texts.Render(context, ChatMessages.SystemAnnouncement, ("text", Texts.Clip(text, 60)));
            var system = await messages.AppendSystemAsync(context, caller.Side, conversation.Id, text, preview, caller.UserId, users.GetValueOrDefault(caller.UserId)?.UserName).ConfigureAwait(false);
            if (!system.TryGetValue(out var appended))
            {
                return system.Error!;
            }

            await push.MessageAsync(caller.Side, ChatStore.ItemOf(appended.Message), appended.Conversation, recipients, context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 转让群主
    /// </summary>
    /// <remarks>
    /// 只在群聊、只有群主；旧群主降为普通成员
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="newOwnerUserId">新群主</param>
    /// <returns>不是群聊、调用方不是群主、转给自己或新群主不是成员为失败</returns>
    public async Task<Result> TransferOwnerAsync(InvocationContext context, ChatCaller caller, Guid conversationId, Guid newOwnerUserId)
    {
        var found = await store.LockedConversationAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        if (conversation.Type != ChatConversationType.Group)
        {
            return Error.Validation(ChatErrors.GroupOnly, ChatMessages.GroupOnly);
        }

        if (conversation.OwnerUserId != caller.UserId)
        {
            return Error.Denied(ChatErrors.OwnerRequired, ChatMessages.OwnerRequired);
        }

        if (newOwnerUserId == caller.UserId)
        {
            return Error.Validation(ChatErrors.SelfTarget, ChatMessages.SelfTarget);
        }

        // 两个人都得还是成员
        var oldOwner = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        var newOwner = await store.RequireMemberAsync(caller.Side, conversationId, newOwnerUserId, context.CancellationToken).ConfigureAwait(false);
        if (!oldOwner.TryGetValue(out var from) || !newOwner.TryGetValue(out var to))
        {
            return oldOwner.IsFailure ? oldOwner.Error! : newOwner.Error!;
        }

        // 两个人的角色与会话行上的群主一起改，三处始终一致
        from.Role = ChatMemberRole.Member;
        to.Role = ChatMemberRole.Owner;
        await store.Rows.UpdateColumnsAsync([from, to], [nameof(from.Role)], context.CancellationToken).ConfigureAwait(false);
        conversation.OwnerUserId = newOwnerUserId;
        await store.Rows.UpdateAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        var users = await store.UsersAsync([caller.UserId, newOwnerUserId], context.CancellationToken).ConfigureAwait(false);
        var text = texts.Render(context, ChatMessages.SystemOwnerTransferred, ("from", users.GetValueOrDefault(caller.UserId)?.UserName), ("to", users.GetValueOrDefault(newOwnerUserId)?.UserName));
        var recipients = await store.MemberIdsAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        var announced = await AnnounceAsync(context, caller, conversationId, text, ChatRealtimeMethods.ChangeTypes.OwnerTransferred, recipients, memberCount: null).ConfigureAwait(false);
        return announced.IsFailure ? announced.Error! : Result.Success();
    }

    /// <summary>
    /// 解散群
    /// </summary>
    /// <remarks>
    /// 只在群聊、只有群主。里面还没结束的通话先结束，追加一条解散提示，再把会话与全部成员行一起软删除：
    /// 谁的会话列表里都不再有它，消息留着（保留清理照常），聊天审计照样看得到；解散提示不推给成员，他们收到的是会话变更
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <returns>不是群聊或调用方不是群主为失败</returns>
    public async Task<Result> DissolveAsync(InvocationContext context, ChatCaller caller, Guid conversationId)
    {
        var cancellationToken = context.CancellationToken;
        var found = await store.LockedConversationAsync(caller.Side, conversationId, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        if (conversation.Type != ChatConversationType.Group)
        {
            return Error.Validation(ChatErrors.GroupOnly, ChatMessages.GroupOnly);
        }

        if (conversation.OwnerUserId != caller.UserId)
        {
            return Error.Denied(ChatErrors.OwnerRequired, ChatMessages.OwnerRequired);
        }

        // 先收场没结束的通话：会话删掉之后就追加不了通话记录了
        var ended = await calls.EndForConversationAsync(context, caller.Side, conversationId).ConfigureAwait(false);
        if (ended.IsFailure)
        {
            return ended.Error!;
        }

        // 解散提示同样要赶在删除之前写，留给聊天审计看
        var users = await store.UsersAsync([caller.UserId], cancellationToken).ConfigureAwait(false);
        var text = texts.Render(context, ChatMessages.SystemGroupDissolved, ("name", users.GetValueOrDefault(caller.UserId)?.UserName));
        var system = await messages.AppendSystemAsync(context, caller.Side, conversationId, text, text, senderUserId: null, senderName: null).ConfigureAwait(false);
        if (!system.TryGetValue(out var appended))
        {
            return system.Error!;
        }

        // 拿追加提示之后的会话行去删：删除是整行更新，用先前读的那份会把消息序号写回去
        var members = await store.DissolveAsync(appended.Conversation, cancellationToken).ConfigureAwait(false);
        await push.ChangedAsync(caller.Side, conversationId, ChatRealtimeMethods.ChangeTypes.Dissolved, [.. members.Select(static m => m.UserId)], cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 禁言或解除：逐个成功或失败
    /// </summary>
    /// <remarks>
    /// 群聊与部门群的群主或管理员；群主与管理员不能禁言
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="userIds">要禁言或解除的成员</param>
    /// <param name="isSilenced">禁言为真，解除为假</param>
    /// <returns>成功的与逐项失败的；单聊或调用方不是群主、管理员为失败</returns>
    public async Task<Result<BatchResult>> SilenceAsync(InvocationContext context, ChatCaller caller, Guid conversationId, IReadOnlyList<Guid> userIds, bool isSilenced)
    {
        var found = await store.ConversationAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        if (conversation.Type == ChatConversationType.Single)
        {
            return Error.Validation(ChatErrors.SingleUnsupported, ChatMessages.SingleUnsupported);
        }

        var manager = await store.RequireManagerAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (manager.IsFailure)
        {
            return manager.Error!;
        }

        var current = await store.MembersAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        var byUser = current.ToDictionary(static m => m.UserId);
        var changed = new List<SysChatConversationMember>();
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐个判断：不是成员的、群主与管理员记失败；本来就是这个状态的算成功，不用写库
        foreach (var userId in userIds.Distinct())
        {
            if (!byUser.TryGetValue(userId, out var target))
            {
                failed.Add(new BatchFailure(userId, ChatErrors.NotMember, ChatMessages.NotMember.L()));
                continue;
            }

            if (target.Role is ChatMemberRole.Owner or ChatMemberRole.Admin)
            {
                failed.Add(new BatchFailure(userId, ChatErrors.SilenceProtected, ChatMessages.SilenceProtected.L()));
                continue;
            }

            succeeded.Add(userId);
            if (target.IsSilenced != isSilenced)
            {
                target.IsSilenced = isSilenced;
                changed.Add(target);
            }
        }

        // 成员行的未读数随新消息变，只写禁言这一列
        await store.Rows.UpdateColumnsAsync(changed, [nameof(SysChatConversationMember.IsSilenced)], context.CancellationToken).ConfigureAwait(false);
        // 全都失败就没有变化可推
        if (succeeded.Count > 0)
        {
            await push.ChangedAsync(caller.Side, conversationId, ChatRealtimeMethods.ChangeTypes.MemberSilenced, [.. current.Select(static m => m.UserId)], context.CancellationToken).ConfigureAwait(false);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 设管理员或取消（只在群聊、只有群主，在管理员与普通成员之间切换）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="userId">要改的成员</param>
    /// <param name="role">管理员或普通成员</param>
    /// <returns>改后的成员，不是群聊、调用方不是群主、目标是自己或不是成员为失败</returns>
    public async Task<Result<ChatMemberItem>> SetRoleAsync(InvocationContext context, ChatCaller caller, Guid conversationId, Guid userId, ChatMemberRole role)
    {
        var found = await store.ConversationAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        if (conversation.Type != ChatConversationType.Group)
        {
            return Error.Validation(ChatErrors.GroupOnly, ChatMessages.GroupOnly);
        }

        if (conversation.OwnerUserId != caller.UserId)
        {
            return Error.Denied(ChatErrors.OwnerRequired, ChatMessages.OwnerRequired);
        }

        // 群主不能改自己，也不能把别人设成群主：换群主只能走转让
        if (userId == caller.UserId)
        {
            return Error.Validation(ChatErrors.SelfTarget, ChatMessages.SelfTarget);
        }

        if (role is not (ChatMemberRole.Admin or ChatMemberRole.Member))
        {
            return Error.Validation(ChatErrors.RoleInvalid, ChatMessages.RoleInvalid);
        }

        var member = await store.RequireMemberAsync(caller.Side, conversationId, userId, context.CancellationToken).ConfigureAwait(false);
        if (!member.TryGetValue(out var target))
        {
            return member.Error!;
        }

        if (target.Role == ChatMemberRole.Owner)
        {
            return Error.Denied(ChatErrors.OwnerRoleLocked, ChatMessages.OwnerRoleLocked);
        }

        // 本来就是这个角色就不写库
        if (target.Role != role)
        {
            target.Role = role;
            await store.Rows.UpdateColumnsAsync([target], [nameof(target.Role)], context.CancellationToken).ConfigureAwait(false);
        }

        var recipients = await store.MemberIdsAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        await push.ChangedAsync(caller.Side, conversationId, ChatRealtimeMethods.ChangeTypes.MemberRoleChanged, recipients, context.CancellationToken).ConfigureAwait(false);
        var users = await store.UsersAsync([userId], context.CancellationToken).ConfigureAwait(false);
        var user = users.GetValueOrDefault(userId);
        var online = await presence.ConnectedUsersAsync(caller.Side, [userId], context.CancellationToken).ConfigureAwait(false);
        return new ChatMemberItem(userId, user?.UserName, user?.DisplayName, target.Role, target.IsSilenced, target.JoinedAt, user?.AvatarFileId, online.Contains(userId));
    }

    /// <summary>
    /// 会话置顶或免打扰（个人设置，只推本人的其他端）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="isPinned">置顶开关，为空即不改</param>
    /// <param name="isMuted">免打扰开关，为空即不改</param>
    /// <returns>这次改的那一项现在的值，不是成员为失败</returns>
    public async Task<Result<ChatToggleResponse>> SetPersonalAsync(InvocationContext context, ChatCaller caller, Guid conversationId, bool? isPinned, bool? isMuted)
    {
        var member = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!member.TryGetValue(out var mine))
        {
            return member.Error!;
        }

        // 置顶与免打扰共用这里，一次只给一个，没给的保持原样
        mine.IsPinned = isPinned ?? mine.IsPinned;
        mine.IsMuted = isMuted ?? mine.IsMuted;
        // 只写给了的那一项：未读数与另一项可能刚被别的请求改过
        List<string> columns = [.. isPinned.HasValue ? [nameof(mine.IsPinned)] : Array.Empty<string>(), .. isMuted.HasValue ? [nameof(mine.IsMuted)] : Array.Empty<string>()];
        await store.Rows.UpdateColumnsAsync([mine], columns, context.CancellationToken).ConfigureAwait(false);
        await push.ChangedAsync(caller.Side, conversationId, ChatRealtimeMethods.ChangeTypes.MemberSettingChanged, [caller.UserId], context.CancellationToken).ConfigureAwait(false);
        return new ChatToggleResponse(isPinned.HasValue ? mine.IsPinned : mine.IsMuted);
    }

    /// <summary>
    /// 隐藏会话或重新显示（个人设置，只推本人的其他端）
    /// </summary>
    /// <remarks>
    /// 隐藏记下此刻会话的最大消息序号，之后来了新消息会话自己回到列表；置顶、免打扰与未读都不动
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="isHidden">隐藏为真，重新显示为假</param>
    /// <returns>现在是否隐藏，不是成员为失败</returns>
    public async Task<Result<ChatToggleResponse>> SetHiddenAsync(InvocationContext context, ChatCaller caller, Guid conversationId, bool isHidden)
    {
        var member = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!member.TryGetValue(out var mine))
        {
            return member.Error!;
        }

        // 重新显示即清掉记下的序号，隐藏才去取会话此刻的最大序号
        long? hiddenUpTo = null;
        if (isHidden)
        {
            var found = await store.ConversationAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var conversation))
            {
                return found.Error!;
            }

            hiddenUpTo = conversation.LastSeq;
        }

        mine.HiddenUpToSeq = hiddenUpTo;
        await store.Rows.UpdateColumnsAsync([mine], [nameof(mine.HiddenUpToSeq)], context.CancellationToken).ConfigureAwait(false);
        await push.ChangedAsync(caller.Side, conversationId, ChatRealtimeMethods.ChangeTypes.MemberSettingChanged, [caller.UserId], context.CancellationToken).ConfigureAwait(false);
        return new ChatToggleResponse(isHidden);
    }

    /// <summary>
    /// 部门对应的部门群
    /// </summary>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="departmentId">部门</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>部门群，还没建过为空</returns>
    public async Task<SysChatConversation?> DepartmentConversationAsync(string side, Guid departmentId, CancellationToken cancellationToken)
    {
        // 取最早建的：两个人同时首次打开可能各建一个，之后都进同一个
        var found = await store.Conversations(side).Where(c => c.DepartmentId == departmentId && c.Type == ChatConversationType.Department).OrderBy(c => c.CreatedAt).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false);
        return found.Count == 0 ? null : found[0];
    }

    /// <summary>
    /// 加成员行
    /// </summary>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="conversationId">会话</param>
    /// <param name="userIds">要加的用户，须还不是成员</param>
    /// <param name="ownerUserId">其中的群主，没有群主的会话为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    public Task AddMemberRowsAsync(string side, Guid conversationId, IReadOnlyCollection<Guid> userIds, Guid? ownerUserId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var rows = userIds.Select(userId => new SysChatConversationMember
        {
            Id = ids.NewId(),
            TenantId = side,
            ConversationId = conversationId,
            UserId = userId,
            Role = ownerUserId == userId ? ChatMemberRole.Owner : ChatMemberRole.Member,
            JoinedAt = now,
        }).ToList();
        return store.Rows.InsertRangeAsync(rows, cancellationToken);
    }

    /// <summary>
    /// 重算会话的成员数
    /// </summary>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="conversationId">会话</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>更新后的会话，不存在或已解散为失败</returns>
    public async Task<Result<SysChatConversation>> RecountAsync(string side, Guid conversationId, CancellationToken cancellationToken)
    {
        // 先锁住会话行再读：会话是整行更新的，读旧了写回去会把同时发出的消息的序号与预览盖掉
        var found = await store.LockedConversationAsync(side, conversationId, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found;
        }

        conversation.MemberCount = (await store.MemberIdsAsync(side, conversationId, cancellationToken).ConfigureAwait(false)).Count;
        await store.Rows.UpdateAsync(conversation, cancellationToken).ConfigureAwait(false);
        return conversation;
    }

    /// <summary>
    /// 打开会话的响应
    /// </summary>
    /// <param name="conversation">会话</param>
    /// <param name="created">这次新建的为真</param>
    /// <returns>响应</returns>
    private static ChatConversationOpenResponse OpenedOf(SysChatConversation conversation, bool created) => new(conversation.Id, conversation.Type, conversation.Name, created);

    /// <summary>
    /// 群聊里的治理：会话存在、是群聊、调用方是群主或管理员
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <returns>会话，三项有一项不满足为失败</returns>
    private async Task<Result<SysChatConversation>> GroupForManagerAsync(InvocationContext context, ChatCaller caller, Guid conversationId)
    {
        var found = await store.ConversationAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found;
        }

        if (conversation.Type != ChatConversationType.Group)
        {
            return Error.Validation(ChatErrors.GroupOnly, ChatMessages.GroupOnly);
        }

        var manager = await store.RequireManagerAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        return manager.IsFailure ? manager.Error! : conversation;
    }

    /// <summary>
    /// 治理之后：写中性的系统提示（可同时重算成员数），推会话变更与提示给接收人
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="text">系统提示，同时作会话预览</param>
    /// <param name="changeType">会话变更的种类</param>
    /// <param name="recipients">收件的用户</param>
    /// <param name="memberCount">新的成员数，为空即不改</param>
    /// <returns>提示写不进去为失败</returns>
    private async Task<Result> AnnounceAsync(InvocationContext context, ChatCaller caller, Guid conversationId, string text, string changeType, IReadOnlyCollection<Guid> recipients, int? memberCount)
    {
        var system = await messages.AppendSystemAsync(context, caller.Side, conversationId, text, text, senderUserId: null, senderName: null, memberCount).ConfigureAwait(false);
        if (!system.TryGetValue(out var appended))
        {
            return system.Error!;
        }

        await push.ChangedAsync(caller.Side, conversationId, changeType, recipients, context.CancellationToken).ConfigureAwait(false);
        await push.MessageAsync(caller.Side, ChatStore.ItemOf(appended.Message), appended.Conversation, recipients, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
