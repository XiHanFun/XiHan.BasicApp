// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 发给账号本人的安全通知（作用域）
/// </summary>
/// <remarks>
/// 经 Contracts 的站内投递发一条安全通知（不看收件人的通知偏好，投递失败只记日志、不挡业务）。文案按收件人的界面语言，没存语言的按发起这次调用的区域
/// 通知落在收件人要去的那一侧：调用不在那一侧时（平台主体模仿租户里的人、匿名的登录调用、退出时通知别的侧）另起一次那一侧的调用，独立提交（调用自己的事务写不到那一侧），所以要在调用第一次写入之前调用，SQLite 上才不会等自己的写锁
/// 收件箱与推送都按侧，提醒别的设备时投到它们各自所在的一侧、每侧一条，那一侧在线的端实时收到
/// 安全提醒按系统参数 <see cref="SecurityAlertSettings.ConfigKey"/>：高危的在参数打开时一并发邮件（多侧投递只有一侧带邮件，免得一封提醒收几遍）；被动触发的同一账号同一类在冷却期内只发一条
/// 失败路径上的提醒（锁定、第二步连错、二次验证用完）另起一次调用独立提交，不随失败的调用回滚
/// </remarks>
/// <param name="deliveries">站内投递（Notification 实现）</param>
/// <param name="locales">用户的界面语言</param>
/// <param name="localizer">消息本地化</param>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="cache">共享缓存（提醒的冷却）</param>
/// <param name="logger">日志</param>
public sealed partial class SecurityNotices(IEnumerable<IInboxDelivery> deliveries, IUserLocales locales, IMessageLocalizer localizer, ITenantScopeRunner runner, ISharedCache cache, ILogger<SecurityNotices> logger)
{
    /// <summary>
    /// 模仿登录通知的业务类型
    /// </summary>
    public const string ImpersonationBusinessType = "auth.impersonation";

    /// <summary>
    /// 强制改密提醒的业务类型
    /// </summary>
    public const string PasswordChangeBusinessType = "auth.password-change-required";

    /// <summary>
    /// 添加通行密钥通知的业务类型
    /// </summary>
    public const string PasskeyAddedBusinessType = "auth.passkey-added";

    /// <summary>
    /// 登录成功通知的业务类型
    /// </summary>
    public const string LoginBusinessType = "auth.login";

    /// <summary>
    /// 账号在其他设备或新设备登录通知的业务类型
    /// </summary>
    public const string LoginElsewhereBusinessType = "auth.login-elsewhere";

    /// <summary>
    /// 账号在其他设备退出登录通知的业务类型
    /// </summary>
    public const string LogoutElsewhereBusinessType = "auth.logout-elsewhere";

    /// <summary>
    /// 管理员强制下线通知的业务类型
    /// </summary>
    public const string SessionRevokedBusinessType = "auth.session-revoked";

    /// <summary>
    /// 密码已修改通知的业务类型
    /// </summary>
    public const string PasswordChangedBusinessType = "auth.password-changed";

    /// <summary>
    /// 用户名已修改通知的业务类型
    /// </summary>
    public const string UserNameChangedBusinessType = "auth.username-changed";

    /// <summary>
    /// 绑定第三方账号通知的业务类型
    /// </summary>
    public const string ExternalLinkedBusinessType = "auth.external-linked";

    /// <summary>
    /// 开放接口凭证变更通知的业务类型
    /// </summary>
    public const string ApiCredentialBusinessType = "auth.api-credential";

    /// <summary>
    /// 账号锁定提醒的业务类型
    /// </summary>
    public const string LockedOutBusinessType = "auth.locked-out";

    /// <summary>
    /// 第二步连错提醒的业务类型
    /// </summary>
    public const string TwoFactorFailedBusinessType = "auth.two-factor-failed";

    /// <summary>
    /// 二次验证用完、会话被吊销提醒的业务类型
    /// </summary>
    public const string StepUpExhaustedBusinessType = "auth.step-up-exhausted";

    /// <summary>
    /// 作废的刷新令牌被再次使用、会话被吊销提醒的业务类型
    /// </summary>
    public const string RefreshReusedBusinessType = "auth.refresh-reused";

    /// <summary>
    /// 异地登录提醒的业务类型
    /// </summary>
    public const string NewLocationBusinessType = "auth.login-new-location";

    /// <summary>
    /// 双因素与恢复码变更提醒的业务类型
    /// </summary>
    public const string TwoFactorChangedBusinessType = "auth.two-factor-changed";

    /// <summary>
    /// 用恢复码登录提醒的业务类型
    /// </summary>
    public const string RecoveryCodeUsedBusinessType = "auth.recovery-code-used";

    /// <summary>
    /// 管理员处置账号（重置密码或双因素、锁定、停用、取消可信设备）提醒的业务类型
    /// </summary>
    public const string AdminActionBusinessType = "auth.admin-action";

