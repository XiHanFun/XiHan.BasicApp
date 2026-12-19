// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace XiHan.BasicApp.Identity;

/// <summary>
/// 身份包配置（<c>BasicApp:Auth</c>）
/// </summary>
/// <remarks>
/// 包括令牌有效期、登录失败锁定、会话门禁缓存、图形验证码、登录节流、双因素、验证码与自助注册；密码策略在系统参数 <c>identity.password</c>
/// </remarks>
public sealed record IdentityOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string ConfigurationSection = "BasicApp:Auth";

    /// <summary>
    /// 访问令牌有效期（<c>AccessTokenMinutes</c>，缺省 120 分钟）
    /// </summary>
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(120);

    /// <summary>
    /// 刷新令牌（会话）有效期（<c>RefreshTokenDays</c>，缺省 7 天）
    /// </summary>
    public TimeSpan RefreshTokenLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>
    /// 会话从登录起算的最长存活时间（<c>SessionMaxDays</c>，缺省 30 天）
    /// </summary>
    /// <remarks>
    /// 续签、二次验证、切换租户与激活角色都顺延刷新令牌，但不越过它：到点必须重新登录，活跃的会话也不能一直续下去
    /// </remarks>
    public TimeSpan SessionMaxLifetime { get; init; } = TimeSpan.FromDays(30);

    /// <summary>
    /// 连续登录失败多少次后锁定
    /// </summary>
    /// <remarks>
    /// 配置键 <c>MaxFailedAccessAttempts</c>，缺省 5
    /// </remarks>
    public int MaxFailedAccessAttempts { get; init; } = 5;

    /// <summary>
    /// 锁定时长（<c>LockoutMinutes</c>，缺省 15 分钟）
    /// </summary>
    public TimeSpan LockoutDuration { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// 会话门禁的缓存存活时间
    /// </summary>
    /// <remarks>
    /// 配置键 <c>SessionCacheSeconds</c>，缺省 30 秒。吊销最迟在此时长后对其他实例生效
    /// </remarks>
    public TimeSpan SessionCacheTimeToLive { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 刷新令牌轮换后的宽限期
    /// </summary>
    /// <remarks>
    /// 配置键 <c>RefreshReuseGraceSeconds</c>，缺省 30 秒。刚作废的上一枚在这段时间内再来（两处同时刷新、响应丢了重发）只拒绝；过了宽限期，或者更早的令牌再来，即令牌已被复制，吊销会话
    /// </remarks>
    public TimeSpan RefreshReuseGrace { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 密码登录是否要求图形验证码（<c>CaptchaEnabled</c>，缺省开）
    /// </summary>
    public bool CaptchaEnabled { get; init; } = true;

    /// <summary>
    /// 图形验证码有效期（<c>CaptchaSeconds</c>，缺省 300 秒）
    /// </summary>
    public TimeSpan CaptchaLifetime { get; init; } = TimeSpan.FromSeconds(300);

    /// <summary>
    /// 登录节流的固定窗口
    /// </summary>
    /// <remarks>
    /// 配置键 <c>LoginThrottleWindowSeconds</c>，缺省 60 秒
    /// </remarks>
    public TimeSpan LoginThrottleWindow { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// 同一账号在同一地址上每个窗口允许的失败次数
    /// </summary>
    /// <remarks>
    /// 配置键 <c>LoginThrottleAccountLimit</c>，缺省 5
    /// </remarks>
    public int LoginThrottleAccountLimit { get; init; } = 5;

    /// <summary>
    /// 同一地址每个窗口允许的失败次数，跨账号累计
    /// </summary>
    /// <remarks>
    /// 配置键 <c>LoginThrottleIpLimit</c>，缺省 30
    /// </remarks>
    public int LoginThrottleIpLimit { get; init; } = 30;

    /// <summary>
    /// 两步验证票据有效期
    /// </summary>
    /// <remarks>
    /// 配置键 <c>TwoFactorTicketMinutes</c>，缺省 10 分钟。从签发起算、不顺延
    /// </remarks>
    public TimeSpan TwoFactorTicketLifetime { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 一张票据允许输错验证码的次数
    /// </summary>
    /// <remarks>
    /// 配置键 <c>TwoFactorTicketMaxFailures</c>，缺省 5。用完即作废、须重新登录
    /// </remarks>
    public int TwoFactorTicketMaxFailures { get; init; } = 5;

    /// <summary>
    /// 认证器里显示的签发方
    /// </summary>
    /// <remarks>
    /// 配置键 <c>TotpIssuer</c>，缺省 <c>XiHan BasicApp</c>
    /// </remarks>
    public string TotpIssuer { get; init; } = "XiHan BasicApp";

    /// <summary>
    /// 是否开放自助注册（<c>auth.register</c>）
    /// </summary>
    /// <remarks>
    /// 配置键 <c>SelfRegistrationEnabled</c>，缺省关：注册的是平台账号，部署方确认要开放再打开
    /// </remarks>
    public bool SelfRegistrationEnabled { get; init; }

    /// <summary>
    /// 邮件 / 短信验证码的有效期
    /// </summary>
    /// <remarks>
    /// 配置键 <c>VerificationCodeMinutes</c>，缺省 10 分钟
    /// </remarks>
    public TimeSpan VerificationCodeLifetime { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 同一用途、同一目标两次发码的最短间隔
    /// </summary>
    /// <remarks>
    /// 配置键 <c>VerificationCodeIntervalSeconds</c>，缺省 60 秒
    /// </remarks>
    public TimeSpan VerificationCodeInterval { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// 一个邮箱 / 手机号每天（UTC）最多收几次验证码
    /// </summary>
    /// <remarks>
    /// 配置键 <c>VerificationCodeDailyPerTarget</c>，缺省 10，不分用途
    /// </remarks>
    public int VerificationCodeDailyPerTarget { get; init; } = 10;

    /// <summary>
    /// 一个客户端地址每天（UTC）最多发几次验证码
    /// </summary>
    /// <remarks>
    /// 配置键 <c>VerificationCodeDailyPerAddress</c>，缺省 50，不分用途
    /// </remarks>
    public int VerificationCodeDailyPerAddress { get; init; } = 50;

    /// <summary>
    /// 一个验证码允许输错的次数
    /// </summary>
    /// <remarks>
    /// 配置键 <c>VerificationCodeMaxFailures</c>，缺省 5；用完即作废并锁定 <see cref="VerificationCodeLockout"/>
    /// </remarks>
    public int VerificationCodeMaxFailures { get; init; } = 5;

    /// <summary>
    /// 输错用完后同一用途、同一主体不能再发码与校验的时长
    /// </summary>
    /// <remarks>
    /// 配置键 <c>VerificationCodeLockoutMinutes</c>，缺省 10 分钟
    /// </remarks>
    public TimeSpan VerificationCodeLockout { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 从配置读取身份包配置
    /// </summary>
    /// <param name="configuration">应用配置</param>
    /// <returns>读到的配置；没写的项取缺省值</returns>
    /// <exception cref="ArgumentException">配置里有不合法的值时抛出（装配错误）</exception>
    public static IdentityOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(ConfigurationSection);
        var options = new IdentityOptions();
        // 逐项读：写了才盖掉缺省值，写错了直接抛出、启动中断
        if (ReadPositive(section, "AccessTokenMinutes") is { } accessMinutes)
        {
            options = options with { AccessTokenLifetime = TimeSpan.FromMinutes(accessMinutes) };
        }

        if (ReadPositive(section, "RefreshTokenDays") is { } refreshDays)
        {
            options = options with { RefreshTokenLifetime = TimeSpan.FromDays(refreshDays) };
        }

        if (ReadPositive(section, "SessionMaxDays") is { } maxDays)
        {
            options = options with { SessionMaxLifetime = TimeSpan.FromDays(maxDays) };
        }

        if (ReadCount(section, "MaxFailedAccessAttempts") is { } attempts)
        {
            options = options with { MaxFailedAccessAttempts = attempts };
        }

        if (ReadPositive(section, "LockoutMinutes") is { } lockoutMinutes)
        {
            options = options with { LockoutDuration = TimeSpan.FromMinutes(lockoutMinutes) };
        }

        if (ReadPositive(section, "SessionCacheSeconds") is { } cacheSeconds)
        {
            options = options with { SessionCacheTimeToLive = TimeSpan.FromSeconds(cacheSeconds) };
        }

        if (ReadPositive(section, "RefreshReuseGraceSeconds") is { } graceSeconds)
        {
            options = options with { RefreshReuseGrace = TimeSpan.FromSeconds(graceSeconds) };
        }

        if (ReadBoolean(section, "CaptchaEnabled") is { } captchaEnabled)
        {
            options = options with { CaptchaEnabled = captchaEnabled };
        }

        if (ReadBoolean(section, "SelfRegistrationEnabled") is { } registration)
        {
            options = options with { SelfRegistrationEnabled = registration };
        }

        if (ReadPositive(section, "CaptchaSeconds") is { } captchaSeconds)
        {
            options = options with { CaptchaLifetime = TimeSpan.FromSeconds(captchaSeconds) };
        }

        if (ReadPositive(section, "LoginThrottleWindowSeconds") is { } windowSeconds)
        {
            options = options with { LoginThrottleWindow = TimeSpan.FromSeconds(windowSeconds) };
        }

        if (ReadCount(section, "LoginThrottleAccountLimit") is { } accountLimit)
        {
            options = options with { LoginThrottleAccountLimit = accountLimit };
        }

        if (ReadCount(section, "LoginThrottleIpLimit") is { } ipLimit)
        {
            options = options with { LoginThrottleIpLimit = ipLimit };
        }

        if (ReadPositive(section, "TwoFactorTicketMinutes") is { } ticketMinutes)
        {
            options = options with { TwoFactorTicketLifetime = TimeSpan.FromMinutes(ticketMinutes) };
        }

        if (ReadCount(section, "TwoFactorTicketMaxFailures") is { } ticketFailures)
        {
            options = options with { TwoFactorTicketMaxFailures = ticketFailures };
        }

        if (ReadPositive(section, "VerificationCodeMinutes") is { } codeMinutes)
        {
            options = options with { VerificationCodeLifetime = TimeSpan.FromMinutes(codeMinutes) };
        }

        if (ReadPositive(section, "VerificationCodeIntervalSeconds") is { } codeInterval)
        {
            options = options with { VerificationCodeInterval = TimeSpan.FromSeconds(codeInterval) };
        }

        if (ReadCount(section, "VerificationCodeDailyPerTarget") is { } perTarget)
        {
            options = options with { VerificationCodeDailyPerTarget = perTarget };
        }

        if (ReadCount(section, "VerificationCodeDailyPerAddress") is { } perAddress)
        {
            options = options with { VerificationCodeDailyPerAddress = perAddress };
        }

        if (ReadCount(section, "VerificationCodeMaxFailures") is { } codeFailures)
        {
            options = options with { VerificationCodeMaxFailures = codeFailures };
        }

        if (ReadPositive(section, "VerificationCodeLockoutMinutes") is { } codeLockout)
        {
            options = options with { VerificationCodeLockout = TimeSpan.FromMinutes(codeLockout) };
        }

        // 签发方要拼进认证器链接的「签发方:账号」，所以里面不能再有冒号
        if (section["TotpIssuer"] is { } issuer)
        {
            options = options with { TotpIssuer = !string.IsNullOrWhiteSpace(issuer) && !issuer.Contains(':', StringComparison.Ordinal) ? issuer.Trim() : throw new ArgumentException($"'{ConfigurationSection}:TotpIssuer' must be non-blank and must not contain ':', but was '{issuer}'.") };
        }

        return options;
    }

    /// <summary>
    /// 会话这次续用之后的过期时间
    /// </summary>
    /// <remarks>
    /// 顺延一个刷新令牌有效期，但不越过登录起算的 <see cref="SessionMaxLifetime"/>
    /// </remarks>
    /// <param name="issuedAt">会话的签发时间</param>
    /// <param name="now">现在</param>
    /// <returns>续用后的过期时间</returns>
    public DateTimeOffset RefreshExpiryOf(DateTimeOffset issuedAt, DateTimeOffset now)
    {
        // 顺延的时间与登录起算的上限，取早的那个
        var slid = now + RefreshTokenLifetime;
        var cap = issuedAt + SessionMaxLifetime;
        return slid < cap ? slid : cap;
    }

    /// <summary>
    /// 读一个布尔配置项
    /// </summary>
    /// <param name="section">配置节</param>
    /// <param name="key">配置键</param>
    /// <returns>没写为 <see langword="null"/>；写了但不是 <c>true</c> 或 <c>false</c> 则抛出</returns>
    private static bool? ReadBoolean(IConfiguration section, string key)
    {
        var raw = section[key];
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        return bool.TryParse(raw, out var value) ? value : throw new ArgumentException($"'{ConfigurationSection}:{key}' must be 'true' or 'false', but was '{raw}'.");
    }

    /// <summary>
    /// 读一个正数配置项
    /// </summary>
    /// <param name="section">配置节</param>
    /// <param name="key">配置键</param>
    /// <returns>没写为 <see langword="null"/>；写了但不是正数则抛出</returns>
    private static double? ReadPositive(IConfiguration section, string key)
    {
        var raw = section[key];
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : throw new ArgumentException($"'{ConfigurationSection}:{key}' must be a positive number, but was '{raw}'.");
    }

    /// <summary>
    /// 读一个次数配置项
    /// </summary>
    /// <remarks>
    /// 次数只认整数：小数取整会变成 0，等于一次都不许
    /// </remarks>
    /// <param name="section">配置节</param>
    /// <param name="key">配置键</param>
    /// <returns>没写为 <see langword="null"/>；写了但不是正整数则抛出</returns>
    private static int? ReadCount(IConfiguration section, string key)
    {
        var raw = section[key];
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : throw new ArgumentException($"'{ConfigurationSection}:{key}' must be a positive integer, but was '{raw}'.");
    }
}
