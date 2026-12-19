// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 安全提醒的参数
/// </summary>
/// <remarks>
/// 系统参数 <see cref="ConfigKey"/> 的 JSON 值，只认平台的（账号跨租户）；没建即缺省值
/// 提醒都发站内信（账号安全类，不看通知偏好）；高危的（锁定、第二步连错、二次验证用完、新设备、关双因素、重生成或用恢复码、管理员重置与锁定、找回密码）在 <see cref="Email"/> 打开时一并发邮件，邮件按收件人的邮件偏好筛
/// 被动触发的（锁定、第二步连错、二次验证用完、新设备、异地）同一账号同一类在 <see cref="CooldownMinutes"/> 内只发一条，本人主动做的事每次都发
/// 写错的值保存时即拒绝；库里的值仍不对（手工改库）即 <c>IDENTITY_VALIDATION_033</c>，提醒不发、只记日志，不挡登录
/// </remarks>
/// <param name="Email">高危提醒是否一并发邮件</param>
/// <param name="CooldownMinutes">被动触发的提醒同一账号同一类多少分钟内只发一条（0–1440，0 即每次都发）</param>
/// <param name="TwoFactorFailureThreshold">一次登录的第二步连错几次即提醒（1–20；超过第二步票据的可错次数即按票据作废时算）</param>
public sealed record SecurityAlertSettings(bool Email = true, int CooldownMinutes = 15, int TwoFactorFailureThreshold = 3)
{
    /// <summary>
    /// 系统参数键
    /// </summary>
    public const string ConfigKey = "identity.security-alerts";

    /// <summary>
    /// 冷却分钟数上限
    /// </summary>
    public const int MaxCooldownMinutes = 1440;

    /// <summary>
    /// 第二步连错次数上限
    /// </summary>
    public const int MaxTwoFactorFailureThreshold = 20;

    /// <summary>
    /// 缺省值
    /// </summary>
    public static SecurityAlertSettings Default { get; } = new();

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "安全提醒",
        "身份认证",
        ConfigDataType.Json,
        """{"email":true,"cooldownMinutes":15,"twoFactorFailureThreshold":3}""",
        "账号出现锁定、第二步连错、二次验证用完、新设备或异地登录、关闭双因素、恢复码、管理员重置或锁定、找回密码等情况时提醒本人，站内信都发。email：高危提醒是否一并发邮件（按本人的邮件偏好）；cooldownMinutes：被动触发的提醒同一账号同一类多少分钟内只发一条（0–1440，0 即每次都发）；twoFactorFailureThreshold：一次登录的第二步连错几次即提醒（1–20）。只认平台的，写错的值保存时即拒绝",
        Order: 116,
        Accepts: static json => Parse(json) is not null);

    /// <summary>
    /// 冷却时长
    /// </summary>
    public TimeSpan Cooldown => TimeSpan.FromMinutes(CooldownMinutes);

    /// <summary>
    /// 读参数
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或没建参数即缺省值；不是 JSON 或取值越界即失败
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>参数</returns>
    public static async ValueTask<Result<SecurityAlertSettings>> ReadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return Default;
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        if (!value.TryGetValue(out var json))
        {
            return Default;
        }

        // 值写坏了要让人看见，不悄悄退回缺省
        return Parse(json) is { } parsed
            ? parsed
            : Error.Validation(IdentityErrors.SecurityAlertSettingsInvalid, IdentityMessages.SecurityAlertSettingsInvalid, MessageArguments.Of(("key", ConfigKey)));
    }

    /// <summary>
    /// 解析参数值
    /// </summary>
    /// <param name="json">参数值</param>
    /// <returns>不是 JSON、字段类型不对或越界为 <see langword="null"/></returns>
    private static SecurityAlertSettings? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, IdentityJsonContext.Default.SecurityAlertSettings) is { CooldownMinutes: >= 0 and <= MaxCooldownMinutes, TwoFactorFailureThreshold: >= 1 and <= MaxTwoFactorFailureThreshold } settings
                ? settings
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
