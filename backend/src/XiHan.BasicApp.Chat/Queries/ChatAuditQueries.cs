// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using SqlSugar;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Domain.Services;
using XiHan.BasicApp.Chat.Operations.ChatAudit;
using XiHan.BasicApp.Chat.Operations.ChatCalls;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Queries;

/// <summary>
/// 聊天审计的查询（作用域）
/// </summary>
/// <remarks>
/// 持有审计权限即看当前一侧全部会话的消息，不要求是成员。关键字匹配正文、发送人名与附件；
/// 筛选 <c>conversationId</c>、<c>senderUserId</c>（<c>eq</c>）、<c>messageType</c>（<c>eq</c> / <c>in</c>）、<c>createdAt</c>（<c>ge</c> / <c>le</c>）、<c>isRecalled</c>（<c>eq</c>）；
/// 没给 <c>isRecalled</c> 时缺省不含已撤回的，给 <c>includeRecalled</c> 为 <c>true</c> 即都看
/// 排序 <c>createdAt</c>、<c>messageType</c>，缺省按发送时间倒序。另有消息详情与会话成员（方案 H4）
/// 通话记录另列：筛选 <c>conversationId</c>、<c>initiatorUserId</c>、<c>participantUserId</c>、<c>media</c>、<c>status</c>（<c>eq</c>）、<c>endReason</c>（<c>eq</c> / <c>in</c>）、<c>startedAt</c>（<c>ge</c> / <c>le</c>），
/// 排序 <c>startedAt</c>、缺省倒序，没有关键字
/// </remarks>
/// <param name="store">按侧读写聊天表</param>
/// <param name="chats">聊天的查询（成员条目）</param>
public sealed class ChatAuditQueries(ChatStore store, ChatQueries chats)
{
    private const string FieldConversationId = "conversationId";
    private const string FieldSenderUserId = "senderUserId";
    private const string FieldMessageType = "messageType";
    private const string FieldCreatedAt = "createdAt";
    private const string FieldIsRecalled = "isRecalled";
    private const string FieldIncludeRecalled = "includeRecalled";
    private const string FieldInitiatorUserId = "initiatorUserId";
    private const string FieldParticipantUserId = "participantUserId";
    private const string FieldMedia = "media";
    private const string FieldStatus = "status";
    private const string FieldEndReason = "endReason";
    private const string FieldStartedAt = "startedAt";

