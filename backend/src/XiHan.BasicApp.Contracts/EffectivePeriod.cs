// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts;

/// <summary>
/// 生效区间的判断
/// </summary>
/// <remarks>
/// 起点含、终点不含，两头都可以不设。只用在内存里的对象上，查询条件照旧写成列的比较
/// </remarks>
public static class EffectivePeriod
{
    /// <summary>
    /// 某一刻是否在生效区间里
    /// </summary>
    /// <param name="effectiveAt">生效时间，为空表示一直有效到失效为止</param>
    /// <param name="expiresAt">失效时间，为空表示不失效</param>
    /// <param name="now">要判断的时刻</param>
    /// <returns>在区间里为真</returns>
    public static bool Covers(DateTimeOffset? effectiveAt, DateTimeOffset? expiresAt, DateTimeOffset now)
        => (effectiveAt is null || effectiveAt <= now) && (expiresAt is null || expiresAt > now);
}
