/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

// ==================== 个人中心类型 ====================

export interface UserProfile {
  userId: string
  userName: string
  realName?: string
  nickName?: string
  avatar?: string
  email?: string
  phone?: string
  gender: number
  birthday?: string
  timeZone?: string
  country?: string
  /** 收消息用的语言，没填即用界面语言 */
  language?: string
  remark?: string
  tenantId?: null | string
  lastLoginTime?: string
  lastLoginIp?: string
  isSystemAccount: boolean
  twoFactorEnabled: boolean
  /** 位标志（可组合）：1=TOTP 2=邮箱 4=手机，0=未启用 */
  twoFactorMethod: number
  emailVerified: boolean
  phoneVerified: boolean
  lastPasswordChangeTime?: string
  lastUserNameChangeTime?: string
  canChangeUserName: boolean
  /** 是否已锁定 */
  isLocked: boolean
  /** 锁定结束时间 */
  lockoutEndTime?: string
  /** 连续失败登录次数 */
  failedLoginAttempts: number
  /** 最后失败登录时间 */
  lastFailedLoginTime?: string
  /** 还没用过的双因素恢复码个数，没生成过或已用完为 0 */
  recoveryCodesRemaining: number
  /** 恢复码的生成时间 */
  recoveryCodesGeneratedAt?: string
}

/**
 * 保存本人资料（后端 `profile.update`，整体覆盖；nickName 即显示名、必填，gender 是壳层的数字 0 未设置 / 1 男 / 2 女，空白当作没填）
 * 资料里没有头像与时区：头像走上传端点与 `profile.remove-avatar`（uploadAvatarApi / removeAvatarApi），时区是偏好
 * language 是收消息用的语言，与偏好里的界面语言是两回事，空着即用界面语言
 */
export interface UpdateProfileParams {
  nickName: string
  realName?: string
  gender: number
  birthday?: string
  country?: string
  language?: null | string
  remark?: string
}

export interface ChangePasswordParams {
  oldPassword: string
  newPassword: string
}

export interface ChangeEmailParams {
  newEmail: string
  password: string
}

export interface ChangePhoneParams {
  newPhone: string
  password: string
}

/**
 * 个人中心「登录日志」的结果（含认证审计事件）：
 * 后端记的是认证事件 + 成败 + 错误码，由壳层（src/app/context.ts）按事件换成这里的结果；RolesActivated 对应会话角色激活
 */
export type LoginAuditResult
  = | 'AccountDisabled'
    | 'AccountLocked'
    | 'Failed'
    | 'ImpersonationEnded'
    | 'ImpersonationStarted'
    | 'InvalidCredentials'
    | 'Logout'
    | 'MfaBound'
    | 'MfaUnbound'
    | 'PasswordChanged'
    | 'PasswordReset'
    | 'RecoveryCodesGenerated'
    | 'RequiresTwoFactor'
    | 'RolesActivated'
    | 'SessionRevoked'
    | 'StepUpVerified'
    | 'Success'
    | 'TenantSwitched'
    | 'TokenRefreshed'
    | 'TwoFactorFailed'

export interface LoginLogItem {
  loginTime: string
  loginIp?: string
  loginLocation?: string
  browser?: string
  os?: string
  loginResult: LoginAuditResult
  message?: string
}

export interface LoginLogPage {
  items: LoginLogItem[]
  total: number
}

export interface ChangeUserNameParams {
  userName: string
  password: string
}

export interface UserSessionItem {
  sessionId: string
  deviceName?: string
  deviceType: number
  browser?: string
  operatingSystem?: string
  ipAddress?: string
  location?: string
  loginTime: string
  lastActivityTime: string
  isCurrent: boolean
}

/** 本人信任的一台设备（后端 `my-trusted-devices.list`）：信任期内在这台设备登录免两步验证 */
export interface TrustedDeviceItem {
  id: string
  deviceType: number
  browser?: string
  operatingSystem?: string
  ipAddress?: string
  location?: string
  trustedTime: string
  /** 信任到期时间（按系统参数现在的天数算） */
  trustedUntil: string
  lastSeenTime: string
  isCurrent: boolean
}

/** 本人的可信设备与平台给的信任天数（0 即没开放「记住这台设备」） */
export interface TrustedDeviceList {
  items: TrustedDeviceItem[]
  rememberDeviceDays: number
}

/** 「不是我」的处置结果（后端 `profile.secure-account`） */
export interface SecureAccountResult {
  sessionsRevoked: number
  devicesUntrusted: number
}

/**
 * 新生成的一组双因素恢复码（后端 `profile.generate-recovery-codes`）：明文只给这一次，旧的一组作废
 */
export interface RecoveryCodesResult {
  codes: string[]
  generatedAt: string
}

export interface TwoFactorSetupResult {
  sharedKey: string
  authenticatorUri: string
}

/**
 * 用户通知偏好（渠道 × 类型；与后端 `profile.notification-preference` 同名同义，整体覆盖保存，没保存过即全收）
 * 强制阅读与紧急通知不受偏好影响
 */
export interface NotificationPreference {
  channelInApp: boolean
  channelEmail: boolean
  channelSms: boolean
  typeAnnouncement: boolean
  typeTask: boolean
  typeSecurity: boolean
}

/**
 * 绑定的第三方账号（个人中心「账号绑定」；后端 `ExternalLoginResponse` 的投影）：
 * provider 是规范的提供方类型（github / gitee / google / qq / wechat / wecom / lark / dingtalk），登录配置里的名称可能是自定义的；
 * providerDisplayName 是第三方账号自己的显示名
 */
