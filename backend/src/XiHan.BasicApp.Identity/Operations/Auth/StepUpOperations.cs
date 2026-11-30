// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Operations.Profile;
using XiHan.BasicApp.Identity.Operations.Users;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Caching.Abstractions.Locking;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Auth;

/// <summary>
/// <c>auth.step-up-methods</c> 的请求（无参数）
/// </summary>
public sealed record StepUpMethodsRequest;

/// <summary>
/// 当前用户能用的二次验证方式
/// </summary>
/// <param name="Methods">能用的方式（认证器、邮箱、短信的顺序）；为空即没有方式可用，须先验证邮箱或手机号、或开启双因素</param>
/// <param name="Method">预先选定的方式：只有认证器一种时就是它，否则为 <see langword="null"/>，由用户选（邮箱与短信选中后发码）</param>
public sealed record StepUpMethodsResponse(IReadOnlyList<TwoFactorMethod> Methods, TwoFactorMethod? Method);

/// <summary>
/// <c>auth.send-step-up-code</c> 的请求
/// </summary>
/// <param name="Method">邮箱还是短信</param>
public sealed record SendStepUpCodeRequest(TwoFactorMethod Method);

/// <summary>
/// <c>auth.step-up</c> 的请求
/// </summary>
/// <param name="Method">验证方式（见 <c>auth.step-up-methods</c>）</param>
/// <param name="Code">认证器的码，或 <c>auth.send-step-up-code</c> 发出的码</param>
public sealed record StepUpRequest(TwoFactorMethod Method, [Required, StringLength(16, MinimumLength = 1)] string Code);

/// <summary>
/// 列出当前用户能用的二次验证方式
/// </summary>
/// <remarks>
/// <c>GET /api/auth:step-up-methods</c>。敏感操作返回 <c>SECURITY_DENIED_007</c> 时，前端据此弹出验证框；规则见 <see cref="StepUpMethods"/>。模仿会话被拒
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ListStepUpMethods(IRepository<SysUser, Guid> users, UserAccountService accounts) : IOperation<StepUpMethodsRequest, StepUpMethodsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "auth.step-up-methods";

    /// <inheritdoc />
    public async ValueTask<Result<StepUpMethodsResponse>> HandleAsync(StepUpMethodsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var resolved))
        {
            return subject.Error!;
        }

        var methods = StepUpMethods.UsableAt(resolved.User, resolved.Security);
        return new StepUpMethodsResponse(methods, methods is [TwoFactorMethod.Totp] ? TwoFactorMethod.Totp : null);
    }
}

/// <summary>
/// 发二次验证用的邮件或短信验证码
/// </summary>
/// <remarks>
/// <c>POST /api/auth:send-step-up-code</c>。方式须是 <c>auth.step-up-methods</c> 里的邮箱或短信，发到本人已验证的联系方式；认证器不发码
/// 限频同其他验证码（同一目标 60 秒、每天的目标与地址上限），码交给 <c>auth.step-up</c>。模仿会话被拒
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="contacts">发码</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class SendStepUpCode(IRepository<SysUser, Guid> users, UserAccountService accounts, ContactCodes contacts) : IOperation<SendStepUpCodeRequest, CodeSentResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "auth.send-step-up-code";

    /// <inheritdoc />
    public async ValueTask<Result<CodeSentResponse>> HandleAsync(SendStepUpCodeRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var resolved))
        {
            return subject.Error!;
        }

        var user = resolved.User;
        if (TwoFactorSettings.ChannelOf(request.Method) is not { } channel || !StepUpMethods.UsableAt(user, resolved.Security).Contains(request.Method))
        {
            return Error.Validation(IdentityErrors.TwoFactorMethodUnavailable, IdentityMessages.TwoFactorMethodUnavailable, MessageArguments.Of(("method", request.Method.ToString())));
        }

        var to = Contacts.Current(user, channel)!;
        var title = context.Localize(channel == ContactChannel.Email ? IdentityMessages.CodeTitleStepUpEmail : IdentityMessages.CodeTitleStepUpPhone);
        var sent = await contacts.SendAsync(context, channel, to, new CodeRequest(StepUpCodes.Purpose(channel), user.Id.ToString("N"), to), (Contacts.VerificationTemplate(channel), title), user.Id).ConfigureAwait(false);
        return sent.TryGetValue(out var seconds) ? new CodeSentResponse(seconds) : sent.Error!;
    }
}

