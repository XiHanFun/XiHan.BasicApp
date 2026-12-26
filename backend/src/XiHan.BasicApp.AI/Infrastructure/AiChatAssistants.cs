// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Domain.Services;
using XiHan.BasicApp.Contracts.Assistants;
using XiHan.Framework.AI.Abstractions.Chat;
using XiHan.Framework.AI.Abstractions.Knowledge;
using XiHan.Framework.AI.Abstractions.Tools;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using FrameworkAIErrors = XiHan.Framework.AI.Abstractions.AIErrors;
using FrameworkAIMessages = XiHan.Framework.AI.Abstractions.AIMessages;

namespace XiHan.BasicApp.AI.Infrastructure;

/// <summary>
/// 聊天的助手应答
/// </summary>
/// <remarks>
/// 系统提示词 + 历史 + 检索增强后的本轮提问，流式生成
/// 没配提示词时用消息目录里按调用方区域取的缺省提示词；引用的提示词停用了回复失败、不回落；检索失败回复失败、不退化成纯模型回答；
/// 最大输出与温度取提供商的配置；工具只取助手勾选的：自带的绑到当前调用，以调用方身份执行，没有权限时模型收到拒绝、回复本身不失败；
/// 外部的由 <see cref="AiExternalTools"/> 挑出这个人现在能用的，用不了的不带，回复照常
/// </remarks>
/// <param name="assistants">助手仓储</param>
/// <param name="prompts">提示词仓储</param>
/// <param name="service">助手规则</param>
/// <param name="knowledge">知识检索</param>
/// <param name="augmenter">检索增强</param>
/// <param name="chat">聊天</param>
/// <param name="catalog">提供商目录</param>
/// <param name="tools">自带工具的目录</param>
/// <param name="external">外部工具</param>
public sealed class AiChatAssistants(
    IRepository<SysAiAssistant, Guid> assistants,
    IRepository<SysAiPrompt, Guid> prompts,
    AiAssistantService service,
    KnowledgeDocumentService knowledge,
    IRagPromptAugmenter augmenter,
    IAIChat chat,
    AiProviderCatalog catalog,
    IAIToolCatalog tools,
    AiExternalTools external) : IChatAssistants
{
    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<ChatAssistantInfo>>> ListAvailableAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rows = await assistants.ListAsync(EntityQuery.All<SysAiAssistant>().Where(new Specification<SysAiAssistant>(a => a.Status == AiStatus.Active)), context.CancellationToken).ConfigureAwait(false);
        return rows.OrderBy(static a => a.Order).ThenBy(static a => a.Name, StringComparer.Ordinal).Select(InfoOf).ToList();
    }

    /// <inheritdoc />
    public async ValueTask<Result<ChatAssistantInfo>> FindAsync(InvocationContext context, Guid assistantId)
    {
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindActiveAsync(assistantId, context.CancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var assistant) ? InfoOf(assistant) : found.Error!;
    }

    /// <inheritdoc />
    public async ValueTask<Result<IAsyncEnumerable<string>>> StreamReplyAsync(InvocationContext context, Guid assistantId, IReadOnlyList<ChatAssistantTurn> turns)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(turns);
        // 助手删了或停用了就不再应答，已有会话也一样
        var found = await service.FindActiveAsync(assistantId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var assistant))
        {
            return found.Error!;
        }

        var system = await SystemPromptAsync(assistant, context).ConfigureAwait(false);
        if (!system.TryGetValue(out var prompt))
        {
            return system.Error!;
        }

        // 系统提示词在最前，后面依次是历史与本轮提问
        var messages = new List<ChatMessage> { new(ChatRole.System, prompt) };
        messages.AddRange(turns.Select(static turn => new ChatMessage(turn.Role == ChatAssistantRole.Assistant ? ChatRole.Assistant : ChatRole.User, turn.Text)));
        // 开了知识库的先检索，把命中的片段并进本轮提问
        var augmented = await AugmentAsync(assistant, messages, context).ConfigureAwait(false);
        if (augmented.IsFailure)
        {
            return augmented.Error!;
        }

        // 自带的与外部的工具一起带上：框架的工具目录只认自带的，所以放进选项，不按名字点
        var options = catalog.ChatOptionsOf(assistant.ProviderCode) ?? new ChatOptions();
        var selected = await SelectToolsAsync(assistant, options, context).ConfigureAwait(false);
        if (!selected.TryGetValue(out var session))
        {
            return selected.Error!;
        }

        // 用助手指定的提供商流式生成；到这里还没有连过外部服务，失败直接返回
        var stream = await chat.StreamAsync(new AIChatRequest { Messages = messages, Provider = assistant.ProviderCode, Options = options }, context.CancellationToken).ConfigureAwait(false);
        return stream.TryGetValue(out var updates) ? Result.Success(TextsOf(updates, session, context.CancellationToken)) : stream.Error!;
    }

    /// <summary>
    /// 投影成聊天用的助手信息
    /// </summary>
    /// <param name="assistant">助手</param>
    /// <returns>助手信息，不带提示词与提供商</returns>
    private static ChatAssistantInfo InfoOf(SysAiAssistant assistant)
        => new(assistant.Id, assistant.Code, assistant.Name, assistant.Avatar, assistant.Description, assistant.Greeting, assistant.IsDefault, assistant.HistoryRounds);

    /// <summary>
    /// 从流式更新里取出文本
    /// </summary>
    /// <param name="updates">模型的流式更新</param>
    /// <param name="session">这次回复的外部工具</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按到达顺序的文本片段</returns>
    private static async IAsyncEnumerable<string> TextsOf(IAsyncEnumerable<ChatResponseUpdate> updates, McpToolSession session, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // 说完、出错或中途停止，都断开这次回复连上的外部服务
        await using (session.ConfigureAwait(false))
        {
            await foreach (var update in updates.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                // 工具调用、用量等更新不带文本，跳过
                if (!string.IsNullOrEmpty(update.Text))
                {
                    yield return update.Text;
                }
            }
        }
    }

    /// <summary>
    /// 把助手勾选的工具放进选项
    /// </summary>
    /// <param name="assistant">助手</param>
    /// <param name="options">模型选项，有工具可用时写上</param>
    /// <param name="context">调用上下文</param>
    /// <returns>这次回复的外部工具；勾选的自带工具不在目录里即失败</returns>
    private async Task<Result<McpToolSession>> SelectToolsAsync(SysAiAssistant assistant, ChatOptions options, InvocationContext context)
    {
        var bound = tools.Bind(context).ToDictionary(static tool => tool.Name, StringComparer.Ordinal);
        var selected = new List<AITool>();
        var names = new List<string>();
        foreach (var name in AiAssistantService.DeserializeTools(assistant.Tools).Distinct(StringComparer.Ordinal))
        {
            if (bound.TryGetValue(name, out var tool))
            {
                selected.Add(tool);
            }
            else if (AiMcpServerService.IsExternal(name))
            {
                names.Add(name);
            }
            else
            {
                // 自带的工具没了（模块关掉了）：配置错了要让人看见，不悄悄少带一个
                return Error.NotFound(FrameworkAIErrors.ToolNotFound, FrameworkAIMessages.ToolNotFound, MessageArguments.Of(("name", name)));
            }
        }

        var opened = await external.OpenAsync(names, context).ConfigureAwait(false);
        if (!opened.TryGetValue(out var session))
        {
            return opened.Error!;
        }

        selected.AddRange(session.Tools);
        // 没有工具时不写：有的模型接口不收空的工具列表
        if (selected.Count > 0)
        {
            options.Tools = selected;
        }

        return session;
    }

    /// <summary>
    /// 取系统提示词
    /// </summary>
    /// <remarks>
    /// 提示词正文原样使用；没配用缺省的，引用的提示词没了或停用了即失败
    /// </remarks>
    /// <param name="assistant">助手</param>
    /// <param name="context">调用上下文</param>
    /// <returns>提示词正文</returns>
    private async Task<Result<string>> SystemPromptAsync(SysAiAssistant assistant, InvocationContext context)
    {
        // 没配提示词：用消息目录里的缺省提示词，按调用方的区域取
        if (assistant.PromptCode is not { } code)
        {
            return context.Localize(AIMessages.AssistantDefaultSystemPrompt);
        }

        // 配了就只认启用中的：停用或删掉了即回复失败，不悄悄换成缺省的
        var rows = await prompts.ListAsync(EntityQuery.All<SysAiPrompt>().Where(new Specification<SysAiPrompt>(p => p.Code == code && p.Status == AiStatus.Active)), context.CancellationToken).ConfigureAwait(false);
        return rows.Count > 0
            ? rows[0].Content
            : Error.Unavailable(AIErrors.AssistantPromptDisabled, AIMessages.AssistantPromptDisabled, MessageArguments.Of(("code", code)));
    }

    /// <summary>
    /// 在调用方一侧检索，增强最后一条用户消息
    /// </summary>
    /// <remarks>
    /// 没有命中保留原问题
    /// </remarks>
    /// <param name="assistant">助手</param>
    /// <param name="messages">要发给模型的消息；命中时最后一条用户消息换成带片段的</param>
    /// <param name="context">调用上下文</param>
    /// <returns>检索失败即返回那个失败</returns>
    private async Task<Result> AugmentAsync(SysAiAssistant assistant, List<ChatMessage> messages, InvocationContext context)
    {
        var last = messages.FindLastIndex(static message => message.Role == ChatRole.User);
        // 没开知识库，或没有用户提问可检索：原样发给模型
        if (!assistant.EnableKnowledge || last < 0)
        {
            return Result.Success();
        }

        var question = messages[last].Text;
        var retrieved = await knowledge.RetrieveAsync(question, assistant.KnowledgeTopK, assistant.KnowledgeProviderCode, context).ConfigureAwait(false);
        // 检索失败整个回复就失败，不退化成没有依据的纯模型回答
        if (!retrieved.TryGetValue(out var chunks))
        {
            return retrieved.Error!;
        }

        if (chunks.Count > 0)
        {
            messages[last] = new ChatMessage(ChatRole.User, augmenter.Augment(question, chunks));
        }

        return Result.Success();
    }
}
