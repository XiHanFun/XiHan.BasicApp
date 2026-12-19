// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Chat.Domain.Services;
using XiHan.BasicApp.Chat.Operations.ChatConversations;
using XiHan.BasicApp.Chat.Queries;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Operations.ChatMessages;

/// <summary>
/// 做完了的消息
/// </summary>
/// <param name="MessageId">消息</param>
public sealed record ChatMessageIdResponse(Guid MessageId);

/// <summary>
/// 消息历史
/// </summary>
/// <remarks>
/// <c>GET /api/chat-messages:history?conversationId=&amp;beforeMessageId=&amp;aroundMessageId=&amp;take=</c>。只给成员看，带表情回应
/// </remarks>
/// <param name="queries">聊天的查询</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesRead)]
public sealed class ChatMessageHistory(ChatQueries queries) : IOperation<ChatMessageHistoryRequest, ChatMessagePageResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.history";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessagePageResponse>> HandleAsync(ChatMessageHistoryRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先认出发起调用的用户与所在的一侧，认不出即失败；是不是会话成员由查询核对
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await queries.HistoryAsync(context, me, request).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 会话内搜索
/// </summary>
/// <remarks>
/// <c>GET /api/chat-messages:search?conversationId=&amp;keyword=&amp;beforeMessageId=&amp;take=</c>。匹配正文与附件、不含已撤回的，按时间倒序、不带回应
/// </remarks>
/// <param name="queries">聊天的查询</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesRead)]
public sealed class SearchChatMessages(ChatQueries queries) : IOperation<ChatMessageSearchRequest, ChatMessagePageResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.search";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessagePageResponse>> HandleAsync(ChatMessageSearchRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先认出发起调用的用户，认不出即失败；是不是会话成员由查询核对
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await queries.SearchAsync(context, me, request).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 跨会话搜索
/// </summary>
/// <remarks>
/// <c>GET /api/chat-messages:search-all?keyword=&amp;skip=&amp;take=</c>。在调用方所在的全部会话里找，匹配正文与附件、不含已撤回的，按时间倒序、按偏移翻页、不带回应
/// </remarks>
/// <param name="queries">聊天的查询</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesRead)]
public sealed class SearchAllChatMessages(ChatQueries queries) : IOperation<ChatMessageSearchAllRequest, ChatMessagePageResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.search-all";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessagePageResponse>> HandleAsync(ChatMessageSearchAllRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先认出发起调用的用户，认不出即失败；查询只在他所在的会话里找
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await queries.SearchAllAsync(context, me, request).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 会话里的图片与文件
/// </summary>
/// <remarks>
/// <c>GET /api/chat-messages:media?conversationId=&amp;kind=&amp;beforeMessageId=&amp;take=</c>。会话成员取这个会话里未撤回的图片消息或文件消息，最近的在前
/// </remarks>
/// <param name="queries">聊天的查询</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesRead)]
public sealed class ListChatMessageMedia(ChatQueries queries) : IOperation<ChatMessageMediaRequest, ChatMessagePageResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.media";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessagePageResponse>> HandleAsync(ChatMessageMediaRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先认出发起调用的用户，认不出即失败；是不是会话成员由查询核对
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await queries.MediaAsync(context, me, request).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 会话里置顶的消息
/// </summary>
/// <remarks>
/// <c>GET /api/chat-messages:pinned?conversationId=</c>。最近置顶的在前
/// </remarks>
/// <param name="queries">聊天的查询</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesRead)]
public sealed class ListPinnedChatMessages(ChatQueries queries) : IOperation<ChatConversationRequest, ChatMessagesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.pinned";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessagesResponse>> HandleAsync(ChatConversationRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先认出发起调用的用户，认不出即失败；是不是会话成员由查询核对
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await queries.PinnedAsync(context, me, request.ConversationId).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 发消息
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:send</c>。核对敏感词、类型与附件、提及与回复，落库后推给全体成员（含发送人的其他端）；附件须是自己在聊天里上传的文件
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class SendChatMessage(ChatMessageService service) : IOperation<SendChatMessageRequest, ChatMessageItem>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.send";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessageItem>> HandleAsync(SendChatMessageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 以发起调用的用户为发送人，认不出即失败；成员、禁言与内容都由服务核对
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await service.SendAsync(context, me, request).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 撤回
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:recall</c>。本人、发出 2 分钟内；清空正文、保留行与附件
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class RecallChatMessage(ChatMessageService service) : IOperation<ChatMessageRequest, ChatMessageIdResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.recall";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessageIdResponse>> HandleAsync(ChatMessageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认不出用户即失败；是不是本人、过没过时限由服务核对
        var caller = ChatCaller.Of(context);
        if (!caller.TryGetValue(out var me))
        {
            return caller.Error!;
        }

        var recalled = await service.RecallAsync(context, me, request.MessageId).ConfigureAwait(false);
        return recalled.IsFailure ? recalled.Error! : new ChatMessageIdResponse(request.MessageId);
    }
}

