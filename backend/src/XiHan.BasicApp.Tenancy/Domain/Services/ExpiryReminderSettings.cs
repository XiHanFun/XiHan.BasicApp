// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Domain.Services;

/// <summary>
/// 租户到期提醒的参数
/// </summary>
/// <param name="IsEnabled">是否提醒</param>
/// <param name="Days">提醒点：到期前多少天，从大到小</param>
/// <param name="TenantRoleCodes">租户侧收件的角色编码（所有者总在内）</param>
/// <param name="PlatformRoleCodes">平台运营收件的角色编码，空即平台不收</param>
/// <param name="Email">邮件通道可用时一并发邮件</param>
/// <param name="Sms">短信通道可用时一并发短信</param>
public sealed record ExpiryReminderSettings(bool IsEnabled, IReadOnlyList<int> Days, IReadOnlyList<string> TenantRoleCodes, IReadOnlyList<string> PlatformRoleCodes, bool Email, bool Sms)
{
    /// <summary>
    /// 系统参数键
    /// </summary>
    public const string ConfigKey = "tenancy.expiry-reminder";

    /// <summary>
    /// 提醒点的个数上限
    /// </summary>
    public const int MaxPoints = 10;

    /// <summary>
    /// 提醒点天数的上限
    /// </summary>
    public const int MaxDays = 365;

    /// <summary>
    /// 每侧收件角色的个数上限
    /// </summary>
    public const int MaxRoleCodes = 20;

