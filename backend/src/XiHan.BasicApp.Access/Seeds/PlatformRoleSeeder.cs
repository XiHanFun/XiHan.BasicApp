// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Access.Seeds;

/// <summary>
/// 平台角色种子
/// </summary>
/// <remarks>
/// 号段 100 + 模块偏移 10，在平台身份种子之后
/// 内建平台角色 <c>admin</c>（平台授予 <c>*</c>）并把 <c>superadmin</c> 指派进去，指派过但已失效的改成长期有效。已有的角色不改名；缺了 <c>*</c> 时补授予，其余授予不动
/// </remarks>
/// <param name="roles">角色仓储</param>
/// <param name="members">指派仓储</param>
/// <param name="service">角色域服务</param>
/// <param name="grants">角色授予</param>
/// <param name="accounts">账号域服务（找超级管理员）</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源</param>
public sealed class PlatformRoleSeeder(
    IRepository<SysRole, Guid> roles,
    IRepository<SysUserRole, Guid> members,
    RoleService service,
    RoleGrants grants,
    UserAccountService accounts,
    IIdGenerator<Guid> ids,
    TimeProvider clock) : ISeeder
{
    /// <summary>
    /// 内建平台管理员角色码
    /// </summary>
    public const string AdminRoleCode = "admin";

    /// <inheritdoc />
    public string Name => "access.platform";

    /// <inheritdoc />
    public int Order => SeedOrders.PlatformIdentity + SeedOrders.ModuleOffset;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        SysRole admin;
        // 角色已有就沿用，名字等不动；没有才新建
        if ((await service.FindByCodeAsync(TenantIds.Platform, AdminRoleCode, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var found))
        {
            admin = found;
        }
        else
        {
            admin = new SysRole { Id = ids.NewId(), OwnerTenantId = TenantIds.Platform, Code = AdminRoleCode, Name = "管理员", Description = "平台内置管理员，拥有全部权限。", Order = 0, IsBuiltIn = true, Status = RoleStatus.Active, DataScope = DataScope.All, RequireTwoFactor = false };
            var added = await roles.AddAsync(admin, context.CancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
            {
                return added;
            }
        }

        // 管理员靠通配授予拥有全部权限，被撤掉了就补回来，其余授予不动
        var listed = await grants.ListAsync(admin, context.CancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var current))
        {
            return listed.Error!;
        }

        if (!current.Contains(PermissionGrant.All, StringComparer.Ordinal))
        {
            foreach (var outcome in await grants.GrantAsync(admin, [PermissionGrant.All], context.CancellationToken).ConfigureAwait(false))
            {
                if (outcome.Outcome.IsFailure)
                {
                    return outcome.Outcome;
                }
            }
        }

        // 没有超级管理员账号就没有人可指派，角色建好即可
        if (!(await accounts.FindByNameAsync(TenantIds.Platform, SeedOptions.SuperAdminUserName, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var superAdmin))
        {
            return Result.Success();
        }

        // 一人在一个角色里只有一行：没有就新加
        var userId = superAdmin.Id;
        var roleId = admin.Id;
        var assigned = await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.UserId == userId && m.RoleId == roleId)).Page(0, 1), context.CancellationToken).ConfigureAwait(false);
        if (assigned.Count == 0)
        {
            return await members.AddAsync(new SysUserRole { Id = ids.NewId(), OwnerTenantId = TenantIds.Platform, UserId = userId, RoleId = roleId }, context.CancellationToken).ConfigureAwait(false);
        }

        // 还有效的保持原样；到期了或还没生效的等于没有，改成从现在起长期有效
        var member = assigned[0];
        if (member.IsEffectiveAt(clock.GetUtcNow()))
        {
            return Result.Success();
        }

        member.EffectiveAt = null;
        member.ExpiresAt = null;
        return await members.UpdateAsync(member, context.CancellationToken).ConfigureAwait(false);
    }
}