/// <summary>
/// 二次验证：再验证一次本人，刷新会话的最近一次认证时间并换发令牌
/// </summary>
/// <remarks>
/// <c>POST /api/auth:step-up</c>。敏感操作要求最近若干秒内验证过（框架 <c>SECURITY_DENIED_007</c>）时调用，通过即按 <c>auth.refresh</c> 的形态换发令牌对：会话的最近一次认证时间记为此刻，新访问令牌的 <c>auth_time</c> 随之更新，刷新令牌轮换
/// 方式见 <see cref="StepUpMethods"/>：认证器的码按时间步防重放，邮箱与短信的码先调 <c>auth.send-step-up-code</c> 发出、一次有效。模仿会话一律被拒（模仿者不能替本人确认）
/// 码错按会话计数，失败的调用会回滚，所以计数与吊销在调用之外提交；连错 <see cref="SessionLockReasons.MaxStepUpAttempts"/> 次即吊销会话（<c>step-up-exhausted</c>），只能重新登录，登录的失败计数与锁定接着生效
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="sessions">会话仓储</param>
/// <param name="securities">账号安全仓储（认证器记下用过的时间步）</param>
/// <param name="accounts">账号域服务</param>
/// <param name="codes">邮件与短信验证码</param>
/// <param name="protector">密钥解密</param>
/// <param name="issuer">令牌签发器</param>
/// <param name="activators">会话角色激活（令牌只带激活的角色）</param>
/// <param name="options">身份配置</param>
/// <param name="tenants">框架租户目录</param>
/// <param name="gate">会话门禁（吊销之后让缓存失效）</param>
/// <param name="scopes">作用域工厂（调用之外写计数与吊销）</param>
/// <param name="locks">分布式锁（同一账号的核对排队，<see cref="SignInLocks"/>）</param>
/// <param name="clock">时间源</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class StepUp(
    IRepository<SysUser, Guid> users,
    IRepository<SysUserSession, Guid> sessions,
    IRepository<SysUserSecurity, Guid> securities,
    UserAccountService accounts,
    VerificationCodes codes,
    ISecretProtector protector,
    AccessTokenIssuer issuer,
    IEnumerable<ISessionRoleActivator> activators,
    IdentityOptions options,
    ITenantStore tenants,
    SessionGate gate,
    IServiceScopeFactory scopes,
    IDistributedLock locks,
    TimeProvider clock) : IOperation<StepUpRequest, TokenResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "auth.step-up";

    /// <inheritdoc />
    public async ValueTask<Result<TokenResponse>> HandleAsync(StepUpRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var principal = context.GetSecurity().Principal;
        if (principal.ClaimValues(IdentityClaims.Actor).Any())
        {
            return Error.Conflict(IdentityErrors.ImpersonationActive, IdentityMessages.ImpersonationActive);
        }

        if (!Guid.TryParse(principal.Id, out var userId))
        {
            return Error.Validation(IdentityErrors.NoSession, IdentityMessages.NoSession);
        }

        // 与登录同一把锁：认证器用过的时间步与会话的失败次数都在锁里读写，次数以拿到锁之后读到的为准
        var signIn = await SignInLocks.AcquireAsync(locks, userId, context.CancellationToken).ConfigureAwait(false);
        if (!signIn.TryGetValue(out var lease))
        {
            return signIn.Error!;
        }

        await using var held = lease;
        var found = await CurrentSessions.FindAsync(sessions, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var session))
        {
            return found.Error!;
        }

        var now = clock.GetUtcNow();
        if (!session.IsActive(now) || session.UserId != userId)
        {
            return Error.Denied(IdentityErrors.SessionInvalid, IdentityMessages.SessionInvalid);
        }

        if (session.ImpersonatorUserId is not null)
        {
            return Error.Conflict(IdentityErrors.ImpersonationActive, IdentityMessages.ImpersonationActive);
        }

        if (!(await users.FindAsync(userId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || user.Status != UserStatus.Active)
        {
            return Error.Denied(IdentityErrors.AccountUnavailable, IdentityMessages.AccountUnavailable, MessageArguments.Of(("status", user?.Status.ToString() ?? "Deleted")));
        }

        var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!securityResult.TryGetValue(out var security))
        {
            return securityResult.Error!;
        }

        if (!StepUpMethods.UsableAt(user, security).Contains(request.Method))
        {
            return Error.Validation(IdentityErrors.TwoFactorMethodUnavailable, IdentityMessages.TwoFactorMethodUnavailable, MessageArguments.Of(("method", request.Method.ToString())));
        }

        long? step = null;
        bool passed;
        if (TwoFactorSettings.ChannelOf(request.Method) is { } channel)
        {
            passed = await StepUpCodes.ConsumeAsync(codes, user, channel, request.Code, context.CancellationToken).ConfigureAwait(false);
        }
        else
        {
            step = protector.TryUnprotect(VerifyTwoFactor.SecretPurpose, security.TwoFactorSecret!, out var secret) ? Totp.Verify(secret, request.Code, now, security.TwoFactorLastStep) : null;
            passed = step is not null;
        }

        if (!passed)
        {
            return await RecordFailureAsync(session, context.CancellationToken).ConfigureAwait(false);
        }

        if (step is not null)
        {
            security.TwoFactorLastStep = step;
            var securityUpdated = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
            if (securityUpdated.IsFailure)
            {
                return securityUpdated.Error!;
            }
        }

        // 续用会话：认证时间记为此刻、清掉失败次数，轮换刷新令牌（旧的立即失效）并顺延有效期
        var refreshToken = RefreshTokens.Generate();
        session.AuthenticatedAt = now;
        session.StepUpFailedAttempts = 0;
        session.RefreshTokenHash = RefreshTokens.Hash(refreshToken);
        session.LastSeenAt = now;
        session.RefreshExpiresAt = now + options.RefreshTokenLifetime;
        var updated = await sessions.UpdateAsync(session, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        var resolvedName = await TenantNames.ResolveAsync(tenants, session.ActiveTenantId, context.CancellationToken).ConfigureAwait(false);
        if (!resolvedName.TryGetValue(out var tenantName))
        {
            return resolvedName.Error!;
        }

        var roles = await accounts.RolesOfAsync(user.Id, session.ActiveTenantId, context.CancellationToken).ConfigureAwait(false);
        var active = await activators.RefreshAsync(session.Id, user.Id, session.ActiveTenantId, roles, context).ConfigureAwait(false);
        var access = issuer.Issue(user, session, active);
        return new TokenResponse(access.Token, access.ExpiresAt, refreshToken, session.RefreshExpiresAt, session.Id, session.ActiveTenantId, session.IsPasswordChangeRequired(), UserResponse.From(user), tenantName.TryGetValue(out var displayName) ? displayName : null, TwoFactorEnrollmentRequired: session.IsTwoFactorEnrollmentRequired());
    }

    /// <summary>
    /// 记一次码错，用完次数即吊销会话
    /// </summary>
    /// <remarks>
    /// 在调用之外提交：本次调用以失败结束、会整体回滚
    /// </remarks>
    private async Task<Error> RecordFailureAsync(SysUserSession session, CancellationToken cancellationToken)
    {
        var sessionId = session.Id;
        var attempts = session.StepUpFailedAttempts + 1;
        var exhausted = attempts >= SessionLockReasons.MaxStepUpAttempts;
        var now = clock.GetUtcNow();
        var written = await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            var update = unitOfWork.ConnectionFor(typeof(SysUserSession)).Updateable<SysUserSession>();
            update = exhausted
                ? update.SetColumns(s => new SysUserSession { RevokedAt = now, RevokeReason = "step-up-exhausted", StepUpFailedAttempts = 0 })
                : update.SetColumns(s => new SysUserSession { StepUpFailedAttempts = attempts });
            await update.Where(s => s.Id == sessionId).ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        written.ThrowIfFailure();
        if (!exhausted)
        {
            return Error.Denied(IdentityErrors.StepUpCodeInvalid, IdentityMessages.StepUpCodeInvalid, MessageArguments.Of(("remaining", SessionLockReasons.MaxStepUpAttempts - attempts)));
        }

        // 吊销已在调用之外提交；门禁缓存的失效推到本次调用的工作单元结束之后（调用随即以失败结束）
        await gate.InvalidateAsync(sessionId, cancellationToken).ConfigureAwait(false);
        return Error.Denied(IdentityErrors.StepUpExhausted, IdentityMessages.StepUpExhausted);
    }
}

/// <summary>
/// 二次验证的邮件与短信验证码
/// </summary>
internal static class StepUpCodes
{
    /// <summary>
    /// 码的用途
    /// </summary>
    public static string Purpose(ContactChannel channel) => "step-up:" + LoginMethods.Of(channel);

    /// <summary>
    /// 核对并作废收到的码
    /// </summary>
    /// <remarks>
    /// 码记的是发到哪里：发码之后联系方式被改过，同样当作码错
    /// </remarks>
    public static async Task<bool> ConsumeAsync(VerificationCodes codes, SysUser user, ContactChannel channel, string code, CancellationToken cancellationToken)
    {
        var consumed = await codes.ConsumeAsync(Purpose(channel), user.Id.ToString("N"), code, cancellationToken).ConfigureAwait(false);
        return consumed.TryGetValue(out var target) && Contacts.SameAs(channel, Contacts.Current(user, channel), target);
    }
}
