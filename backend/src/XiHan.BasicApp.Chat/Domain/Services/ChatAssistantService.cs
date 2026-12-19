// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Operations.ChatConversations;
using XiHan.BasicApp.Chat.Operations.ChatMessages;
using XiHan.BasicApp.Contracts.Assistants;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Domain.Services;

/// <summary>
/// 聊天里的助手
/// </summary>
/// <remarks>
/// 回复是前端发出用户消息后单独发起的调用，生成期间增量推给本人，结束才落库为一条助手消息并按普通消息推送；助手输出与用户输入过同一套敏感词
/// AI 关掉时没有 <see cref="IChatAssistants"/> 的实现，助手操作明确返回 <c>CHAT_UNAVAILABLE_001</c>；失败以 Problem Details 结束，同时立即推 <c>ChatAssistantCompleted</c> 带错误（方案 D13），不返回伪成功
/// 写库都在生成结束之后：生成期间这次调用没有开事务，增量才能立即推（方案 D10）
/// </remarks>
/// <param name="assistants">助手应答（AI 实现）</param>
/// <param name="store">按侧读写聊天表</param>
/// <param name="conversations">会话服务</param>
/// <param name="messages">消息服务</param>
/// <param name="policy">聊天策略（敏感词）</param>
/// <param name="push">推送</param>
/// <param name="scopes">作用域工厂，失败的推送不跟这次调用的事务</param>
/// <param name="logger">日志</param>
public sealed partial class ChatAssistantService(
    IEnumerable<IChatAssistants> assistants,
    ChatStore store,
    ChatConversationService conversations,
    ChatMessageService messages,
    ChatPolicy policy,
    ChatPush push,
    IServiceScopeFactory scopes,
    ILogger<ChatAssistantService> logger)
{
    private readonly IChatAssistants? _assistants = assistants.FirstOrDefault();

    /// <summary>
    /// 可用的助手
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>启用中的助手；AI 关掉时失败</returns>
    public async Task<Result<ChatAssistantsResponse>> ListAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // AI 关掉就没有实现：明确返回不可用，不拿空列表冒充没有助手
        if (_assistants is null)
        {
            return Unavailable();
        }

        var listed = await _assistants.ListAvailableAsync(context).ConfigureAwait(false);
        return listed.TryGetValue(out var items)
            ? new ChatAssistantsResponse(items.Select(static item => new ChatAssistantItem(item.Id, item.Code, item.Name, item.Avatar, item.Description, item.IsDefault)).ToList())
            : listed.Error!;
    }

    /// <summary>
    /// 打开与助手的会话，没有即建
    /// </summary>
    /// <remarks>
    /// 新建时发开场白
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">发起调用的用户与所在的一侧</param>
    /// <param name="assistantId">助手 ID</param>
    /// <returns>会话与助手的信息，带是否新建；助手不存在或已停用时失败</returns>
    public async Task<Result<ChatAssistantOpenResponse>> OpenAsync(InvocationContext context, ChatCaller caller, Guid assistantId)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(caller);
        if (_assistants is null)
        {
            return Unavailable();
        }

        var found = await _assistants.FindAsync(context, assistantId).ConfigureAwait(false);
        if (!found.TryGetValue(out var assistant))
        {
            return found.Error!;
        }

        // 同一个人与同一个助手只有一个会话，有就直接打开
        var opened = await conversations.OpenAssistantAsync(context, caller, assistant).ConfigureAwait(false);
        if (!opened.TryGetValue(out var conversation))
        {
            return opened.Error!;
        }

        // 只在新建时发开场白，再次打开不重复；落成一条助手消息，再按普通消息推给本人
        if (conversation.Created && !string.IsNullOrWhiteSpace(assistant.Greeting))
        {
            var greeting = await messages.AppendAssistantAsync(context, caller.Side, conversation.Conversation.Id, assistant.Id, assistant.Name, assistant.Greeting).ConfigureAwait(false);
            if (!greeting.TryGetValue(out var appended))
            {
                return greeting.Error!;
            }

            await push.MessageAsync(caller.Side, ChatStore.ItemOf(appended.Message), appended.Conversation, [caller.UserId], context.CancellationToken).ConfigureAwait(false);
        }

        return new ChatAssistantOpenResponse(conversation.Conversation.Id, assistant.Id, assistant.Name, assistant.Avatar, conversation.Created);
    }

    /// <summary>
    /// 回复会话里最近一条用户提问
    /// </summary>
    /// <remarks>
    /// 上下文取自库而不是前端（前端可以篡改，多端发起时也该看到同一份）
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">发起调用的用户与所在的一侧</param>
    /// <param name="conversationId">会话 ID</param>
    /// <param name="replyId">前端生成的回复标识：增量按它归位到同一条占位气泡</param>
    /// <returns>落库的助手消息 ID；失败为对应的错误</returns>
    public async Task<Result<ReplyAssistantResponse>> ReplyAsync(InvocationContext context, ChatCaller caller, Guid conversationId, string replyId)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(caller);
        if (_assistants is null)
        {
            return Unavailable();
        }

        // 先核对能不能回复：会话存在、是助手会话、本人是成员
        var found = await store.ConversationAsync(caller.Side, conversationId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var conversation))
        {
            return found.Error!;
        }

        if (conversation.Type != ChatConversationType.Assistant || conversation.AssistantId is not { } assistantId)
        {
            return Error.Validation(ChatErrors.NotAssistantConversation, ChatMessages.NotAssistantConversation);
        }

        var member = await store.RequireMemberAsync(caller.Side, conversationId, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            return member.Error!;
        }

        // 从这里起的失败都先立即推给本人再返回，前端的占位气泡才收得到结束
        var assistantFound = await _assistants.FindAsync(context, assistantId).ConfigureAwait(false);
        if (!assistantFound.TryGetValue(out var assistant))
        {
            return await FailAsync(context, caller, conversationId, replyId, assistantFound.Error!).ConfigureAwait(false);
        }

        // 上下文从库里取；里面没有用户提问就没有可回复的
        var turns = await TurnsAsync(context, caller.Side, conversationId, assistant.HistoryRounds).ConfigureAwait(false);
        if (!turns.Any(static turn => turn.Role == ChatAssistantRole.User))
        {
            return await FailAsync(context, caller, conversationId, replyId, Error.Validation(ChatErrors.NoQuestion, ChatMessages.NoQuestion)).ConfigureAwait(false);
        }

        // 边生成边推增量，这时还没写库、没有事务
        var generated = await GenerateAsync(context, caller, conversationId, replyId, assistantId, turns).ConfigureAwait(false);
        if (!generated.TryGetValue(out var answer))
        {
            return await FailAsync(context, caller, conversationId, replyId, generated.Error!).ConfigureAwait(false);
        }

        // 全文过敏感词，命中就不落库
        var allowed = await policy.EnsureAllowedAsync(context, answer).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return await FailAsync(context, caller, conversationId, replyId, allowed.Error!).ConfigureAwait(false);
        }

        // 生成结束才写库：落成一条助手消息并刷新会话预览
        var appended = await messages.AppendAssistantAsync(context, caller.Side, conversationId, assistantId, assistant.Name, answer).ConfigureAwait(false);
        if (!appended.TryGetValue(out var result))
        {
            return await FailAsync(context, caller, conversationId, replyId, appended.Error!).ConfigureAwait(false);
        }

        // 两个推送都在提交之后发出：先是落库的消息，再是回复完成
        await push.MessageAsync(caller.Side, ChatStore.ItemOf(result.Message), result.Conversation, [caller.UserId], context.CancellationToken).ConfigureAwait(false);
        await push.AssistantCompletedAsync(caller.Side, conversationId, replyId, result.Message.Id, caller.UserId, context.CancellationToken).ConfigureAwait(false);
        return new ReplyAssistantResponse(result.Message.Id);
    }

    /// <summary>
    /// 没有助手实现（AI 关掉）时的失败
    /// </summary>
    /// <returns><c>CHAT_UNAVAILABLE_001</c></returns>
    private static Error Unavailable() => Error.Unavailable(ChatErrors.AssistantUnavailable, ChatMessages.AssistantUnavailable);

    /// <summary>
    /// 库里最近的 <c>max(历史条数, 1)</c> 条未撤回的提问与回复，按时间从早到晚
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="side">会话所在的一侧</param>
    /// <param name="conversationId">会话 ID</param>
    /// <param name="historyRounds">助手设置的历史条数</param>
    /// <returns>按时间从早到晚的提问与回复</returns>
    private async Task<List<ChatAssistantTurn>> TurnsAsync(InvocationContext context, string side, Guid conversationId, int historyRounds)
    {
        // 倒着取最近的几条，去掉空内容后再翻回从早到晚
        var rows = await store.Messages(side)
            .Where(m => m.ConversationId == conversationId && !m.IsRecalled && (m.Type == ChatMessageType.Text || m.Type == ChatMessageType.Assistant))
            .OrderBy(m => m.Seq, OrderByType.Desc)
            .Take(Math.Max(historyRounds, 1))
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return rows
            .Where(static m => !string.IsNullOrWhiteSpace(m.Content))
            .Reverse()
            .Select(static m => new ChatAssistantTurn(m.Type == ChatMessageType.Assistant ? ChatAssistantRole.Assistant : ChatAssistantRole.User, m.Content!))
            .ToList();
    }

    /// <summary>
    /// 流式生成并逐段推给本人，返回全文
    /// </summary>
    /// <remarks>
    /// 模型中途出错由枚举抛出（流已经交出去了，不能再返回结果），这里接住按失败处理；调用方取消照常抛出
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">发起调用的用户与所在的一侧</param>
    /// <param name="conversationId">会话 ID</param>
    /// <param name="replyId">前端生成的回复标识</param>
    /// <param name="assistantId">助手 ID</param>
    /// <param name="turns">上下文，按时间从早到晚；最后一条用户消息是本轮提问</param>
    /// <returns>去掉首尾空白的全文；开始前失败、中途出错或没有内容为失败</returns>
    private async Task<Result<string>> GenerateAsync(InvocationContext context, ChatCaller caller, Guid conversationId, string replyId, Guid assistantId, IReadOnlyList<ChatAssistantTurn> turns)
    {
        // 还没开始就失败的（提供商未配置、检索失败等）作为结果返回，不会抛出
        var stream = await _assistants!.StreamReplyAsync(context, assistantId, turns).ConfigureAwait(false);
        if (!stream.TryGetValue(out var updates))
        {
            return stream.Error!;
        }

        var builder = new StringBuilder();
        try
        {
            await foreach (var delta in updates.WithCancellation(context.CancellationToken).ConfigureAwait(false))
            {
                builder.Append(delta);
                await push.AssistantDeltaAsync(caller.Side, conversationId, replyId, delta, caller.UserId, context.CancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReplyFailed(logger, exception, conversationId);
            return Error.Unavailable(ChatErrors.AssistantReplyFailed, ChatMessages.AssistantReplyFailed, MessageArguments.Of(("reason", exception.GetType().FullName ?? exception.GetType().Name)));
        }

        // 模型一个字也没给同样算失败，不落一条空消息
        var answer = builder.ToString().Trim();
        return answer.Length > 0 ? answer : Error.Unavailable(ChatErrors.AssistantReplyEmpty, ChatMessages.AssistantReplyEmpty);
    }

    /// <summary>
    /// 失败：立即推给本人，再把错误交回调用方
    /// </summary>
    /// <remarks>
    /// 回答落不了库时这次调用已经开了事务：跟着事务的推送随回滚丢弃，事务里又不许立即推，所以在另一个作用域里推
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="caller">发起调用的用户与所在的一侧</param>
    /// <param name="conversationId">会话 ID</param>
    /// <param name="replyId">前端生成的回复标识</param>
    /// <param name="error">失败</param>
    /// <returns>传进来的同一个失败</returns>
    private async Task<Result<ReplyAssistantResponse>> FailAsync(InvocationContext context, ChatCaller caller, Guid conversationId, string replyId, Error error)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ChatPush>().AssistantFailedAsync(caller.Side, conversationId, replyId, error.Code, context.Localize(error), caller.UserId, context.CancellationToken).ConfigureAwait(false);
        return error;
    }

    /// <summary>
    /// 记下生成回复时抛出的异常
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="conversationId">会话 ID</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Generating an assistant reply failed in conversation {ConversationId}.")]
    private static partial void LogReplyFailed(ILogger logger, Exception exception, Guid conversationId);
}
