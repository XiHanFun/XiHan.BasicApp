// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 给 Identity 判断用户的角色是否要求开启双因素
/// </summary>
/// <remarks>
/// 角色上勾了 <see cref="SysRole.RequireTwoFactor"/> 且启用着即算要求；角色 ID 是 <see cref="UserRoleResolver"/> 给出的那一侧的
/// </remarks>
/// <param name="roles">角色仓储</param>
public sealed class RoleTwoFactorRequirement(IRepository<SysRole, Guid> roles) : ITwoFactorRequirement
{
    /// <inheritdoc />
    public async ValueTask<bool> RequiresAsync(IReadOnlyList<string> roleIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        // 认不出的角色 ID 略过；一个角色都没有就没有要求
        var ids = roleIds.Select(static id => Guid.TryParse(id, out var parsed) ? parsed : Guid.Empty).Where(static id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return false;
        }

        var found = await roles.FindManyAsync(ids, cancellationToken).ConfigureAwait(false);
        // 有一个启用的角色勾了就算要求；停用的角色不算
        return found.Any(static r => r.RequireTwoFactor && r.Status == RoleStatus.Active);
    }
}
