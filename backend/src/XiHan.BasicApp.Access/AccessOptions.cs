// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;

namespace XiHan.BasicApp.Access;

/// <summary>
/// 权限条件的生效模式
/// </summary>
public enum PermissionConditionMode
{
    /// <summary>
    /// 不按条件判定：有条件的拒绝即拒绝、有条件的授予即授予，不记命中
    /// </summary>
    Disabled = 0,

    /// <summary>
    /// 照常判定并记下本该拒绝的命中，但放行
    /// </summary>
    LogOnly = 1,

    /// <summary>
    /// 照条件判定，不满足即拒绝并记命中
    /// </summary>
    Enforce = 2,
}

/// <summary>
/// 授权包的配置（配置节 <c>BasicApp:Access</c>）
/// </summary>
public sealed record AccessOptions
{
    /// <summary>
    /// 配置节名
    /// </summary>
    public const string ConfigurationSection = "BasicApp:Access";

    /// <summary>
    /// 缺省的条件时区
    /// </summary>
    public const string DefaultTimeZoneId = "Asia/Shanghai";

    /// <summary>
    /// 权限条件的生效模式
    /// </summary>
    /// <remarks>
    /// 配置键 <c>PermissionConditionMode</c>，缺省 <see cref="PermissionConditionMode.Enforce"/>
    /// </remarks>
    public PermissionConditionMode PermissionConditionMode { get; init; } = PermissionConditionMode.Enforce;

    /// <summary>
    /// 访问策略是否判定
    /// </summary>
    /// <remarks>
    /// 配置键 <c>AccessPolicyEnabled</c>，缺省开；总开关，策略把自己锁在外面时由运维在配置里关掉
    /// </remarks>
    public bool AccessPolicyEnabled { get; init; } = true;

    /// <summary>
    /// 条件里时刻、小时、星期与日期所按的时区
    /// </summary>
    /// <remarks>
    /// 配置键 <c>ConditionTimeZone</c>，缺省 Asia/Shanghai
    /// </remarks>
    public TimeZoneInfo ConditionTimeZone { get; init; } = Resolve(DefaultTimeZoneId);

    /// <summary>
    /// 从配置读取授权包的配置
    /// </summary>
    /// <exception cref="ArgumentException">不合法的值是装配错误，直接抛出</exception>
    /// <param name="configuration">应用配置</param>
    /// <returns>授权包的配置；没写的键取缺省值</returns>
    public static AccessOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(ConfigurationSection);
        var options = new AccessOptions();
        // 没写的键保留缺省；写了却认不出的直接抛出，让应用启动不了，免得安全开关悄悄按缺省跑
        if (section["PermissionConditionMode"] is { } mode)
        {
            options = options with
            {
                PermissionConditionMode = Enum.TryParse<PermissionConditionMode>(mode, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
                    ? parsed
                    : throw new ArgumentException($"'{ConfigurationSection}:PermissionConditionMode' must be Disabled, LogOnly or Enforce, but was '{mode}'."),
            };
        }

        if (section["AccessPolicyEnabled"] is { } enabled)
        {
            options = options with
            {
                AccessPolicyEnabled = bool.TryParse(enabled, out var parsed)
                    ? parsed
                    : throw new ArgumentException($"'{ConfigurationSection}:AccessPolicyEnabled' must be true or false, but was '{enabled}'."),
            };
        }

        if (section["ConditionTimeZone"] is { } timeZone)
        {
            options = options with { ConditionTimeZone = Resolve(timeZone) };
        }

        return options;
    }

    /// <summary>
    /// 按 ID 取时区
    /// </summary>
    /// <param name="id">系统时区 ID</param>
    /// <returns>时区；系统里没有这个 ID 即抛出</returns>
    private static TimeZoneInfo Resolve(string id)
        => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : throw new ArgumentException($"'{ConfigurationSection}:ConditionTimeZone' is not a known time zone: '{id}'.");
}
