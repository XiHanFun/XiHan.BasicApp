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
/// <param name="logger">日志</param>
public sealed partial class BindCommandHandler(ILogger<BindCommandHandler> logger) : ITelegramCommandHandler
{
    /// <inheritdoc />
    public TelegramCommand Command { get; } = new("/bind", NotificationMessages.TelegramBindDescription);

    /// <inheritdoc />
    public async Task HandleAsync(TelegramContext context, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(arguments);
        // 绑定的是群：不在群里发的只回一句提示
        if (context.Update.ChatType is not ("group" or "supergroup"))
        {
            await context.ReplyAsync(context.Text(NotificationMessages.TelegramBindGroupOnly)).ConfigureAwait(false);
            return;
        }

        // 没带绑定码，回一条用法说明
        if (arguments.Count == 0)
        {
            await context.ReplyAsync(context.Text(NotificationMessages.TelegramBindUsage)).ConfigureAwait(false);
            return;
        }

        // 在独立工作单元里核对绑定码、记下请求，提交之后才回复；码中间带空格会被切成几段，先拼回来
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
        // 写库失败与码不对不是一回事：细节进日志，群里只回一句出错提示
        if (written.IsFailure)
        {
            LogBindFailed(logger, context.Bot.Name, context.Update.ChatId, written.Error!.Code);
            await context.ReplyAsync(context.Text(NotificationMessages.TelegramInternalError)).ConfigureAwait(false);
            return;
        }

        // 按核对结果回复：已记下等管理员确认、这个群已被占用，其余是码不对、用过或过期
        await context.ReplyAsync(context.Text(outcome switch
        {
            TelegramBindRequestOutcome.Requested => NotificationMessages.TelegramBindRequested,
            TelegramBindRequestOutcome.ChatTaken => NotificationMessages.TelegramBindChatTaken,
            _ => NotificationMessages.TelegramBindCodeInvalid,
        })).ConfigureAwait(false);
    }

    /// <summary>
    /// 记下绑定请求没写进库
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="chatId">群的 chat ID</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {Bot} failed to record the binding request of chat {ChatId}: {Code}.")]
    private static partial void LogBindFailed(ILogger logger, string bot, long chatId, string code);
}
