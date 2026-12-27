// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 点机器人消息的动作按钮（回调 <c>msg:消息:序号</c>）
/// </summary>
/// <remarks>
/// 只有机器人管理员点得动，每条消息只受理一次：先占住这条消息再执行，两步在平台一侧的同一次独立调用里，动作失败即一起回滚、还能再点
/// 提交之后才去掉动作按钮、在群里回一句结果（带处理人）；不能执行的原因只弹给点的人看
/// </remarks>
/// <param name="runner">开平台一侧的独立调用</param>
/// <param name="localizer">本地化</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public sealed partial class BotMessageActionHandler(ITenantScopeRunner runner, IMessageLocalizer localizer, TimeProvider clock, ILogger<BotMessageActionHandler> logger) : ITelegramCallbackHandler
{
    /// <summary>
    /// 动作按钮的 action
    /// </summary>
    public const string CallbackAction = "msg";

    /// <inheritdoc />
    public string Action => CallbackAction;

    /// <inheritdoc />
    public bool AdminOnly => true;

    /// <summary>
    /// 核对动作的登记：编码不能为空、不能重复
    /// </summary>
    /// <param name="actions">登记的动作</param>
    /// <exception cref="InvalidOperationException">编码为空或重复</exception>
    public static void EnsureValid(IEnumerable<IBotAction> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in actions)
        {
            if (string.IsNullOrWhiteSpace(action.Code) || !seen.Add(action.Code))
            {
                throw new InvalidOperationException($"Bot action '{action.Code}' of {action.GetType().Name} is empty or registered twice.");
            }
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(TelegramContext context, string data)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(data);
        var parts = data.Split(':');
        var message = parts.Length == 3 ? await FindAsync(context, parts[1]).ConfigureAwait(false) : null;
        var buttons = message is null ? [] : TelegramKeyboard.ButtonsOf(message);
        // 记录已被清理，或按钮对不上：旧消息上的按钮不再有用
        if (message is null || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index >= buttons.Count || buttons[index].Action is not { } code)
        {
            context.SetCallbackAnswer(context.Text(NotificationMessages.TelegramButtonExpired), showAlert: true);
            return;
        }

        var handledBy = context.Operator;
        var reply = string.Empty;
        var outcome = await runner.RunAsync(TenantIds.Platform, async invocation =>
        {
            // 先占住：没处理过才改得到，两个人同时点只有一个能往下走
            if (await ClaimAsync(message.Id, handledBy, invocation).ConfigureAwait(false) is { } taken)
            {
                return taken;
            }

            // 动作随业务包一起装，包停用之后就没有了
            if (invocation.Services.GetServices<IBotAction>().FirstOrDefault(a => string.Equals(a.Code, code, StringComparison.Ordinal)) is not { } action)
            {
                return Error.Unavailable(NotificationErrors.BotActionMissing, NotificationMessages.TelegramButtonExpired);
            }

            var done = await action.RunAsync(new BotActionRequest(buttons[index].Argument ?? string.Empty, context.Language, handledBy), invocation).ConfigureAwait(false);
            if (!done.TryGetValue(out var text))
            {
                return done.Error!;
            }

            reply = text;
            return Result.Success();
        }, context.CancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            LogActionFailed(logger, code, context.Bot.Name, context.Update.UserId, outcome.Error!.Code);
            context.SetCallbackAnswer(localizer.Localize(outcome.Error, context.Language), showAlert: true);
            return;
        }

        // 已经提交：按钮换成处理过的样子，再回一句结果让全群看到是谁处理的
        LogActionDone(logger, code, context.Bot.Name, context.Update.UserId);
        message.HandledAt = clock.GetUtcNow();
        await context.Notifier.EditMessageReplyMarkupAsync(context.Bot, context.Update.ChatId, context.Update.MessageId, TelegramKeyboard.Of(message), context.CancellationToken).ConfigureAwait(false);
        await context.ReplyAsync(context.Text(NotificationMessages.TelegramButtonDone, ("result", reply), ("name", OperatorOf(context.Update))), TelegramNotifier.Markdown).ConfigureAwait(false);
    }

    /// <summary>
    /// 回到群里的处理人：名字按字面显示，用户 ID 用等宽字
    /// </summary>
    /// <param name="update">这次点击</param>
    /// <returns>Markdown；没有名字的只有用户 ID</returns>
    private static string OperatorOf(TelegramUpdate update)
    {
        var id = BotText.Code(update.UserId.ToString(CultureInfo.InvariantCulture));
        return string.IsNullOrEmpty(update.UserName) ? id : $"{BotText.Escape(update.UserName)} ({id})";
    }

    /// <summary>
    /// 按回调数据里的 ID 取按钮所在的那条消息记录
    /// </summary>
    /// <remarks>
    /// 核对它就是这个机器人发到这个会话的，别的机器人或会话的 ID 当作没有
    /// </remarks>
    /// <param name="context">上下文</param>
    /// <param name="id">消息记录 ID（32 位十六进制）</param>
    /// <returns>记录；没有为 <see langword="null"/></returns>
    private static async Task<SysBotMessage?> FindAsync(TelegramContext context, string id)
    {
        if (!Guid.TryParseExact(id, "N", out var key))
        {
            return null;
        }

        var message = await context.Invocation.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysBotMessage)).Queryable<SysBotMessage>().InSingleAsync(key).ConfigureAwait(false);
        return message is { Channel: BotChannel.Telegram }
            && message.ConfigId == context.Bot.Id
            && string.Equals(message.ChatId, context.Update.ChatId.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                ? message
                : null;
    }

    /// <summary>
    /// 占住一条消息
    /// </summary>
    /// <param name="id">消息记录 ID</param>
    /// <param name="handledBy">处理人</param>
    /// <param name="context">平台一侧的调用</param>
    /// <returns>占住了为 <see langword="null"/>；已被处理过即带处理人的冲突错误</returns>
    private async Task<Error?> ClaimAsync(Guid id, string handledBy, InvocationContext context)
    {
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        await unitOfWork.EnsureTransactionAsync(context.CancellationToken).ConfigureAwait(false);
        var connection = unitOfWork.ConnectionFor(typeof(SysBotMessage));
        var now = clock.GetUtcNow();
        var claimed = await connection.Updateable<SysBotMessage>()
            .SetColumns(m => new SysBotMessage { HandledAt = now, HandledBy = handledBy })
            .Where(m => m.Id == id && !m.HandledAt.HasValue)
            .ExecuteCommandAsync(context.CancellationToken).ConfigureAwait(false);
        if (claimed > 0)
        {
            return null;
        }

        var handled = await connection.Queryable<SysBotMessage>().InSingleAsync(id).ConfigureAwait(false);
        return Error.Conflict(NotificationErrors.BotMessageHandled, NotificationMessages.TelegramButtonHandled, MessageArguments.Of(("name", handled?.HandledBy ?? string.Empty)));
    }

    /// <summary>
    /// 记下执行了一个动作
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="action">动作编码</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="userId">点的人</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Bot action {Action} was run from Telegram bot {Bot} by user {UserId}.")]
    private static partial void LogActionDone(ILogger logger, string action, string bot, long userId);

    /// <summary>
    /// 记下动作没执行成
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="action">动作编码</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="userId">点的人</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Bot action {Action} from Telegram bot {Bot} by user {UserId} was not run: {Code}.")]
    private static partial void LogActionFailed(ILogger logger, string action, string bot, long userId, string code);
}