export interface ExternalLoginItem {
  provider: string
  providerDisplayName?: string
  email?: string
  avatarUrl?: string
  lastLoginTime?: string
}

/** 本人的一个通行密钥（个人中心「账号安全」；对应后端 `my-passkeys.list` 的一项） */
export interface PasskeyItem {
  id: string
  name: string
  /** 能在设备之间同步（同步的通行密钥换了设备照样能用） */
  backupEligible: boolean
  createdTime: string
  lastUsedTime?: string
}

/** 一段时间里的次数与在线时长（个人中心「统计」；对应后端 `my-activity.summary` 的 logins / accesses / operations / onlineSeconds） */
export interface UserActivityPeriod {
  loginCount: number
  accessCount: number
  operationCount: number
  /** 在线时长（秒） */
  onlineTime: number
}

/** 有活动的一天（日期是 yyyy-MM-dd，按请求的时区分天） */
export interface UserActivityTrendPoint {
  date: string
  accessCount: number
  operationCount: number
  /** 在线时长（分钟） */
  onlineMinutes: number
}

/** 本人的活跃度：今天、本周（周一起）、本月的次数，最近一次的时间（近一年内，没有即不给），近 371 天里有活动的日子（稀疏、日期正序） */
export interface UserActivity {
  today: UserActivityPeriod
  thisWeek: UserActivityPeriod
  thisMonth: UserActivityPeriod
  lastLoginTime?: string
  lastAccessTime?: string
  lastOperationTime?: string
  trend: UserActivityTrendPoint[]
}

/** 个人 API 凭证（与后端 ProfileApiCredentialDto 对应；Status 经 JsonStringEnumConverter 序列化为字符串） */
export interface ApiCredentialItem {
  basicId: number | string
  credentialName: string
  appKey: string
  status: 'Disabled' | 'Enabled'
  lastUsedTime?: string | null
  expirationTime?: string | null
  createdTime: string
}

/** 个人 API 凭证密钥（明文 Secret 仅创建/滚动时返回一次） */
export interface ApiCredentialSecret {
  basicId: number | string
  appKey: string
  appSecret: string
}

/** 开放接口的调用安全设置（签名算法与 IP 白名单，作用于本人全部凭证；algorithms 为可选的签名算法） */
export interface ApiCallSettings {
  signAlgorithm: string
  ipWhitelist: string[]
  algorithms: string[]
}

/** 本人的登录 IP 白名单；enabled 为后端是否在核对，currentIp 是这次请求的来源地址 */
export interface LoginIpAllowList {
  ipAllowList: string[]
  currentIp: string | null
  enabled: boolean
}

/** 我的 OAuth 应用（个人中心开发者设置；与后端 MyOAuthAppItemDto 对应） */
export interface MyOAuthAppItem {
  basicId: number | string
  clientId: string
  appName: string
  appDescription?: string | null
  homepage?: string | null
  logo?: string | null
  redirectUris?: string | null
  clientType: 'Confidential' | 'Public'
  grantTypes: string
  scopes?: string | null
  status: 'Disabled' | 'Enabled'
  createdTime: string
}

/** 我的 OAuth 应用密钥（明文仅创建/重置机密客户端时返回一次；公开客户端为空） */
export interface MyOAuthAppSecret {
  basicId: number | string
  clientId: string
  clientType: 'Confidential' | 'Public'
  clientSecret: string
}

/** 创建我的 OAuth 应用入参（精简字段 + 客户端类型） */
export interface MyOAuthAppCreateInput {
  appName: string
  clientType: 'Confidential' | 'Public'
  homepage?: string | null
  appDescription?: string | null
  redirectUris: string
  logo?: string | null
}

/** 已授权的第三方应用（个人中心「OAuth 应用」页签；与后端 OAuthConsentResponse 对应，授权时间沿用壳层的 *Time 命名） */
export interface OAuthConsentItem {
  clientId: string
  appName?: string | null
  logo?: string | null
  homepage?: string | null
  scopes: string[]
  grantedTime: string
}

/** 更新我的 OAuth 应用入参 */
export interface MyOAuthAppUpdateInput {
  basicId: number | string
  appName: string
  homepage?: string | null
  appDescription?: string | null
  redirectUris: string
  logo?: string | null
}

/** 我的 Webhook 订阅（个人中心「Webhook 订阅」页签；与后端 WebhookSubscriptionResponse 对应，时间沿用壳层的 *Time 命名） */
export interface MyWebhookSubscriptionItem {
  id: string
  name: string
  url: string
  eventTypes: string[]
  /** AutoDisabled：连续失败达到阈值被自动停用 */
  status: 'AutoDisabled' | 'Disabled' | 'Enabled'
  successText: string | null
  failureThreshold: number
  consecutiveFailures: number
  autoDisabledTime: string | null
  remark: string | null
  createdTime: string
}

/** 新建或重置后的签名密钥（明文只此一次） */
export interface MyWebhookSubscriptionSecret {
  id: string
  secret: string
}

/** 新建与修改我的 Webhook 订阅的内容（状态与密钥不在其中） */
export interface MyWebhookSubscriptionInput {
  name: string
  url: string
  eventTypes: string[]
  successText?: string | null
  failureThreshold: number
  remark?: string | null
}

/** 可订阅的事件（平台的公开领域事件；名称按当前语言，说明是英文） */
export interface WebhookEventTypeItem {
  type: string
  name: string
  description: string
}
