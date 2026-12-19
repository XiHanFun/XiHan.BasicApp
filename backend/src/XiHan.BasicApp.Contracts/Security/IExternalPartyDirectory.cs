// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// 按主键查外部主体
/// </summary>
/// <remarks>
/// Identity 实现，不经调用的事务读主库；Access 收窄外部账号的权限、各包按类别做事时用
/// </remarks>
public interface IExternalPartyDirectory
{
    /// <summary>
    /// 查一个外部主体
    /// </summary>
    /// <param name="partyId">外部主体主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不存在（或已删除）为 <see langword="null"/></returns>
    ValueTask<ExternalPartyInfo?> FindAsync(Guid partyId, CancellationToken cancellationToken);
}

/// <summary>
/// 外部主体的要点
/// </summary>
/// <param name="Id">主键</param>
/// <param name="OwnerTenantId">所属侧</param>
/// <param name="Category">类别编码</param>
/// <param name="IsActive">是否启用</param>
/// <param name="MasterUserId">主账号</param>
/// <param name="MasterActive">主账号是否正常（没有主账号时为真）</param>
public sealed record ExternalPartyInfo(Guid Id, string OwnerTenantId, string Category, bool IsActive, Guid? MasterUserId, bool MasterActive);
