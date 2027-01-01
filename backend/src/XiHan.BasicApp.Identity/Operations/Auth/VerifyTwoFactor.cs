// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Caching.Abstractions.Locking;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Auth;

/// <summary>
/// 两步验证的第二步：凭票据与验证码完成登录
/// </summary>
/// <remarks>
/// 匿名操作，登记在架构测试的匿名白名单。成功即开会话、签令牌对，票据作废
/// 票据不存在、过期或已作废一律 <see cref="IdentityErrors.TwoFactorTicketInvalid"/>（须重新登录）；
/// 码错计入票据的输错次数（用完即作废）、账号的失败计数（可触发锁定）与登录节流。认证器的码按时间步防重放；
/// 邮箱与短信的码先调 <c>auth.send-two-factor-code</c> 发出，一次有效，发码之后联系方式变了即作废。方式须是票据能用的
/// 恢复码对上即用掉（随登录一起提交），登录日志的说明记为 <c>RecoveryCode</c>；输错与别的方式一样计数
/// 账号状态、锁定期与租户在第二步重新核对：签发票据之后被锁定或停用的账号同样进不来
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="attempts">账号的失败计数与锁定</param>
/// <param name="throttle">登录节流</param>
/// <param name="tickets">两步验证票据</param>
/// <param name="logins">登录完成（开会话、签令牌）</param>
/// <param name="codes">邮件与短信验证码</param>
/// <param name="protector">密钥解密</param>
/// <param name="options">身份配置</param>
/// <param name="clock">时间源</param>
/// <param name="tenants">框架租户目录</param>
/// <param name="guards">登录守卫（认证失败计数；签发前的判定在 <see cref="LoginSessions"/>）</param>
/// <param name="locks">分布式锁（同一账号的核对排队，<see cref="SignInLocks"/>）</param>
/// <param name="notices">发给本人的安全通知</param>
[Operation(Id, Expose = Expose.Http)]
public sealed class VerifyTwoFactor(
    IRepository<SysUser, Guid> users,
    UserAccountService accounts,
    LoginAttempts attempts,
    LoginThrottle throttle,
    TwoFactorTickets tickets,
    LoginSessions logins,
    VerificationCodes codes,
    ISecretProtector protector,
    IdentityOptions options,
    TimeProvider clock,
    ITenantStore tenants,
    IEnumerable<ILoginGuard> guards,
    IDistributedLock locks,
    SecurityNotices notices) : IOperation<VerifyTwoFactorRequest, TokenResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "auth.verify-two-factor";

    /// <summary>
    /// 认证器密钥加密的用途名
    /// </summary>
    internal const string SecretPurpose = "identity.totp";

    /// <inheritdoc />
    public async ValueTask<Result<TokenResponse>> HandleAsync(VerifyTwoFactorRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 第二步成功才是真正的登录：日志记为登录（失败带错误码），认出票据之前没有账号信息
        var log = new LoginLogEntry(LoginEvent.Login);
        context.AddAuditLog(log);
        // 凭票据认出是谁；票据不存在、过期或已作废，或账号已删除，都要重新登录
        var found = await tickets.FindAsync(request.Ticket, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var ticket) || !(await users.FindAsync(ticket.UserId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user))
        {
            return Error.Denied(IdentityErrors.TwoFactorTicketInvalid, IdentityMessages.TwoFactorTicketInvalid);
        }

        log.TenantId = ticket.TenantId;
        log.AccountTenantId = user.HomeTenantId;
        log.UserId = user.Id;
        log.UserName = user.UserName;
        // 与密码登录同一把锁：票据、码与账号的错误次数都在锁里读写；票据在锁里重读，次数以拿到锁之后的为准
        var signIn = await SignInLocks.AcquireAsync(locks, user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!signIn.TryGetValue(out var lease))
        {
            return signIn.Error!;
        }

        await using var held = lease;
        if (!(await tickets.FindAsync(request.Ticket, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out ticket))
        {
            return Error.Denied(IdentityErrors.TwoFactorTicketInvalid, IdentityMessages.TwoFactorTicketInvalid);
        }

        var account = Login.ThrottleKeyOf(user.HomeTenantId, user.UserName);
        var address = SessionClient.AddressOf(context);
        var allowed = await throttle.CheckAsync(account, address, context.CancellationToken).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        // 签发票据之后情况可能变了：账号状态、租户与锁定期重新核对，哪样不过就连票据一起作废
        if (user.Status != UserStatus.Active)
        {
            await tickets.RevokeAsync(request.Ticket, context.CancellationToken).ConfigureAwait(false);
            return Error.Denied(IdentityErrors.AccountUnavailable, IdentityMessages.AccountUnavailable, MessageArguments.Of(("status", user.Status.ToString())));
        }

        string? tenantName = null;
        if (ticket.TenantId is { } tenantId)
        {
            var directory = await TenantDirectoryGate.CheckAsync(tenants, tenantId, clock.GetUtcNow(), context.CancellationToken).ConfigureAwait(false);
            if (!directory.TryGetValue(out var info))
            {
                await tickets.RevokeAsync(request.Ticket, context.CancellationToken).ConfigureAwait(false);
                return directory.Error!;
            }

            tenantName = info.DisplayName;
        }

        var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!securityResult.TryGetValue(out var security))
        {
            return securityResult.Error!;
        }

        var now = clock.GetUtcNow();
        if (security.LockoutEndAt is { } lockoutEnd && lockoutEnd > now)
        {
            await tickets.RevokeAsync(request.Ticket, context.CancellationToken).ConfigureAwait(false);
            return Error.Denied(IdentityErrors.AccountUnavailable, IdentityMessages.LockedOut, MessageArguments.Of(("seconds", (int)Math.Ceiling((lockoutEnd - now).TotalSeconds))));
        }

        // 方式要是票据允许的，且账号此刻仍能用
        if (!ticket.Allows(request.Method) || !TwoFactorSettings.UsableAt(user, security).Contains(request.Method))
        {
            return Error.Validation(IdentityErrors.TwoFactorMethodUnavailable, IdentityMessages.TwoFactorMethodUnavailable, MessageArguments.Of(("method", request.Method.ToString())));
        }

        // 分三类核对：恢复码对上即用掉，邮箱与短信核对并作废收到的码，认证器按时间步验码、用过的那一步不再认
        long? step = null;
        bool passed;
        if (request.Method == TwoFactorMethod.RecoveryCode)
        {
            passed = RecoveryCodes.TryConsume(security, request.Code);
            if (passed)
            {
                log.Detail = nameof(TwoFactorMethod.RecoveryCode);
            }
        }
        else if (TwoFactorSettings.ChannelOf(request.Method) is { } channel)
        {
            passed = await TwoFactorCodes.ConsumeAsync(codes, user, channel, request.Code, context.CancellationToken).ConfigureAwait(false);
        }
        else
        {
            step = protector.TryUnprotect(SecretPurpose, security.TwoFactorSecret!, out var secret) ? Totp.Verify(secret, request.Code, now, security.TwoFactorLastStep) : null;
            passed = step is not null;
        }

        if (!passed)
        {
            // 三处计数各自独立：票据用完即作废、账号到上限即锁定、地址与账号按窗口节流
            var revoked = await tickets.RecordFailureAsync(request.Ticket, ticket, context.CancellationToken).ConfigureAwait(false);
            var lockedOut = await attempts.RecordFailureAsync(security.Id, context.CancellationToken).ConfigureAwait(false);
            await throttle.RecordFailureAsync(account, address, context.CancellationToken).ConfigureAwait(false);
            await guards.RecordFailureAsync(context).ConfigureAwait(false);
            // 这一次让账号进了锁定：票据一并作废，节流计数清掉、之后都按锁定的剩余时间回答，再提醒本人
            if (lockedOut)
            {
                await throttle.ReleaseAccountAsync(account, address, context.CancellationToken).ConfigureAwait(false);
                await tickets.RevokeAsync(request.Ticket, context.CancellationToken).ConfigureAwait(false);
                await notices.LockedOutAsync(user, ticket.TenantId, options.LockoutDuration, context).ConfigureAwait(false);
                return Error.Denied(IdentityErrors.AccountUnavailable, IdentityMessages.LockedOut, MessageArguments.Of(("seconds", (int)Math.Ceiling(options.LockoutDuration.TotalSeconds))));
            }

            // 第一步已经通过、第二步连错到参数的次数（票据可错的次数更少时按票据作废时）提醒一次
            var failures = ticket.Failures + 1;
            var alerts = await SecurityAlertSettings.ReadAsync(context).ConfigureAwait(false);
            if (alerts.TryGetValue(out var alerting) && failures == Math.Min(alerting.TwoFactorFailureThreshold, options.TwoFactorTicketMaxFailures))
            {
                await notices.TwoFactorFailedAsync(user, ticket.TenantId, failures, context).ConfigureAwait(false);
            }

            return revoked
                ? Error.Denied(IdentityErrors.TwoFactorTicketInvalid, IdentityMessages.TwoFactorTicketInvalid)
                : Error.Denied(IdentityErrors.TwoFactorCodeInvalid, IdentityMessages.TwoFactorCodeInvalid);
        }

        // 记下认证器用过的这一步，随登录一起保存，同一个码不能再用第二次
        if (step is not null)
        {
            security.TwoFactorLastStep = step;
        }

        // 本人勾了记住这台设备：信任几天取系统参数，0 即不记住
        var rememberDays = 0;
        if (request.RememberDevice)
        {
            var policy = await TwoFactorPolicy.ReadAsync(context).ConfigureAwait(false);
            if (!policy.TryGetValue(out var read))
            {
                return policy.Error!;
            }

            rememberDays = read.RememberDeviceDays;
        }

        // 票据用完即作废，再开会话、签令牌
        await tickets.RevokeAsync(request.Ticket, context.CancellationToken).ConfigureAwait(false);
        int? recoveryCodesLeft = request.Method == TwoFactorMethod.RecoveryCode ? RecoveryCodes.RemainingOf(security) : null;
        return await logins.StartAsync(user, security, ticket.TenantId, tenantName, log, context, ticket.ByPassword, rememberDays: rememberDays, recoveryCodesLeft: recoveryCodesLeft).ConfigureAwait(false);
    }
}
