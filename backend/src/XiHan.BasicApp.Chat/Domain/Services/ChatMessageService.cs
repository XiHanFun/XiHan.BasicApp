// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Encodings.Web;
using System.Text.Json;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Operations.ChatConversations;
using XiHan.BasicApp.Chat.Operations.ChatMessages;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Files;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Domain.Services;

/// <summary>
/// 追加了一条消息之后的消息与会话
/// </summary>
/// <param name="Message">消息</param>
/// <param name="Conversation">会话（已更新最后消息）</param>
public sealed record ChatAppended(SysChatMessage Message, SysChatConversation Conversation);

/// <summary>
/// 消息（作用域）
/// </summary>
/// <remarks>
/// 只有成员能发，禁言的不能发与编辑；文本必填不超过 4000，图片与文件至少一个附件，语音恰好一个附件、1 到 60 秒、没有正文；
/// 系统提示、助手回复、通话记录与聊天记录只由服务端追加，通话记录不能撤回与转发；提及最多 20 人且都是成员，提及所有人只有群聊的群主与管理员能用；回复只能回本会话未撤回的消息、存快照；撤回只本人 2 分钟内（清正文、留行与附件），编辑只本人的文本 5 分钟内；
/// 置顶消息单聊双方都能、群与部门群只有群主与管理员、每会话最多 10 条。附件以会话为访问范围（方案 H2）：发送时核对附件是自己在聊天里上传的文件，文件名与大小以文件记录为准
/// 转发（方案 H1）在服务端做：同一个会话里的一条或多条转到一个或多个会话，原样复制类型、正文与附件、不带「转发自」，助手回复按文本转出；
/// 合并转发把选中的消息收成一条聊天记录（正文是 JSON，附件列是里面所有消息的附件），聊天记录本身也能再转发、再合并
/// </remarks>
/// <param name="store">按侧读写聊天表</param>
/// <param name="attachments">附件文件（Files 实现）</param>
/// <param name="policy">聊天策略（敏感词）</param>
/// <param name="texts">预览文案</param>
/// <param name="push">推送</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源</param>
public sealed class ChatMessageService(
    ChatStore store,
    IEnumerable<IAttachmentFiles> attachments,
    ChatPolicy policy,
    ChatTexts texts,
    ChatPush push,
    IIdGenerator<Guid> ids,
    TimeProvider clock)
{
    /// <summary>
    /// 核对附件时最多看多少条命中文本的消息
    /// </summary>
    private const int MaxAttachmentCandidates = 200;

    /// <summary>
    /// 写聊天记录正文用的序列化
    /// </summary>
    /// <remarks>
    /// 不转义非 ASCII 字符：存下来的就是原文，长度也不被转义撑大
    /// </remarks>
    private static readonly ChatJsonContext _recordJson = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>
    /// 附件文件的存取，没装 Files 为空
    /// </summary>
    private readonly IAttachmentFiles? _files = attachments.FirstOrDefault();

    /// <summary>
    /// 发一条消息
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">会话与消息的内容</param>
    /// <returns>发出的消息，有一项核对不过就返回那个失败</returns>
    public async Task<Result<ChatMessageItem>> SendAsync(InvocationContext context, ChatCaller caller, SendChatMessageRequest request)
    {
        var found = await store.ConversationAsync(caller.Side, request.ConversationId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        // 先看人：不是成员、被禁言的不能发
        var current = await store.MembersAsync(caller.Side, request.ConversationId, context.CancellationToken).ConfigureAwait(false);
        var sender = current.FirstOrDefault(m => m.UserId == caller.UserId);
        if (sender is null)
        {
            return Error.Denied(ChatErrors.NotMember, ChatMessages.NotMember, MessageArguments.Of(("conversationId", request.ConversationId)));
        }

        if (sender.IsSilenced)
        {
            return Error.Denied(ChatErrors.Silenced, ChatMessages.Silenced);
        }

        // 提及所有人会打扰每一个成员：只在群聊里、只给群主与管理员（部门群没有群主与管理员，用不了）
        if (request.MentionAll)
        {
            if (conversation.Type != ChatConversationType.Group)
            {
                return Error.Validation(ChatErrors.MentionAllUnsupported, ChatMessages.MentionAllUnsupported);
            }

            if (sender.Role is not (ChatMemberRole.Owner or ChatMemberRole.Admin))
            {
                return Error.Denied(ChatErrors.ManagerRequired, ChatMessages.ManagerRequired);
            }
        }

        // 再看内容：敏感词、这种类型对正文与附件的要求、提及的人、被回复的消息
        var allowed = await policy.EnsureAllowedAsync(context, request.Content).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var payload = await PayloadOfAsync(context, caller, request).ConfigureAwait(false);
        if (!payload.TryGetValue(out var checkedPayload))
        {
            return payload.Error!;
        }

        var mentions = MentionsOf(request.MentionedUserIds, current);
        if (!mentions.TryGetValue(out var mentioned))
        {
            return mentions.Error!;
        }

        var reply = await ReplyPreviewAsync(context, caller.Side, request.ReplyToMessageId, request.ConversationId).ConfigureAwait(false);
        if (!reply.TryGetValue(out var replyPreview))
        {
            return reply.Error!;
        }

        // 都过了才追加，发送人的名字存快照
        var users = await store.UsersAsync([caller.UserId], context.CancellationToken).ConfigureAwait(false);
        var appended = await AppendAsync(context, caller.Side, request.ConversationId, new SysChatMessage
        {
            SenderUserId = caller.UserId,
            SenderName = users.GetValueOrDefault(caller.UserId)?.UserName,
            Type = request.MessageType,
            Content = checkedPayload.Content,
            Attachments = ChatAttachmentsJson.Serialize(checkedPayload.Attachments),
            ClientMessageId = ChatRules.Optional(request.ClientMessageId, 50),
            ReplyToMessageId = request.ReplyToMessageId,
            ReplyPreview = replyPreview.TryGetValue(out var preview) ? preview : null,
            MentionedUserIds = ChatAttachmentsJson.MentionsText(mentioned),
            MentionAll = request.MentionAll,
        }, ChatRules.Optional(checkedPayload.Content, ChatRules.MaxContentLength), checkedPayload.Attachments, caller.UserId, sender).ConfigureAwait(false);
        if (!appended.TryGetValue(out var sent))
        {
            return appended.Error!;
        }

        // 推给全体成员，包括发送人自己：他的其他端也要同步
        var item = ChatStore.ItemOf(sent.Message);
        await push.MessageAsync(caller.Side, item, sent.Conversation, [.. current.Select(static m => m.UserId)], context.CancellationToken).ConfigureAwait(false);
        return item;
    }

    /// <summary>
    /// 把同一个会话里的一条或多条消息转发到一个或多个会话：逐个会话成功或失败
    /// </summary>
    /// <remarks>
    /// 调用方须是这些消息所在会话的成员；系统提示、通话记录与已撤回的不能转发；目标会话不存在、不是成员或被禁言的逐项失败
    /// 逐条转发按原来的先后一条条追加；合并转发追加一条聊天记录，里面是这些消息当时的样子
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">要转发的消息、目标会话与是否合并</param>
    /// <returns>逐个目标会话的成功与失败；消息本身不能转发即整体失败</returns>
    public async Task<Result<BatchResult>> ForwardAsync(InvocationContext context, ChatCaller caller, ForwardChatMessageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var cancellationToken = context.CancellationToken;
        // 先核对来源：消息都在、来自同一个会话、调用方是那里的成员、没有不能转发的
        var messageIds = request.MessageIds.Distinct().ToList();
        var originals = await store.Messages(caller.Side).Where(m => messageIds.Contains(m.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (originals.Count != messageIds.Count)
        {
            var missing = messageIds.First(id => originals.TrueForAll(m => m.Id != id));
            return Error.NotFound(ChatErrors.MessageNotFound, ChatMessages.MessageNotFound, MessageArguments.Of(("id", missing)));
        }

        var sourceId = originals[0].ConversationId;
        if (originals.Exists(m => m.ConversationId != sourceId))
        {
            return Error.Validation(ChatErrors.ForwardMixedConversations, ChatMessages.ForwardMixedConversations);
        }

        var member = await store.RequireMemberAsync(caller.Side, sourceId, caller.UserId, cancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        if (originals.Exists(static m => m.IsRecalled || m.Type is ChatMessageType.System or ChatMessageType.Call))
        {
            return Error.Validation(ChatErrors.NotForwardable, ChatMessages.NotForwardable);
        }

        originals = [.. originals.OrderBy(static m => m.Seq)];
        // 聊天记录的正文是 JSON，里面的话在收进去的时候核对过
        foreach (var original in originals.Where(static m => m.Type != ChatMessageType.Record))
        {
            var allowed = await policy.EnsureAllowedAsync(context, original.Content).ConfigureAwait(false);
            if (allowed.IsFailure)
            {
                return allowed.Error!;
            }
        }

        // 定下要追加什么：合并转发是一条聊天记录；逐条转发原样复制，助手回复改成文本
        List<(ChatMessageType Type, string? Content, IReadOnlyList<ChatMessageAttachment> Files)> outgoing;
        if (request.Merge)
        {
            var merged = await RecordOfAsync(caller.Side, sourceId, originals, cancellationToken).ConfigureAwait(false);
            if (!merged.TryGetValue(out var record))
            {
                return merged.Error!;
            }

            outgoing = [(ChatMessageType.Record, record.Content, record.Files)];
        }
        else
        {
            outgoing = [.. originals.Select(static m => (m.Type == ChatMessageType.Assistant ? ChatMessageType.Text : m.Type, m.Content, ChatAttachmentsJson.Deserialize(m.Attachments)))];
        }

        var users = await store.UsersAsync([caller.UserId], cancellationToken).ConfigureAwait(false);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐个目标会话追加：不存在、不是成员、被禁言的记失败，不影响其余会话
        foreach (var conversationId in request.ConversationIds.Distinct())
        {
            if ((await store.ConversationAsync(caller.Side, conversationId, cancellationToken).ConfigureAwait(false)).IsFailure)
            {
                failed.Add(new BatchFailure(conversationId, ChatErrors.ConversationNotFound, ChatMessages.ConversationNotFound.L()));
                continue;
            }

            var current = await store.MembersAsync(caller.Side, conversationId, cancellationToken).ConfigureAwait(false);
            var sender = current.FirstOrDefault(m => m.UserId == caller.UserId);
            if (sender is null || sender.IsSilenced)
            {
                failed.Add(sender is null
                    ? new BatchFailure(conversationId, ChatErrors.NotMember, ChatMessages.NotMember.L())
                    : new BatchFailure(conversationId, ChatErrors.Silenced, ChatMessages.Silenced.L()));
                continue;
            }

            foreach (var (type, content, files) in outgoing)
            {
                var appended = await AppendAsync(context, caller.Side, conversationId, new SysChatMessage
                {
                    SenderUserId = caller.UserId,
                    SenderName = users.GetValueOrDefault(caller.UserId)?.UserName,
                    Type = type,
                    Content = content,
                    Attachments = ChatAttachmentsJson.Serialize(files),
                }, content, files, caller.UserId, sender).ConfigureAwait(false);
                if (!appended.TryGetValue(out var sent))
                {
                    return appended.Error!;
                }

                await push.MessageAsync(caller.Side, ChatStore.ItemOf(sent.Message), sent.Conversation, [.. current.Select(static m => m.UserId)], cancellationToken).ConfigureAwait(false);
            }

            succeeded.Add(conversationId);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 把一组消息收成一条聊天记录的正文与附件
    /// </summary>
    /// <remarks>
    /// 标题由前端按会话类型写：单聊带两个人的名字（先说话的在前），助手会话带里面消息的发送人，群带群名
    /// 附件取里面所有消息的附件（套着的聊天记录连它里面的一起）：目标会话的成员凭这条消息换得到每一个的下载地址
    /// </remarks>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="conversationId">这些消息所在的会话</param>
    /// <param name="originals">要合并的消息，已按序号排好</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>聊天记录的 JSON 与里面的全部附件，正文太长为失败</returns>
    private async Task<Result<(string Content, IReadOnlyList<ChatMessageAttachment> Files)>> RecordOfAsync(string side, Guid conversationId, List<SysChatMessage> originals, CancellationToken cancellationToken)
    {
        var found = await store.ConversationAsync(side, conversationId, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var source))
        {
            return found.Error!;
        }

        // 标题要用的名字按会话类型取，群与部门群用群名，这里留空
        IReadOnlyList<string> participants = [];
        if (source.Type == ChatConversationType.Single)
        {
            // 两个人按在这组消息里说话的先后排，没说话的那个在后：标题读起来与里面的第一行对得上
            var memberIds = await store.MemberIdsAsync(side, conversationId, cancellationToken).ConfigureAwait(false);
            var users = await store.UsersAsync(memberIds, cancellationToken).ConfigureAwait(false);
            // 这个人在这组消息里第一次说话的位置，没说过话的排最后
            int FirstSpokeAt(Guid id) => originals.FindIndex(m => m.SenderUserId == id) is var index and >= 0 ? index : int.MaxValue;
            participants = [.. memberIds.OrderBy(FirstSpokeAt).Select(id => users.GetValueOrDefault(id)?.UserName).Where(static name => !string.IsNullOrWhiteSpace(name)).Select(static name => name!)];
        }
        else if (source.Type == ChatConversationType.Assistant)
        {
            participants = [.. originals.Select(static m => m.SenderName).Where(static name => !string.IsNullOrWhiteSpace(name)).Select(static name => name!).Distinct(StringComparer.Ordinal)];
        }

        List<ChatRecordItem> items = [.. originals.Select(static m => new ChatRecordItem(m.SenderUserId, m.SenderName, m.CreatedAt, m.Type, m.Content, ChatAttachmentsJson.Deserialize(m.Attachments)))];
        var grouped = source.Type is ChatConversationType.Group or ChatConversationType.Department;
        var content = JsonSerializer.Serialize(new ChatRecord(source.Type, grouped ? source.Name : null, participants, items), _recordJson.ChatRecord);
        // 太长只能拒绝：JSON 截断了就读不出来
        if (content.Length > ChatRules.MaxRecordLength)
        {
            return Error.Validation(ChatErrors.RecordTooLarge, ChatMessages.RecordTooLarge);
        }

        return (content, [.. items.SelectMany(static item => item.Attachments).DistinctBy(static attachment => attachment.FileId)]);
    }

    /// <summary>
    /// 撤回（本人、限时内）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="messageId">要撤回的消息</param>
    /// <returns>不是本人发的、已经撤回、是通话记录或过了时限为失败</returns>
    public async Task<Result> RecallAsync(InvocationContext context, ChatCaller caller, Guid messageId)
    {
        var found = await store.RequireMessageAsync(caller.Side, messageId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var message))
        {
            return found.Error!;
        }

        if (message.SenderUserId != caller.UserId)
        {
            return Error.Denied(ChatErrors.NotSender, ChatMessages.NotSender);
        }

        if (message.IsRecalled)
        {
            return Error.Validation(ChatErrors.Recalled, ChatMessages.Recalled);
        }

        // 通话记录以发起人为发送人，但它记的是发生过的事，不是他写的话
        if (message.Type == ChatMessageType.Call)
        {
            return Error.Validation(ChatErrors.CallRecordLocked, ChatMessages.CallRecordLocked);
        }

        var now = clock.GetUtcNow();
        if (now - message.CreatedAt > TimeSpan.FromMinutes(ChatRules.RecallWindowMinutes))
        {
            return Error.Validation(ChatErrors.RecallExpired, ChatMessages.RecallExpired, MessageArguments.Of(("minutes", ChatRules.RecallWindowMinutes)));
        }

        // 只清正文、保留行与附件：时间线与引用它的回复不断开
        message.IsRecalled = true;
        message.RecalledAt = now;
        message.Content = null;
        await store.UpdateMessageAsync(message, context.CancellationToken).ConfigureAwait(false);

        // 撤回的是最后一条时同步刷新会话预览
        var refreshed = await RefreshPreviewAsync(caller.Side, message, texts.Render(context, ChatMessages.PreviewRecalled), context.CancellationToken).ConfigureAwait(false);
        if (refreshed.IsFailure)
        {
            return refreshed;
        }

        var recipients = await store.MemberIdsAsync(caller.Side, message.ConversationId, context.CancellationToken).ConfigureAwait(false);
        await push.RecalledAsync(caller.Side, message.ConversationId, message.Id, recipients, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 编辑（本人的文本、限时内、没被禁言）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="messageId">要编辑的消息</param>
    /// <param name="content">新的正文</param>
    /// <returns>编辑后的消息，不能编辑或新正文不合要求为失败</returns>
    public async Task<Result<ChatMessageItem>> EditAsync(InvocationContext context, ChatCaller caller, Guid messageId, string content)
    {
        var found = await store.RequireMessageAsync(caller.Side, messageId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var message))
        {
            return found.Error!;
        }

        // 先看这条能不能改：自己发的、没撤回、是文本、还在时限内
        if (message.SenderUserId != caller.UserId)
        {
            return Error.Denied(ChatErrors.NotSender, ChatMessages.NotSender);
        }

        if (message.IsRecalled)
        {
            return Error.Validation(ChatErrors.Recalled, ChatMessages.Recalled);
        }

        if (message.Type != ChatMessageType.Text)
        {
            return Error.Validation(ChatErrors.EditTextOnly, ChatMessages.EditTextOnly);
        }

        var now = clock.GetUtcNow();
        if (now - message.CreatedAt > TimeSpan.FromMinutes(ChatRules.EditWindowMinutes))
        {
            return Error.Validation(ChatErrors.EditExpired, ChatMessages.EditExpired, MessageArguments.Of(("minutes", ChatRules.EditWindowMinutes)));
        }

        // 再看人：已经退出或被禁言的，不能借编辑继续说话
        var member = await store.RequireMemberAsync(caller.Side, message.ConversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!member.TryGetValue(out var editor))
        {
            return member.Error!;
        }

        if (editor.IsSilenced)
        {
            return Error.Denied(ChatErrors.Silenced, ChatMessages.Silenced);
        }

        // 新正文照发送时的要求核对长度与敏感词
        var text = content.Trim();
        if (text.Length is 0 or > ChatRules.MaxContentLength)
        {
            return Error.Validation(ChatErrors.ContentInvalid, ChatMessages.ContentInvalid, MessageArguments.Of(("max", ChatRules.MaxContentLength)));
        }

        var allowed = await policy.EnsureAllowedAsync(context, text).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        // 直接覆盖正文、记编辑时间；它是会话最后一条时，会话预览跟着刷新
        message.Content = text;
        message.EditedAt = now;
        await store.UpdateMessageAsync(message, context.CancellationToken).ConfigureAwait(false);
        var refreshed = await RefreshPreviewAsync(caller.Side, message, texts.Preview(context, message.Type, text, []), context.CancellationToken).ConfigureAwait(false);
        if (refreshed.IsFailure)
        {
            return refreshed.Error!;
        }

        var recipients = await store.MemberIdsAsync(caller.Side, message.ConversationId, context.CancellationToken).ConfigureAwait(false);
        await push.EditedAsync(caller.Side, message, recipients, context.CancellationToken).ConfigureAwait(false);
        return ChatStore.ItemOf(message);
    }

    /// <summary>
    /// 表情回应的开关（同一消息、同一用户、同一表情再点即取消）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="messageId">消息</param>
    /// <param name="emoji">表情</param>
    /// <returns>加上为真，取消为假；消息已撤回或调用方不是成员为失败</returns>
    public async Task<Result<ChatReactionResponse>> ReactAsync(InvocationContext context, ChatCaller caller, Guid messageId, string emoji)
    {
        var normalized = emoji.Trim();
        if (normalized.Length is 0 or > 16)
        {
            return Error.Validation(ChatErrors.EmojiInvalid, ChatMessages.EmojiInvalid);
        }

        var found = await store.RequireMessageAsync(caller.Side, messageId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var message))
        {
            return found.Error!;
        }

        if (message.IsRecalled)
        {
            return Error.Validation(ChatErrors.Recalled, ChatMessages.Recalled);
        }

        var member = await store.RequireMemberAsync(caller.Side, message.ConversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        var users = await store.UsersAsync([caller.UserId], context.CancellationToken).ConfigureAwait(false);
        var userName = users.GetValueOrDefault(caller.UserId)?.UserName;
        // 这个人对这条消息已经有同一个表情就删掉，没有就加上
        var existing = (await store.Reactions(caller.Side).Where(r => r.MessageId == messageId && r.UserId == caller.UserId && r.Emoji == normalized).Take(1).ToListAsync(context.CancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (existing is not null)
        {
            await store.DeleteReactionAsync(existing, context.CancellationToken).ConfigureAwait(false);
        }
        else
        {
            await store.Rows.AppendAsync(new SysChatMessageReaction { Id = ids.NewId(), TenantId = caller.Side, ConversationId = message.ConversationId, MessageId = message.Id, UserId = caller.UserId, UserName = userName, Emoji = normalized }, context.CancellationToken).ConfigureAwait(false);
        }

        var added = existing is null;
        var recipients = await store.MemberIdsAsync(caller.Side, message.ConversationId, context.CancellationToken).ConfigureAwait(false);
        await push.ReactionAsync(caller.Side, new ChatReactionChangedPayload(message.ConversationId, message.Id, normalized, caller.UserId, userName, added), recipients, context.CancellationToken).ConfigureAwait(false);
        return new ChatReactionResponse(added);
    }

    /// <summary>
    /// 置顶或取消置顶一条消息
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="messageId">消息</param>
    /// <param name="pin">置顶为真，取消为假</param>
    /// <returns>不是成员、没有权限、要置顶的已撤回或置顶已满为失败</returns>
    public async Task<Result> PinAsync(InvocationContext context, ChatCaller caller, Guid messageId, bool pin)
    {
        var found = await store.RequireMessageAsync(caller.Side, messageId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var message))
        {
            return found.Error!;
        }

        var conversation = await store.ConversationAsync(caller.Side, message.ConversationId, context.CancellationToken).ConfigureAwait(false);
        if (!conversation.TryGetValue(out var owner))
        {
            return conversation.Error!;
        }

        var member = await store.RequireMemberAsync(caller.Side, owner.Id, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!member.TryGetValue(out var pinner))
        {
            return member.Error!;
        }

        // 单聊双方都能置顶，其余会话只有群主与管理员
        if (owner.Type != ChatConversationType.Single && pinner.Role is not (ChatMemberRole.Owner or ChatMemberRole.Admin))
        {
            return Error.Denied(ChatErrors.ManagerRequired, ChatMessages.ManagerRequired);
        }

        // 已撤回的不能再置顶，但之前置顶的可以取消
        if (pin && message.IsRecalled)
        {
            return Error.Validation(ChatErrors.Recalled, ChatMessages.Recalled);
        }

        // 已经是这个状态就不写库；新置顶的先核对没到上限
        if (pin != message.IsPinned)
        {
            if (pin && await store.Messages(caller.Side).Where(m => m.ConversationId == owner.Id && m.IsPinned).CountAsync(context.CancellationToken).ConfigureAwait(false) >= ChatRules.MaxPinnedMessages)
            {
                return Error.Conflict(ChatErrors.PinLimit, ChatMessages.PinLimit, MessageArguments.Of(("max", ChatRules.MaxPinnedMessages)));
            }

            message.IsPinned = pin;
            message.PinnedByUserId = pin ? caller.UserId : null;
            message.PinnedAt = pin ? clock.GetUtcNow() : null;
            await store.UpdateMessageAsync(message, context.CancellationToken).ConfigureAwait(false);
        }

        var recipients = await store.MemberIdsAsync(caller.Side, owner.Id, context.CancellationToken).ConfigureAwait(false);
        await push.ChangedAsync(caller.Side, owner.Id, ChatRealtimeMethods.ChangeTypes.PinnedChanged, recipients, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 标记已读：未读清零、已读位前移（不回退），已读位推给全体成员
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="conversationId">会话</param>
    /// <param name="upToMessageId">读到哪条，为空即读到最新</param>
    /// <returns>更新后的已读位，不是成员或消息不在这个会话里为失败</returns>
    public async Task<Result<ChatReadPosition>> MarkReadAsync(InvocationContext context, ChatCaller caller, Guid conversationId, Guid? upToMessageId)
    {
        var member = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!member.TryGetValue(out var reader))
        {
            return member.Error!;
        }

        // 定下读到哪：给了消息就到那条，没给就到会话的最后一条
        Guid? targetId;
        long targetSeq;
        if (upToMessageId is { } upTo)
        {
            var message = await store.MessageAsync(caller.Side, upTo, context.CancellationToken).ConfigureAwait(false);
            if (message is null || message.ConversationId != conversationId)
            {
                return Error.NotFound(ChatErrors.MessageNotFound, ChatMessages.MessageNotFound, MessageArguments.Of(("id", upTo)));
            }

            (targetId, targetSeq) = (message.Id, message.Seq);
        }
        else
        {
            var found = await store.ConversationAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var conversation))
            {
                return found.Error!;
            }

            (targetId, targetSeq) = (conversation.LastMessageId, conversation.LastSeq);
        }

        // 未读总是清零，已读位只往前走：晚到的请求不能把它拉回去
        reader.UnreadCount = 0;
        reader.LastReadAt = clock.GetUtcNow();
        var columns = new List<string> { nameof(reader.UnreadCount), nameof(reader.LastReadAt) };
        if (targetSeq > reader.LastReadSeq)
        {
            reader.LastReadSeq = targetSeq;
            reader.LastReadMessageId = targetId;
            columns.AddRange([nameof(reader.LastReadSeq), nameof(reader.LastReadMessageId)]);
        }

        // 只写已读相关的列：成员行读出之后，角色、禁言与个人设置可能刚被别的请求改过
        await store.Rows.UpdateColumnsAsync([reader], columns, context.CancellationToken).ConfigureAwait(false);
        var recipients = await store.MemberIdsAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        await push.ReadPositionAsync(caller.Side, new ChatReadPositionChangedPayload(conversationId, caller.UserId, reader.LastReadMessageId, reader.LastReadSeq), recipients, context.CancellationToken).ConfigureAwait(false);
        return new ChatReadPosition(caller.UserId, reader.LastReadMessageId, reader.LastReadSeq);
    }

    /// <summary>
    /// 追加一条系统提示（刷新会话预览，不加未读）
    /// </summary>
    /// <remarks>
    /// 发送人为空即中性的时间线提示；带操作人即公告这类有归属的提示。给了 <paramref name="memberCount"/> 就一并重算会话的成员数
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="conversationId">会话</param>
    /// <param name="content">正文，超长截断</param>
    /// <param name="preview">会话列表里的预览，超长截断</param>
    /// <param name="senderUserId">发送人，中性的提示为空</param>
    /// <param name="senderName">发送人的名字</param>
    /// <param name="memberCount">新的成员数，为空即不改</param>
    /// <returns>落库的消息与更新后的会话，会话不存在或已解散为失败</returns>
    public async Task<Result<ChatAppended>> AppendSystemAsync(InvocationContext context, string side, Guid conversationId, string content, string preview, Guid? senderUserId, string? senderName, int? memberCount = null)
    {
        // 取序号即锁住会话行、读回最新的会话，下面整行更新不会盖掉同时发出的消息
        var allocated = await store.NextSeqAsync(side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!allocated.TryGetValue(out var next))
        {
            return allocated.Error!;
        }

        var message = new SysChatMessage
        {
            Id = ids.NewId(),
            TenantId = side,
            ConversationId = conversationId,
            Seq = next.Seq,
            SenderUserId = senderUserId,
            SenderName = senderName,
            Type = ChatMessageType.System,
            Content = ChatRules.Truncate(content, ChatRules.MaxContentLength),
        };
        await store.Rows.AppendAsync(message, context.CancellationToken).ConfigureAwait(false);
        // 刷新会话的最后一条消息与预览
        var conversation = next.Conversation;
        conversation.LastMessageId = message.Id;
        conversation.LastMessageAt = message.CreatedAt;
        conversation.LastMessagePreview = ChatRules.Truncate(preview, ChatRules.MaxPreviewLength);
        if (memberCount is { } count)
        {
            conversation.MemberCount = count;
        }

        await store.Rows.UpdateAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        return new ChatAppended(message, conversation);
    }

    /// <summary>
    /// 追加一条助手回复（刷新会话预览，不加未读）
    /// </summary>
    /// <remarks>
    /// 助手不是成员：不核对成员、不算未读；超长截断而不是拒绝：模型已经生成完，丢掉整条代价更大
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="conversationId">助手会话</param>
    /// <param name="assistantId">助手，记作发送人</param>
    /// <param name="assistantName">助手的名字</param>
    /// <param name="content">回复的全文</param>
    /// <returns>落库的消息与更新后的会话，会话不存在或已解散为失败</returns>
    public async Task<Result<ChatAppended>> AppendAssistantAsync(InvocationContext context, string side, Guid conversationId, Guid assistantId, string assistantName, string content)
    {
        // 取序号即锁住会话行、读回最新的会话
        var allocated = await store.NextSeqAsync(side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!allocated.TryGetValue(out var next))
        {
            return allocated.Error!;
        }

        var text = ChatRules.Truncate(content, ChatRules.MaxAssistantContentLength);
        var message = new SysChatMessage
        {
            Id = ids.NewId(),
            TenantId = side,
            ConversationId = conversationId,
            Seq = next.Seq,
            SenderUserId = assistantId,
            SenderName = ChatRules.Optional(assistantName, 50),
            Type = ChatMessageType.Assistant,
            Content = text,
        };
        await store.Rows.AppendAsync(message, context.CancellationToken).ConfigureAwait(false);
        // 刷新会话的最后一条消息与预览
        var conversation = next.Conversation;
        conversation.LastMessageId = message.Id;
        conversation.LastMessageAt = message.CreatedAt;
        conversation.LastMessagePreview = texts.Preview(context, ChatMessageType.Assistant, text, []);
        await store.Rows.UpdateAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        return new ChatAppended(message, conversation);
    }

    /// <summary>
    /// 追加一条通话记录（刷新会话预览）
    /// </summary>
    /// <remarks>
    /// 发送人是发起人，正文是通话记录的 JSON；<paramref name="missedUserIds"/> 里的人各记一条未读（他们没接到这通电话）
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="conversationId">通话所在的会话</param>
    /// <param name="initiatorUserId">通话的发起人，记作发送人</param>
    /// <param name="initiatorName">发起人的名字</param>
    /// <param name="content">通话记录的 JSON</param>
    /// <param name="preview">会话列表里的预览</param>
    /// <param name="missedUserIds">没接到这通电话的人</param>
    /// <returns>落库的消息与更新后的会话，会话不存在或已解散为失败</returns>
    public async Task<Result<ChatAppended>> AppendCallAsync(InvocationContext context, string side, Guid conversationId, Guid initiatorUserId, string? initiatorName, string content, string preview, IReadOnlyCollection<Guid> missedUserIds)
    {
        // 取序号即锁住会话行、读回最新的会话
        var allocated = await store.NextSeqAsync(side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!allocated.TryGetValue(out var next))
        {
            return allocated.Error!;
        }

        var message = new SysChatMessage
        {
            Id = ids.NewId(),
            TenantId = side,
            ConversationId = conversationId,
            Seq = next.Seq,
            SenderUserId = initiatorUserId,
            SenderName = initiatorName,
            Type = ChatMessageType.Call,
            Content = content,
        };
        await store.Rows.AppendAsync(message, context.CancellationToken).ConfigureAwait(false);
        // 刷新会话的最后一条消息与预览，未读只给没接到的人加
        var conversation = next.Conversation;
        conversation.LastMessageId = message.Id;
        conversation.LastMessageAt = message.CreatedAt;
        conversation.LastMessagePreview = ChatRules.Truncate(preview, ChatRules.MaxPreviewLength);
        await store.Rows.UpdateAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        await store.IncrementUnreadForAsync(side, conversationId, missedUserIds, context.CancellationToken).ConfigureAwait(false);

        return new ChatAppended(message, conversation);
    }

    /// <summary>
    /// 秒传一个聊天附件
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="request">文件的散列、大小与名字</param>
    /// <returns>命中即新附件，没命中时附件为空、前端再走普通上传</returns>
    public async Task<Result<ChatAttachmentUploadResponse>> FastUploadAsync(InvocationContext context, FastUploadChatAttachmentRequest request)
    {
        // 没装 Files 就没有可复用的文件，按没命中处理
        if (_files is null)
        {
            return new ChatAttachmentUploadResponse(null);
        }

        var reused = await _files.FastUploadAsync(context, ChatRules.AttachmentSource, request.Hash, request.Size, request.FileName, request.ContentType).ConfigureAwait(false);
        if (!reused.TryGetValue(out var hit))
        {
            return reused.Error!;
        }

        return new ChatAttachmentUploadResponse(hit.TryGetValue(out var file) ? new ChatAttachmentResponse(file.Id, file.Name, file.Size, file.ContentType) : null);
    }

    /// <summary>
    /// 文件是不是这个会话里某条消息的附件
    /// </summary>
    /// <remarks>
    /// 文本匹配只用来缩小范围：附件 JSON 里有上传方给的文件名，写上别人的文件 ID 也能命中，要解析出来逐条比。命中文本的消息只有这么多，超过上限的不再看
    /// </remarks>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="conversationId">会话</param>
    /// <param name="fileId">文件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是附件为真</returns>
    private async Task<bool> IsAttachedAsync(string side, Guid conversationId, Guid fileId, CancellationToken cancellationToken)
    {
        var marker = fileId.ToString();
        var candidates = await store.Messages(side)
            .Where(m => m.ConversationId == conversationId && m.Attachments != null && m.Attachments.Contains(marker))
            .OrderByDescending(m => m.Seq)
            .Take(MaxAttachmentCandidates)
            .Select(m => m.Attachments)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return candidates.Any(json => ChatAttachmentsJson.Deserialize(json).Any(a => a.FileId == fileId));
    }

    /// <summary>
    /// 会话成员凭会话换附件的下载地址
    /// </summary>
    /// <remarks>
    /// 附件须出现在这个会话的消息里、是会话现在的头像，或是调用方自己在聊天里上传、还没发出的文件（发送前的预览）
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">会话、文件与是否以附件下载</param>
    /// <returns>限时的下载地址，不是成员或文件不属于这个会话为失败</returns>
    public async Task<Result<ChatAttachmentUrlResponse>> PresignAsync(InvocationContext context, ChatCaller caller, PresignChatAttachmentRequest request)
    {
        var member = await store.RequireMemberAsync(caller.Side, request.ConversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        if (_files is null)
        {
            return AttachmentNotFound(request.FileId);
        }

        // 先看文件是不是会话现在的头像，或者某条消息的附件
        var marker = request.FileId.ToString();
        var conversationId = request.ConversationId;
        var referenced = await store.Conversations(caller.Side).Where(c => c.Id == conversationId && c.Avatar == marker).AnyAsync(context.CancellationToken).ConfigureAwait(false)
            || await IsAttachedAsync(caller.Side, conversationId, request.FileId, context.CancellationToken).ConfigureAwait(false);
        // 都不是的，只放行调用方自己在聊天里上传的
        if (!referenced)
        {
            var own = await _files.FindAsync(context, [request.FileId]).ConfigureAwait(false);
            if (!own.TryGetValue(request.FileId, out var file) || !IsOwnChatFile(file, caller))
            {
                return AttachmentNotFound(request.FileId);
            }
        }

        var signed = await _files.SignAsync(context, request.FileId, request.Download).ConfigureAwait(false);
        return signed.TryGetValue(out var link) ? new ChatAttachmentUrlResponse(link.Url, link.ExpiresAt) : signed.Error!;
    }

    /// <summary>
    /// 核对群头像
    /// </summary>
    /// <remarks>
    /// 给的是文件主键时须是调用方自己在聊天里上传的（会话成员凭会话换得到它的地址），没变的照旧；直链与清空不核对
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="current">会话现在的头像</param>
    /// <param name="avatar">要换成的头像：文件主键、直链，清空为空</param>
    /// <returns>文件不存在或不是调用方自己在聊天里上传的为失败</returns>
    internal async Task<Result> EnsureAvatarAsync(InvocationContext context, ChatCaller caller, string? current, string? avatar)
    {
        // 清空、没变与直链都不用核对，只有换成另一个文件时才往下走
        if (avatar is null || string.Equals(avatar, current, StringComparison.Ordinal) || !Guid.TryParse(avatar, out var fileId))
        {
            return Result.Success();
        }

        var owned = await OwnAttachmentsAsync(context, caller, [new ChatMessageAttachment(fileId, avatar)]).ConfigureAwait(false);
        return owned.IsFailure ? owned.Error! : Result.Success();
    }

    /// <summary>
    /// 附件不存在的错误
    /// </summary>
    /// <param name="fileId">文件</param>
    /// <returns>错误</returns>
    private static Error AttachmentNotFound(Guid fileId) => Error.NotFound(ChatErrors.AttachmentNotFound, ChatMessages.AttachmentNotFound, MessageArguments.Of(("id", fileId)));

    /// <summary>
    /// 文件是不是调用方自己在聊天里上传的
    /// </summary>
    /// <param name="file">文件</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <returns>来源是聊天、上传人是本人为真</returns>
    private static bool IsOwnChatFile(AttachmentFile file, ChatCaller caller)
        => string.Equals(file.Source, ChatRules.AttachmentSource, StringComparison.Ordinal) && Guid.TryParse(file.UploadedBy, out var uploader) && uploader == caller.UserId;

    /// <summary>
    /// 追加一条用户消息
    /// </summary>
    /// <remarks>
    /// 取序号、落消息、刷新会话的最后消息、其余成员未读加一、发送人的已读位前移
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="conversationId">会话</param>
    /// <param name="message">要追加的消息，主键、会话与序号由这里填</param>
    /// <param name="content">生成会话预览用的正文</param>
    /// <param name="files">生成会话预览用的附件</param>
    /// <param name="senderUserId">发送人</param>
    /// <param name="sender">发送人的成员行，已读位由这里前移</param>
    /// <returns>落库的消息与更新后的会话，会话不存在或已解散为失败</returns>
    private async Task<Result<ChatAppended>> AppendAsync(InvocationContext context, string side, Guid conversationId, SysChatMessage message, string? content, IReadOnlyList<ChatMessageAttachment> files, Guid senderUserId, SysChatConversationMember sender)
    {
        // 取序号即锁住会话行，同一会话的发送因此排成先后
        var allocated = await store.NextSeqAsync(side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!allocated.TryGetValue(out var next))
        {
            return allocated.Error!;
        }

        message.Id = ids.NewId();
        message.TenantId = side;
        message.ConversationId = conversationId;
        message.Seq = next.Seq;
        await store.Rows.AppendAsync(message, context.CancellationToken).ConfigureAwait(false);
        // 刷新会话的最后一条消息与预览
        var conversation = next.Conversation;
        conversation.LastMessageId = message.Id;
        conversation.LastMessageAt = message.CreatedAt;
        conversation.LastMessagePreview = texts.Preview(context, message.Type, content, files);
        await store.Rows.UpdateAsync(conversation, context.CancellationToken).ConfigureAwait(false);
        // 其余成员未读加一；自己发的算已读，已读位跟到这条
        await store.IncrementUnreadAsync(side, conversationId, senderUserId, context.CancellationToken).ConfigureAwait(false);
        sender.LastReadMessageId = message.Id;
        sender.LastReadSeq = message.Seq;
        sender.LastReadAt = message.CreatedAt;
        // 成员行是排队之前读的，等待期间未读数、角色与禁言都可能变了，只写已读位
        await store.Rows.UpdateColumnsAsync([sender], [nameof(sender.LastReadMessageId), nameof(sender.LastReadSeq), nameof(sender.LastReadAt)], context.CancellationToken).ConfigureAwait(false);
        return new ChatAppended(message, conversation);
    }

    /// <summary>
    /// 被撤回或编辑的是最后一条时刷新会话预览
    /// </summary>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="message">被撤回或编辑的消息</param>
    /// <param name="preview">新的预览，超长截断</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>会话不存在或已解散为失败</returns>
    private async Task<Result> RefreshPreviewAsync(string side, SysChatMessage message, string preview, CancellationToken cancellationToken)
    {
        // 先锁住会话行再读：会话是整行更新的，读旧了写回去会把同时发出的消息的序号与预览盖掉
        var found = await store.LockedConversationAsync(side, message.ConversationId, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        // 预览只跟着最后一条消息，改的是更早的（含等锁时又来了新消息）就不用动
        if (conversation.LastMessageId != message.Id)
        {
            return Result.Success();
        }

        conversation.LastMessagePreview = ChatRules.Truncate(preview, ChatRules.MaxPreviewLength);
        await store.Rows.UpdateAsync(conversation, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 按消息类型核对正文与附件，附件以文件记录为准
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="request">发送的请求</param>
    /// <returns>要落库的正文与附件，不合这种类型的要求为失败</returns>
    private async Task<Result<(string? Content, IReadOnlyList<ChatMessageAttachment> Attachments)>> PayloadOfAsync(InvocationContext context, ChatCaller caller, SendChatMessageRequest request)
    {
        var requested = request.Attachments ?? [];
        switch (request.MessageType)
        {
            case ChatMessageType.Text:
                var text = request.Content?.Trim();
                if (string.IsNullOrEmpty(text) || text.Length > ChatRules.MaxContentLength)
                {
                    return Error.Validation(ChatErrors.ContentInvalid, ChatMessages.ContentInvalid, MessageArguments.Of(("max", ChatRules.MaxContentLength)));
                }

                return (text, []);
            case ChatMessageType.Voice:
                if (requested.Count != 1 || requested[0].DurationSeconds is not (> 0 and <= ChatRules.MaxVoiceSeconds))
                {
                    return Error.Validation(ChatErrors.VoiceInvalid, ChatMessages.VoiceInvalid, MessageArguments.Of(("max", ChatRules.MaxVoiceSeconds)));
                }

                // 语音没有正文：说明文字要么没有，要么该走文本消息
                var voice = await OwnAttachmentsAsync(context, caller, requested).ConfigureAwait(false);
                return voice.TryGetValue(out var voiceFiles) ? (null, voiceFiles) : voice.Error!;
            // 图片与文件至少一个附件，正文是可有可无的说明
            case ChatMessageType.Image:
            case ChatMessageType.File:
                if (requested.Count == 0)
                {
                    return Error.Validation(ChatErrors.AttachmentsRequired, ChatMessages.AttachmentsRequired);
                }

                var files = await OwnAttachmentsAsync(context, caller, requested).ConfigureAwait(false);
                return files.TryGetValue(out var owned) ? (ChatRules.Optional(request.Content, ChatRules.MaxContentLength), owned) : files.Error!;
            // 其余类型只由服务端追加，客户端不能直接发
            default:
                return Error.Validation(ChatErrors.TypeNotSendable, ChatMessages.TypeNotSendable);
        }
    }

    /// <summary>
    /// 核对附件是调用方自己在聊天里上传的文件（方案 H2），文件名与大小取文件记录
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">调用方与所在的一侧</param>
    /// <param name="requested">请求里的附件，至少一个</param>
    /// <returns>照文件记录写好的附件，有一个不存在或不是自己的就整体失败</returns>
    private async Task<Result<IReadOnlyList<ChatMessageAttachment>>> OwnAttachmentsAsync(InvocationContext context, ChatCaller caller, IReadOnlyList<ChatMessageAttachment> requested)
    {
        // 没装 Files 就没有附件文件，按找不到处理
        if (_files is null)
        {
            return AttachmentNotFound(requested[0].FileId);
        }

        var found = await _files.FindAsync(context, [.. requested.Select(static a => a.FileId)]).ConfigureAwait(false);
        var checkedFiles = new List<ChatMessageAttachment>(requested.Count);
        foreach (var attachment in requested)
        {
            if (!found.TryGetValue(attachment.FileId, out var file))
            {
                return AttachmentNotFound(attachment.FileId);
            }

            if (!IsOwnChatFile(file, caller))
            {
                return Error.Denied(ChatErrors.AttachmentNotOwned, ChatMessages.AttachmentNotOwned, MessageArguments.Of(("id", attachment.FileId), ("name", file.Name)));
            }

            // 文件名与大小取文件记录，只有语音时长文件记录里没有，取请求里的
            checkedFiles.Add(new ChatMessageAttachment(file.Id, file.Name, file.Size, attachment.DurationSeconds));
        }

        return checkedFiles;
    }

    /// <summary>
    /// 核对提及：都是成员、不超过上限
    /// </summary>
    /// <param name="mentionedUserIds">请求里提及的用户，没有提及为空</param>
    /// <param name="current">会话现在的成员</param>
    /// <returns>去掉空值与重复之后的用户，超过上限或有人不是成员为失败</returns>
    private static Result<IReadOnlyList<Guid>> MentionsOf(IReadOnlyList<Guid>? mentionedUserIds, IReadOnlyList<SysChatConversationMember> current)
    {
        var mentioned = (mentionedUserIds ?? []).Where(static id => id != Guid.Empty).Distinct().ToList();
        if (mentioned.Count > ChatRules.MaxMentionCount)
        {
            return Error.Validation(ChatErrors.TooManyMentions, ChatMessages.TooManyMentions, MessageArguments.Of(("max", ChatRules.MaxMentionCount)));
        }

        var memberIds = current.Select(static m => m.UserId).ToHashSet();
        return mentioned.All(memberIds.Contains) ? mentioned : Error.Validation(ChatErrors.MentionNotMember, ChatMessages.MentionNotMember);
    }

    /// <summary>
    /// 回复快照「发送人: 内容」（被回复的须在本会话、未撤回）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="side">侧（租户 ID 或 <c>platform</c>）</param>
    /// <param name="replyToMessageId">被回复的消息，不是回复为空</param>
    /// <param name="conversationId">正在发消息的会话</param>
    /// <returns>快照，不是回复时没有值，被回复的消息不合要求为失败</returns>
    private async Task<Result<Maybe<string>>> ReplyPreviewAsync(InvocationContext context, string side, Guid? replyToMessageId, Guid conversationId)
    {
        if (replyToMessageId is not { } replyTo)
        {
            return Maybe.None<string>();
        }

        var original = await store.MessageAsync(side, replyTo, context.CancellationToken).ConfigureAwait(false);
        if (original is null || original.ConversationId != conversationId || original.IsRecalled)
        {
            return Error.Validation(ChatErrors.ReplyInvalid, ChatMessages.ReplyInvalid);
        }

        // 存的是此刻的内容，原消息之后撤回或编辑都不影响它
        var body = texts.Preview(context, original.Type, original.Content, ChatAttachmentsJson.Deserialize(original.Attachments));
        return Maybe.Some(ChatRules.Truncate($"{original.SenderName}: {body}", ChatRules.MaxReplyPreviewLength));
    }
}
