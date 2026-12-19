// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Settings;

/// <summary>
/// 业务时钟
/// </summary>
/// <remarks>
/// 按业务时区（系统参数 <c>settings.business-time-zone</c>，平台设、租户可覆盖）切业务日：日报、按日限额与按日统计以它为准，不按 UTC，也不按看的人所在的时区
/// 由 Settings 实现；没装 Settings 时调用方按 UTC 切日
/// </remarks>
public interface IBusinessClock
{
    /// <summary>
    /// 某一时刻所在的业务日
    /// </summary>
    /// <param name="instant">时刻</param>
    /// <param name="context">调用上下文（按它的租户取业务时区）</param>
    /// <returns>业务日；读参数失败为失败</returns>
    ValueTask<Result<BusinessDay>> DayOfAsync(DateTimeOffset instant, InvocationContext context);
}

/// <summary>
/// 一个业务日
/// </summary>
/// <param name="Date">日期（业务时区的当地日期）</param>
/// <param name="Start">起始时刻（含）</param>
/// <param name="End">结束时刻（不含，即下一天的起始）</param>
/// <param name="TimeZone">业务时区</param>
public sealed record BusinessDay(DateOnly Date, DateTimeOffset Start, DateTimeOffset End, string TimeZone)
{
    /// <summary>
    /// 时刻在某个时区里所在的那一天
    /// </summary>
    /// <remarks>
    /// 一天从当地零点起；零点落在夏令时跳过的区间里时从跳过之后的第一刻起
    /// </remarks>
    /// <param name="instant">时刻</param>
    /// <param name="zone">时区</param>
    /// <returns>业务日</returns>
    public static BusinessDay Of(DateTimeOffset instant, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);
        return new BusinessDay(date, StartOf(date, zone), StartOf(date.AddDays(1), zone), zone.Id);
    }

    /// <summary>
    /// 某一天在时区里的起始时刻
    /// </summary>
    /// <param name="date">当地日期</param>
    /// <param name="zone">时区</param>
    /// <returns>起始时刻，带那一刻当地的偏移</returns>
    private static DateTimeOffset StartOf(DateOnly date, TimeZoneInfo zone)
    {
        var midnight = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // 夏令时可能正好跳过零点，逐分钟往后找到当地真实存在的第一刻
        while (zone.IsInvalidTime(midnight))
        {
            midnight = midnight.AddMinutes(1);
        }

        return new DateTimeOffset(midnight, zone.GetUtcOffset(midnight));
    }
}
