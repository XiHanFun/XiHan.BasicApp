// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Auditing;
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
/// <param name="Methods">能用的方式（认证器、密码、邮箱、短信的顺序）；为空即没有方式可用，须先设置密码、验证邮箱或手机号</param>
/// <param name="Method">预先选定的方式：有密码即密码，只有认证器一种即认证器；为 <see langword="null"/> 时由用户选（邮箱与短信选中后发码）</param>
public sealed record StepUpMethodsResponse(IReadOnlyList<StepUpMethod> Methods, StepUpMethod? Method);

/// <summary>
/// <c>auth.send-step-up-code</c> 的请求
/// </summary>
/// <param name="Method">邮箱还是短信</param>
public sealed record SendStepUpCodeRequest(StepUpMethod Method);

/// <summary>
/// <c>auth.step-up</c> 的请求
/// </summary>
/// <param name="Method">验证方式（见 <c>auth.step-up-methods</c>）</param>
/// <param name="Code">认证器的码，或 <c>auth.send-step-up-code</c> 发出的码；密码方式不填</param>
/// <param name="Password">登录密码；只有密码方式填</param>
public sealed record StepUpRequest(StepUpMethod Method, [StringLength(16)] string? Code = null, [StringLength(128)] string? Password = null) : IValidatableObject
{
    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // 选密码就要填密码，其余方式都要填验证码
        if (Method == StepUpMethod.Password)
        {
            if (string.IsNullOrEmpty(Password))
            {
                yield return new ValidationResult(IdentityMessages.StepUpPasswordRequired.L(), [nameof(Password)]);
            }
        }
        else if (string.IsNullOrEmpty(Code))
        {
            yield return new ValidationResult(IdentityMessages.StepUpCodeRequired.L(), [nameof(Code)]);
        }
    }
}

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

        // 开了双因素只认它开着的方式，没开的认密码与已验证的联系方式
        var methods = StepUpMethods.UsableAt(resolved.User, resolved.Security);
        return new StepUpMethodsResponse(methods, StepUpMethods.PreselectedOf(methods));
    }
}

