// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Runtime.Queries;

/// <summary>
/// 列表筛选值里的枚举，可以逗号隔开给多个
/// </summary>
/// <remarks>
/// 状态、类型这类筛选用它：<c>eq</c> 给一个，<c>in</c> 给多个，查询都写成 <c>Contains</c>
/// </remarks>
public static class FilterEnums
{
    /// <summary>
    /// 把筛选值解析成枚举列表
    /// </summary>
    /// <typeparam name="TEnum">枚举类型</typeparam>
    /// <param name="value">筛选值：一个或逗号隔开的多个名称，不分大小写</param>
    /// <returns>枚举值；没有值或有一项不认识时为 <see langword="null"/>，由调用方报筛选不支持</returns>
    public static List<TEnum>? Of<TEnum>(string value)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(value);
        var parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var parsed = new List<TEnum>(parts.Length);
        foreach (var part in parts)
        {
            // 只认名称：有一项不认识、没定义或写成数字，整条筛选都不算数，不悄悄漏掉那一项
            if (!Enum.TryParse<TEnum>(part, ignoreCase: true, out var item) || !Enum.IsDefined(item) || int.TryParse(part, out _))
            {
                return null;
            }

            parsed.Add(item);
        }

        return parsed.Count == 0 ? null : parsed;
    }
}
