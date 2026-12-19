// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Seeds;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// <see cref="ITenantInitializer"/> 的实现，为新租户建内建角色
/// </summary>
/// <remarks>
/// 为新租户建内建角色 <c>admin</c>（租户侧、<c>*</c>、数据范围全部），并把管理员指派进去
/// 角色与授予都走租户侧（授予主体 <c>role:&lt;角色 ID&gt;</c>、租户列为该租户），与平台的内建管理员角色同构。幂等：已有即复用
/// 管理员的指派长期有效：原来带着有效期的改成长期，所有者不会到点丢掉管理权限
/// 转移所有权时新所有者同样指派进 <c>admin</c>（新加的与改成长期的记一条指派日志），原所有者的角色不动；两人的指派缓存随即失效（判定与下次续签立即看到）
/// 成员被移出租户时解除他在这个租户的全部角色，每条记一条解除日志
/// </remarks>
/// <param name="roles">角色仓储</param>
/// <param name="members">指派仓储</param>
/// <param name="service">角色域服务</param>
/// <param name="grants">角色授予</param>
/// <param name="ids">标识生成器</param>
/// <param name="assignments">指派缓存</param>
/// <param name="clock">时钟，判定指派此刻有没有效</param>
public sealed class TenantRoleInitializer(
    IRepository<SysRole, Guid> roles,
    IRepository<SysUserRole, Guid> members,
    RoleService service,
    RoleGrants grants,
    IIdGenerator<Guid> ids,
    RoleAssignments assignments,
    TimeProvider clock) : ITenantInitializer
{
    /// <inheritdoc />
    public async Task<Result> InitializeAsync(string tenantId, Guid adminUserId, InvocationContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentNullException.ThrowIfNull(context);
        var ensured = await EnsureAdminAsync(tenantId, adminUserId, context).ConfigureAwait(false);
        if (ensured.IsFailure)
        {
            return ensured.Error!;
        }

        // 指派缓存随即失效，下次判定就看得到新角色
        await assignments.InvalidateAsync(tenantId, adminUserId, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result> TransferOwnerAsync(string tenantId, Guid previousOwnerId, Guid ownerId, InvocationContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentNullException.ThrowIfNull(context);
        var ensured = await EnsureAdminAsync(tenantId, ownerId, context).ConfigureAwait(false);
        if (!ensured.TryGetValue(out var outcome))
        {
            return ensured.Error!;
        }

        // 本来就是长期管理员的没有变更，不记日志
        if (outcome.Assigned)
        {
            context.AddAuditLog(new PermissionChangeLogEntry(PermissionChangeType.RoleAssign) { RoleId = outcome.Role.Id, RoleName = outcome.Role.Name, TargetUserId = ownerId, TargetTenantId = tenantId });
        }

        // 两人的指派缓存都失效，判定与下次续签立即看到
        await assignments.InvalidateAsync(tenantId, ownerId, context.CancellationToken).ConfigureAwait(false);
        await assignments.InvalidateAsync(tenantId, previousOwnerId, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result> RemoveMemberAsync(string tenantId, Guid userId, InvocationContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentNullException.ThrowIfNull(context);
        var rows = await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.UserId == userId && m.OwnerTenantId == tenantId)), context.CancellationToken).ConfigureAwait(false);
        // 在这个租户里没有角色，不用解除
        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await members.RemoveRangeAsync(rows, context.CancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        // 每解除一个角色记一条日志，带上角色名；角色已删的没有名字
        var held = (await service.FindManyAsync(rows.Select(static m => m.RoleId).Distinct().ToList(), tenantId, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static r => r.Id);
        foreach (var row in rows)
        {
            context.AddAuditLog(new PermissionChangeLogEntry(PermissionChangeType.RoleUnassign) { RoleId = row.RoleId, RoleName = held.GetValueOrDefault(row.RoleId)?.Name, TargetUserId = userId, TargetTenantId = tenantId });
        }

        await assignments.InvalidateAsync(tenantId, userId, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 备好租户的 <c>admin</c> 角色并把用户指派进去
    /// </summary>
    /// <param name="tenantId">租户</param>
    /// <param name="adminUserId">要成为管理员的用户</param>
    /// <param name="context">调用上下文</param>
    /// <returns>角色，以及这次是否新加了指派或把它改成了长期</returns>
    private async Task<Result<(SysRole Role, bool Assigned)>> EnsureAdminAsync(string tenantId, Guid adminUserId, InvocationContext context)
    {
        SysRole admin;
        // 第一步，角色：有就复用，没有就建
        if ((await service.FindByCodeAsync(tenantId, PlatformRoleSeeder.AdminRoleCode, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var found))
        {
            admin = found;
        }
        else
        {
            admin = new SysRole { Id = ids.NewId(), OwnerTenantId = tenantId, Code = PlatformRoleSeeder.AdminRoleCode, Name = "Administrator", Description = "Built-in tenant administrator with every tenant-side permission.", IsBuiltIn = true, DataScope = DataScope.All };
            var added = await roles.AddAsync(admin, context.CancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
            {
                return added.Error!;
            }
        }

        // 第二步，授予：缺 * 才补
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
                    return outcome.Outcome.Error!;
                }
            }
        }

        // 第三步，指派：一人在一个角色里只有一行
        var roleId = admin.Id;
        var assigned = await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.UserId == adminUserId && m.RoleId == roleId)).Page(0, 1), context.CancellationToken).ConfigureAwait(false);
        if (assigned.Count > 0)
        {
            var member = assigned[0];
            // 已经生效且不会到期的不用动
            if (member.ExpiresAt is null && member.IsEffectiveAt(clock.GetUtcNow()))
            {
                return (admin, false);
            }

            // 到期了、还没生效或会到期的，改成从现在起长期有效
            member.EffectiveAt = null;
            member.ExpiresAt = null;
            var extended = await members.UpdateAsync(member, context.CancellationToken).ConfigureAwait(false);
            return extended.IsFailure ? extended.Error! : (admin, true);
        }

        var joined = await members.AddAsync(new SysUserRole { Id = ids.NewId(), OwnerTenantId = tenantId, UserId = adminUserId, RoleId = roleId }, context.CancellationToken).ConfigureAwait(false);
        return joined.IsFailure ? joined.Error! : (admin, true);
    }
}