/// <summary>
/// 发二次验证用的邮件或短信验证码
/// </summary>
/// <remarks>
/// <c>POST /api/auth:send-step-up-code</c>。方式须是 <c>auth.step-up-methods</c> 里的邮箱或短信，发到本人已验证的联系方式；认证器与密码不发码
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
        // 只有邮箱与短信发码，且要是账号此刻能用的
        if (StepUpMethods.ChannelOf(request.Method) is not { } channel || !StepUpMethods.UsableAt(user, resolved.Security).Contains(request.Method))
        {
            return Error.Validation(IdentityErrors.TwoFactorMethodUnavailable, IdentityMessages.TwoFactorMethodUnavailable, MessageArguments.Of(("method", request.Method.ToString())));
        }

        // 随码记下发到哪里，核对时据此发现联系方式换过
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
/// 方式见 <see cref="StepUpMethods"/>：认证器的码按时间步防重放，邮箱与短信的码先调 <c>auth.send-step-up-code</c> 发出、一次有效，密码与登录同样核对。模仿会话一律被拒（模仿者不能替本人确认）
/// 码错与密码错按会话合并计数，失败的调用会回滚，所以计数与吊销在调用之外提交；连错 <see cref="SessionLockReasons.MaxStepUpAttempts"/> 次即吊销会话（<c>step-up-exhausted</c>），只能重新登录，登录的失败计数与锁定接着生效
/// 每次核对记一条登录日志（<see cref="LoginEvent.StepUp"/>，说明是验证方式），成败与错误码取调用结果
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
/// <param name="notices">发给本人的安全通知</param>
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
    TimeProvider clock,
    SecurityNotices notices) : IOperation<StepUpRequest, TokenResponse>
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
        // 模仿者不能替本人确认
        if (principal.ClaimValues(IdentityClaims.Actor).Any())
        {
            return Error.Conflict(IdentityErrors.ImpersonationActive, IdentityMessages.ImpersonationActive);
        }

        if (!Guid.TryParse(principal.Id, out var userId))
        {
            return Error.Validation(IdentityErrors.NoSession, IdentityMessages.NoSession);
        }

        // 成败都进登录日志：日志在调用结束后另行落库，失败的调用回滚了也照样记下
        context.AddAuditLog(new LoginLogEntry(LoginEvent.StepUp) { Detail = request.Method.ToString() });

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

        // 会话要有效、属于令牌里的这个人、不是模仿态，账号也要正常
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

        // 分三类核对：密码比散列，邮箱与短信核对并作废收到的码，认证器按时间步验码、用过的那一步不再认
        long? step = null;
        bool passed;
        if (request.Method == StepUpMethod.Password)
        {
            passed = PasswordHasher.Verify(request.Password!, security.PasswordHash);
        }
        else if (StepUpMethods.ChannelOf(request.Method) is { } channel)
        {
            passed = await StepUpCodes.ConsumeAsync(codes, user, channel, request.Code!, context.CancellationToken).ConfigureAwait(false);
        }
        else
        {
            step = protector.TryUnprotect(VerifyTwoFactor.SecretPurpose, security.TwoFactorSecret!, out var secret) ? Totp.Verify(secret, request.Code!, now, security.TwoFactorLastStep) : null;
            passed = step is not null;
        }

        // 没过：计在这个会话上，用完次数就吊销会话
        if (!passed)
        {
            return await RecordFailureAsync(session, request.Method, context).ConfigureAwait(false);
        }

        // 记下认证器用过的这一步，同一个码不能再用第二次
        if (step is not null)
        {
            security.TwoFactorLastStep = step;
            var securityUpdated = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
            if (securityUpdated.IsFailure)
            {
                return securityUpdated.Error!;
            }
        }

        // 续用会话：认证时间记为此刻、清掉失败次数，轮换刷新令牌（旧的立即失效）并顺延有效期（不越过会话的最长存活时间）
        session.AuthenticatedAt = now;
        session.StepUpFailedAttempts = 0;
        var refreshToken = RefreshTokens.Issue(session, now);
        session.LastSeenAt = now;
        session.RefreshExpiresAt = options.RefreshExpiryOf(session.IssuedAt, now);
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

        // 角色按此刻持有的重算，激活集沿用并重新核对
        var roles = await accounts.RolesOfAsync(user.Id, session.ActiveTenantId, context.CancellationToken).ConfigureAwait(false);
        var active = await activators.RefreshAsync(session.Id, user.Id, session.ActiveTenantId, roles, context).ConfigureAwait(false);
        var access = issuer.Issue(user, session, active);
        return new TokenResponse(access.Token, access.ExpiresAt, refreshToken, session.RefreshExpiresAt, session.Id, session.ActiveTenantId, session.IsPasswordChangeRequired(), UserResponse.From(user), tenantName.TryGetValue(out var displayName) ? displayName : null, TwoFactorEnrollmentRequired: session.IsTwoFactorEnrollmentRequired());
    }

    /// <summary>
    /// 记一次码错或密码错，用完次数即吊销会话
    /// </summary>
    /// <remarks>
    /// 在调用之外提交：本次调用以失败结束、会整体回滚。吊销时提醒本人（同样独立提交）
    /// </remarks>
    /// <param name="session">当前会话</param>
    /// <param name="method">用的验证方式</param>
    /// <param name="context">调用上下文</param>
    /// <returns>还有次数时带着剩余次数，用完时是次数用尽的错误</returns>
    private async Task<Error> RecordFailureAsync(SysUserSession session, StepUpMethod method, InvocationContext context)
    {
        var cancellationToken = context.CancellationToken;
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
            var remaining = MessageArguments.Of(("remaining", SessionLockReasons.MaxStepUpAttempts - attempts));
            return method == StepUpMethod.Password
                ? Error.Denied(IdentityErrors.StepUpPasswordInvalid, IdentityMessages.StepUpPasswordInvalid, remaining)
                : Error.Denied(IdentityErrors.StepUpCodeInvalid, IdentityMessages.StepUpCodeInvalid, remaining);
        }

        // 吊销已在调用之外提交；门禁缓存的失效推到本次调用的工作单元结束之后（调用随即以失败结束）
        await gate.InvalidateAsync(sessionId, cancellationToken).ConfigureAwait(false);
        await notices.StepUpExhaustedAsync(session, context).ConfigureAwait(false);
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
    /// <param name="channel">渠道</param>
    /// <returns>用途，邮箱与手机号分开</returns>
    public static string Purpose(ContactChannel channel) => "step-up:" + LoginMethods.Of(channel);

    /// <summary>
    /// 核对并作废收到的码
    /// </summary>
    /// <remarks>
    /// 码记的是发到哪里：发码之后联系方式被改过，同样当作码错
    /// </remarks>
    /// <param name="codes">邮件与短信验证码</param>
    /// <param name="user">账号</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">用户输入的码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>码对且联系方式没换过为真</returns>
    public static async Task<bool> ConsumeAsync(VerificationCodes codes, SysUser user, ContactChannel channel, string code, CancellationToken cancellationToken)
    {
        var consumed = await codes.ConsumeAsync(Purpose(channel), user.Id.ToString("N"), code, cancellationToken).ConfigureAwait(false);
        return consumed.TryGetValue(out var target) && Contacts.SameAs(channel, Contacts.Current(user, channel), target);
    }
}