/// <summary>
/// 编辑
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:edit</c>。本人的文本、发出 5 分钟内、没被禁言
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class EditChatMessage(ChatMessageService service) : IOperation<EditChatMessageRequest, ChatMessageItem>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.edit";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessageItem>> HandleAsync(EditChatMessageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认不出用户即失败；是不是本人、过没过时限由服务核对
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await service.EditAsync(context, me, request.MessageId, request.Content).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 表情回应的开关
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:react</c>。同一消息、同一用户、同一表情再点即取消
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class ReactChatMessage(ChatMessageService service) : IOperation<ReactChatMessageRequest, ChatReactionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.react";

    /// <inheritdoc />
    public async ValueTask<Result<ChatReactionResponse>> HandleAsync(ReactChatMessageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认不出用户即失败；点过的再点即取消，由服务判断这次是加上还是取消
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await service.ReactAsync(context, me, request.MessageId, request.Emoji).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 置顶消息
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:pin</c>。单聊双方都能，群与部门群只有群主与管理员，每会话最多 10 条
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class PinChatMessage(ChatMessageService service) : IOperation<ChatMessageRequest, ChatMessageIdResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.pin";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessageIdResponse>> HandleAsync(ChatMessageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认不出用户即失败；能不能置顶（成员、群主或管理员、条数上限）由服务核对
        var caller = ChatCaller.Of(context);
        if (!caller.TryGetValue(out var me))
        {
            return caller.Error!;
        }

        var pinned = await service.PinAsync(context, me, request.MessageId, pin: true).ConfigureAwait(false);
        return pinned.IsFailure ? pinned.Error! : new ChatMessageIdResponse(request.MessageId);
    }
}

/// <summary>
/// 取消置顶消息
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:unpin</c>。权限同置顶
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class UnpinChatMessage(ChatMessageService service) : IOperation<ChatMessageRequest, ChatMessageIdResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.unpin";

    /// <inheritdoc />
    public async ValueTask<Result<ChatMessageIdResponse>> HandleAsync(ChatMessageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认不出用户即失败；与置顶走同一个方法，只是方向相反
        var caller = ChatCaller.Of(context);
        if (!caller.TryGetValue(out var me))
        {
            return caller.Error!;
        }

        var unpinned = await service.PinAsync(context, me, request.MessageId, pin: false).ConfigureAwait(false);
        return unpinned.IsFailure ? unpinned.Error! : new ChatMessageIdResponse(request.MessageId);
    }
}

/// <summary>
/// 转发
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:forward</c>（方案 H1）。把同一个会话里的一条或多条消息转发到一个或多个会话，逐个会话成功或失败
/// 逐条转发按原来的先后原样复制类型、正文与附件，不带「转发自」，助手回复按文本转出；<c>merge</c> 为真即合并成一条聊天记录转发
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class ForwardChatMessage(ChatMessageService service) : IOperation<ForwardChatMessageRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.forward";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(ForwardChatMessageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认不出用户即失败；源会话与每个目标会话的成员资格由服务核对
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await service.ForwardAsync(context, me, request).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 秒传聊天附件
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:fast-upload</c>。同一侧已有内容相同的正常文件时直接得到一个附件，没命中返回空，前端再走普通上传
/// （<c>POST /api/chat-messages/attachments</c>）。只要聊天的发送权限（方案 H2）
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class FastUploadChatAttachment(ChatMessageService service) : IOperation<FastUploadChatAttachmentRequest, ChatAttachmentUploadResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.fast-upload";

    /// <inheritdoc />
    public ValueTask<Result<ChatAttachmentUploadResponse>> HandleAsync(FastUploadChatAttachmentRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return new(service.FastUploadAsync(context, request));
    }
}

/// <summary>
/// 凭会话换附件的下载地址
/// </summary>
/// <remarks>
/// <c>GET /api/chat-messages:presign?conversationId=&amp;fileId=&amp;download=</c>。须是会话成员，附件须出现在这个会话的消息里、是会话现在的头像，
/// 或是自己在聊天里上传、还没发出的文件（方案 H2）。地址原样使用、不能再拼参数
/// </remarks>
/// <param name="service">消息服务</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesRead)]
public sealed class PresignChatAttachment(ChatMessageService service) : IOperation<PresignChatAttachmentRequest, ChatAttachmentUrlResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.presign";

    /// <inheritdoc />
    public async ValueTask<Result<ChatAttachmentUrlResponse>> HandleAsync(PresignChatAttachmentRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认不出用户即失败；看不看得到这个附件由服务核对
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await service.PresignAsync(context, me, request).ConfigureAwait(false) : caller.Error!;
    }
}

/// <summary>
/// 请求助手回复
/// </summary>
/// <remarks>
/// <c>POST /api/chat-messages:reply-assistant</c>。回复会话里最近一条用户提问：生成期间增量推给本人（<c>ChatAssistantDelta</c>），结束落库为一条助手消息、照常推送，再推 <c>ChatAssistantCompleted</c>
/// 失败以 Problem Details 结束，同时立即推 <c>ChatAssistantCompleted</c> 带错误（方案 D13）；不是助手会话 <c>CHAT_VALIDATION_026</c>，没有提问 <c>CHAT_VALIDATION_027</c>，AI 关掉 <c>CHAT_UNAVAILABLE_001</c>，生成失败 <c>CHAT_UNAVAILABLE_002</c>，空输出 <c>CHAT_UNAVAILABLE_003</c>，命中敏感词 <c>CHAT_VALIDATION_023</c>
/// 这次调用在写库之前不开事务，增量才能立即推（方案 D10）；工具以调用方身份执行，没有权限时模型收到拒绝、回复本身不失败
/// </remarks>
/// <param name="service">助手服务</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ChatPermissions.ChatMessagesSend)]
public sealed class ReplyAssistantChatMessage(ChatAssistantService service) : IOperation<ReplyAssistantRequest, ReplyAssistantResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "chat-messages.reply-assistant";

    /// <inheritdoc />
    public async ValueTask<Result<ReplyAssistantResponse>> HandleAsync(ReplyAssistantRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认不出用户即失败；回复以他的身份生成，增量也只推给他
        var caller = ChatCaller.Of(context);
        return caller.TryGetValue(out var me) ? await service.ReplyAsync(context, me, request.ConversationId, request.ReplyId).ConfigureAwait(false) : caller.Error!;
    }
}
