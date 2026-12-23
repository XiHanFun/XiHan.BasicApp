// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 把 Access 的授予规则接进框架的权限判定
/// </summary>
/// <remarks>
/// ADR-0039 的 <see cref="IPermissionFilter"/>，单例
/// 框架的授予命中之后，按本包的合并次序重新判一次——
/// 用户与角色的 Deny、授予与指派的有效期、令牌里已不算数的角色都在这里拿掉。与 <see cref="EffectivePermissions"/> 同源（<see cref="GrantEvaluator"/>）
/// 作用侧在这里统一拦：租户主体持 <c>*</c> 也调不到只属于平台的权限码，反过来同样。这一条、模仿态的拒绝清单（<see cref="ImpersonationLimits"/>）与只归主账号的权限码（<see cref="SubAccountLimits"/>）对任何主体都生效
/// 不是本应用用户的主体（外部签发的令牌）不做授予上的收窄
/// </remarks>
/// <param name="evaluator">授予全貌</param>
/// <param name="catalog">权限目录</param>
/// <param name="parties">外部主体目录（收窄外部账号）</param>
public sealed class AccessPermissionFilter(GrantEvaluator evaluator, PermissionCatalog catalog, IExternalPartyDirectory parties) : IPermissionFilter
{
    /// <inheritdoc />
    public async ValueTask<Result<bool>> AllowsAsync(SecurityContext security, string permission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        // 作用侧不符的、模仿登录时不许碰的权限码，对任何主体都拒绝，持 * 也不例外
        if (!catalog.AllowsSide(permission, platformSide: security.Tenant is null) || ImpersonationLimits.Denies(security, permission))
        {
            return false;
        }

        // 外部账号先过一道收窄，这一道不放行就不用往下看
        if (ExternalAccounts.PartyOf(security).TryGetValue(out var partyId))
        {
            var external = await AllowsExternalAsync(security, partyId, permission, cancellationToken).ConfigureAwait(false);
            if (!external.TryGetValue(out var allowed) || !allowed)
            {
                return external;
            }
        }
        // 员工账号没有子账号可管，持 * 也不例外
        else if (SubAccountLimits.Covers(permission))
        {
            return false;
        }

        // 再按授予全貌判拒绝、有效期与继承；没有全貌的是外部签发的令牌，不收窄
        var view = await evaluator.ViewAsync(security, cancellationToken).ConfigureAwait(false);
        return view.Map(found => !found.TryGetValue(out var grants) || grants.Allows(permission));
    }

    /// <summary>
    /// 外部账号能否持有权限码
    /// </summary>
    /// <remarks>
    /// 只放行对外开放的码；主体停用即一个都不放行；管理子账号的码只放行主账号；子账号再要主账号此刻持有这个码（按指派判定）
    /// </remarks>
    /// <param name="security">安全上下文</param>
    /// <param name="partyId">账号所属的外部主体</param>
    /// <param name="permission">权限码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>能持有为真；授予读不到即失败</returns>
    private async Task<Result<bool>> AllowsExternalAsync(SecurityContext security, Guid partyId, string permission, CancellationToken cancellationToken)
    {
        if (catalog.Find(permission) is not { External: true })
        {
            return false;
        }

        if (await parties.FindAsync(partyId, cancellationToken).ConfigureAwait(false) is not { IsActive: true } party)
        {
            return false;
        }

        // 管理子账号只归主账号，主体没设主账号时谁都不行
        var isMaster = SubAccountLimits.IsMaster(security, party);
        if (SubAccountLimits.Covers(permission) && !isMaster)
        {
            return false;
        }

        // 主体没有主账号，或这个账号就是主账号：没有上限可比
        if (party.MasterUserId is not { } master || isMaster)
        {
            return true;
        }

        // 子账号：主账号此刻正常，且自己持有这个码才放行
        return party.MasterActive
            ? await evaluator.HoldsAsync(party.OwnerTenantId, master, permission, null, cancellationToken).ConfigureAwait(false)
            : false;
    }
}
