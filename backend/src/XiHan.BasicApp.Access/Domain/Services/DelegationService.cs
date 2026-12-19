// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 新建委托的内容
/// </summary>
/// <param name="DelegatorId">委托人</param>
/// <param name="DelegateeId">被委托人</param>
/// <param name="Permission">委托的权限码（与 <paramref name="RoleId"/> 二选一）</param>
/// <param name="RoleId">委托的角色</param>
/// <param name="EffectiveAt">生效时间；为空即立即生效</param>
/// <param name="ExpiresAt">到期时间</param>
/// <param name="Reason">委托原因</param>
public sealed record DelegationDefinition(Guid DelegatorId, Guid DelegateeId, string? Permission, Guid? RoleId, DateTimeOffset? EffectiveAt, DateTimeOffset ExpiresAt, string? Reason);

/// <summary>
/// 委托的写入规则
/// </summary>
/// <remarks>
/// 见方案 5.9
/// 新建时委托人此刻须持有所委托的权限或角色；未到生效时间的到点自动生效（状态按时间推出）；
/// 重复只看同一委托人、被委托人与目标上未撤销、未到期的那条，撤销或到期后可以重建。委托的角色须启用且不是内置角色
/// 被委托人是外部账号时，委托的权限码须对外开放，委托角色即它与上级授予的码都要对外开放；子账号以主账号为上限是随时变的，只在判定时收窄
/// </remarks>
/// <param name="delegations">委托仓储</param>
/// <param name="users">用户仓储</param>
/// <param name="sideUsers">这一侧的用户（含外部成员）</param>
/// <param name="roles">角色查找</param>
/// <param name="catalog">权限目录</param>
/// <param name="evaluator">授予全貌（委托人是否持有）</param>
/// <param name="cache">被委托人的委托缓存（写入后失效）</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源</param>
public sealed class DelegationService(
    IRepository<SysPermissionDelegation, Guid> delegations,
    IRepository<SysUser, Guid> users,
    SideUsers sideUsers,
    RoleService roles,
    PermissionCatalog catalog,
    GrantEvaluator evaluator,
    Delegations cache,
    IIdGenerator<Guid> ids,
    TimeProvider clock)
{
    /// <summary>
    /// 原因的长度上限
    /// </summary>
    public const int MaxReasonLength = 512;

    /// <summary>
    /// 提示里至多列出的不对外开放的权限码
    /// </summary>
    private const int MaxListedCodes = 10;

    /// <summary>
    /// 当前时间（状态按它推出）
    /// </summary>
    public DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>
    /// 按 ID 取这一侧的委托
    /// </summary>
    /// <param name="id">委托 ID</param>
    /// <param name="owner">所属侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>委托；不存在或属于别的侧为空</returns>
    public async Task<Maybe<SysPermissionDelegation>> FindAsync(Guid id, string owner, CancellationToken cancellationToken)
    {
        var found = await delegations.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var delegation) && string.Equals(delegation.OwnerTenantId, owner, StringComparison.Ordinal) ? Maybe.Some(delegation) : Maybe.None<SysPermissionDelegation>();
    }

    /// <summary>
    /// 新建一条委托
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="definition">委托的内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新建的委托；有一项校验不过即失败</returns>
    public async Task<Result<SysPermissionDelegation>> CreateAsync(string owner, DelegationDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        // 委托的是一个权限码或一个角色，恰好给一样
        var permission = string.IsNullOrWhiteSpace(definition.Permission) ? null : definition.Permission.Trim();
        if ((permission is null) == (definition.RoleId is null))
        {
            return Error.Validation(AccessErrors.DelegationTargetInvalid, AccessMessages.DelegationTargetInvalid);
        }

        // 到期时间要晚于现在；给了生效时间的，还要晚于生效时间
        var now = clock.GetUtcNow();
        if (definition.ExpiresAt <= now || (definition.EffectiveAt is { } from && from >= definition.ExpiresAt))
        {
            return Error.Validation(AccessErrors.DelegationWindowInvalid, AccessMessages.DelegationWindowInvalid, MessageArguments.Of(("effectiveAt", definition.EffectiveAt), ("expiresAt", definition.ExpiresAt)));
        }

        if (definition.DelegatorId == definition.DelegateeId)
        {
            return Error.Validation(AccessErrors.DelegationSelf, AccessMessages.DelegationSelf);
        }

        // 原因只作说明，超长就截断，不为它拒绝
        var reason = string.IsNullOrWhiteSpace(definition.Reason) ? null : definition.Reason.Trim();
        if (reason is { Length: > MaxReasonLength })
        {
            reason = reason[..MaxReasonLength];
        }

        // 委托人与被委托人都要在这一侧
        if (!(await sideUsers.FindAsync(definition.DelegatorId, owner, cancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.NotFound(AccessErrors.MemberNotFound, AccessMessages.MemberNotFound, MessageArguments.Of(("id", definition.DelegatorId)));
        }

        if (!(await sideUsers.FindAsync(definition.DelegateeId, owner, cancellationToken).ConfigureAwait(false)).TryGetValue(out var delegatee))
        {
            return Error.NotFound(AccessErrors.MemberNotFound, AccessMessages.MemberNotFound, MessageArguments.Of(("id", definition.DelegateeId)));
        }

        // 外部账号只能持有对外开放的权限码：写入时就拒绝，判定时的收窄只作兜底
        var external = delegatee.ExternalPartyId is not null;
        string target;
        if (permission is not null)
        {
            // 委托权限码：目录里要有，且作用侧与这一侧相符
            var descriptor = catalog.Find(permission);
            if (descriptor is null)
            {
                return Error.Validation(AccessErrors.PermissionUnknown, AccessMessages.PermissionUnknown, MessageArguments.Of(("code", permission)));
            }

            if (!PermissionCatalog.AllowsSide(descriptor, RoleService.IsPlatform(owner)))
            {
                return Error.Validation(AccessErrors.PermissionScopeMismatch, AccessMessages.PermissionScopeMismatch, MessageArguments.Of(("code", permission), ("side", RoleService.IsPlatform(owner) ? "platform" : "tenant")));
            }

            if (external && !descriptor.External)
            {
                return NotExternal([permission]);
            }

            target = permission;
        }
        else
        {
            // 委托角色：要在这一侧、启用着，内置角色不能委托
            if (!(await roles.FindAsync(definition.RoleId!.Value, owner, cancellationToken).ConfigureAwait(false)).TryGetValue(out var role))
            {
                return Error.NotFound(AccessErrors.RoleNotFound, AccessMessages.RoleNotFound, MessageArguments.Of(("id", definition.RoleId.Value)));
            }

            if (role.IsBuiltIn || role.Status != RoleStatus.Active)
            {
                return Error.Validation(AccessErrors.DelegationRoleInvalid, AccessMessages.DelegationRoleInvalid, MessageArguments.Of(("name", role.Name)));
            }

            if (external)
            {
                // 角色不能只委托一部分：它与上级授予的码有一个不对外开放，就整个拒绝
                var granted = await evaluator.RoleGrantsAsync(owner, role.Id, cancellationToken).ConfigureAwait(false);
                if (!granted.TryGetValue(out var codes))
                {
                    return granted.Error!;
                }

                var closed = codes.Where(c => catalog.Find(c) is not { External: true }).Order(StringComparer.Ordinal).ToList();
                if (closed.Count > 0)
                {
                    return NotExternal(closed);
                }
            }

            target = role.Name;
        }

        // 委托人自己此刻要持有才给得出去；别人委托给他的不算，不能再转手
        var holds = await evaluator.HoldsAsync(owner, definition.DelegatorId, permission, definition.RoleId, cancellationToken).ConfigureAwait(false);
        if (!holds.TryGetValue(out var held))
        {
            return holds.Error!;
        }

        if (!held)
        {
            return Error.Validation(AccessErrors.DelegatorNotHolding, AccessMessages.DelegatorNotHolding, MessageArguments.Of(("target", target)));
        }

        // 同一委托人、被委托人与目标，没撤销也没到期的只能有一条
        var delegatorId = definition.DelegatorId;
        var delegateeId = definition.DelegateeId;
        var open = await delegations.ListAsync(
            EntityQuery.All<SysPermissionDelegation>().Where(new Specification<SysPermissionDelegation>(d => d.OwnerTenantId == owner && d.DelegatorId == delegatorId && d.DelegateeId == delegateeId && !d.RevokedAt.HasValue && d.ExpiresAt > now)),
            cancellationToken).ConfigureAwait(false);
        if (open.Any(d => string.Equals(d.Permission, permission, StringComparison.Ordinal) && d.RoleId == definition.RoleId))
        {
            return Error.Conflict(AccessErrors.DelegationTaken, AccessMessages.DelegationTaken);
        }

        var delegation = new SysPermissionDelegation
        {
            Id = ids.NewId(),
            OwnerTenantId = owner,
            DelegatorId = delegatorId,
            DelegateeId = delegateeId,
            Permission = permission,
            RoleId = definition.RoleId,
            EffectiveAt = definition.EffectiveAt,
            ExpiresAt = definition.ExpiresAt,
            Reason = reason,
        };
        var added = await delegations.AddAsync(delegation, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 委托按被委托人缓存，失效他的缓存即立即生效
        await cache.InvalidateAsync(owner, delegateeId, cancellationToken).ConfigureAwait(false);
        return delegation;
    }

    /// <summary>
    /// 撤销一条未撤销、未到期的委托（保留记录）
    /// </summary>
    /// <param name="delegation">要撤销的委托</param>
    /// <param name="revokedBy">撤销人；认不出是哪个用户为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已撤销、已到期或写入失败即失败</returns>
    public async Task<Result> RevokeAsync(SysPermissionDelegation delegation, Guid? revokedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(delegation);
        var now = clock.GetUtcNow();
        // 已撤销或已到期的没有可撤的；还没到生效时间的可以撤
        if (delegation.StatusAt(now) is DelegationStatus.Revoked or DelegationStatus.Expired)
        {
            return Error.Conflict(AccessErrors.DelegationClosed, AccessMessages.DelegationClosed, MessageArguments.Of(("id", delegation.Id)));
        }

        // 状态由撤销时间与有效期推出，只记撤销时间与撤销人，行留着备查
        delegation.RevokedAt = now;
        delegation.RevokedBy = revokedBy;
        var updated = await delegations.UpdateAsync(delegation, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        await cache.InvalidateAsync(delegation.OwnerTenantId, delegation.DelegateeId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 删除一条委托记录（生效中的随之失效）
    /// </summary>
    /// <param name="delegation">要删除的委托</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入失败即失败</returns>
    public async Task<Result> DeleteAsync(SysPermissionDelegation delegation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(delegation);
        var removed = await delegations.RemoveAsync(delegation, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            return removed;
        }

        await cache.InvalidateAsync(delegation.OwnerTenantId, delegation.DelegateeId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 删除角色时连同删掉委托这个角色的记录
    /// </summary>
    /// <param name="role">要删除的角色</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一行删除失败就返回那个失败</returns>
    public async Task<Result> RemoveForRoleAsync(SysRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        var roleId = role.Id;
        // 已撤销、已到期的记录也一起删
        var rows = await delegations.ListAsync(EntityQuery.All<SysPermissionDelegation>().Where(new Specification<SysPermissionDelegation>(d => d.RoleId == roleId)), cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await delegations.RemoveRangeAsync(rows, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        // 受影响的是各条委托的被委托人，逐个失效他们的缓存
        foreach (var delegateeId in rows.Select(static d => d.DelegateeId).Distinct())
        {
            await cache.InvalidateAsync(role.OwnerTenantId, delegateeId, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 委托给外部账号的权限码不对外开放
    /// </summary>
    /// <remarks>
    /// 提示带个数，列出前 <see cref="MaxListedCodes"/> 个，余下的以省略号代替
    /// </remarks>
    /// <param name="codes">不对外开放的权限码</param>
    /// <returns>校验失败的错误</returns>
    private static Error NotExternal(List<string> codes)
    {
        var listed = string.Join(", ", codes.Take(MaxListedCodes)) + (codes.Count > MaxListedCodes ? ", …" : string.Empty);
        return Error.Validation(AccessErrors.DelegationNotExternal, AccessMessages.DelegationNotExternal, MessageArguments.Of(("count", codes.Count), ("codes", listed)));
    }

    /// <summary>
    /// 委托涉及的用户与角色的显示名：用户为「显示名 (@登录名)」，角色为名称
    /// </summary>
    /// <param name="rows">委托</param>
    /// <param name="owner">所属侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按 ID 索引的用户显示名与角色名；查不到的不在结果里</returns>
    public async Task<(IReadOnlyDictionary<Guid, string> Users, IReadOnlyDictionary<Guid, string> Roles)> NamesAsync(IReadOnlyList<SysPermissionDelegation> rows, string owner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        // 先收齐去重的 ID，用户与角色各查一次，不逐行查库
        var userIds = rows.SelectMany(static d => new[] { d.DelegatorId, d.DelegateeId }).Distinct().ToList();
        var roleIds = rows.Where(static d => d.RoleId.HasValue).Select(static d => d.RoleId!.Value).Distinct().ToList();
        var userNames = userIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await users.FindManyAsync(userIds, cancellationToken).ConfigureAwait(false)).ToDictionary(static u => u.Id, static u => $"{u.DisplayName} (@{u.UserName})");
        var roleNames = (await roles.FindManyAsync(roleIds, owner, cancellationToken).ConfigureAwait(false)).ToDictionary(static r => r.Id, static r => r.Name);
        return (userNames, roleNames);
    }
}
