// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 登录封禁的群告警（单例）
/// </summary>
/// <remarks>
/// 地址被自动封禁时往平台的机器人与 Telegram 广播群发一条，Telegram 的消息下面带「解除封禁」（<see cref="LiftLoginBanAction"/>）
/// 封禁发生在匿名、随后以失败回滚的登录调用里，所以另开一次平台一侧的调用来排队；没有机器人或没有启用的模板就不发，发不了只记日志，不影响登录
/// </remarks>
/// <param name="runner">开平台一侧的独立调用</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class LoginBanAlert(ITenantScopeRunner runner, TimeProvider clock, ILogger<LoginBanAlert> logger)
{
    /// <summary>
    /// 告警一条封禁
    /// </summary>
    /// <param name="ban">刚成立的封禁</param>
    /// <param name="settings">自动封禁的参数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>告警</returns>
    public async Task SendAsync(LoginBanEntry ban, LoginAutoBanSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ban);
        ArgumentNullException.ThrowIfNull(settings);
        try
        {
            var outcome = await runner.RunAsync(TenantIds.Platform, async context =>
            {
                // 没装通知包，或平台没有机器人、模板停用了：没处可发，不算出错
                if (context.Services.GetService<IBotMessenger>() is not { } messenger || !await messenger.CanSendAsync(context, MessageTemplateCodes.BotLoginBan).ConfigureAwait(false))
                {
                    return Result.Success();
                }

                var queued = await messenger.EnqueueAsync(context, new BotMessage(
                    MessageTemplateCodes.BotLoginBan,
                    [
                        new("ip", ban.Ip),
                        new("window", settings.WindowMinutes.ToString(CultureInfo.InvariantCulture)),
                        new("failures", settings.MaxFailures.ToString(CultureInfo.InvariantCulture)),
                        new("minutes", Math.Ceiling((ban.Until - clock.GetUtcNow()).TotalMinutes).ToString(CultureInfo.InvariantCulture)),
                    ],
                    [BotButton.Run(AccessMessages.LoginBanLiftButton, LiftLoginBanAction.ActionCode, ban.Ip, BotButtonStyle.Danger)],
                    "login-ban",
                    ban.Ip)).ConfigureAwait(false);
                return queued.IsFailure ? queued.Error! : Result.Success();
            }, cancellationToken).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                LogRejected(logger, ban.Ip, outcome.Error!.Code);
            }
        }
#pragma warning disable CA1031 // 告警发不了只记日志，封禁已经成立
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception, ban.Ip);
        }
    }

    /// <summary>
    /// 记下告警没能排队
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="ip">被封的地址</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The bot alert for the login ban of {Ip} was not queued: {Code}.")]
    private static partial void LogRejected(ILogger logger, string ip, string code);

    /// <summary>
    /// 记下告警抛出的异常
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">抛出的异常</param>
    /// <param name="ip">被封的地址</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Queueing the bot alert for the login ban of {Ip} failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string ip);
}

/// <summary>
/// 群告警上的「解除封禁」
/// </summary>
/// <remarks>
/// 与操作 <c>login-bans.lift</c> 同一件事：解封地址，连同这一窗口的失败计数；到期自动解封了的，告诉点的人已经没封着
/// </remarks>
/// <param name="bans">封禁存储</param>
/// <param name="localizer">本地化</param>
public sealed class LiftLoginBanAction(LoginBans bans, IMessageLocalizer localizer) : IBotAction
{
    /// <summary>
    /// 动作编码
    /// </summary>
    public const string ActionCode = "access.login-bans.lift";

    /// <inheritdoc />
    public string Code => ActionCode;

    /// <inheritdoc />
    public async ValueTask<Result<string>> RunAsync(BotActionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 失败计数的键带窗口长度，所以要读参数；读不出按缺省，封禁本身照样解得开
        var configured = await LoginDefense.SettingsAsync(context).ConfigureAwait(false);
        var settings = configured.TryGetValue(out var current) ? current : LoginAutoBanSettings.Default;
        return await bans.LiftAsync(request.Argument, settings, context.CancellationToken).ConfigureAwait(false)
            ? localizer.Localize(AccessMessages.LoginBanLifted, request.Language, MessageArguments.Of(("ip", BotText.Code(request.Argument))))
            : Error.NotFound(AccessErrors.LoginBanNotFound, AccessMessages.LoginBanNotFound, MessageArguments.Of(("ip", request.Argument)));
    }
}
