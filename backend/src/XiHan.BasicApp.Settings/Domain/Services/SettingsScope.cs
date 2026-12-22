// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Settings.Domain.Services;

/// <summary>
/// 本包数据的两侧规则
/// </summary>
/// <remarks>
/// 读共享（平台的加当前租户自己的），写不共享（只写自己这一侧）
/// </remarks>
public static class SettingsScope
{
    /// <summary>
    /// 这行数据对这一侧是否可见：平台的谁都能读，租户的只有它自己能读
    /// </summary>
    /// <param name="row">带属主的数据行</param>
    /// <param name="owner">查看的一侧：平台或租户 ID</param>
    /// <returns>看得见为真</returns>
    public static bool IsVisible(IOwnedByTenant row, string owner)
    {
        ArgumentNullException.ThrowIfNull(row);
        return TenantIds.IsPlatform(row.OwnerTenantId) || string.Equals(row.OwnerTenantId, owner, StringComparison.Ordinal);
    }

    /// <summary>
    /// 这一侧能否改这行数据：只有属主自己
    /// </summary>
    /// <param name="row">带属主的数据行</param>
    /// <param name="owner">要改数据的一侧：平台或租户 ID</param>
    /// <returns>归这一侧为真</returns>
    public static bool IsOwnedBy(IOwnedByTenant row, string owner)
    {
        ArgumentNullException.ThrowIfNull(row);
        return string.Equals(row.OwnerTenantId, owner, StringComparison.Ordinal);
    }
}
