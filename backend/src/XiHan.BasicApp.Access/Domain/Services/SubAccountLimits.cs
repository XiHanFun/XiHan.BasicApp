// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Kernel.Security;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 只归主账号的权限码
/// </summary>
/// <remarks>
/// 管理子账号的权限码只有外部主体的主账号用得上：子账号与主账号挂了同一个角色、员工持有 <c>*</c>，都当作没有
/// 权限过滤器与有效权限同判，所以接口、按钮与菜单是同一个结论
/// </remarks>
public static class SubAccountLimits
{
    private static readonly FrozenSet<string> _codes = new[]
    {
        AccessPermissions.SubAccountsRead,
        AccessPermissions.SubAccountsCreate,
        AccessPermissions.SubAccountsUpdate,
        AccessPermissions.SubAccountsResetCredentials,
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// 权限码是不是只归主账号
    /// </summary>
    /// <param name="permission">权限码</param>
    /// <returns>是管理子账号的权限码为真</returns>
    public static bool Covers(string permission) => _codes.Contains(permission);

    /// <summary>
    /// 当前主体是不是这个外部主体的主账号
    /// </summary>
    /// <param name="security">安全上下文</param>
    /// <param name="party">外部主体</param>
    /// <returns>是主账号为真；外部主体没设主账号为假</returns>
    public static bool IsMaster(SecurityContext security, ExternalPartyInfo party)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(party);
        return party.MasterUserId is { } master && string.Equals(master.ToString("D"), security.Principal.Id, StringComparison.OrdinalIgnoreCase);
    }
}
