// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Domain.Services;

/// <summary>
/// <see cref="IBusinessClock"/> 的实现
/// </summary>
/// <remarks>
/// 业务时区读系统参数 <see cref="ConfigKey"/>（租户的覆盖值优先），没建参数即 UTC；IANA 或 Windows 标识都认
/// </remarks>
/// <param name="reader">参数读取</param>
public sealed class BusinessClock(IConfigValueReader reader) : IBusinessClock
{
    /// <summary>
    /// 参数键
    /// </summary>
    public const string ConfigKey = "settings.business-time-zone";

    /// <summary>
    /// 缺省业务时区
    /// </summary>
    public const string DefaultTimeZone = "UTC";

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "业务时区",
        "系统设置",
        ConfigDataType.Text,
        DefaultTimeZone,
        "业务日按这个时区切：按日限额（如验证码的每日上限）、日报与按日统计都以它为准。写 IANA 时区名（如 Asia/Shanghai），租户可以改成自己的；认不出的时区保存时即拒绝",
        AllowTenantOverride: true,
        Order: 20,
        Accepts: static value => NumberingFormatter.TryResolveTimeZone(value, out _));

    /// <inheritdoc />
    public async ValueTask<Result<BusinessDay>> DayOfAsync(DateTimeOffset instant, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 没建参数或值是空白，按缺省时区切日
        var id = value.TryGetValue(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : DefaultTimeZone;
        // 配了却认不出的时区要报错，不悄悄换成缺省时区
        return NumberingFormatter.TryResolveTimeZone(id, out var zone)
            ? BusinessDay.Of(instant, zone)
            : Error.Validation(SettingsErrors.TimeZoneInvalid, SettingsMessages.TimeZoneInvalid, MessageArguments.Of(("timeZone", id)));
    }
}
