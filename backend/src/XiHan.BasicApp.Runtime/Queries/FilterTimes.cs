// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;

namespace XiHan.BasicApp.Runtime.Queries;

/// <summary>
/// 列表筛选值里的时刻
/// </summary>
public static class FilterTimes
{
    /// <summary>
    /// 把筛选值解析成时刻
    /// </summary>
    /// <param name="value">ISO 8601 的时刻，没带时区按 UTC</param>
    /// <returns>时刻；认不出为 <see langword="null"/>，由调用方报筛选不支持</returns>
    public static DateTimeOffset? Of(string? value)
        => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;
}