    /// <summary>
    /// 缺省值：开着，到期前 30、7、1 天，租户管理员与平台管理员都收，一并发邮件
    /// </summary>
    public static ExpiryReminderSettings Default { get; } = new(true, [30, 7, 1], ["admin"], ["admin"], true, false);

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "租户到期提醒",
        "租户管理",
        ConfigDataType.Json,
        """{"isEnabled":true,"days":[30,7,1],"tenantRoleCodes":["admin"],"platformRoleCodes":["admin"],"email":true,"sms":false}""",
        "生效且有到期时间的租户在到期前提醒：isEnabled 开关；days 提醒点，到期前多少天（1–10 个不重复的 1–365 整数），每个到期时间的每个提醒点只发一次，续期后重新计算；tenantRoleCodes 租户侧收件的角色编码（0–20 个，租户所有者总会收到）；platformRoleCodes 平台运营收件的角色编码（0–20 个，空即平台不收）；email、sms 为真时对应通道可用即一并发送，不可用只发站内信。只认平台的，写错即提醒作业失败",
        Order: 150,
        Accepts: static json => Parse(json) is not null);

    /// <summary>
    /// 剩余时间落进的提醒点
    /// </summary>
    /// <remarks>
    /// 剩余时间不超过的提醒点里最小的那个：剩 5 天、提醒点 30 / 7 / 1 即 7
    /// </remarks>
    /// <param name="remaining">离到期还有多久</param>
    /// <returns>提醒点；还没到任何一个为 <see langword="null"/></returns>
    public int? PointOf(TimeSpan remaining)
    {
        int? point = null;
        foreach (var days in Days)
        {
            if (remaining <= TimeSpan.FromDays(days) && (point is null || days < point))
            {
                point = days;
            }
        }

        return point;
    }

    /// <summary>
    /// 下一个要发的提醒点
    /// </summary>
    /// <remarks>
    /// 只看比已发过的最小提醒点更近的那些：已经到了的（下一次整点作业发）取最小的，否则取最先到来的
    /// </remarks>
    /// <param name="expiresAt">到期时间</param>
    /// <param name="sentDays">这个到期时间下已发过的提醒点</param>
    /// <param name="now">此刻</param>
    /// <returns>提醒点与它到来的时刻；没有更近的点为 <see langword="null"/></returns>
    public (int Days, DateTimeOffset At)? NextOf(DateTimeOffset expiresAt, IReadOnlyCollection<int> sentDays, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sentDays);
        // 已发过的最小提醒点：不比它更近的点都算处理过，错过的也不补
        var handled = sentDays.Count == 0 ? int.MaxValue : sentDays.Min();
        var pending = Days.Where(d => d < handled).ToList();
        // 最近的点也发过了，这个到期时间不会再提醒
        if (pending.Count == 0)
        {
            return null;
        }

        // 已经跨过的几个点只会发最小的那个；一个都没跨过，就等天数最大、最先到来的那个
        var reached = pending.Where(d => expiresAt.AddDays(-d) <= now).ToList();
        var next = reached.Count > 0 ? reached.Min() : pending.Max();
        return (next, expiresAt.AddDays(-next));
    }

    /// <summary>
    /// 读参数
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或没建参数即缺省值；不是 JSON、缺项或越界即失败
    /// </remarks>
    /// <param name="context">调用上下文（平台一侧）</param>
    /// <returns>参数</returns>
    public static async ValueTask<Result<ExpiryReminderSettings>> ReadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没装 Settings，没处读参数，用缺省值
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return Default;
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 没建这个参数，同样用缺省值
        if (!value.TryGetValue(out var json))
        {
            return Default;
        }

        // 写了却解析不出就失败，让提醒作业报错，不悄悄按缺省值发
        return Parse(json) is { } parsed
            ? parsed
            : Error.Validation(TenancyErrors.ExpiryReminderSettingsInvalid, TenancyMessages.ExpiryReminderSettingsInvalid, MessageArguments.Of(("key", ConfigKey)));
    }

    /// <summary>
    /// 解析参数值
    /// </summary>
    /// <param name="json">参数值</param>
    /// <returns>参数（提醒点从大到小）；不是 JSON、缺项或越界为 <see langword="null"/></returns>
    public static ExpiryReminderSettings? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            // 六项都要写且类型要对，缺一项整个不认
            if (root.ValueKind != JsonValueKind.Object
                || !Flag(root, "isEnabled", out var enabled)
                || !Flag(root, "email", out var email)
                || !Flag(root, "sms", out var sms)
                || !root.TryGetProperty("days", out var daysElement) || daysElement.ValueKind != JsonValueKind.Array
                || Codes(root, "tenantRoleCodes") is not { } tenantRoles
                || Codes(root, "platformRoleCodes") is not { } platformRoles)
            {
                return null;
            }

            // 提醒点是不重复的整数，天数与个数都不能越界
            var days = new List<int>();
            foreach (var item in daysElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var day) || day is < 1 or > MaxDays || days.Contains(day))
                {
                    return null;
                }

                days.Add(day);
            }

            return days.Count is >= 1 and <= MaxPoints
                ? new ExpiryReminderSettings(enabled, [.. days.OrderDescending()], tenantRoles, platformRoles, email, sms)
                : null;
        }
        catch (JsonException)
        {
            // 不是 JSON，同样当作无效的参数值
            return null;
        }
    }

    /// <summary>
    /// 读一个布尔属性
    /// </summary>
    /// <param name="root">参数的根对象</param>
    /// <param name="name">属性名</param>
    /// <param name="value">读到的值，读不出为假</param>
    /// <returns>有这个属性且是布尔值为真</returns>
    private static bool Flag(JsonElement root, string name, out bool value)
    {
        value = false;
        if (!root.TryGetProperty(name, out var element) || element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = element.GetBoolean();
        return true;
    }

    /// <summary>
    /// 读一个角色编码数组
    /// </summary>
    /// <param name="root">参数的根对象</param>
    /// <param name="name">属性名</param>
    /// <returns>去空白、去重后的编码；缺项、不是数组、有空白项或超过个数上限为 <see langword="null"/></returns>
    private static List<string>? Codes(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var codes = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } code || string.IsNullOrWhiteSpace(code))
            {
                return null;
            }

            codes.Add(code.Trim());
        }

        return codes.Count <= MaxRoleCodes ? [.. codes.Distinct(StringComparer.Ordinal)] : null;
    }
}
