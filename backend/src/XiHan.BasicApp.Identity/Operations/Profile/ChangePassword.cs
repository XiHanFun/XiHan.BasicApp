// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Operations.Users;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Profile;

/// <summary>
/// 修改本人的密码
/// </summary>
/// <remarks>
/// 自助操作，只要求已认证。<c>POST /api/profile:change-password</c>。校验当前密码后设新密码，吊销除当前会话外的其他会话
/// 当前会话处于强制改密锁定时一并解开（门禁单独放行本操作）；账号同时被要求开启双因素而还没开时，改成强制双因素锁。改完给本人发一条「密码已修改」的安全通知
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="sessions">会话仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="notices">发给本人的安全通知</param>
/// <param name="gate">会话门禁</param>
/// <param name="clock">时间源</param>
/// <param name="enforcement">强制双因素的判定</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ChangePassword(IRepository<SysUser, Guid> users, IRepository<SysUserSession, Guid> sessions, UserAccountService accounts, SecurityNotices notices, SessionGate gate, TimeProvider clock, TwoFactorEnforcement enforcement) : IOperation<ChangePasswordRequest, PasswordChangedResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.change-password";

    /// <inheritdoc />
    public async ValueTask<Result<PasswordChangedResponse>> HandleAsync(ChangePasswordRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 改密成败都记登录日志
        context.AddAuditLog(new LoginLogEntry(LoginEvent.ChangePassword));
        var principal = context.GetSecurity().Principal;
        if (!Guid.TryParse(principal.Id, out var userId) || !(await users.FindAsync(userId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user))
        {
            return Error.NotFound(IdentityErrors.UserNotFound, IdentityMessages.UserNotFound, MessageArguments.Of(("id", principal.Id)));
        }

        var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!securityResult.TryGetValue(out var security))
        {
            return securityResult.Error!;
        }

        // 先核对当前密码，再按策略与历史校验并写入新密码，安全戳随之换新
        if (!PasswordHasher.Verify(request.CurrentPassword, security.PasswordHash))
        {
            return Error.Denied(IdentityErrors.InvalidCredentials, IdentityMessages.InvalidCredentials);
        }

        var set = await accounts.SetPasswordAsync(security, request.NewPassword, mustChange: false, context).ConfigureAwait(false);
        if (set.IsFailure)
        {
            return set.Error!;
        }

        // 其他会话全部下线；当前这个改记新安全戳，照常可用
        var sid = principal.ClaimValues(IdentityClaims.Session).FirstOrDefault();
        var current = sid is not null && Guid.TryParse(sid, out var sessionId) ? sessionId : (Guid?)null;
        var revoked = await accounts.EndStaleSessionsAsync(security, "password-changed", context.CancellationToken, keep: current).ConfigureAwait(false);
        if (revoked.IsFailure)
        {
            return revoked.Error!;
        }

        // 当前会话正因强制改密锁着：改完解开；账号还被要求开双因素而没开的，接着换成那把锁
        if (current is { } id && (await sessions.FindAsync(id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var session) && session.IsPasswordChangeRequired())
        {
            var enroll = false;
            if (!security.TwoFactorEnabled)
            {
                var required = await enforcement.RequiredAsync(user.Id, session.ActiveTenantId, null, context).ConfigureAwait(false);
                if (!required.TryGetValue(out enroll))
                {
                    return required.Error!;
                }
            }

            session.LockReason = enroll ? SessionLockReasons.TwoFactorEnrollmentRequired : null;
            session.LockedAt = enroll ? clock.GetUtcNow() : null;
            var released = await sessions.UpdateAsync(session, context.CancellationToken).ConfigureAwait(false);
            if (released.IsFailure)
            {
                return released.Error!;
            }

            // 锁定状态变了，让门禁的缓存失效才会马上生效
            await gate.InvalidateAsync(id, context.CancellationToken).ConfigureAwait(false);
        }

        await notices.PasswordChangedAsync(user, context).ConfigureAwait(false);
        return new PasswordChangedResponse(user.Id, clock.GetUtcNow(), SessionsRevoked: true);
    }
}
