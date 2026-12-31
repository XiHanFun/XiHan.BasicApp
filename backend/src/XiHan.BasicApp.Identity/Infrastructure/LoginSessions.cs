// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Operations.Auth;
using XiHan.BasicApp.Identity.Operations.Users;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 登录完成：开会话并签发令牌对
/// </summary>
/// <remarks>
/// 作用域服务。密码登录与两步验证的最后一步共用——清零失败计数与锁定、记最近登录、开会话、取角色并签发令牌对
/// 会话记下客户端地址与 User-Agent，最近一次认证时间即此刻（令牌的 <c>auth_time</c>），凭可信设备免了第二步的不记（第一个敏感操作即要二次验证）；会话从登录起最多存活 <see cref="IdentityOptions.SessionMaxLifetime"/>；登录日志补上会话 ID。开会话之前先过登录守卫（<see cref="ILoginGuard"/>，Access 按登录时机的访问策略判定），被拒绝时什么都不写
/// 用密码登录时按系统参数 <see cref="PasswordSettings.ConfigKey"/>：密码由他人设置且打开了强制改密，或密码超过有效期，会话一开即锁定到改密为止并提醒本人（验证码、通行密钥与第三方登录不走这一步）
/// 账号被要求开启双因素（<see cref="TwoFactorEnforcement"/>）而还没开时，不论怎么登录，会话一开即锁定到开启为止；同时要先改密的先锁改密，改完再锁这一种
/// 按设备 Cookie 登记这台设备（<see cref="UserDevices"/>），过完第二步时勾了记住即开始信任它。提醒只提醒、不踢：新设备、异地、其他设备或登录成功（<see cref="SecurityNotices.LoginAsync"/>），用恢复码登录的另有一条
/// 平台的单设备登录（<see cref="SingleDeviceLogin"/>）或用户的登录策略（不允许多端、限设备数）挤掉的会话也算别的设备：先收到这条提醒，再被吊销并强制下线
/// 提醒在会失败的读取之后、第一次写入之前发出，登录提醒排在改密提醒之前：跨侧的投递另起一次那一侧的调用、独立提交，前面有本次调用的写入时 SQLite 上会等自己的写锁，提醒也就丢了。登录方式自己要写的（第三方资料、签名计数）因此经 <c>firstWrite</c> 交进来，不在调用之前写
/// </remarks>
/// <param name="accounts">账号域服务</param>
/// <param name="users">用户仓储</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="sessions">会话仓储</param>
/// <param name="issuer">令牌签发器</param>
/// <param name="guards">登录守卫</param>
/// <param name="activators">会话角色激活（令牌只带激活的角色）</param>
/// <param name="options">身份配置</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源</param>
/// <param name="notices">发给本人的安全通知（登录提醒、改密提醒）</param>
/// <param name="enforcement">强制双因素的判定</param>
/// <param name="devices">登录过的设备与可信设备</param>
public sealed class LoginSessions(
    UserAccountService accounts,
    IRepository<SysUser, Guid> users,
    IRepository<SysUserSecurity, Guid> securities,
    IRepository<SysUserSession, Guid> sessions,
    AccessTokenIssuer issuer,
    IEnumerable<ILoginGuard> guards,
    IEnumerable<ISessionRoleActivator> activators,
    IdentityOptions options,
    IIdGenerator<Guid> ids,
    TimeProvider clock,
    SecurityNotices notices,
    TwoFactorEnforcement enforcement,
    UserDevices devices)
{
    /// <summary>
    /// 为已通过全部验证的账号开会话
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="security">账号安全（本方法写回清零的计数与锁定）</param>
    /// <param name="tenantId">登录的上下文；平台为 <see langword="null"/></param>
    /// <param name="tenantName">上下文的显示名</param>
    /// <param name="log">本次调用登记的登录日志</param>
    /// <param name="context">调用上下文</param>
    /// <param name="byPassword">这次登录是不是凭密码（验证码、第三方登录不是）</param>
    /// <param name="trustedDevice">开了双因素、凭可信设备免了第二步</param>
    /// <param name="rememberDays">过完第二步、本人勾了记住这台设备时信任的天数；0 即不记住</param>
    /// <param name="recoveryCodesLeft">第二步用了恢复码时还剩几个；没用为 <see langword="null"/></param>
    /// <param name="firstWrite">登录方式自己要写库的，提醒都发完之后最先写；失败即不开会话</param>
    /// <returns>令牌对与账号信息；守卫拒绝、参数读不出或写入失败时返回失败</returns>
    public async Task<Result<TokenResponse>> StartAsync(SysUser user, SysUserSecurity security, string? tenantId, string? tenantName, LoginLogEntry log, InvocationContext context, bool byPassword = false, bool trustedDevice = false, int rememberDays = 0, int? recoveryCodesLeft = null, Func<ValueTask<Result>>? firstWrite = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(context);
        // 先过登录守卫，被拒绝时什么都还没写
        var roles = await accounts.RolesOfAsync(user.Id, tenantId, context.CancellationToken).ConfigureAwait(false);
        var guarded = await guards.CheckAllAsync(new LoginAttempt(tenantId ?? TenantIds.Platform, user.Id, user.UserName, roles), context).ConfigureAwait(false);
        if (guarded.IsFailure)
        {
            return guarded.Error!;
        }

        var now = clock.GetUtcNow();
        var mustChange = false;
        int? expiredAfterDays = null;
        // 只有凭密码登录才看密码：别人设的要强制改，或用过了有效期，两种都要求先改密
        if (byPassword)
        {
            var configured = await PasswordSettings.ReadAsync(context).ConfigureAwait(false);
            if (!configured.TryGetValue(out var settings))
            {
                return configured.Error!;
            }

            mustChange = security.MustChangePassword && settings.ForceChange;
            expiredAfterDays = !mustChange && settings.IsExpired(security.PasswordChangedAt, now) ? settings.ExpiryDays : null;
        }

        var locked = mustChange || expiredAfterDays.HasValue;
        var enroll = false;
        // 还没开双因素的，看这个账号是不是被要求开启
        if (!security.TwoFactorEnabled)
        {
            var required = await enforcement.RequiredAsync(user.Id, tenantId, roles, context).ConfigureAwait(false);
            if (!required.TryGetValue(out enroll))
            {
                return required.Error!;
            }
        }

        // 一个会话只有一种锁：改密与开双因素都要时先锁改密，改完再锁另一种
        var lockReason = locked ? SessionLockReasons.PasswordChangeRequired : enroll ? SessionLockReasons.TwoFactorEnrollmentRequired : null;
        var session = new SysUserSession
        {
            Id = ids.NewId(),
            UserId = user.Id,
            ActiveTenantId = tenantId,
            IssuedAt = now,
            AuthenticatedAt = trustedDevice ? null : now,
            RefreshExpiresAt = options.RefreshExpiryOf(now, now),
            IpAddress = SessionClient.AddressOf(context),
            ClientInfo = SessionClient.AgentOf(context),
            LockReason = lockReason,
            LockedAt = lockReason is null ? null : now,
            SecurityStamp = security.SecurityStamp,
        };
        var refreshToken = RefreshTokens.Issue(session, now);
        SessionClient.Describe(session, context);
        // 平台的单设备登录开关：读不出就不让登录，这时还没发提醒、没写库
        var enforcedByPlatform = await SingleDeviceLogin.ReadAsync(context).ConfigureAwait(false);
        if (!enforcedByPlatform.TryGetValue(out var singleDevice))
        {
            return enforcedByPlatform.Error!;
        }

        // 趁新会话还没写入，先查出别的设备会话、要挤掉的和这台设备登没登录过
        var others = await accounts.DevicesOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        var surplus = UserAccountService.SurplusOf(security, others, singleDevice);
        var device = await devices.LookupAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        // 提醒都赶在第一次写入之前发：先是新的登录，再是用了恢复码，最后是要改密
        await notices.LoginAsync(user, session, device, others, context).ConfigureAwait(false);
        if (recoveryCodesLeft is { } left)
        {
            await notices.RecoveryCodeUsedAsync(user, session, left, context).ConfigureAwait(false);
        }

        if (mustChange)
        {
            await notices.PasswordChangeRequiredAsync(user, tenantId, context).ConfigureAwait(false);
        }
        else if (expiredAfterDays is { } days)
        {
            await notices.PasswordExpiredAsync(user, tenantId, days, context).ConfigureAwait(false);
        }

        // 从这里开始写库，先写登录方式自己的
        if (firstWrite is not null)
        {
            var written = await firstWrite().ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written.Error!;
            }
        }

        // 登录成功，清掉失败计数与锁定，记下最近登录
        security.FailedAccessCount = 0;
        security.LockoutEndAt = null;
        var securityUpdated = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
        if (securityUpdated.IsFailure)
        {
            return securityUpdated.Error!;
        }

        user.LastLoginAt = now;
        user.LastLoginIp = SessionClient.AddressOf(context);
        var userUpdated = await users.UpdateAsync(user, context.CancellationToken).ConfigureAwait(false);
        if (userUpdated.IsFailure)
        {
            return userUpdated.Error!;
        }

        var added = await sessions.AddAsync(session, context.CancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 新会话写入之后，吊销登录策略挤掉的旧会话，再登记这台设备
        var enforced = await accounts.EnforceLoginPolicyAsync(surplus, context.CancellationToken).ConfigureAwait(false);
        if (enforced.IsFailure)
        {
            return enforced.Error!;
        }

        var recorded = await devices.RecordAsync(user.Id, device, session, security, rememberDays, context.CancellationToken).ConfigureAwait(false);
        if (recorded.IsFailure)
        {
            return recorded.Error!;
        }

        // 登录日志补上会话 ID；令牌只带这个会话激活的角色
        log.SessionId = session.Id;
        var active = await activators.StartAsync(session.Id, user.Id, session.ActiveTenantId, roles, context).ConfigureAwait(false);
        var access = issuer.Issue(user, session, active);
        return new TokenResponse(access.Token, access.ExpiresAt, refreshToken, session.RefreshExpiresAt, session.Id, session.ActiveTenantId, locked, UserResponse.From(user), tenantName, TwoFactorEnrollmentRequired: session.IsTwoFactorEnrollmentRequired());
    }
}
