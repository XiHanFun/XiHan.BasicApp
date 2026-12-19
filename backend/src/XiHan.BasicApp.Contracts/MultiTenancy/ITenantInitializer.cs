// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.MultiTenancy;

/// <summary>
/// 租户开通管理员时的扩展点
/// </summary>
/// <remarks>
/// 上层包（Access）为新租户准备内建角色并把管理员指派进去
/// Tenancy 不能引用 Access，所以经此契约倒置依赖；没有任何实现时开通管理员失败（否则管理员会没有权限）
/// </remarks>
public interface ITenantInitializer
{
    /// <summary>
    /// 在 <paramref name="tenantId"/> 里为 <paramref name="adminUserId"/> 准备管理员身份
    /// </summary>
    /// <remarks>
    /// 重复调用必须幂等
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="adminUserId">要成为管理员的用户</param>
    /// <param name="context">调用上下文</param>
    /// <returns>结果；失败即这次开通管理员失败</returns>
    Task<Result> InitializeAsync(string tenantId, Guid adminUserId, InvocationContext context);

    /// <summary>
    /// 所有权从 <paramref name="previousOwnerId"/> 转给 <paramref name="ownerId"/> 之后的处理
    /// </summary>
    /// <remarks>
    /// 新所有者拿到管理员身份（同 <see cref="InitializeAsync"/>，幂等），原所有者保留已有的角色（降为管理员）；两人的授权缓存随即失效
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="previousOwnerId">原所有者</param>
    /// <param name="ownerId">新所有者</param>
    /// <param name="context">调用上下文</param>
    /// <returns>结果；失败即这次转移失败</returns>
    Task<Result> TransferOwnerAsync(string tenantId, Guid previousOwnerId, Guid ownerId, InvocationContext context);

    /// <summary>
    /// 成员被移出 <paramref name="tenantId"/> 之后的处理
    /// </summary>
    /// <remarks>
    /// 解除他在这个租户的角色，授权缓存随即失效：再被加回来也不带旧角色
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="userId">被移出的用户</param>
    /// <param name="context">调用上下文</param>
    /// <returns>结果；失败即这次移出失败</returns>
    Task<Result> RemoveMemberAsync(string tenantId, Guid userId, InvocationContext context);
}
