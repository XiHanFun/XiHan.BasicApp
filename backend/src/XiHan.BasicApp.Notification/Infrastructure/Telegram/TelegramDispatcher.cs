// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 一条 Update 的处理
/// </summary>
/// <remarks>
/// 顺序：群间中转 → 群绑定与群组白名单（去重之前）→ 去重 → 内联查询 → 会话状态 → 回调 → <c>/start</c> 深链 → 命令 → 回复 → 普通消息 → 兜底
/// 别的机器人发来的只进中转，命令、会话、互译与兜底一律不理：两个机器人你一句我一句会停不下来；中转规则里的群不用写进白名单，也只放行中转
/// 群里的 Update 先查这个群已生效的绑定：确认过的群视同在白名单里，绑定交给处理器的上下文
/// 处理在一次平台调用里进行（处理器能读写业务数据）；被取消即撤销去重标记，其他异常回一条出错提示（不撤销标记）
/// 回调 action 没登记也应答（不应答客户端会一直转圈）；<c>/cmd@别的机器人</c> 不处理
/// </remarks>
/// <param name="scopes">作用域工厂</param>
/// <param name="app">内核（开平台调用）</param>
/// <param name="runtime">当前设置</param>
/// <param name="notifier">出站</param>
/// <param name="relay">群间中转</param>
/// <param name="bindings">群绑定</param>
/// <param name="languages">会话语言</param>
/// <param name="localizer">出错提示的翻译</param>
/// <param name="store">共享缓存的存储（去重）</param>
/// <param name="options">选项</param>
/// <param name="logger">日志</param>
public sealed partial class TelegramDispatcher(IServiceScopeFactory scopes, App app, TelegramRuntime runtime, TelegramNotifier notifier, TelegramRelay relay, TelegramChatBindingCache bindings, TelegramChatLanguages languages, IMessageLocalizer localizer, ICacheStore store, TelegramOptions options, ILogger<TelegramDispatcher> logger)
{
    private static readonly byte[] _marker = "1"u8.ToArray();

    /// <summary>
    /// 处理一条 Update
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="update">Update</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>处理</returns>
    public async Task DispatchAsync(TelegramBot bot, TelegramUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bot);
        ArgumentNullException.ThrowIfNull(update);

        // 1. 群间中转（自己去重）；别的机器人说的话到这里为止
        if (await relay.TakeAsync(bot, update, cancellationToken).ConfigureAwait(false) || update.IsFromBot)
        {
            return;
        }

        // 2. 群组与频道白名单（fail-closed，已生效的绑定、常驻命令与常驻按钮例外；私聊不管）
        var binding = update.IsGroupOrChannel && update.ChatId != 0 ? await bindings.ActiveOfAsync(bot.Id, update.ChatId, cancellationToken).ConfigureAwait(false) : null;
        if (update.IsGroupOrChannel && binding is null && !bot.IsGroupAllowed(update.ChatId) && !TelegramCommands.IsAlwaysAvailable(update))
        {
            LogGroupRejected(logger, bot.Name, update.ChatId);
            return;
        }

        // 会话设过语言用设过的，没有用机器人的缺省语言
        var language = update.ChatId == 0 ? bot.Language : await languages.OfAsync(bot.Id, update.ChatId, cancellationToken).ConfigureAwait(false) ?? bot.Language;

