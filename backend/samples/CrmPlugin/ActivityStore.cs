// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;

namespace CrmPlugin;

/// <summary>
/// 按租户分开的动态（进程内）
/// </summary>
/// <remarks>
/// 宿主的事件至少投递一次：按消息 ID 记，重投的同一条只记一次
/// </remarks>
internal sealed class ActivityStore
{
    /// <summary>
    /// 租户 → 动态 ID → 动态
    /// </summary>
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, Activity>> _byTenant = new(StringComparer.Ordinal);

    /// <summary>
    /// 一个租户的全部动态，新的在前
    /// </summary>
    /// <param name="tenant">租户</param>
    public IReadOnlyList<Activity> List(string tenant)
        => _byTenant.TryGetValue(tenant, out var activities) ? [.. activities.Values.OrderByDescending(static a => a.At)] : [];

    /// <summary>
    /// 记一条动态，同一 ID 已记过即不变
    /// </summary>
    /// <param name="tenant">租户</param>
    /// <param name="activity">动态</param>
    public void Add(string tenant, Activity activity)
        => _byTenant.GetOrAdd(tenant, static _ => new ConcurrentDictionary<string, Activity>(StringComparer.Ordinal)).TryAdd(activity.Id, activity);
}
