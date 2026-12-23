// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Operations.Users;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Auth;

/// <summary>
/// 刷新令牌：轮换刷新令牌并签发新的访问令牌
/// </summary>
/// <remarks>
/// 匿名操作。按散列找到有效会话，轮换刷新令牌、顺延会话有效期，签发新的访问令牌。会话已吊销、过期或签发时的安全戳已换新即 <c>IDENTITY_DENIED_001</c>，客户端重新登录；来源地址不在账号的登录 IP 白名单里即 <c>IDENTITY_DENIED_030</c>；会话以成员身份所在的租户里，成员关系被移除或到期即 <c>IDENTITY_DENIED_006</c>
/// 续签不是认证：新令牌的 <c>auth_time</c> 沿用会话记下的最近一次认证时间（登录或二次验证），不刷新它
/// 模仿会话只换令牌不顺延：到期时间在发起时定死，新令牌也不超过它（模仿时长可以比访问令牌长，所以让刷新，但续不了期）
/// 作废的旧令牌再来即令牌被复制过：凭令牌的家族认出有效会话，吊销它（<c>refresh-reused</c>）、记登录日志并提醒本人，调用方照样只拿到 <c>IDENTITY_DENIED_001</c>；刚作废的上一枚在宽限期内（<see cref="IdentityOptions.RefreshReuseGrace"/>）再来只拒绝
/// </remarks>
/// <param name="accounts">账号域服务</param>
/// <param name="users">用户仓储</param>
/// <param name="sessions">会话仓储</param>
/// <param name="issuer">令牌签发器</param>
/// <param name="options">身份配置</param>
/// <param name="clock">时间源</param>
/// <param name="tenants">框架租户目录：会话所属租户已停用或已删即不再续签</param>
/// <param name="activators">会话角色激活（令牌只带激活的角色）</param>
/// <param name="memberships">成员关系（Tenancy 实现）：会话在成员租户里时，成员关系被移除或到期即不再续签</param>
/// <param name="gate">会话门禁（吊销之后让缓存失效）</param>
/// <param name="parties">外部主体目录（外部账号核对主体）</param>
/// <param name="scopes">作用域工厂（调用之外提交吊销）</param>
/// <param name="notices">发给本人的安全通知</param>
[Operation(Id, Expose = Expose.Http)]
public sealed class Refresh(
    UserAccountService accounts,
    IRepository<SysUser, Guid> users,
    IRepository<SysUserSession, Guid> sessions,
    AccessTokenIssuer issuer,
    IdentityOptions options,
    TimeProvider clock,
    ITenantStore tenants,
    IEnumerable<ISessionRoleActivator> activators,
    IEnumerable<ITenantMembershipResolver> memberships,
    SessionGate gate,
    IExternalPartyDirectory parties,
    IServiceScopeFactory scopes,
    SecurityNotices notices) : IOperation<RefreshRequest, TokenResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "auth.refresh";

    /// <summary>
    /// 作废的令牌被再次使用时会话的吊销原因
    /// </summary>
    public const string ReusedRevokeReason = "refresh-reused";

    /// <summary>
    /// 作废的令牌被再次使用时登录日志的说明
    /// </summary>
    public const string ReusedDetail = "RefreshTokenReused";

    /// <inheritdoc />
    public async ValueTask<Result<TokenResponse>> HandleAsync(RefreshRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var now = clock.GetUtcNow();
        var hash = RefreshTokens.Hash(request.RefreshToken);
        var matches = await sessions.ListAsync(EntityQuery.All<SysUserSession>().Where(new Specification<SysUserSession>(s => s.RefreshTokenHash == hash)).Page(0, 1), context.CancellationToken).ConfigureAwait(false);
        // 不是任何会话的当前令牌：可能是伪造的，也可能是作废的旧令牌又被拿来用，另行判定
        if (matches.Count == 0)
        {
            return await RejectRetiredAsync(request.RefreshToken, hash, now, context).ConfigureAwait(false);
        }

        if (!matches[0].IsActive(now))
        {
            return Error.Denied(IdentityErrors.SessionInvalid, IdentityMessages.SessionInvalid);
        }

        var session = matches[0];
        // 认出会话之后才记登录日志（拿着无效令牌的调用不记）；落在会话当前所在的一侧
        var log = new LoginLogEntry(LoginEvent.Refresh) { TenantId = session.ActiveTenantId ?? TenantIds.Platform, UserId = session.UserId, SessionId = session.Id, ImpersonatorUserId = session.ImpersonatorUserId };
        context.AddAuditLog(log);
        string? tenantName = null;
        if (session.ActiveTenantId is { } tenantId)
        {
            var directory = await TenantDirectoryGate.CheckAsync(tenants, tenantId, clock.GetUtcNow(), context.CancellationToken).ConfigureAwait(false);
            if (!directory.TryGetValue(out var info))
            {
                return directory.Error!;
            }

            tenantName = info.DisplayName;
        }

        // 模仿会话随发起人的原会话一起失效，续签前再核一次
        string? impersonator = null;
        var operatorId = session.UserId;
        if (session.ImpersonatorSessionId is { } originId)
        {
            if (!(await sessions.FindAsync(originId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var origin) || !origin.IsActive(now))
            {
                return Error.Denied(IdentityErrors.SessionInvalid, IdentityMessages.SessionInvalid);
            }

            operatorId = origin.UserId;
            if (session.ImpersonatorUserId is { } actorId && (await users.FindAsync(actorId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var actor))
            {
                impersonator = actor.UserName;
            }
        }

        if (!(await users.FindAsync(session.UserId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || user.Status != UserStatus.Active)
        {
            return Error.Denied(IdentityErrors.AccountUnavailable, IdentityMessages.AccountUnavailable, MessageArguments.Of(("status", user?.Status.ToString() ?? "Deleted")));
        }

        log.UserName = user.UserName;
        log.AccountTenantId = user.HomeTenantId;
        // 外部账号与登录时一样核对：主体停用、换了一侧或主账号停用即不再续签
        if (user.ExternalPartyId is { } partyId)
        {
            var allowed = ExternalPartyLoginGuard.Check(await parties.FindAsync(partyId, context.CancellationToken).ConfigureAwait(false), user.Id, session.ActiveTenantId ?? TenantIds.Platform);
            if (allowed.IsFailure)
            {
                return allowed.Error!;
            }
        }

        var security = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!security.TryGetValue(out var stamp))
        {
            return security.Error!;
        }

        // 签发之后账号的安全戳换过（改密、开关双因素等），这个会话不再认
        if (!session.MatchesStamp(stamp))
        {
            return Error.Denied(IdentityErrors.SessionInvalid, IdentityMessages.SessionInvalid);
        }

        // 来源地址要在登录 IP 白名单里；模仿会话在操作的是发起人，看他的名单
        var guarded = operatorId == user.Id ? stamp : null;
        if (guarded is null)
        {
            var actorSecurity = await accounts.SecurityOfAsync(operatorId, context.CancellationToken).ConfigureAwait(false);
            if (!actorSecurity.TryGetValue(out guarded))
            {
                return actorSecurity.Error!;
            }
        }

        var allowedAddress = LoginIpAllowListService.Check(LoginIpAllowListService.EffectiveOf(guarded, options), context);
        if (allowedAddress.IsFailure)
        {
            return allowedAddress.Error!;
        }

        // 以成员身份所在的租户（非注册地、非模仿）：成员关系移除或到期即不再续签
        if (session.ActiveTenantId is { } memberTenant && session.ImpersonatorUserId is null && !string.Equals(user.HomeTenantId, memberTenant, StringComparison.Ordinal) && !await CanEnterAsync(memberTenant, user.Id, context.CancellationToken).ConfigureAwait(false))
        {
            return Error.Denied(IdentityErrors.TenantNotAccessible, IdentityMessages.TenantNotAccessible, MessageArguments.Of(("tenantId", memberTenant)));
        }

        // 轮换：旧刷新令牌立即失效；会话有效期按滑动口径顺延（不越过会话的最长存活时间），模仿会话不顺延
        var refreshToken = RefreshTokens.Issue(session, now);
        session.LastSeenAt = now;
        if (session.ImpersonatorUserId is null)
        {
            session.RefreshExpiresAt = options.RefreshExpiryOf(session.IssuedAt, now);
        }

        var updated = await sessions.UpdateAsync(session, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 角色在每次刷新时重算：角色指派的变化最迟在下一次刷新生效；激活集沿用并按当前的动态职责分离规则重新核对
        var roles = await accounts.RolesOfAsync(user.Id, session.ActiveTenantId, context.CancellationToken).ConfigureAwait(false);
        var active = await activators.RefreshAsync(session.Id, user.Id, session.ActiveTenantId, roles, context).ConfigureAwait(false);
        var access = issuer.Issue(user, session, active);
        return new TokenResponse(access.Token, access.ExpiresAt, refreshToken, session.RefreshExpiresAt, session.Id, session.ActiveTenantId, session.IsPasswordChangeRequired(), UserResponse.From(user), tenantName, impersonator, session.IsTwoFactorEnrollmentRequired());
    }

    /// <summary>
    /// 拒绝不是当前的刷新令牌，作废的旧令牌再来即吊销会话
    /// </summary>
    /// <remarks>
    /// 认得出是某个有效会话作废的旧令牌，即令牌被复制过
    /// 家族认不出（伪造、会话已清掉）、会话已失效，或是刚作废的上一枚还在宽限期内（两处同时刷新、响应丢了重发），都只拒绝
    /// 本次调用以失败结束、会整体回滚，所以吊销在调用之外提交；登录日志无论成败都记，提醒另起一次调用提交
    /// </remarks>
    /// <param name="token">请求里的刷新令牌（明文）</param>
    /// <param name="hash">它的散列</param>
    /// <param name="now">现在</param>
    /// <param name="context">调用上下文</param>
    /// <returns>总是会话无效的错误，不向调用方透露是哪种情况</returns>
    private async Task<Error> RejectRetiredAsync(string token, string hash, DateTimeOffset now, InvocationContext context)
    {
        var denied = Error.Denied(IdentityErrors.SessionInvalid, IdentityMessages.SessionInvalid);
        // 靠令牌的家族段认会话；认不出，或会话已经失效，就没有什么要吊销的
        if (RefreshTokens.FamilyOf(token) is not { } family)
        {
            return denied;
        }

        var owners = await sessions.ListAsync(EntityQuery.All<SysUserSession>().Where(new Specification<SysUserSession>(s => s.RefreshFamily == family)).Page(0, 1), context.CancellationToken).ConfigureAwait(false);
        if (owners.Count == 0 || !owners[0].IsActive(now))
        {
            return denied;
        }

        var session = owners[0];
        // 刚作废的上一枚还在宽限期内：多半是两处同时刷新或响应丢了重发，不当作泄露
        if (string.Equals(hash, session.PreviousRefreshTokenHash, StringComparison.Ordinal) && session.RefreshRotatedAt is { } rotatedAt && now - rotatedAt <= options.RefreshReuseGrace)
        {
            return denied;
        }

        // 到这里即认定令牌被复制过：记登录日志、吊销会话、提醒本人
        var log = new LoginLogEntry(LoginEvent.Refresh) { TenantId = session.ActiveTenantId ?? TenantIds.Platform, UserId = session.UserId, SessionId = session.Id, ImpersonatorUserId = session.ImpersonatorUserId, Detail = ReusedDetail };
        if ((await users.FindAsync(session.UserId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user))
        {
            log.UserName = user.UserName;
            log.AccountTenantId = user.HomeTenantId;
        }

        context.AddAuditLog(log);
        var sessionId = session.Id;
        var written = await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            await unitOfWork.ConnectionFor(typeof(SysUserSession)).Updateable<SysUserSession>()
                .SetColumns(s => new SysUserSession { RevokedAt = now, RevokeReason = ReusedRevokeReason })
                .Where(s => s.Id == sessionId && !s.RevokedAt.HasValue)
                .ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, context.CancellationToken).ConfigureAwait(false);
        written.ThrowIfFailure();

        // 吊销已在调用之外提交；门禁缓存的失效推到本次调用的工作单元结束之后（调用随即以失败结束）
        await gate.InvalidateAsync(sessionId, context.CancellationToken).ConfigureAwait(false);
        await notices.RefreshReusedAsync(session, context).ConfigureAwait(false);
        return denied;
    }

    /// <summary>
    /// 用户能否以成员身份进入租户
    /// </summary>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="userId">用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>有生效的成员关系为真；没装 Tenancy 为假</returns>
    private async Task<bool> CanEnterAsync(string tenantId, Guid userId, CancellationToken cancellationToken)
    {
        foreach (var resolver in memberships)
        {
            if (await resolver.CanEnterAsync(tenantId, userId, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }
}