    /// <summary>
    /// 分页列出消息
    /// </summary>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页消息，每条带会话名与类型；筛选或排序不支持即失败</returns>
    public async ValueTask<Result<PageResult<ChatAuditMessageResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var query = store.Messages(side);
        // 关键字在正文、发送人名与附件（JSON，含文件名）里找，命中一处即可
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(m => (m.Content != null && m.Content.Contains(keyword)) || (m.SenderName != null && m.SenderName.Contains(keyword)) || (m.Attachments != null && m.Attachments.Contains(keyword)));
        }

        // 逐个套筛选条件；recalledFiltered 记调用方有没有说明怎么看已撤回的
        var recalledFiltered = false;
        foreach (var filter in request.Filters)
        {
            var value = filter.Value?.Trim() ?? string.Empty;
            // includeRecalled 只是开关，不进查询条件：为 true 即撤回与没撤回的都看
            if (string.Equals(filter.Field, FieldIncludeRecalled, StringComparison.Ordinal))
            {
                if (!string.Equals(filter.Operator, "eq", StringComparison.Ordinal) || !bool.TryParse(value, out var include))
                {
                    return Unsupported(filter);
                }

                recalledFiltered |= include;
                continue;
            }

            var filtered = Apply(query, filter, value);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }

            recalledFiltered |= string.Equals(filter.Field, FieldIsRecalled, StringComparison.Ordinal);
        }

        // 没说明的缺省不看已撤回的
        if (!recalledFiltered)
        {
            query = query.Where(m => !m.IsRecalled);
        }

        // 没给排序按发送时间倒序，同一时刻的再按主键定先后，翻页才稳定
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(m => m.CreatedAt, OrderByType.Desc).OrderBy(m => m.Id, OrderByType.Desc);
        }

        // 给了排序就逐个套上，只认发送时间与消息类型
        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldCreatedAt => query.OrderBy(m => m.CreatedAt, direction),
                FieldMessageType => query.OrderBy(m => m.Type, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(ChatErrors.QueryUnsupported, ChatMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        // 取一页，再批量补上会话名与类型
        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        var conversations = await ConversationsAsync(side, [.. rows.Select(static m => m.ConversationId)], context.CancellationToken).ConfigureAwait(false);
        return new PageResult<ChatAuditMessageResponse>([.. rows.Select(m => ItemOf(m, conversations.GetValueOrDefault(m.ConversationId)))], total.Value, request.Page);
    }

    /// <summary>
    /// 消息详情
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="messageId">消息</param>
    /// <returns>消息、所在会话与表情回应；消息或会话不存在即失败</returns>
    public async Task<Result<ChatAuditMessageDetailResponse>> GetAsync(InvocationContext context, Guid messageId)
    {
        var side = SideRows.SideOf(context);
        var found = await store.RequireMessageAsync(side, messageId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var message))
        {
            return found.Error!;
        }

        // 群解散之后消息还在，会话要连已解散的一起找
        var conversation = await store.ConversationWithDissolvedAsync(side, message.ConversationId, context.CancellationToken).ConfigureAwait(false);
        if (!conversation.TryGetValue(out var owner))
        {
            return conversation.Error!;
        }

        var reactions = await store.ReactionsAsync(side, [message.Id], context.CancellationToken).ConfigureAwait(false);
        return new ChatAuditMessageDetailResponse(
            ItemOf(message, owner),
            ConversationOf(owner),
            message.Seq,
            ChatAttachmentsJson.Deserialize(message.Attachments),
            ChatAttachmentsJson.MentionsOf(message.MentionedUserIds),
            message.MentionAll,
            message.ReplyToMessageId,
            message.ReplyPreview,
            message.RecalledAt,
            message.IsPinned,
            message.PinnedAt,
            message.ClientMessageId,
            [.. reactions[message.Id]]);
    }

    /// <summary>
    /// 分页列出通话
    /// </summary>
    /// <remarks>
    /// 每通带它的参与者与各自的状态；解散了的群里的通话照样列出
    /// </remarks>
    /// <param name="request">分页、筛选与排序，带关键字即失败</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页通话；筛选或排序不支持即失败</returns>
    public async ValueTask<Result<PageResult<ChatAuditCallResponse>>> CallsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var cancellationToken = context.CancellationToken;
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            // 通话没有可按关键字找的文字
            return Error.Validation(ChatErrors.QueryUnsupported, ChatMessages.FilterUnsupported, MessageArguments.Of(("field", "keyword"), ("operator", "contains")));
        }

        // 逐个套筛选条件，有一个不支持就整个失败
        var query = store.Calls(side);
        foreach (var filter in request.Filters)
        {
            var filtered = ApplyCall(query, side, filter, filter.Value?.Trim() ?? string.Empty);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没给排序按发起时间倒序
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(c => c.CreatedAt, OrderByType.Desc).OrderBy(c => c.Id, OrderByType.Desc);
        }

        // 给了排序只认发起时间
        foreach (var sort in request.Sorts)
        {
            if (!string.Equals(sort.Field, FieldStartedAt, StringComparison.Ordinal))
            {
                return Error.Validation(ChatErrors.QueryUnsupported, ChatMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            query = query.OrderBy(c => c.CreatedAt, direction).OrderBy(c => c.Id, direction);
        }

        // 取一页通话，再批量取参与者、会话与用户，按通话拼起来
        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, cancellationToken).ConfigureAwait(false);
        var callIds = rows.Select(static c => c.Id).ToList();
        var participants = callIds.Count == 0
            ? []
            : await store.CallParticipants(side).Where(p => callIds.Contains(p.CallId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var conversations = await ConversationsAsync(side, [.. rows.Select(static c => c.ConversationId)], cancellationToken).ConfigureAwait(false);
        var users = await store.UsersAsync([.. rows.Select(static c => c.InitiatorUserId), .. participants.Select(static p => p.UserId)], cancellationToken).ConfigureAwait(false);
        var byCall = participants.ToLookup(static p => p.CallId);
        return new PageResult<ChatAuditCallResponse>([.. rows.Select(c => CallOf(c, conversations.GetValueOrDefault(c.ConversationId), byCall[c.Id], users))], total.Value, request.Page);
    }

    /// <summary>
    /// 会话与它现在的成员
    /// </summary>
    /// <remarks>
    /// 已解散的群给解散时还在里面的成员
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="conversationId">会话</param>
    /// <returns>会话与成员；会话不存在即失败</returns>
    public async Task<Result<ChatAuditMembersResponse>> MembersAsync(InvocationContext context, Guid conversationId)
    {
        var side = SideRows.SideOf(context);
        var cancellationToken = context.CancellationToken;
        var found = await store.ConversationWithDissolvedAsync(side, conversationId, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        // 解散时成员行一起软删除了，要按解散时刻找回来；没解散的取现有成员
        var members = conversation.IsDeleted
            ? await store.MembersAtDissolutionAsync(conversation, cancellationToken).ConfigureAwait(false)
            : await store.MembersAsync(side, conversationId, cancellationToken).ConfigureAwait(false);
        return new ChatAuditMembersResponse(ConversationOf(conversation), await chats.MemberItemsAsync(side, members, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// 会话的审计条目
    /// </summary>
    /// <param name="conversation">会话，可以是已解散的</param>
    /// <returns>审计条目，已解散的带解散时间</returns>
    private static ChatAuditConversationResponse ConversationOf(SysChatConversation conversation)
        => new(
            conversation.Id,
            conversation.Type,
            conversation.Name,
            conversation.MemberCount,
            conversation.OwnerUserId,
            conversation.DepartmentId,
            conversation.Announcement,
            conversation.CreatedAt,
            conversation.LastMessageAt,
            conversation.IsDeleted ? conversation.DeletedAt : null);

    /// <summary>
    /// 消息的审计条目
    /// </summary>
    /// <remarks>
    /// 附件只列文件名，逗号隔开；会话对不上时没有会话名、类型当单聊
    /// </remarks>
    /// <param name="message">消息</param>
    /// <param name="conversation">消息所在的会话，对不上为空</param>
    /// <returns>审计条目</returns>
    private static ChatAuditMessageResponse ItemOf(SysChatMessage message, SysChatConversation? conversation)
    {
        var names = ChatAttachmentsJson.Deserialize(message.Attachments).Select(static a => a.FileName).Where(static n => !string.IsNullOrWhiteSpace(n)).ToList();
        return new ChatAuditMessageResponse(
            message.Id,
            message.ConversationId,
            conversation?.Name,
            conversation?.Type ?? ChatConversationType.Single,
            message.SenderUserId,
            message.SenderName,
            message.Type,
            message.Content,
            names.Count == 0 ? null : string.Join(", ", names),
            message.IsRecalled,
            message.EditedAt,
            message.CreatedAt);
    }

    /// <summary>
    /// 通话的审计条目
    /// </summary>
    /// <remarks>
    /// 单聊没有会话名；时长从接通算到结束，没接通的为空；参与者里发起人排第一
    /// </remarks>
    /// <param name="call">通话</param>
    /// <param name="conversation">通话所在的会话，对不上为空</param>
    /// <param name="participants">这通电话的参与者</param>
    /// <param name="users">用户，按主键索引</param>
    /// <returns>审计条目</returns>
    private static ChatAuditCallResponse CallOf(SysChatCall call, SysChatConversation? conversation, IEnumerable<SysChatCallParticipant> participants, IReadOnlyDictionary<Guid, SysUser> users)
        => new(
            call.Id,
            call.ConversationId,
            conversation?.Type == ChatConversationType.Single ? null : conversation?.Name,
            conversation?.Type ?? ChatConversationType.Single,
            call.InitiatorUserId,
            users.GetValueOrDefault(call.InitiatorUserId)?.UserName,
            call.Media,
            call.Status,
            call.EndReason,
            call.CreatedAt,
            call.AnsweredAt,
            call.EndedAt,
            call is { AnsweredAt: { } answered, EndedAt: { } ended } ? Math.Max(0, (int)(ended - answered).TotalSeconds) : null,
            [.. participants
                .OrderByDescending(p => p.UserId == call.InitiatorUserId)
                .ThenBy(static p => p.UserId)
                .Select(p =>
                {
                    var user = users.GetValueOrDefault(p.UserId);
                    return new ChatCallParticipantItem(p.UserId, user?.UserName, user?.DisplayName, user?.AvatarFileId, p.Status, p.JoinedAt, p.LeftAt);
                })]);

    /// <summary>
    /// 给通话查询套一个筛选条件
    /// </summary>
    /// <param name="query">套到现在的查询</param>
    /// <param name="side">侧，按参与人筛时子查询要用</param>
    /// <param name="filter">筛选条件</param>
    /// <param name="value">去掉首尾空白的取值</param>
    /// <returns>套好条件的查询；字段、操作符或取值不支持即失败</returns>
    private static Result<ISugarQueryable<SysChatCall>> ApplyCall(ISugarQueryable<SysChatCall> query, string side, PageFilter filter, string value)
    {
        switch (filter.Field, filter.Operator)
        {
            case (FieldConversationId, "eq"):
                return Guid.TryParse(value, out var conversationId) ? Result.Success(query.Where(c => c.ConversationId == conversationId)) : Unsupported(filter);
            case (FieldInitiatorUserId, "eq"):
                return Guid.TryParse(value, out var initiatorId) ? Result.Success(query.Where(c => c.InitiatorUserId == initiatorId)) : Unsupported(filter);
            // 参与者在另一张表，用子查询判断；侧与软删除在子查询里要另写一遍
            case (FieldParticipantUserId, "eq"):
                return Guid.TryParse(value, out var participantId)
                    ? Result.Success(query.Where(c => SqlFunc.Subqueryable<SysChatCallParticipant>().Where(p => p.CallId == c.Id && p.UserId == participantId && p.TenantId == side && !p.IsDeleted).Any()))
                    : Unsupported(filter);
            // 枚举不分大小写，能解析但没定义的数值同样拒绝
            case (FieldMedia, "eq"):
                return Enum.TryParse<ChatCallMedia>(value, ignoreCase: true, out var media) && Enum.IsDefined(media) ? Result.Success(query.Where(c => c.Media == media)) : Unsupported(filter);
            case (FieldStatus, "eq"):
                return Enum.TryParse<ChatCallStatus>(value, ignoreCase: true, out var status) && Enum.IsDefined(status) ? Result.Success(query.Where(c => c.Status == status)) : Unsupported(filter);
            // 结束原因可以逗号隔开给多个，有一个认不出就整个拒绝
            case (FieldEndReason, "eq" or "in"):
                var reasons = new List<ChatCallEndReason?>();
                foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!Enum.TryParse<ChatCallEndReason>(part, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
                    {
                        return Unsupported(filter);
                    }

                    reasons.Add(parsed);
                }

                return reasons.Count == 0 ? Unsupported(filter) : Result.Success(query.Where(c => reasons.Contains(c.EndReason)));
            // 起止时间没带时区的按 UTC 算
            case (FieldStartedAt, "ge" or "le"):
                if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                {
                    return Unsupported(filter);
                }

                return Result.Success(string.Equals(filter.Operator, "ge", StringComparison.Ordinal) ? query.Where(c => c.CreatedAt >= at) : query.Where(c => c.CreatedAt <= at));
            default:
                return Unsupported(filter);
        }
    }

    /// <summary>
    /// 给消息查询套一个筛选条件
    /// </summary>
    /// <param name="query">套到现在的查询</param>
    /// <param name="filter">筛选条件</param>
    /// <param name="value">去掉首尾空白的取值</param>
    /// <returns>套好条件的查询；字段、操作符或取值不支持即失败</returns>
    private static Result<ISugarQueryable<SysChatMessage>> Apply(ISugarQueryable<SysChatMessage> query, PageFilter filter, string value)
    {
        switch (filter.Field, filter.Operator)
        {
            case (FieldConversationId, "eq"):
                return Guid.TryParse(value, out var conversationId) ? Result.Success(query.Where(m => m.ConversationId == conversationId)) : Unsupported(filter);
            case (FieldSenderUserId, "eq"):
                return Guid.TryParse(value, out var senderId) ? Result.Success(query.Where(m => m.SenderUserId == senderId)) : Unsupported(filter);
            // 枚举不分大小写，能解析但没定义的数值同样拒绝
            case (FieldMessageType, "eq"):
                return Enum.TryParse<ChatMessageType>(value, ignoreCase: true, out var type) && Enum.IsDefined(type) ? Result.Success(query.Where(m => m.Type == type)) : Unsupported(filter);
            // 类型可以逗号隔开给多个，有一个认不出就整个拒绝
            case (FieldMessageType, "in"):
                var types = new List<ChatMessageType>();
                foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!Enum.TryParse<ChatMessageType>(part, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
                    {
                        return Unsupported(filter);
                    }

                    types.Add(parsed);
                }

                return types.Count == 0 ? Unsupported(filter) : Result.Success(query.Where(m => types.Contains(m.Type)));
            // 起止时间没带时区的按 UTC 算
            case (FieldCreatedAt, "ge" or "le"):
                if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                {
                    return Unsupported(filter);
                }

                return Result.Success(string.Equals(filter.Operator, "ge", StringComparison.Ordinal) ? query.Where(m => m.CreatedAt >= at) : query.Where(m => m.CreatedAt <= at));
            case (FieldIsRecalled, "eq"):
                return bool.TryParse(value, out var recalled) ? Result.Success(query.Where(m => m.IsRecalled == recalled)) : Unsupported(filter);
            default:
                return Unsupported(filter);
        }
    }

    /// <summary>
    /// 筛选条件不支持的错误
    /// </summary>
    /// <param name="filter">筛选条件</param>
    /// <returns>带字段与操作符的校验错误</returns>
    private static Error Unsupported(PageFilter filter)
        => Error.Validation(ChatErrors.QueryUnsupported, ChatMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));

    /// <summary>
    /// 批量取会话，连已解散的
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="conversationIds">会话主键，可以重复</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按主键索引的会话，找不到的不在里面</returns>
    private async Task<IReadOnlyDictionary<Guid, SysChatConversation>> ConversationsAsync(string side, IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken)
    {
        var ids = conversationIds.Distinct().ToList();
        // 解散了的群的消息还在，会话名照样要对得上
        return ids.Count == 0 ? new Dictionary<Guid, SysChatConversation>() : (await store.ConversationsWithDissolved(side).Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(static c => c.Id);
    }
}