    /// <summary>
    /// 找回密码完成提醒的业务类型
    /// </summary>
    public const string PasswordRecoveredBusinessType = "auth.password-recovered";

    /// <summary>
    /// 解绑第三方账号提醒的业务类型
    /// </summary>
    public const string ExternalUnlinkedBusinessType = "auth.external-unlinked";

    /// <summary>
    /// 删除通行密钥提醒的业务类型
    /// </summary>
    public const string PasskeyDeletedBusinessType = "auth.passkey-deleted";

    /// <summary>
    /// 个人中心的前端路由
    /// </summary>
    public const string ProfileLink = "/profile";

    /// <summary>
    /// 「不是我」的前端路由
    /// </summary>
    /// <remarks>
    /// 个人中心的登录设备页，打开即问要不要下线其他设备、取消全部可信设备（<c>profile.secure-account</c>）再改密
    /// </remarks>
    public const string NotMeLink = "/profile?tab=devices&notMe=1";

    /// <summary>
    /// 告诉被模仿者有人以他的身份登录
    /// </summary>
    /// <remarks>
    /// 参数 <see cref="ImpersonationSettings.NotifyTarget"/> 关着即不发
    /// </remarks>
    /// <param name="target">被模仿者</param>
    /// <param name="actor">发起人</param>
    /// <param name="targetTenant">模仿会话所在的租户；平台为 <see langword="null"/></param>
    /// <param name="settings">模仿登录的参数</param>
    /// <param name="context">调用上下文</param>
    public Task ImpersonationAsync(SysUser target, SysUser actor, string? targetTenant, ImpersonationSettings settings, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(settings);
        return !settings.NotifyTarget
            ? Task.CompletedTask
            : DeliverAsync(target.Id, targetTenant, IdentityMessages.ImpersonationNoticeTitle, IdentityMessages.ImpersonationNoticeContent, [("actor", actor.UserName), ("minutes", settings.SessionMinutes)], link: null, ImpersonationBusinessType, actor.Id, context);
    }

    /// <summary>
    /// 提醒账号本人要先改密
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="tenant">登录的上下文；平台为 <see langword="null"/></param>
    /// <param name="context">调用上下文</param>
    public Task PasswordChangeRequiredAsync(SysUser user, string? tenant, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        return DeliverAsync(user.Id, tenant, IdentityMessages.PasswordChangeNoticeTitle, IdentityMessages.PasswordChangeNoticeContent, [], ProfileLink, PasswordChangeBusinessType, user.Id, context);
    }

    /// <summary>
    /// 提醒账号本人密码已过期、要先改密
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="tenant">登录的上下文；平台为 <see langword="null"/></param>
    /// <param name="days">密码有效天数</param>
    /// <param name="context">调用上下文</param>
    public Task PasswordExpiredAsync(SysUser user, string? tenant, int days, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        return DeliverAsync(user.Id, tenant, IdentityMessages.PasswordExpiredNoticeTitle, IdentityMessages.PasswordExpiredNoticeContent, [("days", days)], ProfileLink, PasswordChangeBusinessType, user.Id, context);
    }

    /// <summary>
    /// 告诉账号本人添加了一个通行密钥
    /// </summary>
    /// <remarks>
    /// 本人在当前上下文里添加，通知落在同一侧、随调用的事务提交
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="passkey">添加的通行密钥</param>
    /// <param name="context">调用上下文</param>
    public Task PasskeyAddedAsync(SysUser user, SysUserPasskey passkey, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(passkey);
        return DeliverHereAsync(user.Id, IdentityMessages.PasskeyAddedNoticeTitle, IdentityMessages.PasskeyAddedNoticeContent, [("name", passkey.Name)], PasskeyAddedBusinessType, passkey.Id, context);
    }

