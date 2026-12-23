// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 当前主体的有效权限
/// </summary>
/// <remarks>
/// 本侧目录里 <see cref="GrantEvaluator"/> 判定持有的权限码（用户与角色的授予、Deny、有效期、此刻算数的角色，与权限过滤器同源），
/// 租户侧再与套餐白名单求交（<see cref="IEditionGate"/>，租户管理员的 <c>*</c> 也被收窄）。主体不是本应用用户时退回授予之并（通配展开）
/// </remarks>
/// <param name="store">框架授予存储</param>
/// <param name="catalog">权限目录</param>
/// <param name="options">安全选项（角色声明名）</param>
/// <param name="gates">套餐门控（Tenancy 实现；没有即不门控）</param>
/// <param name="evaluator">授予全貌</param>
/// <param name="parties">外部主体目录（收窄外部账号）</param>
/// <param name="clock">时钟</param>
public sealed class EffectivePermissions(IPermissionGrantStore store, PermissionCatalog catalog, SecurityOptions options, IEnumerable<IEditionGate> gates, GrantEvaluator evaluator, IExternalPartyDirectory parties, TimeProvider clock)
{
    /// <summary>
    /// 解析为权限码集合
    /// </summary>
    /// <param name="security">主体的安全上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>权限码；授予存储读不到时是它的失败</returns>
    public async Task<Result<IReadOnlySet<string>>> ResolveAsync(SecurityContext security, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(security);
        var tenant = security.Tenant?.Id;
        // 先圈出可能持有的码：这一侧目录里的，去掉模仿会话里不许用的，外部账号再收窄
        var side = catalog.ForSide(platformSide: tenant is null).Where(p => !ImpersonationLimits.Denies(security, p.Code)).ToList();
        var narrowed = await ExternalSideAsync(security, side, cancellationToken).ConfigureAwait(false);
        if (!narrowed.TryGetValue(out side))
        {
            return narrowed.Error!;
        }

        var viewed = await evaluator.ViewAsync(security, cancellationToken).ConfigureAwait(false);
        if (!viewed.TryGetValue(out var found))
        {
            return viewed.Error!;
        }

        // 本应用的用户：按授予全貌逐码判定，租户里再过套餐
        if (found.TryGetValue(out var view))
        {
            var held = side.Where(p => view.Allows(p.Code)).Select(static p => p.Code).ToHashSet(StringComparer.Ordinal);
            return Result.Success<IReadOnlySet<string>>(tenant is null ? held : await NarrowAsync(held, tenant, cancellationToken).ConfigureAwait(false));
        }

        // 匿名主体没有授予
        if (security.Principal.Id is not { } principalId)
        {
            return Result.Success<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal));
        }

        // 授予存储读不到时把失败原样返回，不当作没有授予
        var own = await store.GetGrantsAsync(GrantSubject.ForUser(principalId), tenant, cancellationToken).ConfigureAwait(false);
        if (!own.TryGetValue(out var granted))
        {
            return own.Error!;
        }

        // 不是本应用用户：取它自己与令牌里各角色的授予之并
        var grants = new HashSet<string>(granted, StringComparer.Ordinal);
        foreach (var role in security.Principal.ClaimValues(options.RoleClaim))
        {
            var roleGrants = await store.GetGrantsAsync(GrantSubject.ForRole(role), tenant, cancellationToken).ConfigureAwait(false);
            if (!roleGrants.TryGetValue(out var inherited))
            {
                return roleGrants.Error!;
            }

            grants.UnionWith(inherited);
        }

        // 持有 * 即圈出的码全部算持有
        var all = grants.Contains(PermissionGrant.All);
        var effective = side.Where(p => all || grants.Contains(p.Code)).Select(static p => p.Code).ToHashSet(StringComparer.Ordinal);
        return Result.Success<IReadOnlySet<string>>(tenant is null ? effective : await NarrowAsync(effective, tenant, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// 按账号种类收窄
    /// </summary>
    /// <remarks>
    /// 与 <see cref="AccessPermissionFilter"/> 同一规则：外部账号只留对外开放的码，主体停用即一个不留，子账号再以主账号此刻自己持有的为上限
    /// 管理子账号的码（<see cref="SubAccountLimits"/>）只留给主账号，员工也没有
    /// </remarks>
    /// <param name="security">主体的安全上下文</param>
    /// <param name="side">这一侧目录里的权限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>收窄后的权限；查主账号的授予失败时是那个失败</returns>
    private async Task<Result<List<PermissionDescriptor>>> ExternalSideAsync(SecurityContext security, List<PermissionDescriptor> side, CancellationToken cancellationToken)
    {
        // 员工账号只去掉归主账号的码
        if (!ExternalAccounts.PartyOf(security).TryGetValue(out var partyId))
        {
            return side.Where(static p => !SubAccountLimits.Covers(p.Code)).ToList();
        }

        // 主体停用或已删除：一个不留
        if (await parties.FindAsync(partyId, cancellationToken).ConfigureAwait(false) is not { IsActive: true } party)
        {
            return new List<PermissionDescriptor>();
        }

        // 只留对外开放的码，管理子账号的只留给主账号；没设主账号、或本人就是主账号，到这里为止
        var isMaster = SubAccountLimits.IsMaster(security, party);
        var external = side.Where(p => p.External && (isMaster || !SubAccountLimits.Covers(p.Code))).ToList();
        if (party.MasterUserId is not { } master || isMaster)
        {
            return external;
        }

        // 子账号以主账号为上限：主账号停用了就一个不留，否则只留主账号此刻持有的
        if (!party.MasterActive)
        {
            return new List<PermissionDescriptor>();
        }

        var masterView = await evaluator.ViewOfAsync(party.OwnerTenantId, master, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (!masterView.TryGetValue(out var view))
        {
            return masterView.Error!;
        }

        // 别人委托给主账号的不算：委托不再往下传
        var own = view.WithoutDelegations();
        return external.Where(p => own.Allows(p.Code)).ToList();
    }

    /// <summary>
    /// 某一侧可授予的权限目录
    /// </summary>
    /// <remarks>
    /// 平台侧是 Platform / Both，租户侧是 Tenant / Both；调用方在租户里时再按该租户的套餐白名单收窄（授予了也不会生效的不列出）
    /// </remarks>
    /// <param name="platformSide">是否平台侧</param>
    /// <param name="tenantId">调用方所在租户；在平台上下文时为空，不收窄</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可授予的权限</returns>
    public async Task<IReadOnlyList<PermissionDescriptor>> CatalogAsync(bool platformSide, string? tenantId, CancellationToken cancellationToken)
    {
        var items = catalog.ForSide(platformSide);
        if (tenantId is null)
        {
            return items;
        }

        var allowed = await NarrowAsync(items.Select(static p => p.Code).ToHashSet(StringComparer.Ordinal), tenantId, cancellationToken).ConfigureAwait(false);
        return items.Where(p => allowed.Contains(p.Code)).ToList();
    }

    /// <summary>
    /// 按租户的套餐白名单收窄一组权限码（平台侧不调用）
    /// </summary>
    /// <param name="codes">权限码，就地收窄</param>
    /// <param name="tenantId">租户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>收窄后的 <paramref name="codes"/></returns>
    public async Task<HashSet<string>> NarrowAsync(HashSet<string> codes, string tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        foreach (var gate in gates)
        {
            // 白名单为空值表示没绑套餐，不收窄
            if (await gate.AllowedAsync(tenantId, cancellationToken).ConfigureAwait(false) is { } allowed)
            {
                codes.IntersectWith(allowed);
            }
        }

        return codes;
    }
}
