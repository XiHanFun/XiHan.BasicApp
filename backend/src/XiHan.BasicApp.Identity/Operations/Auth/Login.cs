// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Caching.Abstractions.Locking;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Auth;

/// <summary>
/// 密码登录
/// </summary>
/// <remarks>
/// 匿名操作，登记在架构测试的匿名白名单。按注册地租户与登录名找账号，校验状态、锁定期与密码
/// 依次过三道关：登录节流（<see cref="LoginThrottle"/>，超限直接拒绝）、图形验证码（开启时，一次性）、账号与密码；
/// 账号开了双因素即签发两步验证票据、不开会话（日志记为 <see cref="LoginEvent.TwoFactorChallenge"/>），否则开会话并签发令牌对
/// 失败计数在独立作用域里提交（<see cref="LoginAttempts"/>），否则随本次失败调用一起回滚。用户名或密码错误不区分哪一个
/// </remarks>
/// <param name="accounts">账号域服务</param>
/// <param name="attempts">账号的失败计数与锁定</param>
/// <param name="throttle">登录节流</param>
/// <param name="captchas">图形验证码</param>
/// <param name="tickets">两步验证票据</param>
/// <param name="logins">登录完成（开会话、签令牌）</param>
/// <param name="options">身份配置</param>
/// <param name="clock">时间源</param>
/// <param name="tenants">框架租户目录：租户账号登录前先确认租户存在且启用</param>
/// <param name="guards">登录守卫（认证失败计数；签发前的判定在 <see cref="LoginSessions"/>）</param>
/// <param name="locks">分布式锁（同一账号的核对排队，<see cref="SignInLocks"/>）</param>
/// <param name="devices">登录过的设备与可信设备</param>
/// <param name="notices">发给本人的安全通知</param>
[Operation(Id, Expose = Expose.Http)]
public sealed class Login(
    UserAccountService accounts,
    LoginAttempts attempts,
    LoginThrottle throttle,
    Captchas captchas,
    TwoFactorTickets tickets,
    LoginSessions logins,
    IdentityOptions options,
    TimeProvider clock,
    ITenantStore tenants,
    IEnumerable<ILoginGuard> guards,
    IDistributedLock locks,
    UserDevices devices,
    SecurityNotices notices) : IOperation<LoginRequest, LoginResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "auth.login";

    /// <inheritdoc />
    public async ValueTask<Result<LoginResponse>> HandleAsync(LoginRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var tenant = string.IsNullOrWhiteSpace(request.Tenant) ? TenantIds.Platform : request.Tenant.Trim();
        var userName = request.UserName.Trim().ToLowerInvariant();
        // 登录日志成败都记（成败取调用结果，节流与验证码的拒绝也在内）：租户核实之前落在平台一侧，账号所在租户留原值供排查
        var log = new LoginLogEntry(LoginEvent.Login) { AccountTenantId = tenant, UserName = userName };
        context.AddAuditLog(log);
        var account = ThrottleKeyOf(tenant, userName);
        var address = SessionClient.AddressOf(context);
        var allowed = await throttle.CheckAsync(account, address, context.CancellationToken).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        if (options.CaptchaEnabled && !await captchas.ConsumeAsync(request.CaptchaId, request.CaptchaCode, context.CancellationToken).ConfigureAwait(false))
        {
            await throttle.RecordFailureAsync(account, address, context.CancellationToken).ConfigureAwait(false);
            return Error.Validation(IdentityErrors.CaptchaInvalid, IdentityMessages.CaptchaInvalid);
        }

        string? tenantName = null;
        // 租户账号：租户须在目录里、启用且没到期（停用或到期的租户连用户名都不核对，直接拒绝）
        if (!TenantIds.IsPlatform(tenant))
        {
            var directory = await TenantDirectoryGate.CheckAsync(tenants, tenant, clock.GetUtcNow(), context.CancellationToken).ConfigureAwait(false);
            if (!directory.TryGetValue(out var info))
            {
                return directory.Error!;
            }

            tenantName = info.DisplayName;
            log.TenantId = tenant;
        }

        // 账号不存在与密码错是同一个回答，不让人借此探测账号
        var found = await accounts.FindByNameAsync(tenant, userName, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var user))
        {
            await throttle.RecordFailureAsync(account, address, context.CancellationToken).ConfigureAwait(false);
            await guards.RecordFailureAsync(context).ConfigureAwait(false);
            return Error.Denied(IdentityErrors.InvalidCredentials, IdentityMessages.InvalidCredentials);
        }

        log.UserId = user.Id;
        log.UserName = user.UserName;
        // 停用与其他不正常的状态分开回答，都不再核对密码
        if (user.Status == UserStatus.Disabled)
        {
            return Error.Denied(IdentityErrors.AccountDisabled, IdentityMessages.AccountDisabled);
        }

        if (user.Status != UserStatus.Active)
        {
            return Error.Denied(IdentityErrors.AccountUnavailable, IdentityMessages.AccountUnavailable, MessageArguments.Of(("status", user.Status.ToString())));
        }

        // 同一账号的核对排队：读锁定与次数、核对密码、记失败在一把锁里，并发的猜测不会少记
        var signIn = await SignInLocks.AcquireAsync(locks, user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!signIn.TryGetValue(out var lease))
        {
            return signIn.Error!;
        }

        await using var held = lease;
        var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!securityResult.TryGetValue(out var security))
        {
            return securityResult.Error!;
        }

        var now = clock.GetUtcNow();
        if (security.LockoutEndAt is { } lockoutEnd && lockoutEnd > now)
        {
            return LockedOut(lockoutEnd - now);
        }

        if (!PasswordHasher.Verify(request.Password, security.PasswordHash))
        {
            // 调用以失败结束时工作单元会回滚，计数在独立作用域里提交
            await throttle.RecordFailureAsync(account, address, context.CancellationToken).ConfigureAwait(false);
            await guards.RecordFailureAsync(context).ConfigureAwait(false);
            var lockedOut = await attempts.RecordFailureAsync(security.Id, context.CancellationToken).ConfigureAwait(false);
            if (!lockedOut)
            {
                return Error.Denied(IdentityErrors.InvalidCredentials, IdentityMessages.InvalidCredentials);
            }

            // 这一次让账号进了锁定：节流计数清掉，之后都按锁定的剩余时间回答，再提醒本人
            await throttle.ReleaseAccountAsync(account, address, context.CancellationToken).ConfigureAwait(false);
            await notices.LockedOutAsync(user, TenantIds.IsPlatform(tenant) ? null : tenant, options.LockoutDuration, context).ConfigureAwait(false);
            return LockedOut(options.LockoutDuration);
        }

        // 开了双因素要过第二步，除非这台设备在信任期内；要过第二步时只发票据，不开会话
        var sessionTenant = TenantIds.IsPlatform(tenant) ? null : tenant;
        var trusted = false;
        if (security.TwoFactorEnabled)
        {
            var second = await devices.SecondStepAsync(security, context).ConfigureAwait(false);
            if (!second.TryGetValue(out var step))
            {
                return second.Error!;
            }

            if (!step.Trusted)
            {
                // 失败计数与锁定等第二步通过才清零：只知道密码的人不能靠反复登录把计数清掉
                var methods = TwoFactorSettings.UsableAt(user, security);
                if (methods.Count == 0)
                {
                    return Error.Denied(IdentityErrors.TwoFactorUnavailable, IdentityMessages.TwoFactorUnavailable);
                }

                var (ticket, expiresAt) = await tickets.IssueAsync(user.Id, sessionTenant, methods, context.CancellationToken, byPassword: true).ConfigureAwait(false);
                log.Event = LoginEvent.TwoFactorChallenge;
                return new LoginResponse(null, new TwoFactorChallengeResponse(ticket, methods, TwoFactorSettings.PreselectedOf(methods), CodeSent: false, expiresAt, step.RememberDeviceDays));
            }

            trusted = SecondStep.MarkTrusted(log);
        }

        var token = await logins.StartAsync(user, security, sessionTenant, tenantName, log, context, byPassword: true, trustedDevice: trusted).ConfigureAwait(false);
        return token.TryGetValue(out var issued) ? new LoginResponse(issued, null) : token.Error!;
    }

    /// <summary>
    /// 节流的账号键：注册地租户与登录名（第二步按同一个键计）
    /// </summary>
    /// <param name="tenant">注册地租户</param>
    /// <param name="userName">登录名</param>
    /// <returns>账号键</returns>
    internal static string ThrottleKeyOf(string tenant, string userName) => tenant + "/" + userName;

    /// <summary>
    /// 账号锁定中的错误
    /// </summary>
    /// <param name="remaining">还要锁多久</param>
    /// <returns>错误，带向上取整的剩余秒数</returns>
    private static Error LockedOut(TimeSpan remaining)
        => Error.Denied(IdentityErrors.AccountUnavailable, IdentityMessages.LockedOut, MessageArguments.Of(("seconds", (int)Math.Ceiling(remaining.TotalSeconds))));
}