    /// <summary>
    /// 告诉账号本人有一次新的登录
    /// </summary>
    /// <remarks>
    /// 这台设备没登录过这个账号（账号第一次登记设备不算）即「新设备登录」：高危，冷却期外一并发邮件，别处没登录着也发；
    /// 登录过、但地点与它上次登录的不同即「异地登录」；都不是时，别的设备上还登录着即「其他设备登录」，否则只在新会话这一侧记一条「登录成功」
    /// 新设备、异地与其他设备的提醒投到别的设备会话所在的各侧（别处没登录着即新会话这一侧）；正文带新登录的浏览器、系统、IP 与地点，业务 ID 是新会话，链接到「不是我」
    /// 在调用第一次写入之前、新会话还没写入时调用
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="session">新会话</param>
    /// <param name="device">登录前查到的设备</param>
    /// <param name="others">账号别的设备会话（这次被登录策略挤掉的也在内，它们随后收到强制下线）</param>
    /// <param name="context">调用上下文</param>
    public async Task LoginAsync(SysUser user, SysUserSession session, DeviceLookup device, IReadOnlyCollection<SysUserSession> others, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(others);
        (string Name, object? Value)[] arguments = [("client", ClientOf(session))];
        // 投到别的设备所在的各侧；别处都没登录着，就投到新会话这一侧
        IEnumerable<string?> sides = others.Count == 0 ? [session.ActiveTenantId] : others.Select(static s => s.ActiveTenantId);
        // 新设备登录最要紧，先判断；冷却期里不重复发这一条，往下按普通的登录提醒
        if (device.IsNewDevice && await AlertAsync(user.Id, "new-device", context).ConfigureAwait(false) is { } fresh)
        {
            await DeliverToSidesAsync(user.Id, sides, IdentityMessages.NewDeviceNoticeTitle, IdentityMessages.NewDeviceNoticeContent, arguments, NotMeLink, LoginElsewhereBusinessType, session.Id, context, fresh.Email).ConfigureAwait(false);
            return;
        }

        // 登录过的设备换了地点：两次的地点都知道且不同才算异地
        if (device.Current is { Location: { Length: > 0 } previous } && session.Location is { Length: > 0 } location && !string.Equals(previous, location, StringComparison.Ordinal)
            && await AlertAsync(user.Id, "new-location", context).ConfigureAwait(false) is not null)
        {
            await DeliverToSidesAsync(user.Id, sides, IdentityMessages.NewLocationNoticeTitle, IdentityMessages.NewLocationNoticeContent, [.. arguments, ("previous", previous)], NotMeLink, NewLocationBusinessType, session.Id, context).ConfigureAwait(false);
            return;
        }

        // 别处没登录着，只给新会话这一侧记一条登录成功
        if (others.Count == 0)
        {
            await DeliverAsync(user.Id, session.ActiveTenantId, IdentityMessages.LoginNoticeTitle, IdentityMessages.LoginNoticeContent, arguments, NotMeLink, LoginBusinessType, session.Id, context).ConfigureAwait(false);
            return;
        }

        // 别的设备上还登录着，告诉它们有一次新的登录
        await DeliverToSidesAsync(user.Id, sides, IdentityMessages.LoginElsewhereNoticeTitle, IdentityMessages.LoginElsewhereNoticeContent, arguments, NotMeLink, LoginElsewhereBusinessType, session.Id, context).ConfigureAwait(false);
    }

