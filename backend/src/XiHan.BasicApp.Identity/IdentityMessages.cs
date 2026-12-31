// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Identity;

/// <summary>
/// 身份包的消息键
/// </summary>
/// <remarks>
/// 各区域文案在 <c>Localization/&lt;区域&gt;.json</c>。文案不进代码：错误只带键与参数，由宿主在 Egress 按调用方区域翻译
/// 操作说明用约定键 <c>&lt;操作 ID&gt;.description</c>（<c>-</c> 换成 <c>_</c>），接口文档摘要与 MCP tool 描述共用
/// </remarks>
public static class IdentityMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.identity";

    /// <summary>
    /// 操作 <c>users.create</c> 的说明
    /// </summary>
    public const string CreateUserDescription = "users.create.description";

    /// <summary>
    /// 操作 <c>users.import</c> 的说明
    /// </summary>
    public const string ImportUsersDescription = "users.import.description";

    /// <summary>
    /// 操作 <c>users.get</c> 的说明
    /// </summary>
    public const string GetUserDescription = "users.get.description";

    /// <summary>
    /// 操作 <c>users.list</c> 的说明
    /// </summary>
    public const string ListUsersDescription = "users.list.description";

    /// <summary>
    /// 操作 <c>users.update</c> 的说明
    /// </summary>
    public const string UpdateUserDescription = "users.update.description";

    /// <summary>
    /// 操作 <c>users.delete</c> 的说明
    /// </summary>
    public const string DeleteUsersDescription = "users.delete.description";

    /// <summary>
    /// 操作 <c>users.lock</c> 的说明
    /// </summary>
    public const string LockUsersDescription = "users.lock.description";

    /// <summary>
    /// 操作 <c>users.unlock</c> 的说明
    /// </summary>
    public const string UnlockUsersDescription = "users.unlock.description";

    /// <summary>
    /// 操作 <c>users.disable</c> 的说明
    /// </summary>
    public const string DisableUsersDescription = "users.disable.description";

    /// <summary>
    /// 操作 <c>users.enable</c> 的说明
    /// </summary>
    public const string EnableUsersDescription = "users.enable.description";

    /// <summary>
    /// 操作 <c>users.reset-password</c> 的说明
    /// </summary>
    public const string ResetPasswordDescription = "users.reset_password.description";

    /// <summary>
    /// 操作 <c>auth.login</c> 的说明
    /// </summary>
    public const string LoginDescription = "auth.login.description";

    /// <summary>
    /// 操作 <c>auth.refresh</c> 的说明
    /// </summary>
    public const string RefreshDescription = "auth.refresh.description";

    /// <summary>
    /// 操作 <c>auth.logout</c> 的说明
    /// </summary>
    public const string LogoutDescription = "auth.logout.description";

    /// <summary>
    /// 操作 <c>auth.me</c> 的说明
    /// </summary>
    public const string MeDescription = "auth.me.description";

    /// <summary>
    /// 操作 <c>profile.change-password</c> 的说明
    /// </summary>
    public const string ChangePasswordDescription = "profile.change_password.description";

    /// <summary>
    /// 操作 <c>user-settings.get</c> 的说明
    /// </summary>
    public const string GetUserSettingDescription = "user_settings.get.description";

    /// <summary>
    /// 操作 <c>user-settings.update</c> 的说明
    /// </summary>
    public const string UpdateUserSettingDescription = "user_settings.update.description";

    /// <summary>
    /// 操作 <c>sessions.list</c> 的说明
    /// </summary>
    public const string ListSessionsDescription = "sessions.list.description";

    /// <summary>
    /// 操作 <c>sessions.summary</c> 的说明
    /// </summary>
    public const string GetSessionSummaryDescription = "sessions.summary.description";

    /// <summary>
    /// 操作 <c>sessions.revoke</c> 的说明
    /// </summary>
    public const string RevokeSessionsDescription = "sessions.revoke.description";

    /// <summary>
    /// 操作 <c>api-credentials.list</c> 的说明
    /// </summary>
    public const string ListApiCredentialsDescription = "api_credentials.list.description";

    /// <summary>
    /// 操作 <c>api-credentials.set-rate-limit</c> 的说明
    /// </summary>
    public const string SetApiCredentialRateLimitDescription = "api_credentials.set_rate_limit.description";

    /// <summary>
    /// 操作 <c>api-credentials.set-status</c> 的说明
    /// </summary>
    public const string SetApiCredentialStatusDescription = "api_credentials.set_status.description";

    /// <summary>
    /// 操作 <c>external-parties.list</c> 的说明
    /// </summary>
    public const string ListExternalPartiesDescription = "external_parties.list.description";

    /// <summary>
    /// 操作 <c>external-parties.get</c> 的说明
    /// </summary>
    public const string GetExternalPartyDescription = "external_parties.get.description";

    /// <summary>
    /// 操作 <c>external-parties.categories</c> 的说明
    /// </summary>
    public const string ListExternalCategoriesDescription = "external_parties.categories.description";

    /// <summary>
    /// 操作 <c>external-parties.create</c> 的说明
    /// </summary>
    public const string CreateExternalPartyDescription = "external_parties.create.description";

    /// <summary>
    /// 操作 <c>external-parties.update</c> 的说明
    /// </summary>
    public const string UpdateExternalPartyDescription = "external_parties.update.description";

    /// <summary>
    /// 操作 <c>external-parties.set-status</c> 的说明
    /// </summary>
    public const string SetExternalPartyStatusDescription = "external_parties.set_status.description";

    /// <summary>
    /// 操作 <c>external-parties.delete</c> 的说明
    /// </summary>
    public const string DeleteExternalPartiesDescription = "external_parties.delete.description";

    /// <summary>
    /// 操作 <c>external-parties.attach-accounts</c> 的说明
    /// </summary>
    public const string AttachExternalPartyAccountsDescription = "external_parties.attach_accounts.description";

    /// <summary>
    /// 操作 <c>external-parties.detach-accounts</c> 的说明
    /// </summary>
    public const string DetachExternalPartyAccountsDescription = "external_parties.detach_accounts.description";

    /// <summary>
    /// 操作 <c>external-parties.set-master</c> 的说明
    /// </summary>
    public const string SetExternalPartyMasterDescription = "external_parties.set_master.description";

    /// <summary>
    /// 会话不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SessionNotFound = "identity.session.not_found";

    /// <summary>
    /// 不能强制下线自己当前的会话
    /// </summary>
    public const string CurrentSessionNotRevocable = "identity.session.current";

    /// <summary>
    /// 安全通知里认不出的客户端
    /// </summary>
    /// <remarks>
    /// 浏览器、系统、IP 与地点都没有时代替参数 <c>client</c>
    /// </remarks>
    public const string UnknownClient = "identity.session.unknown_client";

    /// <summary>
    /// 登录成功的安全通知标题
    /// </summary>
    public const string LoginNoticeTitle = "identity.session.login_notice_title";

    /// <summary>
    /// 登录成功的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>（这次登录的浏览器、系统、IP 与地点）
    /// </remarks>
    public const string LoginNoticeContent = "identity.session.login_notice_content";

    /// <summary>
    /// 账号在其他设备登录的安全通知标题
    /// </summary>
    public const string LoginElsewhereNoticeTitle = "identity.session.elsewhere_notice_title";

    /// <summary>
    /// 账号在其他设备登录的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>（新登录的浏览器、系统、IP 与地点）
    /// </remarks>
    public const string LoginElsewhereNoticeContent = "identity.session.elsewhere_notice_content";

    /// <summary>
    /// 账号在新设备登录的安全通知标题
    /// </summary>
    public const string NewDeviceNoticeTitle = "identity.session.new_device_notice_title";

    /// <summary>
    /// 账号在新设备登录的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>（新登录的浏览器、系统、IP 与地点）
    /// </remarks>
    public const string NewDeviceNoticeContent = "identity.session.new_device_notice_content";

    /// <summary>
    /// 账号在其他设备退出登录的安全通知标题
    /// </summary>
    public const string LogoutNoticeTitle = "identity.session.logout_notice_title";

    /// <summary>
    /// 账号在其他设备退出登录的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>（退出的那台设备的浏览器、系统、IP 与地点）
    /// </remarks>
    public const string LogoutNoticeContent = "identity.session.logout_notice_content";

    /// <summary>
    /// 管理员强制下线的安全通知标题
    /// </summary>
    public const string SessionRevokedNoticeTitle = "identity.session.revoked_notice_title";

    /// <summary>
    /// 管理员强制下线的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>（被下线的那台设备的浏览器、系统、IP 与地点）
    /// </remarks>
    public const string SessionRevokedNoticeContent = "identity.session.revoked_notice_content";

    /// <summary>
    /// 管理员强制下线的安全通知正文（带原因）
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>（被下线的那台设备）、<c>reason</c>（管理员填的原因）
    /// </remarks>
    public const string SessionRevokedNoticeContentWithReason = "identity.session.revoked_notice_content_with_reason";

    /// <summary>
    /// 用户不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string UserNotFound = "identity.user.not_found";

    /// <summary>
    /// 用户名已被占用
    /// </summary>
    /// <remarks>
    /// 参数 <c>userName</c>、<c>tenant</c>
    /// </remarks>
    public const string UserNameTaken = "identity.user.name_taken";

    /// <summary>
    /// 同一次导入里有重复的用户名
    /// </summary>
    /// <remarks>
    /// 参数 <c>userName</c>
    /// </remarks>
    public const string UserNameDuplicated = "identity.user.name_duplicated";

    /// <summary>
    /// 请求的注册地租户与当前租户不一致
    /// </summary>
    /// <remarks>
    /// 参数 <c>requested</c>、<c>current</c>
    /// </remarks>
    public const string TenantMismatch = "identity.user.tenant_mismatch";

    /// <summary>
    /// 不能对自己的账号执行该操作
    /// </summary>
    /// <remarks>
    /// 批量结果的逐项错误码 <c>IDENTITY_CONFLICT_002</c> 的文案
    /// </remarks>
    public const string SelfOperation = "identity.user.self_operation";

    /// <summary>
    /// 用户处于锁定状态，要先解锁
    /// </summary>
    /// <remarks>
    /// 批量结果的逐项错误码 <c>IDENTITY_CONFLICT_012</c> 的文案，参数 <c>name</c>
    /// </remarks>
    public const string UserLocked = "identity.user.locked";

    /// <summary>
    /// 用户是租户的所有者，不能删除或锁定
    /// </summary>
    public const string TenantOwner = "identity.user.tenant_owner";

    /// <summary>
    /// 系统内置账号不能执行这个操作
    /// </summary>
    public const string SystemAccount = "identity.user.system_account";

    /// <summary>
    /// 改别人的联系方式要有重置密码的权限
    /// </summary>
    public const string ContactChangeNotPermitted = "identity.user.contact_change_not_permitted";

    /// <summary>
    /// 首次写入超级管理员时没配初始密码
    /// </summary>
    public const string SuperAdminPasswordMissing = "identity.user.super_admin_password_missing";

    /// <summary>
    /// 这条会话已经有进行中的模仿会话
    /// </summary>
    public const string ImpersonationRunning = "identity.impersonation.running";

    /// <summary>
    /// 显示名只有空白
    /// </summary>
    /// <remarks>
    /// <c>CreateUserRequest</c> 自校验的文案
    /// </remarks>
    public const string DisplayNameBlank = "identity.user.display_name_blank";

    /// <summary>
    /// 邮箱格式不对
    /// </summary>
    /// <remarks>
    /// 自校验的文案
    /// </remarks>
    public const string EmailInvalid = "identity.user.email_invalid";

    /// <summary>
    /// 列表筛选不受支持
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>、<c>operator</c>
    /// </remarks>
    public const string FilterUnsupported = "identity.user.filter_unsupported";

    /// <summary>
    /// 列表排序字段不受支持
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string SortUnsupported = "identity.user.sort_unsupported";

    /// <summary>
    /// 用户名或密码不正确
    /// </summary>
    public const string InvalidCredentials = "identity.auth.invalid_credentials";

    /// <summary>
    /// 账号不可用
    /// </summary>
    /// <remarks>
    /// 参数 <c>status</c>
    /// </remarks>
    public const string AccountUnavailable = "identity.auth.account_unavailable";

    /// <summary>
    /// 账号已停用
    /// </summary>
    public const string AccountDisabled = "identity.auth.account_disabled";

    /// <summary>
    /// 登录失败次数过多，暂时锁定
    /// </summary>
    /// <remarks>
    /// 参数 <c>seconds</c>
    /// </remarks>
    public const string LockedOut = "identity.auth.locked_out";

    /// <summary>
    /// 会话已失效
    /// </summary>
    public const string SessionInvalid = "identity.auth.session_invalid";

    /// <summary>
    /// 当前令牌不带会话，不能注销
    /// </summary>
    public const string NoSession = "identity.auth.no_session";

    /// <summary>
    /// 租户不存在或已停用
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string TenantUnavailable = "identity.auth.tenant_unavailable";

    /// <summary>
    /// 租户已到期
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string TenantExpired = "identity.auth.tenant_expired";

    /// <summary>
    /// 没有开放自助注册
    /// </summary>
    public const string RegistrationClosed = "identity.auth.registration_closed";

    /// <summary>
    /// 邮箱已被使用
    /// </summary>
    /// <remarks>
    /// 参数 <c>email</c>
    /// </remarks>
    public const string EmailTaken = "identity.auth.email_taken";

    /// <summary>
    /// 自助注册的说明
    /// </summary>
    public const string RegisterDescription = "auth.register.description";

    /// <summary>
    /// 找回密码发码的说明
    /// </summary>
    public const string RequestPasswordResetDescription = "auth.request_password_reset.description";

    /// <summary>
    /// 凭验证码重设密码的说明
    /// </summary>
    public const string ResetPasswordWithCodeDescription = "auth.reset_password.description";

    /// <summary>
    /// 密码太短
    /// </summary>
    /// <remarks>
    /// 参数 <c>min</c>
    /// </remarks>
    public const string PasswordTooShort = "identity.password.too_short";

    /// <summary>
    /// 密码须含字母
    /// </summary>
    public const string PasswordNeedsLetter = "identity.password.needs_letter";

    /// <summary>
    /// 密码须含数字
    /// </summary>
    public const string PasswordNeedsDigit = "identity.password.needs_digit";

    /// <summary>
    /// 密码须含大写字母
    /// </summary>
    public const string PasswordNeedsUppercase = "identity.password.needs_uppercase";

    /// <summary>
    /// 密码须含小写字母
    /// </summary>
    public const string PasswordNeedsLowercase = "identity.password.needs_lowercase";

    /// <summary>
    /// 密码须含字母与数字以外的字符
    /// </summary>
    public const string PasswordNeedsSymbol = "identity.password.needs_symbol";

    /// <summary>
    /// 密码与最近的历史密码相同
    /// </summary>
    /// <remarks>
    /// 参数 <c>depth</c>
    /// </remarks>
    public const string PasswordReused = "identity.password.reused";

    /// <summary>
    /// 操作 <c>auth.switch-tenant</c> 的说明
    /// </summary>
    public const string SwitchTenantDescription = "auth.switch_tenant.description";

    /// <summary>
    /// 操作 <c>auth.activate-roles</c> 的说明
    /// </summary>
    public const string ActivateRolesDescription = "auth.activate_roles.description";

    /// <summary>
    /// 操作 <c>impersonation.start</c> 的说明
    /// </summary>
    public const string StartImpersonationDescription = "impersonation.start.description";

    /// <summary>
    /// 操作 <c>impersonation.stop</c> 的说明
    /// </summary>
    public const string StopImpersonationDescription = "impersonation.stop.description";

    /// <summary>
    /// 操作 <c>impersonation.candidates</c> 的说明
    /// </summary>
    public const string ImpersonationCandidatesDescription = "impersonation.candidates.description";

    /// <summary>
    /// 不能进入该租户
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string TenantNotAccessible = "identity.auth.tenant_not_accessible";

    /// <summary>
    /// 当前会话处于模仿态
    /// </summary>
    public const string ImpersonationActive = "identity.impersonation.active";

    /// <summary>
    /// 当前不处于模仿态
    /// </summary>
    public const string NotImpersonating = "identity.impersonation.not_active";

    /// <summary>
    /// 模仿目标不可用
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>（只随 details 返回，文案不显示）
    /// </remarks>
    public const string ImpersonationTargetUnavailable = "identity.impersonation.target_unavailable";

    /// <summary>
    /// 系统参数里的模仿登录设置写得不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string ImpersonationSettingsInvalid = "identity.impersonation.settings_invalid";

    /// <summary>
    /// 给被模仿者的通知的标题
    /// </summary>
    public const string ImpersonationNoticeTitle = "identity.impersonation.notice_title";

    /// <summary>
    /// 给被模仿者的通知的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>actor</c>（发起人登录名）、<c>minutes</c>（有效分钟数）
    /// </remarks>
    public const string ImpersonationNoticeContent = "identity.impersonation.notice_content";

    /// <summary>
    /// 系统参数里的密码设置写得不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string PasswordSettingsInvalid = "identity.password.settings_invalid";

    /// <summary>
    /// 会话因为要先改密而锁定
    /// </summary>
    public const string PasswordChangeRequired = "identity.password.change_required";

    /// <summary>
    /// 会话因为要先开启双因素而锁定
    /// </summary>
    public const string TwoFactorEnrollmentRequired = "identity.two_factor.enrollment_required";

    /// <summary>
    /// 系统参数里的强制双因素策略写得不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string TwoFactorPolicyInvalid = "identity.two_factor.policy_invalid";

    /// <summary>
    /// 策略要求开着双因素
    /// </summary>
    public const string TwoFactorRequiredByPolicy = "identity.two_factor.required_by_policy";

    /// <summary>
    /// 没开双因素，不能生成恢复码
    /// </summary>
    public const string RecoveryCodesNeedTwoFactor = "identity.two_factor.recovery_codes_need_two_factor";

    /// <summary>
    /// 操作 <c>profile.generate-recovery-codes</c> 的说明
    /// </summary>
    public const string GenerateRecoveryCodesDescription = "profile.generate_recovery_codes.description";

    /// <summary>
    /// 提醒本人先改密的通知的标题
    /// </summary>
    public const string PasswordChangeNoticeTitle = "identity.password.notice_title";

    /// <summary>
    /// 提醒本人先改密的通知的正文
    /// </summary>
    public const string PasswordChangeNoticeContent = "identity.password.notice_content";

    /// <summary>
    /// 提醒本人密码已过期的通知的标题
    /// </summary>
    public const string PasswordExpiredNoticeTitle = "identity.password.expired_notice_title";

    /// <summary>
    /// 提醒本人密码已过期的通知的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>days</c>
    /// </remarks>
    public const string PasswordExpiredNoticeContent = "identity.password.expired_notice_content";

    /// <summary>
    /// 密码已修改的安全通知标题
    /// </summary>
    public const string PasswordChangedNoticeTitle = "identity.password.changed_notice_title";

    /// <summary>
    /// 密码已修改的安全通知正文
    /// </summary>
    public const string PasswordChangedNoticeContent = "identity.password.changed_notice_content";

    /// <summary>
    /// 操作 <c>auth.verify-two-factor</c> 的说明
    /// </summary>
    public const string VerifyTwoFactorDescription = "auth.verify_two_factor.description";

    /// <summary>
    /// 操作 <c>auth.captcha</c> 的说明
    /// </summary>
    public const string IssueCaptchaDescription = "auth.captcha.description";

    /// <summary>
    /// 操作 <c>auth.login-config</c> 的说明
    /// </summary>
    public const string LoginConfigDescription = "auth.login_config.description";

    /// <summary>
    /// 操作 <c>profile.get</c> 的说明
    /// </summary>
    public const string GetProfileDescription = "profile.get.description";

    /// <summary>
    /// 操作 <c>profile.setup-totp</c> 的说明
    /// </summary>
    public const string SetupTotpDescription = "profile.setup_totp.description";

    /// <summary>
    /// 操作 <c>profile.enable-two-factor</c> 的说明
    /// </summary>
    public const string EnableTwoFactorDescription = "profile.enable_two_factor.description";

    /// <summary>
    /// 操作 <c>profile.disable-two-factor</c> 的说明
    /// </summary>
    public const string DisableTwoFactorDescription = "profile.disable_two_factor.description";

    /// <summary>
    /// 操作 <c>users.reset-two-factor</c> 的说明
    /// </summary>
    public const string ResetTwoFactorDescription = "users.reset_two_factor.description";

    /// <summary>
    /// 操作 <c>users.revoke-trusted-devices</c> 的说明
    /// </summary>
    public const string RevokeTrustedDevicesDescription = "users.revoke_trusted_devices.description";

    /// <summary>
    /// 操作 <c>users.login-policy</c> 的说明
    /// </summary>
    public const string GetUserLoginPolicyDescription = "users.login_policy.description";

    /// <summary>
    /// 操作 <c>users.set-login-policy</c> 的说明
    /// </summary>
    public const string SetUserLoginPolicyDescription = "users.set_login_policy.description";

    /// <summary>
    /// 操作 <c>users.detail</c> 的说明
    /// </summary>
    public const string GetUserDetailDescription = "users.detail.description";

    /// <summary>
    /// 时区不认得
    /// </summary>
    /// <remarks>
    /// 参数 <c>timeZone</c>
    /// </remarks>
    public const string TimeZoneInvalid = "identity.time_zone.invalid";

    /// <summary>
    /// 图形验证码不对
    /// </summary>
    public const string CaptchaInvalid = "identity.auth.captcha_invalid";

    /// <summary>
    /// 登录被节流
    /// </summary>
    /// <remarks>
    /// 参数 <c>retryAfter</c>
    /// </remarks>
    public const string LoginThrottled = "identity.auth.login_throttled";

    /// <summary>
    /// 两步验证票据失效
    /// </summary>
    public const string TwoFactorTicketInvalid = "identity.two_factor.ticket_invalid";

    /// <summary>
    /// 双因素验证码不对
    /// </summary>
    public const string TwoFactorCodeInvalid = "identity.two_factor.code_invalid";

    /// <summary>
    /// 双因素方式不可用
    /// </summary>
    /// <remarks>
    /// 参数 <c>method</c>
    /// </remarks>
    public const string TwoFactorMethodUnavailable = "identity.two_factor.method_unavailable";

    /// <summary>
    /// 开着双因素却没有可用方式
    /// </summary>
    public const string TwoFactorUnavailable = "identity.two_factor.unavailable";

    /// <summary>
    /// 认证器已经绑定
    /// </summary>
    public const string TotpAlreadyEnabled = "identity.two_factor.totp_already_enabled";

    /// <summary>
    /// 没有待确认的认证器密钥
    /// </summary>
    public const string TotpSetupMissing = "identity.two_factor.totp_setup_missing";

    /// <summary>
    /// 操作 <c>auth.lock</c> 的说明
    /// </summary>
    public const string LockDescription = "auth.lock.description";

    /// <summary>
    /// 操作 <c>auth.unlock</c> 的说明
    /// </summary>
    public const string UnlockDescription = "auth.unlock.description";

    /// <summary>
    /// 会话已锁定，只放行解锁与注销
    /// </summary>
    /// <remarks>
    /// 参数 <c>reason</c>（锁定原因，锁屏为 <c>ScreenLock</c>）
    /// </remarks>
    public const string SessionLocked = "identity.auth.session_locked";

    /// <summary>
    /// 锁屏密码不能为空（没有密码的锁屏谁都能解开）
    /// </summary>
    public const string LockPasswordRequired = "identity.auth.lock_password_required";

    /// <summary>
    /// 锁屏密码不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>remaining</c>（还能试几次）
    /// </remarks>
    public const string UnlockPasswordWrong = "identity.auth.unlock_password_wrong";

    /// <summary>
    /// 解锁连错 5 次，会话已吊销
    /// </summary>
    public const string UnlockExhausted = "identity.auth.unlock_exhausted";

    /// <summary>
    /// 会话的锁定原因不是锁屏，不能用锁屏密码解开
    /// </summary>
    /// <remarks>
    /// 参数 <c>reason</c>
    /// </remarks>
    public const string LockReasonUnsupported = "identity.auth.lock_reason_unsupported";

    /// <summary>
    /// 操作 <c>my-api-credentials.list</c> 的说明
    /// </summary>
    public const string MyApiCredentialsListDescription = "my_api_credentials.list.description";

    /// <summary>
    /// 操作 <c>my-api-credentials.create</c> 的说明
    /// </summary>
    public const string MyApiCredentialsCreateDescription = "my_api_credentials.create.description";

    /// <summary>
    /// 操作 <c>my-api-credentials.update</c> 的说明
    /// </summary>
    public const string MyApiCredentialsUpdateDescription = "my_api_credentials.update.description";

    /// <summary>
    /// 操作 <c>my-api-credentials.rotate-secret</c> 的说明
    /// </summary>
    public const string MyApiCredentialsRotateSecretDescription = "my_api_credentials.rotate_secret.description";

    /// <summary>
    /// 操作 <c>my-api-credentials.delete</c> 的说明
    /// </summary>
    public const string MyApiCredentialsDeleteDescription = "my_api_credentials.delete.description";

    /// <summary>
    /// 操作 <c>my-api-credentials.settings</c> 的说明
    /// </summary>
    public const string MyApiCredentialsSettingsDescription = "my_api_credentials.settings.description";

    /// <summary>
    /// 写本人调用安全设置的操作说明
    /// </summary>
    /// <remarks>
    /// 操作 <c>my-api-credentials.update-settings</c> 的说明
    /// </remarks>
    public const string MyApiCredentialsUpdateSettingsDescription = "my_api_credentials.update_settings.description";

    /// <summary>
    /// 新建凭证没填名称时的名称
    /// </summary>
    public const string ApiCredentialDefaultName = "identity.api_credentials.default_name";

    /// <summary>
    /// 新建 API 凭证的安全通知标题
    /// </summary>
    public const string ApiCredentialCreatedNoticeTitle = "identity.api_credentials.created_notice_title";

    /// <summary>
    /// 新建 API 凭证的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>（凭证名）、<c>appKey</c>
    /// </remarks>
    public const string ApiCredentialCreatedNoticeContent = "identity.api_credentials.created_notice_content";

    /// <summary>
    /// 滚动 API 凭证密钥的安全通知标题
    /// </summary>
    public const string ApiCredentialRotatedNoticeTitle = "identity.api_credentials.rotated_notice_title";

    /// <summary>
    /// 滚动 API 凭证密钥的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>（凭证名）、<c>appKey</c>
    /// </remarks>
    public const string ApiCredentialRotatedNoticeContent = "identity.api_credentials.rotated_notice_content";

    /// <summary>
    /// 删除 API 凭证的安全通知标题
    /// </summary>
    public const string ApiCredentialDeletedNoticeTitle = "identity.api_credentials.deleted_notice_title";

    /// <summary>
    /// 删除 API 凭证的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>（凭证名）、<c>appKey</c>
    /// </remarks>
    public const string ApiCredentialDeletedNoticeContent = "identity.api_credentials.deleted_notice_content";

    /// <summary>
    /// 开放接口凭证到了上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string ApiCredentialLimitReached = "identity.api_credentials.limit_reached";

    /// <summary>
    /// 开放接口凭证不存在或不是本人的
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string ApiCredentialNotFound = "identity.api_credentials.not_found";

    /// <summary>
    /// 单独设额度时次数与周期没给全
    /// </summary>
    public const string ApiCredentialRateLimitIncomplete = "identity.api_credentials.rate_limit_incomplete";

    /// <summary>
    /// 不是单独设额度却给了次数或周期
    /// </summary>
    public const string ApiCredentialRateLimitUnexpected = "identity.api_credentials.rate_limit_unexpected";

    /// <summary>
    /// 外部账号所属的主体已停用
    /// </summary>
    public const string ExternalPartyDisabled = "identity.external_party.disabled";

    /// <summary>
    /// 子账号的主账号已停用
    /// </summary>
    public const string ExternalMasterDisabled = "identity.external_party.master_disabled";

    /// <summary>
    /// 外部账号要进入的不是所属主体的那一侧
    /// </summary>
    public const string ExternalAccountWrongSide = "identity.external_party.wrong_side";

    /// <summary>
    /// 外部主体不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string ExternalPartyNotFound = "identity.external_party.not_found";

    /// <summary>
    /// 外部主体的编码已被占用
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string ExternalPartyCodeTaken = "identity.external_party.code_taken";

    /// <summary>
    /// 外部主体还挂着账号
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string ExternalPartyHasAccounts = "identity.external_party.has_accounts";

    /// <summary>
    /// 外部主体的类别不在类别字典里或已停用
    /// </summary>
    /// <remarks>
    /// 参数 <c>category</c>
    /// </remarks>
    public const string ExternalCategoryUnknown = "identity.external_party.category_unknown";

    /// <summary>
    /// 账号不能挂进外部主体
    /// </summary>
    /// <remarks>
    /// 参数 <c>userName</c>
    /// </remarks>
    public const string ExternalAccountUnavailable = "identity.external_party.account_unavailable";

    /// <summary>
    /// 指定的主账号不是这个主体下的账号
    /// </summary>
    public const string ExternalMasterNotMember = "identity.external_party.master_not_member";

    /// <summary>
    /// 外部主体这个数据范围维度的名称
    /// </summary>
    public const string ExternalPartyDimensionLabel = "identity.external_party.dimension_label";

    /// <summary>
    /// 签名算法不认识
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string ApiSignatureAlgorithmInvalid = "identity.api_credentials.algorithm_invalid";

    /// <summary>
    /// IP 白名单有一条不是 IP 或 CIDR
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string ApiIpAllowListInvalid = "identity.api_credentials.ip_invalid";

    /// <summary>
    /// IP 白名单条数超过上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string ApiIpAllowListTooLong = "identity.api_credentials.ip_too_many";

    /// <summary>
    /// 来源地址不在账号的登录 IP 白名单里
    /// </summary>
    /// <remarks>
    /// 参数 <c>ip</c>
    /// </remarks>
    public const string LoginIpNotAllowed = "identity.login_ip.not_allowed";

    /// <summary>
    /// 给自己设的登录 IP 白名单不含当前地址
    /// </summary>
    /// <remarks>
    /// 参数 <c>ip</c>
    /// </remarks>
    public const string LoginIpCurrentExcluded = "identity.login_ip.current_excluded";

    /// <summary>
    /// 单设备登录的参数不是布尔值
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string SingleDeviceInvalid = "identity.single_device.invalid";

    /// <summary>
    /// 改了登录 IP 白名单、登录地址不在新名单里而被下线
    /// </summary>
    public const string LoginIpSessionRevoked = "identity.login_ip.session_revoked";

    /// <summary>
    /// 操作 <c>auth.external-login</c> 的说明
    /// </summary>
    public const string ExternalLoginDescription = "auth.external_login.description";

    /// <summary>
    /// 操作 <c>profile.external-logins</c> 的说明
    /// </summary>
    public const string ExternalLoginsDescription = "profile.external_logins.description";

    /// <summary>
    /// 操作 <c>profile.link-external</c> 的说明
    /// </summary>
    public const string LinkExternalDescription = "profile.link_external.description";

    /// <summary>
    /// 操作 <c>profile.unlink-external</c> 的说明
    /// </summary>
    public const string UnlinkExternalDescription = "profile.unlink_external.description";

    /// <summary>
    /// 第三方登录的票据不存在、过期、已用过或用途不符
    /// </summary>
    public const string ExternalTicketInvalid = "identity.external.ticket_invalid";

    /// <summary>
    /// 这个第三方账号在所选注册地没有绑定账号
    /// </summary>
    /// <remarks>
    /// 参数 <c>provider</c>
    /// </remarks>
    public const string ExternalLoginNotBound = "identity.external.not_bound";

    /// <summary>
    /// 这个第三方账号已被同一注册地的别人绑定
    /// </summary>
    /// <remarks>
    /// 参数 <c>provider</c>
    /// </remarks>
    public const string ExternalLoginTaken = "identity.external.taken";

    /// <summary>
    /// 绑定第三方账号的安全通知标题
    /// </summary>
    public const string ExternalLinkedNoticeTitle = "identity.external.linked_notice_title";

    /// <summary>
    /// 绑定第三方账号的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>provider</c>（第三方登录方式的名字）
    /// </remarks>
    public const string ExternalLinkedNoticeContent = "identity.external.linked_notice_content";

    /// <summary>
    /// 本人没有绑定这个提供商
    /// </summary>
    /// <remarks>
    /// 参数 <c>provider</c>
    /// </remarks>
    public const string ExternalLoginNotFound = "identity.external.not_found";

    /// <summary>
    /// 操作 <c>profile.begin-external-bind</c> 的说明
    /// </summary>
    public const string BeginExternalBindDescription = "profile.begin_external_bind.description";

    /// <summary>
    /// 这个第三方登录方式不存在或没有启用
    /// </summary>
    /// <remarks>
    /// 参数 <c>provider</c>
    /// </remarks>
    public const string ExternalProviderNotFound = "identity.external.provider_not_found";

    /// <summary>
    /// 操作 <c>profile.sessions</c> 的说明
    /// </summary>
    public const string MySessionsDescription = "profile.sessions.description";

    /// <summary>
    /// 操作 <c>profile.revoke-session</c> 的说明
    /// </summary>
    public const string RevokeMySessionDescription = "profile.revoke_session.description";

    /// <summary>
    /// 操作 <c>profile.revoke-other-sessions</c> 的说明
    /// </summary>
    public const string RevokeMyOtherSessionsDescription = "profile.revoke_other_sessions.description";

    /// <summary>
    /// 操作 <c>profile.secure-account</c> 的说明
    /// </summary>
    public const string SecureAccountDescription = "profile.secure_account.description";

    /// <summary>
    /// 操作 <c>profile.login-ip-allow-list</c> 的说明
    /// </summary>
    public const string MyLoginIpAllowListDescription = "profile.login_ip_allow_list.description";

    /// <summary>
    /// 操作 <c>profile.update-login-ip-allow-list</c> 的说明
    /// </summary>
    public const string UpdateMyLoginIpAllowListDescription = "profile.update_login_ip_allow_list.description";

    /// <summary>
    /// 操作 <c>profile.notification-preference</c> 的说明
    /// </summary>
    public const string NotificationPreferenceDescription = "profile.notification_preference.description";

    /// <summary>
    /// 保存本人通知偏好的操作说明
    /// </summary>
    /// <remarks>
    /// 操作 <c>profile.update-notification-preference</c> 的说明
    /// </remarks>
    public const string UpdateNotificationPreferenceDescription = "profile.update_notification_preference.description";

    /// <summary>
    /// 操作 <c>profile.update</c> 的说明
    /// </summary>
    public const string UpdateProfileDescription = "profile.update.description";

    /// <summary>
    /// 操作 <c>profile.change-username</c> 的说明
    /// </summary>
    public const string ChangeUserNameDescription = "profile.change_username.description";

    /// <summary>
    /// 操作 <c>profile.deactivate-account</c> 的说明
    /// </summary>
    public const string DeactivateAccountDescription = "profile.deactivate_account.description";

    /// <summary>
    /// 操作 <c>profile.delete-account</c> 的说明
    /// </summary>
    public const string DeleteAccountDescription = "profile.delete_account.description";

    /// <summary>
    /// 操作 <c>profile.remove-avatar</c> 的说明
    /// </summary>
    public const string RemoveAvatarDescription = "profile.remove_avatar.description";

    /// <summary>
    /// 头像不是 JPEG / PNG 图片（按文件头认）或超过上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>（MB）
    /// </remarks>
    public const string AvatarInvalid = "identity.avatar.invalid";

    /// <summary>
    /// 新用户名与现在的相同
    /// </summary>
    public const string UserNameUnchanged = "identity.user_name.unchanged";

    /// <summary>
    /// 距上次改用户名不到 90 天
    /// </summary>
    /// <remarks>
    /// 参数 <c>days</c>（还要等几天）
    /// </remarks>
    public const string UserNameChangeTooSoon = "identity.user_name.too_soon";

    /// <summary>
    /// 用户名已修改的安全通知标题
    /// </summary>
    public const string UserNameChangedNoticeTitle = "identity.user_name.changed_notice_title";

    /// <summary>
    /// 用户名已修改的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>userName</c>（新用户名）
    /// </remarks>
    public const string UserNameChangedNoticeContent = "identity.user_name.changed_notice_content";

    /// <summary>
    /// 操作 <c>profile.send-verification-code</c> 的说明
    /// </summary>
    public const string SendVerificationCodeDescription = "profile.send_verification_code.description";

    /// <summary>
    /// 操作 <c>profile.verify-contact</c> 的说明
    /// </summary>
    public const string VerifyContactDescription = "profile.verify_contact.description";

    /// <summary>
    /// 操作 <c>profile.send-change-contact-code</c> 的说明
    /// </summary>
    public const string SendChangeContactCodeDescription = "profile.send_change_contact_code.description";

    /// <summary>
    /// 操作 <c>profile.change-contact</c> 的说明
    /// </summary>
    public const string ChangeContactDescription = "profile.change_contact.description";

    /// <summary>
    /// 验证码发得太频繁
    /// </summary>
    /// <remarks>
    /// 参数 <c>seconds</c>
    /// </remarks>
    public const string CodeTooFrequent = "identity.code.too_frequent";

    /// <summary>
    /// 这个邮箱或手机号今天收码的次数已达上限
    /// </summary>
    public const string CodeTargetDailyLimit = "identity.code.target_daily_limit";

    /// <summary>
    /// 当前网络今天发码的次数已达上限
    /// </summary>
    public const string CodeAddressDailyLimit = "identity.code.address_daily_limit";

    /// <summary>
    /// 验证码输错次数过多，暂时锁定
    /// </summary>
    /// <remarks>
    /// 参数 <c>minutes</c>
    /// </remarks>
    public const string CodeLocked = "identity.code.locked";

    /// <summary>
    /// 没有可用的邮件或短信发送配置
    /// </summary>
    public const string CodeChannelUnavailable = "identity.code.channel_unavailable";

    /// <summary>
    /// 验证码无效或已过期
    /// </summary>
    public const string CodeInvalid = "identity.code.invalid";

    /// <summary>
    /// 当前账号没有绑定要验证的联系方式
    /// </summary>
    public const string ContactMissing = "identity.contact.missing";

    /// <summary>
    /// 新的联系方式格式不对，或与现在的相同
    /// </summary>
    public const string ContactInvalid = "identity.contact.invalid";

    /// <summary>
    /// 联系方式已被同一租户的别的账号使用
    /// </summary>
    public const string ContactTaken = "identity.contact.taken";

    /// <summary>
    /// 验证码邮件的用途标题：验证邮箱
    /// </summary>
    public const string CodeTitleVerifyEmail = "identity.code.title.verify_email";

    /// <summary>
    /// 验证码短信的用途标题：验证手机号
    /// </summary>
    public const string CodeTitleVerifyPhone = "identity.code.title.verify_phone";

    /// <summary>
    /// 验证码邮件的用途标题：更换邮箱
    /// </summary>
    public const string CodeTitleChangeEmail = "identity.code.title.change_email";

    /// <summary>
    /// 验证码短信的用途标题：更换手机号
    /// </summary>
    public const string CodeTitleChangePhone = "identity.code.title.change_phone";

    /// <summary>
    /// 操作 <c>auth.send-login-code</c> 的说明
    /// </summary>
    public const string SendLoginCodeDescription = "auth.send_login_code.description";

    /// <summary>
    /// 操作 <c>auth.login-by-code</c> 的说明
    /// </summary>
    public const string LoginByCodeDescription = "auth.login_by_code.description";

    /// <summary>
    /// 没有开放这种登录方式
    /// </summary>
    /// <remarks>
    /// 参数 <c>method</c>
    /// </remarks>
    public const string LoginMethodDisabled = "identity.login.method_disabled";

    /// <summary>
    /// 系统参数里的登录方式写得不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string LoginMethodsInvalid = "identity.login.methods_invalid";

    /// <summary>
    /// 登录用的邮箱或手机号格式不对
    /// </summary>
    public const string LoginTargetInvalid = "identity.login.target_invalid";

    /// <summary>
    /// 操作 <c>auth.send-two-factor-code</c> 的说明
    /// </summary>
    public const string SendTwoFactorCodeDescription = "auth.send_two_factor_code.description";

    /// <summary>
    /// 操作 <c>profile.send-two-factor-code</c> 的说明
    /// </summary>
    public const string SendTwoFactorSetupCodeDescription = "profile.send_two_factor_code.description";

    /// <summary>
    /// 要用作双因素的联系方式还没验证
    /// </summary>
    public const string ContactUnverified = "identity.contact.unverified";

    /// <summary>
    /// 第二步只剩这次登录收码的那种方式
    /// </summary>
    /// <remarks>
    /// 参数 <c>method</c>
    /// </remarks>
    public const string TwoFactorSameAsLogin = "identity.two_factor.same_as_login";

    /// <summary>
    /// 验证码邮件的用途标题：邮箱两步验证
    /// </summary>
    public const string CodeTitleTwoFactorEmail = "identity.code.title.two_factor_email";

    /// <summary>
    /// 验证码短信的用途标题：手机两步验证
    /// </summary>
    public const string CodeTitleTwoFactorPhone = "identity.code.title.two_factor_phone";

    /// <summary>
    /// 验证码用途标题：邮箱找回密码
    /// </summary>
    public const string CodeTitleResetPasswordEmail = "identity.code.title.reset_password_email";

    /// <summary>
    /// 验证码用途标题：手机找回密码
    /// </summary>
    public const string CodeTitleResetPasswordPhone = "identity.code.title.reset_password_phone";

    /// <summary>
    /// 操作 <c>auth.begin-passkey-login</c> 的说明
    /// </summary>
    public const string BeginPasskeyLoginDescription = "auth.begin_passkey_login.description";

    /// <summary>
    /// 操作 <c>auth.login-by-passkey</c> 的说明
    /// </summary>
    public const string LoginByPasskeyDescription = "auth.login_by_passkey.description";

    /// <summary>
    /// 操作 <c>my-passkeys.list</c> 的说明
    /// </summary>
    public const string MyPasskeysListDescription = "my_passkeys.list.description";

    /// <summary>
    /// 操作 <c>my-passkeys.begin-create</c> 的说明
    /// </summary>
    public const string MyPasskeysBeginCreateDescription = "my_passkeys.begin_create.description";

    /// <summary>
    /// 操作 <c>my-passkeys.create</c> 的说明
    /// </summary>
    public const string MyPasskeysCreateDescription = "my_passkeys.create.description";

    /// <summary>
    /// 操作 <c>my-passkeys.update</c> 的说明
    /// </summary>
    public const string MyPasskeysUpdateDescription = "my_passkeys.update.description";

    /// <summary>
    /// 操作 <c>my-passkeys.delete</c> 的说明
    /// </summary>
    public const string MyPasskeysDeleteDescription = "my_passkeys.delete.description";

    /// <summary>
    /// 操作 <c>my-trusted-devices.list</c> 的说明
    /// </summary>
    public const string MyTrustedDevicesListDescription = "my_trusted_devices.list.description";

    /// <summary>
    /// 操作 <c>my-trusted-devices.delete</c> 的说明
    /// </summary>
    public const string MyTrustedDevicesDeleteDescription = "my_trusted_devices.delete.description";

    /// <summary>
    /// 宿主没有配通行密钥
    /// </summary>
    public const string PasskeysNotConfigured = "identity.passkey.not_configured";

    /// <summary>
    /// 通行密钥的票据无效
    /// </summary>
    public const string PasskeyTicketInvalid = "identity.passkey.ticket_invalid";

    /// <summary>
    /// 这个通行密钥没有登记或已删除
    /// </summary>
    public const string PasskeyNotRegistered = "identity.passkey.not_registered";

    /// <summary>
    /// 本人没有这个通行密钥
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string PasskeyNotFound = "identity.passkey.not_found";

    /// <summary>
    /// 通行密钥到了上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string PasskeyLimitReached = "identity.passkey.limit_reached";

    /// <summary>
    /// 这个通行密钥已经登记过
    /// </summary>
    public const string PasskeyTaken = "identity.passkey.taken";

    /// <summary>
    /// 没起名字时通行密钥的缺省名
    /// </summary>
    public const string PasskeyDefaultName = "identity.passkey.default_name";

    /// <summary>
    /// 添加通行密钥的安全通知标题
    /// </summary>
    public const string PasskeyAddedNoticeTitle = "identity.passkey.notice_title";

    /// <summary>
    /// 添加通行密钥的安全通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>（通行密钥的名字）
    /// </remarks>
    public const string PasskeyAddedNoticeContent = "identity.passkey.notice_content";

    /// <summary>
    /// 操作 <c>auth.step-up-methods</c> 的说明
    /// </summary>
    public const string ListStepUpMethodsDescription = "auth.step_up_methods.description";

    /// <summary>
    /// 操作 <c>auth.send-step-up-code</c> 的说明
    /// </summary>
    public const string SendStepUpCodeDescription = "auth.send_step_up_code.description";

    /// <summary>
    /// 操作 <c>auth.step-up</c> 的说明
    /// </summary>
    public const string StepUpDescription = "auth.step_up.description";

    /// <summary>
    /// 二次验证的码不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>remaining</c>（还能试几次）
    /// </remarks>
    public const string StepUpCodeInvalid = "identity.step_up.code_invalid";

    /// <summary>
    /// 二次验证连错次数用完，会话已吊销
    /// </summary>
    public const string StepUpExhausted = "identity.step_up.exhausted";

    /// <summary>
    /// 二次验证的密码不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>remaining</c>（还能试几次）
    /// </remarks>
    public const string StepUpPasswordInvalid = "identity.step_up.password_invalid";

    /// <summary>
    /// 二次验证选了发码或认证器却没给码
    /// </summary>
    public const string StepUpCodeRequired = "identity.step_up.code_required";

    /// <summary>
    /// 二次验证选了密码却没给密码
    /// </summary>
    public const string StepUpPasswordRequired = "identity.step_up.password_required";

    /// <summary>
    /// 验证码用途标题：邮箱二次验证
    /// </summary>
    public const string CodeTitleStepUpEmail = "identity.code.title.step_up_email";

    /// <summary>
    /// 验证码用途标题：手机二次验证
    /// </summary>
    public const string CodeTitleStepUpPhone = "identity.code.title.step_up_phone";

    /// <summary>
    /// 公开事件「用户已创建」的显示名
    /// </summary>
    /// <remarks>
    /// Contracts 的 <c>PublicEvents</c> 里这个事件的 <c>NameKey</c>；Webhook 订阅选事件时按调用方区域显示
    /// </remarks>
    public const string PublicEventUserCreated = "identity.public_events.user_created";

    /// <summary>
    /// 公开事件「用户状态已变更」的显示名
    /// </summary>
    public const string PublicEventUserStatusChanged = "identity.public_events.user_status_changed";

    /// <summary>
    /// 可信设备不存在或不是本人的
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string TrustedDeviceNotFound = "identity.trusted_device.not_found";

    /// <summary>
    /// 安全提醒的参数写错或超出范围
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string SecurityAlertSettingsInvalid = "identity.security_alerts.settings_invalid";

    /// <summary>
    /// 异地登录提醒的标题
    /// </summary>
    public const string NewLocationNoticeTitle = "identity.session.new_location_notice_title";

    /// <summary>
    /// 异地登录提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>、<c>previous</c>
    /// </remarks>
    public const string NewLocationNoticeContent = "identity.session.new_location_notice_content";

    /// <summary>
    /// 用恢复码登录提醒的标题
    /// </summary>
    public const string RecoveryCodeUsedNoticeTitle = "identity.alert.recovery_code_used_title";

    /// <summary>
    /// 用恢复码登录提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>、<c>remaining</c>
    /// </remarks>
    public const string RecoveryCodeUsedNoticeContent = "identity.alert.recovery_code_used_content";

    /// <summary>
    /// 账号锁定提醒的标题
    /// </summary>
    public const string LockedOutNoticeTitle = "identity.alert.locked_out_title";

    /// <summary>
    /// 账号锁定提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>、<c>minutes</c>
    /// </remarks>
    public const string LockedOutNoticeContent = "identity.alert.locked_out_content";

    /// <summary>
    /// 第二步连错提醒的标题
    /// </summary>
    public const string TwoFactorFailedNoticeTitle = "identity.alert.two_factor_failed_title";

    /// <summary>
    /// 第二步连错提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>、<c>count</c>
    /// </remarks>
    public const string TwoFactorFailedNoticeContent = "identity.alert.two_factor_failed_content";

    /// <summary>
    /// 二次验证用完提醒的标题
    /// </summary>
    public const string StepUpExhaustedNoticeTitle = "identity.alert.step_up_exhausted_title";

    /// <summary>
    /// 二次验证用完提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>
    /// </remarks>
    public const string StepUpExhaustedNoticeContent = "identity.alert.step_up_exhausted_content";

    /// <summary>
    /// 刷新令牌被再次使用提醒的标题
    /// </summary>
    public const string RefreshReusedNoticeTitle = "identity.alert.refresh_reused_title";

    /// <summary>
    /// 刷新令牌被再次使用提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>
    /// </remarks>
    public const string RefreshReusedNoticeContent = "identity.alert.refresh_reused_content";

    /// <summary>
    /// 开启双因素提醒的标题
    /// </summary>
    public const string TwoFactorEnabledNoticeTitle = "identity.alert.two_factor_enabled_title";

    /// <summary>
    /// 开启双因素提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>method</c>
    /// </remarks>
    public const string TwoFactorEnabledNoticeContent = "identity.alert.two_factor_enabled_content";

    /// <summary>
    /// 关闭双因素提醒的标题
    /// </summary>
    public const string TwoFactorDisabledNoticeTitle = "identity.alert.two_factor_disabled_title";

    /// <summary>
    /// 关闭双因素提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>method</c>
    /// </remarks>
    public const string TwoFactorDisabledNoticeContent = "identity.alert.two_factor_disabled_content";

    /// <summary>
    /// 重新生成恢复码提醒的标题
    /// </summary>
    public const string RecoveryCodesRegeneratedNoticeTitle = "identity.alert.recovery_codes_regenerated_title";

    /// <summary>
    /// 重新生成恢复码提醒的正文
    /// </summary>
    public const string RecoveryCodesRegeneratedNoticeContent = "identity.alert.recovery_codes_regenerated_content";

    /// <summary>
    /// 管理员重置密码提醒的标题
    /// </summary>
    public const string AdminPasswordResetNoticeTitle = "identity.alert.admin_password_reset_title";

    /// <summary>
    /// 管理员重置密码提醒的正文
    /// </summary>
    public const string AdminPasswordResetNoticeContent = "identity.alert.admin_password_reset_content";

    /// <summary>
    /// 管理员重置双因素提醒的标题
    /// </summary>
    public const string AdminTwoFactorResetNoticeTitle = "identity.alert.admin_two_factor_reset_title";

    /// <summary>
    /// 管理员重置双因素提醒的正文
    /// </summary>
    public const string AdminTwoFactorResetNoticeContent = "identity.alert.admin_two_factor_reset_content";

    /// <summary>
    /// 管理员锁定账号提醒的标题
    /// </summary>
    public const string AdminLockedNoticeTitle = "identity.alert.admin_locked_title";

    /// <summary>
    /// 管理员锁定账号提醒的正文
    /// </summary>
    public const string AdminLockedNoticeContent = "identity.alert.admin_locked_content";

    /// <summary>
    /// 管理员停用账号提醒的标题
    /// </summary>
    public const string AdminDisabledNoticeTitle = "identity.alert.admin_disabled_title";

    /// <summary>
    /// 管理员停用账号提醒的正文
    /// </summary>
    public const string AdminDisabledNoticeContent = "identity.alert.admin_disabled_content";

    /// <summary>
    /// 管理员取消可信设备提醒的标题
    /// </summary>
    public const string AdminTrustedDevicesRevokedNoticeTitle = "identity.alert.admin_trusted_devices_revoked_title";

    /// <summary>
    /// 管理员取消可信设备提醒的正文
    /// </summary>
    public const string AdminTrustedDevicesRevokedNoticeContent = "identity.alert.admin_trusted_devices_revoked_content";

    /// <summary>
    /// 找回密码完成提醒的标题
    /// </summary>
    public const string PasswordRecoveredNoticeTitle = "identity.alert.password_recovered_title";

    /// <summary>
    /// 找回密码完成提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>client</c>
    /// </remarks>
    public const string PasswordRecoveredNoticeContent = "identity.alert.password_recovered_content";

    /// <summary>
    /// 解绑第三方账号提醒的标题
    /// </summary>
    public const string ExternalUnlinkedNoticeTitle = "identity.external.unlinked_notice_title";

    /// <summary>
    /// 解绑第三方账号提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>provider</c>
    /// </remarks>
    public const string ExternalUnlinkedNoticeContent = "identity.external.unlinked_notice_content";

    /// <summary>
    /// 删除通行密钥提醒的标题
    /// </summary>
    public const string PasskeyDeletedNoticeTitle = "identity.passkey.deleted_notice_title";

    /// <summary>
    /// 删除通行密钥提醒的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string PasskeyDeletedNoticeContent = "identity.passkey.deleted_notice_content";

    /// <summary>
    /// 双因素方式名：认证器
    /// </summary>
    public const string TwoFactorMethodTotp = "identity.two_factor.method_name.totp";

    /// <summary>
    /// 双因素方式名：邮箱验证码
    /// </summary>
    public const string TwoFactorMethodEmail = "identity.two_factor.method_name.email";

    /// <summary>
    /// 双因素方式名：短信验证码
    /// </summary>
    public const string TwoFactorMethodPhone = "identity.two_factor.method_name.phone";

    /// <summary>
    /// 双因素方式名：恢复码
    /// </summary>
    public const string TwoFactorMethodRecoveryCode = "identity.two_factor.method_name.recovery_code";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(IdentityMessages)));

    /// <summary>
    /// 本包的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
