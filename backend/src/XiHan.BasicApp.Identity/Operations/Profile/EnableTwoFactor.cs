// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Operations.Auth;
using XiHan.BasicApp.Identity.Queries;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Profile;

/// <summary>
/// 开启一种双因素方式
/// </summary>
/// <remarks>
/// <c>POST /api/profile:enable-two-factor</c>。认证器用 <c>profile.setup-totp</c> 暂存的密钥校验认证器算出的码，
/// 通过才把密钥加密落库、开启双因素（这一步就算用过一次，同一步的码不能再用来登录）
/// 邮箱与短信要本人已验证的联系方式，用 <c>profile.send-two-factor-code</c> 发出的码确认；已开着即原样返回
/// 安全戳随之换新：本人其余会话下线，当前会话照常可用。登录日志记为 <see cref="LoginEvent.TwoFactorEnable"/>。模仿会话不能做
/// 当前会话处于强制双因素锁定时，开启成功即解开（门禁在这把锁下放行本操作）。恢复码不是能单独开启的方式
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="enrollments">绑定中的密钥</param>
/// <param name="codes">邮件与短信验证码</param>
/// <param name="protector">密钥加密</param>
/// <param name="clock">时间源</param>
/// <param name="sessions">会话仓储</param>
/// <param name="gate">会话门禁（解锁之后让缓存失效）</param>
/// <param name="notices">发给本人的安全通知</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class EnableTwoFactor(
    IRepository<SysUser, Guid> users,
    IRepository<SysUserSecurity, Guid> securities,
    UserAccountService accounts,
    TotpEnrollments enrollments,
    VerificationCodes codes,
    ISecretProtector protector,
    TimeProvider clock,
    IRepository<SysUserSession, Guid> sessions,
    SessionGate gate,
    SecurityNotices notices) : IOperation<TwoFactorChangeRequest, ProfileResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.enable-two-factor";

    /// <inheritdoc />
    public async ValueTask<Result<ProfileResponse>> HandleAsync(TwoFactorChangeRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 恢复码只是备用手段，不能单独当作一种方式开启
        if (request.Method == TwoFactorMethod.RecoveryCode)
        {
            return Error.Validation(IdentityErrors.TwoFactorMethodUnavailable, IdentityMessages.TwoFactorMethodUnavailable, MessageArguments.Of(("method", request.Method.ToString())));
        }

        var log = new LoginLogEntry(LoginEvent.TwoFactorEnable) { Detail = request.Method.ToString() };
        context.AddAuditLog(log);
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        var (user, security) = found;
        // 邮箱与短信走这一路：已经开着就原样返回，否则核对发到本人已验证联系方式的码
        if (TwoFactorSettings.ChannelOf(request.Method) is { } channel)
        {
            var flag = TwoFactorSettings.FlagOf(request.Method);
            if (security.TwoFactorMethods.HasFlag(flag))
            {
                return ProfileResponse.From(user, security);
            }

            var confirmed = await TwoFactorSetup.ConfirmAsync(codes, user, channel, request.Code, context.CancellationToken).ConfigureAwait(false);
            if (confirmed.IsFailure)
            {
                return confirmed.Error!;
            }

            // 记下这种方式并换新安全戳：其余会话下线，当前会话改记新戳照常可用
            security.TwoFactorMethods |= flag;
            security.TwoFactorEnabled = true;
            security.SecurityStamp = UserAccountService.NewStamp();
            var saved = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
            if (saved.IsFailure)
            {
                return saved.Error!;
            }

            var ended = await accounts.EndStaleSessionsAsync(security, "two-factor-enabled", context.CancellationToken, SessionQueries.CurrentSessionOf(context)).ConfigureAwait(false);
            if (ended.IsFailure)
            {
                return ended.Error!;
            }

            // 会话若因强制双因素锁着，开启成功就解开
            var released = await ReleaseEnrollmentLockAsync(context).ConfigureAwait(false);
            if (released.IsFailure)
            {
                return released.Error!;
            }

            await notices.TwoFactorEnabledAsync(user, request.Method, context).ConfigureAwait(false);
            return ProfileResponse.From(user, security);
        }

        // 认证器走这一路：已经绑着的不能直接换，先关掉再绑；还没绑的要有暂存的密钥，且它算出的码对得上
        if (security.TwoFactorMethods.HasFlag(TwoFactorMethods.Totp))
        {
            return Error.Conflict(IdentityErrors.TotpAlreadyEnabled, IdentityMessages.TotpAlreadyEnabled);
        }

        if (!(await enrollments.FindAsync(user.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var secret))
        {
            return Error.Validation(IdentityErrors.TotpSetupMissing, IdentityMessages.TotpSetupMissing);
        }

        if (Totp.Verify(secret, request.Code, clock.GetUtcNow(), lastStep: null) is not { } step)
        {
            return Error.Validation(IdentityErrors.TwoFactorCodeRejected, IdentityMessages.TwoFactorCodeInvalid);
        }

        // 通过才把密钥加密落库；这一步记为用过，同一个码不能再拿去登录
        security.TwoFactorSecret = protector.Protect(VerifyTwoFactor.SecretPurpose, secret);
        security.TwoFactorMethods |= TwoFactorMethods.Totp;
        security.TwoFactorEnabled = true;
        security.TwoFactorLastStep = step;
        security.SecurityStamp = UserAccountService.NewStamp();
        var updated = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        var stale = await accounts.EndStaleSessionsAsync(security, "two-factor-enabled", context.CancellationToken, SessionQueries.CurrentSessionOf(context)).ConfigureAwait(false);
        if (stale.IsFailure)
        {
            return stale.Error!;
        }

        // 密钥已经落库，丢掉暂存的；会话若因强制双因素锁着，一并解开
        await enrollments.DiscardAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        var unlocked = await ReleaseEnrollmentLockAsync(context).ConfigureAwait(false);
        if (unlocked.IsFailure)
        {
            return unlocked.Error!;
        }

        await notices.TwoFactorEnabledAsync(user, request.Method, context).ConfigureAwait(false);
        return ProfileResponse.From(user, security);
    }

    /// <summary>
    /// 当前会话处于强制双因素锁定时解开
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>没有这把锁也算成功；写入失败返回那个失败</returns>
    private async ValueTask<Result> ReleaseEnrollmentLockAsync(InvocationContext context)
    {
        // 令牌不带会话、会话不在，或不是因为这个锁着，都没什么可解
        if (SessionQueries.CurrentSessionOf(context) is not { } id
            || !(await sessions.FindAsync(id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var session)
            || !session.IsTwoFactorEnrollmentRequired())
        {
            return Result.Success();
        }

        session.LockReason = null;
        session.LockedAt = null;
        var updated = await sessions.UpdateAsync(session, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        await gate.InvalidateAsync(id, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
