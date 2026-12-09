// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.MultiTenancy;

/// <summary>
/// 租户目录（Tenancy 实现）
/// </summary>
/// <remarks>
/// 平台一侧按全部、套餐或指定的租户选出目标（通知群发）；租户一侧取本租户的管理员：所有者与内建管理员角色此刻有效的成员，与到期提醒同一口径
/// </remarks>
public interface ITenantDirectory
{
    /// <summary>
    /// 选出租户
    /// </summary>
    /// <remarks>
    /// 全部与按套餐只选生效的租户；指定的租户照选（停用、到期的由调用方在进入时得到失败）
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="selection">怎么选</param>
    /// <param name="ids">套餐 ID 或租户主键；全部时不看</param>
    /// <returns>选中的租户（按租户 ID 排序）与认不出的 ID</returns>
    Task<TenantSelectionResult> SelectAsync(InvocationContext context, TenantSelection selection, IReadOnlyCollection<Guid> ids);

    /// <summary>
    /// 本租户的管理员
    /// </summary>
    /// <param name="context">该租户里的调用</param>
    /// <returns>用户 ID，所有者在前；平台一侧的调用为空</returns>
    Task<IReadOnlyList<Guid>> AdminsAsync(InvocationContext context);
}

/// <summary>
/// 怎么选租户
/// </summary>
public enum TenantSelection
{
    /// <summary>
    /// 全部生效的租户
    /// </summary>
    All = 0,

    /// <summary>
    /// 这些套餐下生效的租户
    /// </summary>
    Editions = 1,

    /// <summary>
    /// 指定的租户
    /// </summary>
    Tenants = 2,
}

/// <summary>
/// 目录里的一个租户
/// </summary>
/// <param name="Id">租户主键</param>
/// <param name="TenantId">租户 ID</param>
/// <param name="Name">名称</param>
/// <param name="EditionId">套餐</param>
public sealed record TenantEntry(Guid Id, string TenantId, string Name, Guid? EditionId);

/// <summary>
/// 选租户的结果
/// </summary>
/// <param name="Tenants">选中的租户</param>
/// <param name="Unknown">认不出的套餐 ID 或租户主键</param>
public sealed record TenantSelectionResult(IReadOnlyList<TenantEntry> Tenants, IReadOnlyList<Guid> Unknown);
