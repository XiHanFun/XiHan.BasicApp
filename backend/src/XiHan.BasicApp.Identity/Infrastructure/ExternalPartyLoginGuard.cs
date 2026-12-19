// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 外部账号的登录守卫
/// </summary>
/// <remarks>
/// 外部账号只能登录所属主体的那一侧；主体停用即不能登录，子账号在主账号停用时同样不能登录
/// 已有会话由 <see cref="SessionGate"/> 按同一规则在下一次请求时判失效
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="parties">外部主体目录</param>
public sealed class ExternalPartyLoginGuard(IRepository<SysUser, Guid> users, IExternalPartyDirectory parties) : ILoginGuard
{
    /// <inheritdoc />
    public async ValueTask<Result> CheckAsync(LoginAttempt attempt, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(context);
        // 不是外部账号，这道守卫不管
        if (!(await users.FindAsync(attempt.UserId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || user.ExternalPartyId is not { } partyId)
        {
            return Result.Success();
        }

        return Check(await parties.FindAsync(partyId, context.CancellationToken).ConfigureAwait(false), user.Id, attempt.TenantId);
    }

    /// <inheritdoc />
    public ValueTask RecordFailureAsync(InvocationContext context) => ValueTask.CompletedTask;

    /// <summary>
    /// 外部账号此刻能否在一侧使用
    /// </summary>
    /// <param name="party">所属主体；不存在为 <see langword="null"/></param>
    /// <param name="userId">账号</param>
    /// <param name="side">要进入的一侧（平台为 <c>TenantIds.Platform</c>）</param>
    /// <returns>能用为成功，否则带着原因失败</returns>
    public static Result Check(ExternalPartyInfo? party, Guid userId, string side)
    {
        // 主体不在了或已停用，它下面的账号都不能用
        if (party is null || !party.IsActive)
        {
            return Error.Denied(IdentityErrors.ExternalPartyDisabled, IdentityMessages.ExternalPartyDisabled);
        }

        // 外部账号只能进主体所属的那一侧
        if (!string.Equals(party.OwnerTenantId, side, StringComparison.Ordinal))
        {
            return Error.Denied(IdentityErrors.ExternalAccountWrongSide, IdentityMessages.ExternalAccountWrongSide);
        }

        // 子账号跟着主账号走：主账号停用，子账号也不能用
        return party.MasterUserId is { } master && master != userId && !party.MasterActive
            ? Error.Denied(IdentityErrors.ExternalMasterDisabled, IdentityMessages.ExternalMasterDisabled)
            : Result.Success();
    }
}
