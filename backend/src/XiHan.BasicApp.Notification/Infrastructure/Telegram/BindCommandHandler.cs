// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 内置 <c>/bind 绑定码</c>：把本群交给管理员确认绑定
/// </summary>
/// <remarks>
/// 只在群与超级群里认；群里任何人都能发，生效要管理员在后台确认。是常驻命令（不受群组白名单限制），命令白名单里去掉它即关掉这个机器人的群绑定
/// 记下请求在独立的工作单元里先提交、再回复：库事务不拖过对 Telegram 的网络调用（出站审计另开连接写，同一个库会被这个事务挡住）
/// </remarks>
/// <param name="options">选项</param>
/// <param name="logger">日志</param>
public sealed partial class BindCommandHandler(TelegramOptions options, ILogger<BindCommandHandler> logger) : ITelegramCommandHandler
{
    /// <inheritdoc />
    public TelegramCommand Command { get; } = new("/bind", options.Texts.BindDescription);

    /// <inheritdoc />
    public async Task HandleAsync(TelegramContext context, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(arguments);
        if (context.Update.ChatType is not ("group" or "supergroup"))
        {
            await context.ReplyAsync(options.Texts.BindGroupOnlyReply).ConfigureAwait(false);
            return;
        }

        if (arguments.Count == 0)
        {
            await context.ReplyAsync(options.Texts.BindUsageReply).ConfigureAwait(false);
            return;
        }

        var outcome = TelegramBindRequestOutcome.CodeInvalid;
        var written = await StoreScope.WriteAsync(context.Invocation.Services.GetRequiredService<IServiceScopeFactory>(), async (services, ct) =>
        {
            var requested = await services.GetRequiredService<TelegramChatBindingService>().RequestAsync(context.Bot, context.Update, string.Concat(arguments), ct).ConfigureAwait(false);
            if (!requested.TryGetValue(out var value))
            {
                return Result.Failure(requested.Error!);
            }

            outcome = value;
            return Result.Success();
        }, context.CancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            LogBindFailed(logger, context.Bot.Name, context.Update.ChatId, written.Error!.Code);
            await context.ReplyAsync(options.Texts.InternalErrorReply).ConfigureAwait(false);
            return;
        }

        await context.ReplyAsync(outcome switch
        {
            TelegramBindRequestOutcome.Requested => options.Texts.BindRequestedReply,
            TelegramBindRequestOutcome.ChatTaken => options.Texts.BindChatTakenReply,
            _ => options.Texts.BindCodeInvalidReply,
        }).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {Bot} failed to record the binding request of chat {ChatId}: {Code}.")]
    private static partial void LogBindFailed(ILogger logger, string bot, long chatId, string code);
}
