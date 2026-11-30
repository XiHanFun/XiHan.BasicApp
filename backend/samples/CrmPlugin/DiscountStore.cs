// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;

namespace CrmPlugin;

/// <summary>
/// 按租户分开的折扣申请（进程内）
/// </summary>
/// <remarks>
/// 与客户一样按宿主随调用交来的租户分开，进程重启即丢
/// </remarks>
internal sealed class DiscountStore
{
    /// <summary>
    /// 租户 → 申请 ID → 申请
    /// </summary>
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, Discount>> _byTenant = new(StringComparer.Ordinal);

    /// <summary>
    /// 一个租户的全部申请，按客户名称
    /// </summary>
    /// <param name="tenant">租户</param>
    public IReadOnlyList<Discount> List(string tenant)
        => _byTenant.TryGetValue(tenant, out var discounts) ? [.. discounts.Values.OrderBy(static d => d.Customer, StringComparer.Ordinal)] : [];

    /// <summary>
    /// 新建一张待审批的申请
    /// </summary>
    /// <param name="tenant">租户</param>
    /// <param name="customer">客户名称</param>
    /// <param name="percent">折扣</param>
    /// <param name="submittedBy">提交人</param>
    public Discount Create(string tenant, string customer, int percent, string submittedBy)
    {
        var discount = new Discount(Guid.NewGuid(), customer, percent, "pending", submittedBy);
        _byTenant.GetOrAdd(tenant, static _ => new ConcurrentDictionary<Guid, Discount>())[discount.Id] = discount;
        return discount;
    }

    /// <summary>
    /// 找一张申请
    /// </summary>
    /// <param name="tenant">租户</param>
    /// <param name="id">申请 ID</param>
    /// <returns>这个租户下没有它时为空</returns>
    public Discount? Find(string tenant, Guid id)
        => _byTenant.TryGetValue(tenant, out var discounts) && discounts.TryGetValue(id, out var discount) ? discount : null;

    /// <summary>
    /// 改一张申请的状态
    /// </summary>
    /// <param name="tenant">租户</param>
    /// <param name="id">申请 ID</param>
    /// <param name="status">新状态</param>
    /// <returns>改后的申请；这个租户下没有它时为空</returns>
    public Discount? SetStatus(string tenant, Guid id, string status)
    {
        if (Find(tenant, id) is not { } discount)
        {
            return null;
        }

        var changed = discount with { Status = status };
        _byTenant[tenant][id] = changed;
        return changed;
    }

    /// <summary>
    /// 去掉一张申请（发起审批失败时撤销提交）
    /// </summary>
    /// <param name="tenant">租户</param>
    /// <param name="id">申请 ID</param>
    public void Remove(string tenant, Guid id)
    {
        if (_byTenant.TryGetValue(tenant, out var discounts))
        {
            discounts.TryRemove(id, out _);
        }
    }
}