        // 3. 去重
        var key = new CacheKey($"notification:telegram:dedup:{bot.Name.ToLowerInvariant()}:{update.UpdateId}");
        if (!await store.TryAddAsync(key, _marker, CacheEntryOptions.Expires(options.DedupLifetime), cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var failed = false;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = App.CreateContext(scope.ServiceProvider, cancellationToken);
            var outcome = await app.InvokeAsync(context, async invocation =>
            {
                try
                {
                    await RunAsync(bot, update, binding, language, invocation).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // 处理器出错只记日志、稍后回一句提示；这次调用仍按成功结束，出错前写的数据照样提交
                    LogHandlerFailed(logger, exception, bot.Name, update.UpdateId);
                    failed = true;
                }

                invocation.SetOutcome(Result.Success());
            }).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                LogInvocationFailed(logger, bot.Name, update.UpdateId, outcome.Error!.Code);
                failed = true;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 停机打断的不算处理过：撤掉去重标记，同一条再来时还能处理
            await store.RemoveAsync(key, CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        // 出错时回一条提示：先引用原消息发，没发出去再不引用试一次
        if (failed && update.HasMessage && update.ChatId != 0)
        {
            var text = localizer.Localize(NotificationMessages.TelegramInternalError, language, null);
            var quoted = await notifier.SendTextAsync(bot, update.ChatId, text, update.MessageId == 0 ? null : update.MessageId, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (!quoted.Ok)
            {
                await notifier.SendTextAsync(bot, update.ChatId, text, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 在一次平台调用里按固定顺序找处理器处理
    /// </summary>
    /// <remarks>
    /// 命中一类即结束，后面的不再看；序号接着 <see cref="DispatchAsync"/> 的前三步
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="update">Update</param>
    /// <param name="binding">这个群已生效的绑定，私聊与没绑定的群为空</param>
    /// <param name="language">本会话的语言</param>
    /// <param name="invocation">平台调用的上下文</param>
    private async Task RunAsync(TelegramBot bot, TelegramUpdate update, TelegramChatBinding? binding, string language, InvocationContext invocation)
    {
        var services = invocation.Services;
        var catalog = new TelegramCatalog(
            services.GetServices<ITelegramCommandHandler>(),
            services.GetServices<ITelegramCallbackHandler>(),
            services.GetServices<ITelegramInlineQueryHandler>(),
            services.GetServices<ITelegramStartPayloadHandler>(),
            services.GetServices<ITelegramReplyHandler>(),
            services.GetServices<ITelegramMessageHandler>(),
            services.GetServices<ITelegramStateHandler>());
        var context = new TelegramContext(bot, update, invocation, notifier, services.GetRequiredService<TelegramConversationStore>(), catalog, binding) { Language = language };

        // 4. 内联查询（排在最前；异常吞掉）
        if (update.Kind == TelegramUpdateKind.InlineQuery)
        {
            await InlineQueryAsync(context).ConfigureAwait(false);
            return;
        }

        // 5. 兜底开关：机器人或平台任一开启
        var fallback = bot.EnableFallbackReply || runtime.Settings.EnableFallbackReply;

        // 6. 会话状态：有状态处理器、不是回调也不是命令时；没匹配上即继续往下、不清状态
        if (catalog.States.Count > 0 && update.HasMessage && !update.IsCommand)
        {
            var state = await context.GetStateAsync().ConfigureAwait(false);
            if (state?.Step is { Length: > 0 } step && catalog.States.FirstOrDefault(h => h.CanHandle(step)) is { } stateHandler)
            {
                await stateHandler.HandleAsync(context, state).ConfigureAwait(false);
                return;
            }
        }

        // 7. 回调
        if (update.Kind == TelegramUpdateKind.CallbackQuery)
        {
            await CallbackAsync(context).ConfigureAwait(false);
            return;
        }

        if (!update.HasMessage)
        {
            return;
        }

        var token = TelegramCommands.FirstToken(update.Text);
        var command = update.IsCommand ? TelegramCommands.Normalize(token) : null;
        if (command is not null && TelegramCommands.AddressedBot(token!) is { } addressed && !string.IsNullOrEmpty(bot.Username) && !string.Equals(addressed, bot.Username, StringComparison.OrdinalIgnoreCase))
        {
            // 发给群里别的机器人的命令
            return;
        }

        var arguments = TelegramCommands.Arguments(update.Text);

        // 8. /start 深链（在白名单与管理员检查之前）
        if (command == "/start" && arguments.Count > 0 && arguments[0].Length > 0)
        {
            // 依次问深链处理器，一个出错只记日志、接着问下一个；都没接手就当普通的 /start
            foreach (var handler in catalog.StartPayloads)
            {
                try
                {
                    if (await handler.HandleAsync(context, arguments[0]).ConfigureAwait(false))
                    {
                        return;
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogHandlerFailed(logger, exception, bot.Name, update.UpdateId);
                }
            }
        }

        // 9. 命令：先按主命令与别名找，找不到再用整段文本匹配正则
        (TelegramCommandRoute Route, IReadOnlyList<string> Arguments)? route = command is not null && catalog.Find(command) is { } exact
            ? (exact, arguments)
            : update.Text is { Length: > 0 } text ? catalog.Match(text) : null;
        if (route is { } found)
        {
            // 命令不在机器人的白名单里，或只给管理员而发的人不是，都回一句提示后结束
            if (!found.Route.IsAllowed(bot.AllowedCommands))
            {
                await context.ReplyTemplateAsync(NotificationBotTemplates.CommandDisabled).ConfigureAwait(false);
                return;
            }

            if (found.Route.Command.AdminOnly && !context.IsAdmin)
            {
                await context.ReplyTemplateAsync(NotificationBotTemplates.CommandAdminOnly).ConfigureAwait(false);
                return;
            }

            await found.Route.Handler.HandleAsync(context, found.Arguments).ConfigureAwait(false);
            return;
        }

        // 10. 回复；11. 普通消息
        if (update.IsReply && await FirstAsync(catalog.Replies, h => h.HandleAsync(context)).ConfigureAwait(false))
        {
            return;
        }

        if (await FirstAsync(catalog.Messages, h => h.HandleAsync(context)).ConfigureAwait(false))
        {
            return;
        }

        // 12. 兜底
        if (fallback && update.ChatId != 0)
        {
            await context.ReplyTemplateAsync(NotificationBotTemplates.Fallback).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 依次问处理器，直到有一个接手
    /// </summary>
    /// <param name="handlers">按顺序排好的处理器</param>
    /// <param name="handle">交给处理器处理，接手即返回真</param>
    /// <returns>有处理器接手为真，都没接手为假</returns>
    private static async Task<bool> FirstAsync<T>(IReadOnlyList<T> handlers, Func<T, Task<bool>> handle)
    {
        foreach (var handler in handlers)
        {
            if (await handle(handler).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 应答内联查询
    /// </summary>
    /// <remarks>
    /// 处理器出错只记日志：内联查询没有会话，没处回提示
    /// </remarks>
    /// <param name="context">上下文</param>
    private async Task InlineQueryAsync(TelegramContext context)
    {
        var update = context.Update;
        // 没有处理器认这个查询就不应答
        if (update.InlineQueryId is null || context.Catalog.InlineQueries.FirstOrDefault(h => h.CanHandle(update.InlineQuery)) is not { } handler)
        {
            return;
        }

        try
        {
            var results = await handler.HandleAsync(context, update.InlineQuery).ConfigureAwait(false);
            await notifier.AnswerInlineQueryAsync(context.Bot, update.InlineQueryId, results, context.CancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogHandlerFailed(logger, exception, context.Bot.Name, update.UpdateId);
        }
    }

    /// <summary>
    /// 处理按钮回调，不论结果都应答
    /// </summary>
    /// <param name="context">上下文</param>
    private async Task CallbackAsync(TelegramContext context)
    {
        var update = context.Update;
        var data = update.CallbackData ?? string.Empty;
        // 按回调数据里的 action 找处理器
        var action = TelegramCommands.ActionOf(data);
        var handler = action.Length == 0 ? null : context.Catalog.Callback(action);
        try
        {
            if (handler is null)
            {
                return;
            }

            if (handler.AdminOnly && !context.IsAdmin)
            {
                // 只弹给点的人看，不在群里发消息
                context.SetCallbackAnswer(context.Text(NotificationMessages.TelegramCallbackAdminOnly), showAlert: true);
                return;
            }

            await handler.HandleAsync(context, data).ConfigureAwait(false);
        }
        finally
        {
            // 处理器没自己应答的在这里补上，否则客户端的按钮一直转圈；停机也照发，不跟着取消
            if (!context.CallbackAnswered && update.CallbackQueryId is { } id)
            {
                await notifier.AnswerCallbackQueryAsync(context.Bot, id, context.CallbackAnswerText, context.CallbackAnswerShowAlert, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 记下群不在白名单里、Update 被忽略
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="chatId">会话</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "Telegram bot {Bot} ignored chat {ChatId}: not in the group allow-list.")]
    private static partial void LogGroupRejected(ILogger logger, string bot, long chatId);

    /// <summary>
    /// 记下处理器抛出的异常
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">抛出的异常</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="updateId">Update ID</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A Telegram handler of bot {Bot} failed on update {UpdateId}.")]
    private static partial void LogHandlerFailed(ILogger logger, Exception exception, string bot, long updateId);

    /// <summary>
    /// 记下处理用的平台调用以失败结束
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="updateId">Update ID</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Handling update {UpdateId} of Telegram bot {Bot} failed: {Code}.")]
    private static partial void LogInvocationFailed(ILogger logger, string bot, long updateId, string code);
}