    /// <summary>
    /// 告诉账号本人这次是用恢复码登录的
    /// </summary>
    /// <remarks>
    /// 高危：一并发邮件，正文带还剩几个恢复码。落在新会话这一侧，在调用第一次写入之前调用
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="session">新会话</param>
    /// <param name="remaining">还剩几个恢复码</param>
    /// <param name="context">调用上下文</param>
    public async Task RecoveryCodeUsedAsync(SysUser user, SysUserSession session, int remaining, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(session);
        if (await AlertAsync(user.Id, category: null, context).ConfigureAwait(false) is { } settings)
        {
            await DeliverAsync(user.Id, session.ActiveTenantId, IdentityMessages.RecoveryCodeUsedNoticeTitle, IdentityMessages.RecoveryCodeUsedNoticeContent, [("client", ClientOf(session)), ("remaining", remaining)], NotMeLink, RecoveryCodeUsedBusinessType, session.Id, context, settings.Email).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人连续登录失败、账号已临时锁定
    /// </summary>
    /// <remarks>
    /// 高危、被动触发：冷却期外一并发邮件。在失败的调用里发出，另起一次调用独立提交
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="tenant">登录的上下文；平台为 <see langword="null"/></param>
    /// <param name="duration">锁定时长</param>
    /// <param name="context">调用上下文</param>
    public async Task LockedOutAsync(SysUser user, string? tenant, TimeSpan duration, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (await AlertAsync(user.Id, "locked-out", context).ConfigureAwait(false) is { } settings)
        {
            await DeliverAsync(user.Id, tenant, IdentityMessages.LockedOutNoticeTitle, IdentityMessages.LockedOutNoticeContent, [("client", ClientOf(context)), ("minutes", (int)Math.Ceiling(duration.TotalMinutes))], NotMeLink, LockedOutBusinessType, user.Id, context, settings.Email, detached: true).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人一次登录的第二步连错了几次
    /// </summary>
    /// <remarks>
    /// 第一步已经通过，说明密码（或验证码、第三方账号）可能已落到别人手里。高危、被动触发：冷却期外一并发邮件。在失败的调用里发出，另起一次调用独立提交
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="tenant">登录的上下文；平台为 <see langword="null"/></param>
    /// <param name="failures">这次登录第二步已输错的次数</param>
    /// <param name="context">调用上下文</param>
    public async Task TwoFactorFailedAsync(SysUser user, string? tenant, int failures, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (await AlertAsync(user.Id, "two-factor-failed", context).ConfigureAwait(false) is { } settings)
        {
            await DeliverAsync(user.Id, tenant, IdentityMessages.TwoFactorFailedNoticeTitle, IdentityMessages.TwoFactorFailedNoticeContent, [("client", ClientOf(context)), ("count", failures)], NotMeLink, TwoFactorFailedBusinessType, user.Id, context, settings.Email, detached: true).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人一个会话的二次验证连错用完、已被吊销
    /// </summary>
    /// <remarks>
    /// 高危、被动触发：冷却期外一并发邮件。在失败的调用里发出，另起一次调用独立提交
    /// </remarks>
    /// <param name="session">被吊销的会话</param>
    /// <param name="context">调用上下文</param>
    public async Task StepUpExhaustedAsync(SysUserSession session, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (await AlertAsync(session.UserId, "step-up-exhausted", context).ConfigureAwait(false) is { } settings)
        {
            await DeliverAsync(session.UserId, session.ActiveTenantId, IdentityMessages.StepUpExhaustedNoticeTitle, IdentityMessages.StepUpExhaustedNoticeContent, [("client", ClientOf(session))], NotMeLink, StepUpExhaustedBusinessType, session.Id, context, settings.Email, detached: true).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人一个会话作废的刷新令牌被再次使用、已被吊销
    /// </summary>
    /// <remarks>
    /// 高危、被动触发：冷却期外一并发邮件。在失败的调用（匿名的 <c>auth.refresh</c>）里发出，另起一次调用独立提交
    /// 模仿会话不发：令牌在发起人手里，提醒被模仿的人没有用
    /// </remarks>
    /// <param name="session">被吊销的会话</param>
    /// <param name="context">调用上下文</param>
    public async Task RefreshReusedAsync(SysUserSession session, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.ImpersonatorUserId is null && await AlertAsync(session.UserId, "refresh-reused", context).ConfigureAwait(false) is { } settings)
        {
            await DeliverAsync(session.UserId, session.ActiveTenantId, IdentityMessages.RefreshReusedNoticeTitle, IdentityMessages.RefreshReusedNoticeContent, [("client", ClientOf(session))], NotMeLink, RefreshReusedBusinessType, session.Id, context, settings.Email, detached: true).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人有一台设备退出了登录
    /// </summary>
    /// <remarks>
    /// 投到退出的这一侧与账号别的设备会话所在的各侧，正文带退出的那台设备；推送按记下的顺序发出，退出的这台设备的实时连接要先断开，否则它自己也会弹出这条提醒
    /// 在调用第一次写入之前调用
    /// </remarks>
    /// <param name="session">退出的会话</param>
    /// <param name="others">账号别的设备会话</param>
    /// <param name="context">调用上下文</param>
    public Task LogoutAsync(SysUserSession session, IReadOnlyCollection<SysUserSession> others, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(others);
        return DeliverToSidesAsync(session.UserId, [session.ActiveTenantId, .. others.Select(static s => s.ActiveTenantId)], IdentityMessages.LogoutNoticeTitle, IdentityMessages.LogoutNoticeContent, [("client", ClientOf(session))], ProfileLink, LogoutElsewhereBusinessType, session.Id, context);
    }

    /// <summary>
    /// 告诉账号本人管理员强制下线了他的一个会话
    /// </summary>
    /// <remarks>
    /// 被下线的端先收到强制下线并断开，这条留在那一侧的收件箱里，同一侧别的端实时收到；正文带那台设备与管理员填的原因
    /// </remarks>
    /// <param name="session">被下线的会话（与调用在同一侧）</param>
    /// <param name="reason">管理员填的原因；没填为 <see langword="null"/></param>
    /// <param name="context">调用上下文</param>
    public Task SessionRevokedAsync(SysUserSession session, string? reason, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(session);
        return reason is null
            ? DeliverAsync(session.UserId, session.ActiveTenantId, IdentityMessages.SessionRevokedNoticeTitle, IdentityMessages.SessionRevokedNoticeContent, [("client", ClientOf(session))], ProfileLink, SessionRevokedBusinessType, session.Id, context)
            : DeliverAsync(session.UserId, session.ActiveTenantId, IdentityMessages.SessionRevokedNoticeTitle, IdentityMessages.SessionRevokedNoticeContentWithReason, [("client", ClientOf(session)), ("reason", reason)], ProfileLink, SessionRevokedBusinessType, session.Id, context);
    }

    /// <summary>
    /// 告诉账号本人密码改了
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="context">调用上下文</param>
    public Task PasswordChangedAsync(SysUser user, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        return DeliverHereAsync(user.Id, IdentityMessages.PasswordChangedNoticeTitle, IdentityMessages.PasswordChangedNoticeContent, [], PasswordChangedBusinessType, user.Id, context);
    }

    /// <summary>
    /// 告诉账号本人开启了一种双因素方式
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="method">开启的方式</param>
    /// <param name="context">调用上下文</param>
    public Task TwoFactorEnabledAsync(SysUser user, TwoFactorMethod method, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        return DeliverHereAsync(user.Id, IdentityMessages.TwoFactorEnabledNoticeTitle, IdentityMessages.TwoFactorEnabledNoticeContent, [("method", new Phrase(TwoFactorMethodKey(method)))], TwoFactorChangedBusinessType, user.Id, context);
    }

    /// <summary>
    /// 告诉账号本人关闭了一种双因素方式
    /// </summary>
    /// <remarks>
    /// 高危：一并发邮件
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="method">关闭的方式</param>
    /// <param name="context">调用上下文</param>
    public async Task TwoFactorDisabledAsync(SysUser user, TwoFactorMethod method, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (await AlertAsync(user.Id, category: null, context).ConfigureAwait(false) is { } settings)
        {
            await DeliverHereAsync(user.Id, IdentityMessages.TwoFactorDisabledNoticeTitle, IdentityMessages.TwoFactorDisabledNoticeContent, [("method", new Phrase(TwoFactorMethodKey(method)))], TwoFactorChangedBusinessType, user.Id, context, settings.Email, NotMeLink).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人重新生成了恢复码
    /// </summary>
    /// <remarks>
    /// 高危：一并发邮件
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="context">调用上下文</param>
    public async Task RecoveryCodesRegeneratedAsync(SysUser user, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (await AlertAsync(user.Id, category: null, context).ConfigureAwait(false) is { } settings)
        {
            await DeliverHereAsync(user.Id, IdentityMessages.RecoveryCodesRegeneratedNoticeTitle, IdentityMessages.RecoveryCodesRegeneratedNoticeContent, [], TwoFactorChangedBusinessType, user.Id, context, settings.Email, NotMeLink).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人管理员处置了他的账号
    /// </summary>
    /// <remarks>
    /// 管理员在当前上下文里做的，通知落在同一侧、随调用的事务提交。重置密码、重置双因素、锁定、停用是高危，一并发邮件；取消可信设备只发站内信
    /// </remarks>
    /// <param name="user">被处置的账号</param>
    /// <param name="action">处置</param>
    /// <param name="context">调用上下文</param>
    public async Task AdminActionAsync(SysUser user, AdminAction action, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        var (title, content) = action switch
        {
            AdminAction.PasswordReset => (IdentityMessages.AdminPasswordResetNoticeTitle, IdentityMessages.AdminPasswordResetNoticeContent),
            AdminAction.TwoFactorReset => (IdentityMessages.AdminTwoFactorResetNoticeTitle, IdentityMessages.AdminTwoFactorResetNoticeContent),
            AdminAction.Locked => (IdentityMessages.AdminLockedNoticeTitle, IdentityMessages.AdminLockedNoticeContent),
            AdminAction.Disabled => (IdentityMessages.AdminDisabledNoticeTitle, IdentityMessages.AdminDisabledNoticeContent),
            _ => (IdentityMessages.AdminTrustedDevicesRevokedNoticeTitle, IdentityMessages.AdminTrustedDevicesRevokedNoticeContent),
        };
        if (await AlertAsync(user.Id, category: null, context).ConfigureAwait(false) is { } settings)
        {
            await DeliverHereAsync(user.Id, title, content, [], AdminActionBusinessType, user.Id, context, settings.Email && action != AdminAction.TrustedDevicesRevoked).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人通过找回密码重设了密码
    /// </summary>
    /// <remarks>
    /// 高危：一并发邮件。找回密码是匿名调用，通知落在账号的注册地；在调用第一次写入之前调用
    /// </remarks>
    /// <param name="user">账号</param>
    /// <param name="context">调用上下文</param>
    public async Task PasswordRecoveredAsync(SysUser user, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (await AlertAsync(user.Id, category: null, context).ConfigureAwait(false) is { } settings)
        {
            // 注册地是平台的投到平台一侧，否则投到注册地租户
            var home = string.Equals(user.HomeTenantId, TenantIds.Platform, StringComparison.Ordinal) ? null : user.HomeTenantId;
            await DeliverAsync(user.Id, home, IdentityMessages.PasswordRecoveredNoticeTitle, IdentityMessages.PasswordRecoveredNoticeContent, [("client", ClientOf(context))], NotMeLink, PasswordRecoveredBusinessType, user.Id, context, settings.Email).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 告诉账号本人解绑了一个第三方账号
    /// </summary>
    /// <param name="binding">解除的绑定</param>
    /// <param name="provider">第三方登录方式的名字</param>
    /// <param name="context">调用上下文</param>
    public Task ExternalUnlinkedAsync(SysUserExternalLogin binding, string provider, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return DeliverHereAsync(binding.UserId, IdentityMessages.ExternalUnlinkedNoticeTitle, IdentityMessages.ExternalUnlinkedNoticeContent, [("provider", provider)], ExternalUnlinkedBusinessType, binding.Id, context);
    }

    /// <summary>
    /// 告诉账号本人删除了一个通行密钥
    /// </summary>
    /// <param name="passkey">删除的通行密钥</param>
    /// <param name="context">调用上下文</param>
    public Task PasskeyDeletedAsync(SysUserPasskey passkey, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(passkey);
        return DeliverHereAsync(passkey.UserId, IdentityMessages.PasskeyDeletedNoticeTitle, IdentityMessages.PasskeyDeletedNoticeContent, [("name", passkey.Name)], PasskeyDeletedBusinessType, passkey.Id, context);
    }

    /// <summary>
    /// 告诉账号本人用户名改了
    /// </summary>
    /// <param name="user">改过用户名的账号</param>
    /// <param name="context">调用上下文</param>
    public Task UserNameChangedAsync(SysUser user, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        return DeliverHereAsync(user.Id, IdentityMessages.UserNameChangedNoticeTitle, IdentityMessages.UserNameChangedNoticeContent, [("userName", user.UserName)], UserNameChangedBusinessType, user.Id, context);
    }

    /// <summary>
    /// 告诉账号本人绑定了一个第三方账号
    /// </summary>
    /// <param name="binding">绑定</param>
    /// <param name="provider">第三方登录方式的名字</param>
    /// <param name="context">调用上下文</param>
    public Task ExternalLinkedAsync(SysUserExternalLogin binding, string provider, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return DeliverHereAsync(binding.UserId, IdentityMessages.ExternalLinkedNoticeTitle, IdentityMessages.ExternalLinkedNoticeContent, [("provider", provider)], ExternalLinkedBusinessType, binding.Id, context);
    }

    /// <summary>
    /// 告诉账号本人新建了一个开放接口凭证
    /// </summary>
    /// <param name="credential">凭证</param>
    /// <param name="context">调用上下文</param>
    public Task ApiCredentialCreatedAsync(SysUserApiCredential credential, InvocationContext context)
        => ApiCredentialAsync(credential, IdentityMessages.ApiCredentialCreatedNoticeTitle, IdentityMessages.ApiCredentialCreatedNoticeContent, context);

    /// <summary>
    /// 告诉账号本人滚动了一个开放接口凭证的密钥
    /// </summary>
    /// <param name="credential">凭证</param>
    /// <param name="context">调用上下文</param>
    public Task ApiCredentialRotatedAsync(SysUserApiCredential credential, InvocationContext context)
        => ApiCredentialAsync(credential, IdentityMessages.ApiCredentialRotatedNoticeTitle, IdentityMessages.ApiCredentialRotatedNoticeContent, context);

    /// <summary>
    /// 告诉账号本人删除了一个开放接口凭证
    /// </summary>
    /// <param name="credential">凭证</param>
    /// <param name="context">调用上下文</param>
    public Task ApiCredentialDeletedAsync(SysUserApiCredential credential, InvocationContext context)
        => ApiCredentialAsync(credential, IdentityMessages.ApiCredentialDeletedNoticeTitle, IdentityMessages.ApiCredentialDeletedNoticeContent, context);

    /// <summary>
    /// 登录端的一行描述
    /// </summary>
    /// <remarks>
    /// 浏览器、系统、IP 与地点，都认不出时按收件人的语言写「未知设备」
    /// </remarks>
    /// <param name="session">会话</param>
    /// <returns>描述文本，或「未知设备」的消息键</returns>
    private static object ClientOf(SysUserSession session)
    {
        var client = string.Join(" · ", new[] { session.Browser, session.Os, session.IpAddress, session.Location }.Where(static part => !string.IsNullOrWhiteSpace(part)));
        return client.Length == 0 ? new Phrase(IdentityMessages.UnknownClient) : client;
    }

    /// <summary>
    /// 没有会话的调用从哪个端来
    /// </summary>
    /// <remarks>
    /// 登录失败、找回密码这些调用没有会话：按这次请求的地址与 User-Agent 解析
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>描述文本，或「未知设备」的消息键</returns>
    private static object ClientOf(InvocationContext context)
    {
        // 借一个不落库的会话来解析，描述的写法就与有会话时一致
        var probe = new SysUserSession { IpAddress = SessionClient.AddressOf(context), ClientInfo = SessionClient.AgentOf(context) };
        SessionClient.Describe(probe, context);
        return ClientOf(probe);
    }

    /// <summary>
    /// 双因素方式的名称
    /// </summary>
    /// <param name="method">方式</param>
    /// <returns>消息键，按收件人的语言译出</returns>
    private static string TwoFactorMethodKey(TwoFactorMethod method) => method switch
    {
        TwoFactorMethod.Email => IdentityMessages.TwoFactorMethodEmail,
        TwoFactorMethod.Phone => IdentityMessages.TwoFactorMethodPhone,
        TwoFactorMethod.RecoveryCode => IdentityMessages.TwoFactorMethodRecoveryCode,
        _ => IdentityMessages.TwoFactorMethodTotp,
    };

    /// <summary>
    /// 判断一条安全提醒发不发
    /// </summary>
    /// <remarks>
    /// 读参数（读不出即不发、记日志）；<paramref name="category"/> 不为空的是被动触发的，冷却期内不发、发了即开始冷却
    /// </remarks>
    /// <param name="userId">收件人</param>
    /// <param name="category">被动触发的类别；本人或管理员主动做的事为 <see langword="null"/></param>
    /// <param name="context">调用上下文</param>
    /// <returns>要发时是提醒的参数（看带不带邮件）；不发为 <see langword="null"/></returns>
    private async Task<SecurityAlertSettings?> AlertAsync(Guid userId, string? category, InvocationContext context)
    {
        // 没装 Notification，没有地方可投
        if (!deliveries.Any())
        {
            return null;
        }

        var read = await SecurityAlertSettings.ReadAsync(context).ConfigureAwait(false);
        if (!read.TryGetValue(out var settings))
        {
            LogSettingsInvalid(logger, read.Error!.Code, userId);
            return null;
        }

        // 主动做的事每次都发；冷却设为 0 时被动触发的也每次都发
        if (category is null || settings.CooldownMinutes == 0)
        {
            return settings;
        }

        // 冷却记在共享缓存里，按账号与类别各记各的：还没过期就不发，过期了才发并重新计时
        var key = new CacheKey($"identity:alert:{userId:N}:{category}");
        if ((await cache.GetAsync<string>(key, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return null;
        }

        await cache.SetAsync(key, category, CacheEntryOptions.Expires(settings.Cooldown), context.CancellationToken).ConfigureAwait(false);
        return settings;
    }

    /// <summary>
    /// 投一条开放接口凭证的变动通知
    /// </summary>
    /// <param name="credential">凭证</param>
    /// <param name="titleKey">标题的消息键</param>
    /// <param name="contentKey">正文的消息键</param>
    /// <param name="context">调用上下文</param>
    private Task ApiCredentialAsync(SysUserApiCredential credential, string titleKey, string contentKey, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(credential);
        return DeliverHereAsync(credential.UserId, titleKey, contentKey, [("name", credential.Name), ("appKey", credential.AppKey)], ApiCredentialBusinessType, credential.Id, context);
    }

    /// <summary>
    /// 投到调用所在的这一侧
    /// </summary>
    /// <remarks>
    /// 本人或管理员在当前上下文里做的事：通知落在同一侧、随调用的事务提交
    /// </remarks>
    /// <param name="userId">收件人</param>
    /// <param name="titleKey">标题的消息键</param>
    /// <param name="contentKey">正文的消息键</param>
    /// <param name="arguments">正文的参数</param>
    /// <param name="businessType">业务类型</param>
    /// <param name="businessId">业务 ID</param>
    /// <param name="context">调用上下文</param>
    /// <param name="email">是否一并发邮件</param>
    /// <param name="link">收件人点开跳去的前端路由</param>
    private Task DeliverHereAsync(Guid userId, string titleKey, string contentKey, (string Name, object? Value)[] arguments, string businessType, Guid businessId, InvocationContext context, bool email = false, string link = ProfileLink)
    {
        ArgumentNullException.ThrowIfNull(context);
        return DeliverAsync(userId, context.GetSecurity().Tenant?.Id, titleKey, contentKey, arguments, link, businessType, businessId, context, email);
    }

    /// <summary>
    /// 同一条通知投到几侧
    /// </summary>
    /// <remarks>
    /// 每侧一条，邮件只随第一条发；调用所在的一侧排最后：它随调用的事务写入，之后再起的别侧调用在 SQLite 上会等这把写锁
    /// </remarks>
    /// <param name="userId">收件人</param>
    /// <param name="sides">要投的各侧，平台为 <see langword="null"/>；重复的只投一次</param>
    /// <param name="titleKey">标题的消息键</param>
    /// <param name="contentKey">正文的消息键</param>
    /// <param name="arguments">正文的参数</param>
    /// <param name="link">收件人点开跳去的前端路由</param>
    /// <param name="businessType">业务类型</param>
    /// <param name="businessId">业务 ID</param>
    /// <param name="context">调用上下文</param>
    /// <param name="email">是否一并发邮件</param>
    private async Task DeliverToSidesAsync(Guid userId, IEnumerable<string?> sides, string titleKey, string contentKey, (string Name, object? Value)[] arguments, string link, string businessType, Guid businessId, InvocationContext context, bool email = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        var current = context.GetSecurity().Tenant?.Id;
        foreach (var side in sides.Distinct(StringComparer.Ordinal).OrderBy(side => string.Equals(side, current, StringComparison.Ordinal)))
        {
            await DeliverAsync(userId, side, titleKey, contentKey, arguments, link, businessType, businessId, context, email).ConfigureAwait(false);
            email = false;
        }
    }

    /// <summary>
    /// 按收件人的语言写好通知，投到一侧
    /// </summary>
    /// <remarks>
    /// 投递失败只记日志，不挡业务
    /// </remarks>
    /// <param name="userId">收件人</param>
    /// <param name="tenant">通知落在哪一侧；平台为 <see langword="null"/></param>
    /// <param name="titleKey">标题的消息键</param>
    /// <param name="contentKey">正文的消息键</param>
    /// <param name="arguments">正文的参数</param>
    /// <param name="link">收件人点开跳去的前端路由；为空即没有链接</param>
    /// <param name="businessType">业务类型</param>
    /// <param name="businessId">业务 ID</param>
    /// <param name="context">调用上下文</param>
    /// <param name="email">是否一并发邮件</param>
    /// <param name="detached">为真时另起一次调用独立提交（失败的调用会回滚），不论是不是同一侧</param>
    private async Task DeliverAsync(Guid userId, string? tenant, string titleKey, string contentKey, (string Name, object? Value)[] arguments, string? link, string businessType, Guid businessId, InvocationContext context, bool email = false, bool detached = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!deliveries.Any())
        {
            return;
        }

        // 用收件人自己的界面语言，没存过就用发起这次调用的区域
        var preferred = await locales.PreferredAsync([userId], context.CancellationToken).ConfigureAwait(false);
        var locale = preferred.TryGetValue(userId, out var stored) ? localizer.Options.Negotiate([stored]) : localizer.Options.Resolve(context);
        var message = new InboxMessage([userId], Render(locale, titleKey, []), Render(locale, contentKey, arguments), link, businessType, businessId.ToString("D"), InboxMessageKind.Security, email);
        // 就投在调用这一侧：随调用的事务写入；投到别的侧或要独立提交：另起一次那一侧的调用
        var delivered = !detached && string.Equals(context.GetSecurity().Tenant?.Id, tenant, StringComparison.Ordinal)
            ? await DeliverToAsync(deliveries, context, message).ConfigureAwait(false)
            : await runner.RunAsync(tenant ?? TenantIds.Platform, ctx => new ValueTask<Result>(DeliverToAsync(ctx.Services.GetServices<IInboxDelivery>(), ctx, message)), context.CancellationToken).ConfigureAwait(false);
        if (delivered.IsFailure)
        {
            LogNotDelivered(logger, businessType, delivered.Error!.Code, userId);
        }
    }

    /// <summary>
    /// 把站内信交给每个投递
    /// </summary>
    /// <param name="targets">站内投递</param>
    /// <param name="context">通知所在一侧的调用上下文</param>
    /// <param name="message">站内信</param>
    /// <returns>哪个投递失败就返回那个失败，后面的不再投</returns>
    private static async Task<Result> DeliverToAsync(IEnumerable<IInboxDelivery> targets, InvocationContext context, InboxMessage message)
    {
        foreach (var delivery in targets)
        {
            var delivered = await delivery.DeliverAsync(context, message).ConfigureAwait(false);
            if (delivered.IsFailure)
            {
                return delivered.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 按区域写出一条文案
    /// </summary>
    /// <remarks>
    /// 键都在 10 种区域里，取不到是缺陷，直接抛出；参数是 <c>Phrase</c> 的先按同一区域译出
    /// </remarks>
    /// <param name="locale">区域</param>
    /// <param name="key">消息键</param>
    /// <param name="arguments">文案的参数</param>
    /// <returns>文案</returns>
    private string Render(string locale, string key, (string Name, object? Value)[] arguments)
    {
        var values = arguments.ToDictionary(static a => a.Name, a => a.Value is Phrase phrase ? Render(locale, phrase.Key, []) : a.Value, StringComparer.Ordinal);
        return localizer.Resolve(key, locale, values).TryGetValue(out var text)
            ? text.Text
            : throw new InvalidOperationException($"Identity text '{key}' is missing for locale '{locale}'.");
    }

    /// <summary>
    /// 记下一条通知没投到
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="businessType">业务类型</param>
    /// <param name="code">错误码</param>
    /// <param name="userId">收件人</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The {BusinessType} notice was not delivered ({Code}) to {UserId}; the caller goes on.")]
    private static partial void LogNotDelivered(ILogger logger, string businessType, string code, Guid userId);

    /// <summary>
    /// 记下安全提醒的参数读不出
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="code">错误码</param>
    /// <param name="userId">没收到提醒的收件人</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The security alert settings could not be read ({Code}); no alert was sent to {UserId}.")]
    private static partial void LogSettingsInvalid(ILogger logger, string code, Guid userId);

    /// <summary>
    /// 要按收件人的语言译出的参数
    /// </summary>
    /// <param name="Key">消息键</param>
    private sealed record Phrase(string Key);
}

/// <summary>
/// 管理员对账号的处置
/// </summary>
public enum AdminAction
{
    /// <summary>
    /// 重置密码
    /// </summary>
    PasswordReset = 0,

    /// <summary>
    /// 重置双因素
    /// </summary>
    TwoFactorReset = 1,

    /// <summary>
    /// 锁定
    /// </summary>
    Locked = 2,

    /// <summary>
    /// 停用
    /// </summary>
    Disabled = 3,

    /// <summary>
    /// 取消全部可信设备
    /// </summary>
    TrustedDevicesRevoked = 4,
}
