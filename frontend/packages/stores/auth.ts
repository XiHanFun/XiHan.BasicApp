/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ResponseOf, StepUpMethod, TwoFactorMethod } from '~/contracts'
import type { EmailLoginParams, ImpersonationCandidate, ImpersonationCandidateQuery, ImpersonationTenantOption, LoginParams, LoginResponse, OAuthProviderItem, PhoneLoginParams, SessionRoleOption, StartImpersonationParams } from '~/types'
import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { START_LOCATION } from 'vue-router'
import { clearLockState, isLockedState } from '~/composables/session-lock'
import { dialog } from '~/composables/ui-service'
import { destroyAllSignalRConnections } from '~/composables/useSignalR'
import { LOGIN_PATH } from '~/constants'
import { auth as authApi } from '~/contracts'
import { $t } from '~/locales'
import { endpointUrl } from '~/request'
import { getPasskey } from '~/utils'
import { useAccessStore } from './access'
import { useAppContext } from './app-context'
import { useFavoritesStore } from './favorites'
import { isFavoritesSyncEnabled, resetPreferenceBackendSync } from './helpers'
import { relaunchApp } from './relaunch'
import { useSplitViewStore } from './split-view'
import { useTabbarStore } from './tabbar'

const SESSION_KEY = 'xihan.next.session'
/** 跨标签页的刷新锁：同一时刻只有一个标签页拿刷新令牌去换，排在后面的先看存储里有没有换好的 */
const REFRESH_LOCK = 'xihan.next.session-refresh'
/** 换上下文的广播：切换租户、激活角色、模仿与退出模仿之后写一下，别的标签页跟着整页重建 */
const SESSION_CONTEXT_KEY = 'xihan.next.session-context'
/** 退出登录的广播：主动退出时写一下，别的标签页跟着清掉本地状态。会话只是过期时不写，各标签页留着自己的标签页与分屏 */
const SIGNED_OUT_KEY = 'xihan.next.signed-out'
/** 被强制下线的原因，连同是哪个会话：先收到推送的标签页清会话之前写下，跟着失效的标签页拿它向本人说明 */
const OFFLINE_REASON_KEY = 'xihan.next.offline-reason'
/** 会话没了时记下是谁的：本标签页的标签页与分屏还是他的，登录时据此认出换没换人 */
const EXPIRED_USER_KEY = 'xihan.next.expired-user'
/** 模仿 / 退出模仿后整页重建前留的标记：重建后的偏好水合不拿本地那份（属于上一身份）给新身份播种 */
const IDENTITY_SWITCHED_KEY = 'xihan.next.identity-switched'

/** 取走（并清除）身份切换标记：本次页面生命周期是不是刚经模仿换了身份 */
export function takeIdentitySwitchedMarker(): boolean {
  try {
    const marked = sessionStorage.getItem(IDENTITY_SWITCHED_KEY) !== null
    sessionStorage.removeItem(IDENTITY_SWITCHED_KEY)
    return marked
  }
  catch {
    // 存储不可用，当作没换过身份
    return false
  }
}

/**
 * 退出时清掉会话级存储，只留身份切换标记
 * 标记等重建后的守卫取走；模仿后权限没装载成就回了登录页时它还在，下一个登录的人照样不拿上一身份的偏好播种
 */
function clearSessionStorage(): void {
  try {
    const marker = sessionStorage.getItem(IDENTITY_SWITCHED_KEY)
    sessionStorage.clear()
    if (marker !== null)
      sessionStorage.setItem(IDENTITY_SWITCHED_KEY, marker)
  }
  catch {}
}

/** 记下会话没了的是哪个用户；存储不可用时记不上，登录时按没有上一个人处理 */
function writeExpiredUser(userId: string): void {
  try {
    sessionStorage.setItem(EXPIRED_USER_KEY, userId)
  }
  catch {}
}

/** 会话没了的是哪个用户；没有记录（新开的标签页、主动退出之后）为 null */
function readExpiredUser(): string | null {
  try {
    return sessionStorage.getItem(EXPIRED_USER_KEY)
  }
  catch {
    return null
  }
}

/** 取走（并清除）会话没了的用户 */
function takeExpiredUser(): string | null {
  const userId = readExpiredUser()
  try {
    sessionStorage.removeItem(EXPIRED_USER_KEY)
  }
  catch {}
  return userId
}

/** 记下这个会话被强制下线的原因；存储不可用时记不上，别的标签页按没有原因说明 */
function writeOfflineReason(sessionId: string, reason: string): void {
  try {
    localStorage.setItem(OFFLINE_REASON_KEY, JSON.stringify({ sessionId, reason }))
  }
  catch {}
}

/** 这个会话被强制下线的原因；没有记录，或记的是别的会话，为 null */
function readOfflineReason(sessionId: string): string | null {
  try {
    const record = JSON.parse(localStorage.getItem(OFFLINE_REASON_KEY) ?? 'null') as { sessionId?: unknown, reason?: unknown } | null
    return record?.sessionId === sessionId && typeof record.reason === 'string'
      ? record.reason
      : null
  }
  catch {
    // 存储不可用或记录读不出，当作没有原因
    return null
  }
}

/** 登录 / 刷新返回的会话：访问令牌、刷新令牌、会话 ID、当前租户与用户资料（后端 `TokenResponse`） */
export type Session = ResponseOf<'auth.refresh'>

/** 双因素方式：契约是 `Totp` / `Email` / `Phone` / `RecoveryCode`，登录页按小写标识 `totp` / `email` / `phone` / `recovery` 认 */
const PAGE_METHODS: Record<TwoFactorMethod, string> = {
  Totp: 'totp',
  Email: 'email',
  Phone: 'phone',
  RecoveryCode: 'recovery',
}

/** 登录页的小写标识换回契约的双因素方式；认不出即抛错 */
function contractMethodOf(method: string | undefined): TwoFactorMethod {
  const found = (Object.keys(PAGE_METHODS) as TwoFactorMethod[]).find(key => PAGE_METHODS[key] === method)
  if (!found)
    throw new Error(`未知的双因素方式 ${method}`)
  return found
}

type TwoFactorChallenge = NonNullable<ResponseOf<'auth.login'>['twoFactor']>

/** 双因素挑战（`auth.login` 与 `auth.external-login` 同一形态）→ 登录页认的响应 */
function toPageChallenge(twoFactor: TwoFactorChallenge): LoginResponse {
  return {
    requiresTwoFactor: true,
    availableTwoFactorMethods: twoFactor.methods.map(method => PAGE_METHODS[method]),
    twoFactorMethod: twoFactor.method ? PAGE_METHODS[twoFactor.method] : undefined,
    codeSent: twoFactor.codeSent,
    twoFactorTicket: twoFactor.ticket,
    rememberDeviceDays: twoFactor.rememberDeviceDays,
    token: null,
  }
}

/** 回跳只认站内路径（防开放重定向） */
function safeRedirect(redirect: string | undefined): string {
  return redirect && redirect.startsWith('/') && !redirect.startsWith('//')
    ? redirect
    : '/'
}

// ==================== 第三方登录 / 绑定的发起记录 ====================

const OAUTH_PENDING_KEY = 'xihan.next.oauth-pending'
/** 发起记录的时限：与后端 state 的有效期（10 分钟）一致，过了回调本就失败 */
const OAUTH_PENDING_TTL_MS = 10 * 60 * 1000

/** 第三方流程的用途：登录（登录页发起）或绑定（个人中心发起），与回调地址上的 `mode` 同值 */
export type OAuthMode = 'bind' | 'login'

/**
 * 本标签页发起的第三方流程：整页跳走前记进 sessionStorage，回调页取走并核对用途与提供方
 * 回调地址上的一次性票据谁拿到谁能用，只认这个标签页自己发起的流程带回来的：别人发来的回调链接（带着他的票据）
 * 不会让当前登录的人确认绑上他的第三方账号，也不会把未登录的人登进他的账号。登录页的回跳地址随记录带回来
 */
export interface OAuthPending {
  mode: OAuthMode
  /** 提供方名称（登录配置里的 name，小写，与回调地址上的 `provider` 同值） */
  provider: string
  redirect?: string
  startedAt: number
}

/** 整页跳走前记下发起的第三方流程；存储不可用时记不上，回调页按没有发起记录处理 */
function writeOAuthPending(pending: OAuthPending): void {
  try {
    sessionStorage.setItem(OAUTH_PENDING_KEY, JSON.stringify(pending))
  }
  catch {}
}

/** 取走（并清除）发起记录；没有、过期或格式不对即 null */
export function takeOAuthPending(): OAuthPending | null {
  try {
    const raw = sessionStorage.getItem(OAUTH_PENDING_KEY)
    // 先删再判断，一份记录只能用一次
    sessionStorage.removeItem(OAUTH_PENDING_KEY)
    if (!raw)
      return null
    const parsed = JSON.parse(raw) as Partial<OAuthPending>
    if ((parsed.mode !== 'login' && parsed.mode !== 'bind') || typeof parsed.provider !== 'string' || typeof parsed.startedAt !== 'number')
      return null
    if (Date.now() - parsed.startedAt > OAUTH_PENDING_TTL_MS)
      return null
    return {
      mode: parsed.mode,
      provider: parsed.provider,
      startedAt: parsed.startedAt,
      ...(typeof parsed.redirect === 'string'
        ? { redirect: parsed.redirect }
        : {}),
    }
  }
  catch {
    return null
  }
}

/**
 * 第三方登录的发起地址：普通端点，整页跳转、不经请求层、不带令牌
 * 带注册地租户（登录页那一栏，平台账号留空即不带）；绑定的发起地址由后端给（`profile.begin-external-bind`，带着本人的绑定意图）
 */
export function oauthChallengeUrl(provider: string, tenant?: string): string {
  const query = new URLSearchParams({ mode: 'login' })
  const home = tenant?.trim()
  if (home)
    query.set('tenant', home)
  return endpointUrl(`/api/oauth/${encodeURIComponent(provider)}/challenge?${query.toString()}`)
}
export type SessionUser = Session['user']
/** `auth.permissions`：有效权限码、角色、菜单树与页面码 */
export type Permissions = ResponseOf<'auth.permissions'>
export type MenuNode = Permissions['menus'][number]

/** 读存下的会话；没有、读不出或缺令牌与用户的即 null */
function readSession(): Session | null {
  try {
    const raw = localStorage.getItem(SESSION_KEY)
    if (!raw)
      return null
    const parsed = JSON.parse(raw) as Partial<Session>
    return typeof parsed.accessToken === 'string' && typeof parsed.refreshToken === 'string' && parsed.user
      ? (parsed as Session)
      : null
  }
  catch {
    return null
  }
}

/** 存下会话，null 即删掉；存储不可用时会话只留在内存里 */
function writeSession(session: Session | null): void {
  try {
    if (session)
      localStorage.setItem(SESSION_KEY, JSON.stringify(session))
    else localStorage.removeItem(SESSION_KEY)
  }
  catch {}
}

/**
 * 两份会话是不是同一上下文：同一会话、同一用户、同一租户
 * 同一上下文里变的只是令牌与资料（续签、二次验证、改资料），别的标签页原样接过；否则要整页重建
 */
function sameContext(a: Session, b: Session): boolean {
  return a.sessionId === b.sessionId && a.user.id === b.user.id && (a.tenantId ?? null) === (b.tenantId ?? null)
}

/** 广播给别的标签页（换上下文、退出登录）：值每次不同才会触发它们的 storage 事件 */
function announce(key: typeof SESSION_CONTEXT_KEY | typeof SIGNED_OUT_KEY): void {
  try {
    localStorage.setItem(key, `${Date.now()}-${Math.random()}`)
  }
  catch {}
}

/**
 * 跨标签页互斥地跑一段（同源共用一把锁）
 * 没有 Web Locks（非安全上下文）就直接跑，同时刷新落败的一方再按存储里的会话接回
 */
function withRefreshLock<T>(run: () => Promise<T>): Promise<T> {
  const locks = globalThis.navigator?.locks
  return locks
    ? locks.request(REFRESH_LOCK, run)
    : run()
}

/** 整页重建或回登录页途中：调用方等不到结果，也就不会当成刷新失败去清掉别的标签页正在用的会话 */
function leavingPage(): Promise<never> {
  return new Promise<never>(() => {})
}

/** 别的标签页改了会话：只交给最近建起的 store（测试与热更新会重建它），监听只挂一次 */
let storageFollower: ((event: StorageEvent) => void) | null = null
let storageListening = false

/** 换上处理别的标签页改动的函数；监听只挂一次，没有 window 的环境不挂 */
function followStorage(handler: (event: StorageEvent) => void): void {
  storageFollower = handler
  if (storageListening || typeof window === 'undefined')
    return
  window.addEventListener('storage', event => storageFollower?.(event))
  storageListening = true
}

/**
 * 会话与权限：`auth.login` 写入会话，`auth.refresh` 轮换（单飞，并发的未认证重放共用一次刷新），`auth.logout` 吊销并清掉；
 * `auth.permissions` 在路由守卫首次进入时装载；刷新令牌后当场重取、取到之前沿用手里这份，下次导航再由守卫连路由一起重装，角色变化随之生效
 * 登录与刷新匿名调用（不带旧令牌，否则过期令牌先在 Authenticate 阶段被拒）。授权以后端为准，这里只保存后端返回的结果，`can` 精确匹配、不认通配
 */
export const useAuthStore = defineStore('auth', () => {
  const session = ref<Session | null>(readSession())
  const permissions = ref<Permissions | null>(null)
  /** 换过令牌、菜单路由还没按新权限重装：下次导航由路由守卫重新装载 */
  const permissionsStale = ref(false)
  let refreshing: Promise<string | null> | null = null
  let renewing = false
  /** 「会话已失效」的说明开着：下线推送与别的标签页清掉会话先后都会到，只说明一次 */
  let explainingOffline = false

  const isAuthenticated = computed(() => session.value !== null)
  const accessToken = computed(() => session.value?.accessToken ?? null)
  const user = computed(() => session.value?.user ?? null)
  const tenantId = computed(() => session.value?.tenantId ?? null)
  const mustChangePassword = computed(() => session.value?.mustChangePassword ?? false)
  const granted = computed(() => new Set(permissions.value?.permissions ?? []))
  const menus = computed(() => permissions.value?.menus ?? [])

  /** 换掉当前会话并存下；清空会话时权限一起清 */
  function store(next: Session | null) {
    session.value = next
    writeSession(next)
    if (!next)
      permissions.value = null
  }

  /**
   * 改会话里的资料、令牌不动：以存储里最新的一份为底，免得把别的标签页刚换的令牌盖回旧的
   * 存储里已是别的上下文即本标签页正要整页重建，不再写；存储里没有（别处刚退出，或存储不可用）只改本标签页，不把会话写回去
   */
  function patchSession(patch: Partial<Session>): void {
    const current = session.value
    if (!current)
      return
    const latest = readSession()
    if (!latest) {
      session.value = {
        ...current,
        ...patch,
      }
      return
    }
    if (sameContext(latest, current)) {
      store({
        ...latest,
        ...patch,
      })
    }
  }

  /**
   * 跟上别的标签页写下的会话
   * 同一上下文只换令牌与资料；会话没了（别处先收到下线推送或先发现过期）即向本人说明原因，确认后回登录页；换了会话、用户或租户即整页重建，本标签页的壳层属于上一上下文
   * 过期之后同一个人在别处重新登录，本标签页接过会话、回到原来的页面，标签页还在；换了人则先清掉上一个人的再重建
   * @returns 接过来的会话；要离开本页即 null
   */
  function follow(next: Session | null): Session | null {
    const current = session.value
    if (!next) {
      // 自己的下线推送可能还没到、也可能收不到，说明不能只靠它；没有原因的是别处发现过期
      if (current)
        void explainOffline(readOfflineReason(current.sessionId) ?? $t('page.signalr.session_lost_reason'))
      return null
    }
    if (current && sameContext(current, next)) {
      session.value = next
      return next
    }
    const previous = current?.user.id ?? readExpiredUser()
    if (!current && previous === next.user.id) {
      void resume(next)
      return next
    }
    if (previous !== null && previous !== next.user.id)
      clearLocalState(previous)
    relaunchApp()
    return null
  }

  followStorage((event) => {
    if (event.storageArea !== null && event.storageArea !== localStorage)
      return
    // 别处主动退出，或整个清空了 localStorage（key 为 null）：本标签页也按退出清掉，过期后停在登录页的同样清
    if (event.key === SIGNED_OUT_KEY || event.key === null) {
      if (session.value || readExpiredUser() !== null) {
        clear()
        void endSession({ revoke: false, broadcast: false }).then(() => {
          // 停用账号时下线推送可能先到，说明已经弹出：主动退出不用说明，它没有别的办法收起，整页重建
          if (explainingOffline)
            relaunchApp()
        })
      }
    }
    else if (event.key === SESSION_KEY) {
      follow(readSession())
    }
    else if (event.key === SESSION_CONTEXT_KEY && session.value) {
      relaunchApp()
    }
  })

  /** 是否持有某个权限码（精确匹配；后端已把 `*` 展开） */
  function can(permission: string): boolean {
    return granted.value.has(permission)
  }

  const loginLoading = ref(false)

  /**
   * 密码登录（两步验证各段共用）：拿到令牌即存会话、跳回跳地址并返回 null
   * 不带票据是首段（`auth.login`），开了双因素即返回挑战、不存会话；带票据与验证码是第二段（`auth.verify-two-factor`）
   * 点击、Enter、验证码输满自动提交都汇到此，`loginLoading` 同步置位守住重入
   */
  async function login(params: LoginParams, redirect?: string): Promise<LoginResponse | null> {
    if (loginLoading.value)
      return null
    loginLoading.value = true
    try {
      if (params.twoFactorTicket) {
        const method = contractMethodOf(params.twoFactorMethod)
        // 没带码：登录页选好邮箱 / 短信方式或点重发，凭票据请服务端发码（认证器不发码，登录页不走这里）
        if (!params.twoFactorCode) {
          await authApi.sendTwoFactorCode({ ticket: params.twoFactorTicket, method }, { anonymous: true })
          return {
            requiresTwoFactor: true,
            twoFactorMethod: params.twoFactorMethod,
            codeSent: true,
            twoFactorTicket: params.twoFactorTicket,
            token: null,
          }
        }
        const token = await authApi.verifyTwoFactor({
          ticket: params.twoFactorTicket,
          method,
          code: params.twoFactorCode,
          rememberDevice: params.rememberDevice ?? false,
        }, { anonymous: true })
        await afterLogin(token, redirect)
        return null
      }
      const result = await authApi.login({
        userName: params.username.trim(),
        password: params.password,
        tenant: params.tenant?.trim() || null,
        captchaId: params.captchaId ?? null,
        captchaCode: params.captchaCode ?? null,
      }, { anonymous: true })
      if (result.twoFactor)
        return toPageChallenge(result.twoFactor)
      if (!result.token)
        throw new Error('登录响应既没有令牌也没有双因素挑战')
      await afterLogin(result.token, redirect)
      return null
    }
    finally {
      loginLoading.value = false
    }
  }

  /**
   * 存下会话后跳到回跳地址（缺省首页）；权限与菜单由路由守卫首次进入时装载
   * 上次会话过期或被强制下线时留着的标签页、分屏与收藏：同一个人接着用；换了人就按退出登录清掉，也不去上一个人的页面，从首页开始
   */
  async function afterLogin(token: Session, redirect?: string): Promise<void> {
    const previous = takeExpiredUser()
    const switched = previous !== null && previous !== token.user.id
    if (switched)
      clearLocalState(previous)
    store(token)
    const router = await useAppContext().getRouter()
    await router.replace(switched
      ? '/'
      : safeRedirect(redirect))
  }

  /** 会话没了之后，同一个人在别的标签页重新登录了：接过会话，回到登录页上带着的地址 */
  async function resume(next: Session): Promise<void> {
    takeExpiredUser()
    session.value = next
    const router = await useAppContext().getRouter()
    const current = router.currentRoute.value
    // 还停在原来的页面（失效的说明没关）：原地重新加载，按新会话重装菜单，标签页照旧
    if (current.path !== LOGIN_PATH) {
      window.location.reload()
      return
    }
    const { redirect } = current.query
    await router.replace(safeRedirect(typeof redirect === 'string'
      ? redirect
      : undefined))
  }

  /** 第三方登录：整页跳去发起，带注册地租户；回跳地址随发起记录带回 */
  function startOAuthLogin(provider: OAuthProviderItem, options: { tenant?: string, redirect?: string } = {}): void {
    writeOAuthPending({
      mode: 'login',
      provider: provider.name.toLowerCase(),
      startedAt: Date.now(),
      ...(options.redirect
        ? { redirect: options.redirect }
        : {}),
    })
    window.location.assign(oauthChallengeUrl(provider.name, options.tenant))
  }

  /**
   * 绑定第三方账号（个人中心发起）：领到本人绑定意图的发起地址后整页跳去
   * 回调页由本人调 `profile.link-external` 确认
   */
  async function startOAuthBind(provider: string): Promise<void> {
    const url = await useAppContext().apis.beginOAuthBindApi(provider)
    writeOAuthPending({
      mode: 'bind',
      provider: provider.toLowerCase(),
      startedAt: Date.now(),
    })
    window.location.assign(endpointUrl(url))
  }

  /** 第三方登录换来的双因素挑战：登录页挂载时取走，直接进验证阶段 */
  const pendingTwoFactor = ref<LoginResponse | null>(null)

  /**
   * 第三方登录回调：一次性票据经 `auth.external-login` 换令牌
   * 拿到令牌即同密码登录存会话、跳回跳地址；开了双因素即记下挑战、带回跳地址回登录页，由两步验证阶段凭挑战票据走 `auth.verify-two-factor`
   */
  async function handleOAuthCallback(ticket: string, redirect?: string): Promise<void> {
    await finishOrChallenge(() => authApi.externalLogin({ ticket }, { anonymous: true }), redirect)
  }

  /**
   * 验证码登录（`auth.login-by-code`，带注册地租户）
   * 同第三方登录：拿到令牌即落地，开了双因素即记下挑战、回登录页由两步验证阶段接着走
   */
  async function loginByPhoneCode(params: PhoneLoginParams, redirect?: string): Promise<void> {
    await finishOrChallenge(() => authApi.loginByCode({
      channel: 'Phone',
      target: params.phone.trim(),
      code: params.code,
      tenant: params.tenant?.trim() || null,
    }, { anonymous: true }), redirect)
  }

  /** 邮箱验证码登录（同上） */
  async function loginByEmailCode(params: EmailLoginParams, redirect?: string): Promise<void> {
    await finishOrChallenge(() => authApi.loginByCode({
      channel: 'Email',
      target: params.email.trim(),
      code: params.code,
      tenant: params.tenant?.trim() || null,
    }, { anonymous: true }), redirect)
  }

  /**
   * 通行密钥登录（`auth.begin-passkey-login` → 浏览器选通行密钥 → `auth.login-by-passkey`）
   * 不填账号与租户，由通行密钥找到账号与注册地；本人取消选择时抛 NotAllowedError，由登录页静默收下
   */
  async function loginByPasskey(redirect?: string): Promise<void> {
    await finishOrChallenge(async () => {
      const begun = await authApi.beginPasskeyLogin({}, { anonymous: true })
      const credential = await getPasskey(begun.options)
      return authApi.loginByPasskey({ ticket: begun.ticket, credential }, { anonymous: true })
    }, redirect)
  }

  /** 第三方登录、验证码登录与通行密钥登录的共同收尾：落地会话，或记下双因素挑战回登录页 */
  async function finishOrChallenge(signIn: () => Promise<ResponseOf<'auth.external-login'>>, redirect?: string): Promise<void> {
    // 已有一次登录在进行，不重复发起
    if (loginLoading.value)
      return
    loginLoading.value = true
    let challenge: LoginResponse
    try {
      const result = await signIn()
      // 没开双因素：直接落地会话
      if (!result.twoFactor) {
        if (!result.token)
          throw new Error('登录响应既没有令牌也没有双因素挑战')
        await afterLogin(result.token, redirect)
        return
      }
      challenge = toPageChallenge(result.twoFactor)
    }
    finally {
      loginLoading.value = false
    }
    // 开了双因素：记下挑战，回登录页由它取走接着验证
    pendingTwoFactor.value = challenge
    const target = safeRedirect(redirect)
    const router = await useAppContext().getRouter()
    await router.replace({
      path: LOGIN_PATH,
      query: target === '/'
        ? {}
        : { redirect: target },
    })
  }

  /** 取走（并清除）第三方登录或验证码登录留下的双因素挑战 */
  function takePendingTwoFactor(): LoginResponse | null {
    const pending = pendingTwoFactor.value
    pendingTwoFactor.value = null
    return pending
  }

  /** 接过别的标签页换好的会话，返回它的访问令牌；上下文变了即整页重建，不再有结果 */
  function adoptOrLeave(next: Session): Promise<string> {
    const adopted = follow(next)
    return adopted
      ? Promise.resolve(adopted.accessToken)
      : leavingPage()
  }

  /**
   * 用刷新令牌换新会话，返回新访问令牌；失败（吊销 / 过期）清掉会话返回 null
   * 标签页内单飞，标签页之间经 Web Locks 排队；轮到时先看令牌是否已被别的标签页换过：存储里更新的接过来，排队时经 storage 事件已到手的直接用，都不再换一次
   * 拿作废的旧令牌去换会被后端当成令牌被复制、吊销整个会话，所以手里的令牌一旦落后就不能再用
   */
  function refresh(): Promise<string | null> {
    const requested = session.value?.refreshToken
    if (!requested)
      return Promise.resolve(null)
    refreshing ??= withRefreshLock(async () => {
      const held = session.value
      if (!held)
        return null
      const stored = readSession()
      if (stored && stored.refreshToken !== held.refreshToken)
        return adoptOrLeave(stored)
      if (held.refreshToken !== requested)
        return held.accessToken
      try {
        const result = await authApi.refresh({ refreshToken: held.refreshToken }, { anonymous: true })
        const loaded = permissions.value !== null
        // 换回来的不是原来的用户或租户：手里的权限不属于它，先清掉
        if (!sameContext(held, result))
          permissions.value = null
        store(result)
        // 不等它取完，原请求先重放；还没装载过的由路由守卫装载，这里不取
        if (loaded)
          void renewPermissions()
        return result.accessToken
      }
      catch {
        // 没有 Web Locks 时两个标签页可能同时换：落败的这边先看存储里有没有对方刚换来的
        const winner = readSession()
        if (winner && winner.refreshToken !== held.refreshToken)
          return adoptOrLeave(winner)
        clear()
        return null
      }
    }).finally(() => {
      refreshing = null
    })
    return refreshing
  }

  /**
   * 二次验证：凭认证器、邮箱或短信的码，或者登录密码再验证一次，换上带新认证时间的会话，返回新访问令牌
   * 失败照常抛 `ApiError`：码错、密码错带剩余次数；连错用完即会话失效，由请求层回登录页
   */
  async function stepUp(method: StepUpMethod, secret: string): Promise<string> {
    const result = await authApi.stepUp(method === 'Password'
      ? { method, password: secret }
      : { method, code: secret })
    store(result)
    return result.accessToken
  }

  /** 装载当前主体的权限、菜单与页面；没有会话即 null */
  async function loadPermissions(): Promise<Permissions | null> {
    if (!session.value)
      return null
    const result = await authApi.permissions({})
    permissions.value = result
    permissionsStale.value = false
    return result
  }

  /**
   * 刷新令牌后重取权限：取到之前沿用手里这份，停在当前页面的人菜单与按钮不会空
   * 这里只换数据、不装路由，所以标记过期，下次导航由路由守卫重新装载；取不到也留着手里这份，同样等那一次
   */
  async function renewPermissions(): Promise<void> {
    permissionsStale.value = true
    // 重取自己也撞上 401 又换了令牌：它会带新令牌重放，不再另取，免得接口一直被拒时循环换令牌
    if (renewing)
      return
    renewing = true
    const context = session.value
    try {
      const result = await authApi.permissions({})
      // 等结果时退出了，或换了用户、租户：这份属于上一上下文，丢掉
      if (context && session.value && sameContext(context, session.value))
        permissions.value = result
    }
    catch (error) {
      // 会话没了或被锁定：请求层已经带人回登录页、拉起锁屏，不算重取出错
      if (session.value && !isLockedState())
        console.error('[auth] 刷新令牌后重取权限失败，沿用当前权限，下次导航再取', error)
    }
    finally {
      renewing = false
    }
  }

  /**
   * 收藏属于这个人：退出、换身份时清掉他在本机的那份，再登录时从后端取
   * 关着同步时本机这份没有别的副本，清了就找不回来；它只存在他自己名下，别人看不到，留着等他回来
   */
  function forgetSyncedFavorites(userId: string): void {
    if (isFavoritesSyncEnabled())
      useFavoritesStore().forget(userId)
  }

  /**
   * 清掉属于这个人的本地状态（退出时，或会话过期后换了别人登录），下一个人不该看到
   * 会话不在这里清；菜单路由也不在这里卸：守卫下次装载前先卸掉上一份
   */
  function clearLocalState(userId: string | null): void {
    useTabbarStore().$reset()
    useSplitViewStore().close()
    if (userId)
      forgetSyncedFavorites(userId)
    clearSessionStorage()
    // 下线原因可能是管理员写给这个人的，同样不留
    try {
      localStorage.removeItem(OFFLINE_REASON_KEY)
    }
    catch {}
    // 锁屏标记在 localStorage（跨标签页共享），不清会让重新登录后仍卡在锁屏；
    // 走 clearLockState 而非直接删键：它广播变更，本标签页的遮罩当场收起（storage 事件只通知其他标签页）
    clearLockState()
    // 偏好回写通道属于这个人，退出即关；下一个登录的人重新水合
    resetPreferenceBackendSync()
  }

  /**
   * 注销：断开实时连接、请求后端吊销会话，再清本地并回登录页，别的标签页一起退出
   * 没有会话也要清，刷新失败后从锁屏退出还是走这里
   */
  function logout(): Promise<void> {
    return endSession({ revoke: true, broadcast: true })
  }

  /**
   * 本人停用或注销了自己的账号：会话在服务端已经作废，不再请求吊销，其余同注销
   * 收藏关着同步时本机那份也一起清，不等他回来
   * 最后整页重建：服务端同时会推来下线提示，提示框没有别的办法收起，不重建就留在登录页上
   */
  async function leaveAccount(): Promise<void> {
    const userId = session.value?.user.id ?? readExpiredUser()
    if (userId)
      useFavoritesStore().forget(userId)
    await endSession({ revoke: false, broadcast: true })
    relaunchApp()
  }

  /**
   * 退出的共同流程：断开实时连接，`revoke` 时请求后端吊销会话，清掉本地状态后回登录页
   * 吊销失败也照常清，会话本就不可用；`broadcast` 时告诉别的标签页一起退出，跟着别处退出的不再广播
   * 回登录页由 store 自己跳，壳层各退出入口都指望这一点
   */
  async function endSession(options: { revoke: boolean, broadcast: boolean }): Promise<void> {
    // 全部 Hub 一起销毁，不逐个枚举；各集成在令牌清空后的收尾照旧（销毁可重入）
    await destroyAllSignalRConnections().catch(() => {})
    if (options.revoke && session.value) {
      try {
        await authApi.logout({})
      }
      catch {}
    }
    const userId = session.value?.user.id ?? readExpiredUser()
    // 广播先于清会话：别的标签页先收到退出，才不会把随后的会话没了当成过期、留着标签页
    if (options.broadcast)
      announce(SIGNED_OUT_KEY)
    useAccessStore().$reset()
    clearLocalState(userId)
    const router = await useAppContext().getRouter().catch(() => null)
    if (!router || router.currentRoute.value.path === LOGIN_PATH)
      return
    try {
      await router.replace(LOGIN_PATH)
    }
    catch {
      // 路由走不通也要回到登录页：整页跳过去
      const base = import.meta.env.VITE_BASE || '/'
      const normalizedBase = base.endsWith('/')
        ? base
        : `${base}/`
      window.location.assign(import.meta.env.VITE_ROUTER_HISTORY === 'history'
        ? LOGIN_PATH
        : `${normalizedBase}#${LOGIN_PATH}`)
    }
  }

  /** 按 `auth.me` 刷新资料（改名、改密后或打开页面时） */
  async function loadMe(): Promise<void> {
    if (!session.value)
      return
    const me = await authApi.me({})
    patchSession({ user: me.user, tenantId: me.tenantId })
  }

  /** 本人改密成功后：当前会话保留，强制改密标记清除 */
  function markPasswordChanged(): void {
    patchSession({ mustChangePassword: false })
  }

  /** 本人改资料后换上后端回的用户（令牌不变），顶栏、用户菜单与个人中心随之刷新 */
  function applyUser(nextUser: Session['user']): void {
    patchSession({ user: nextUser })
  }

  /**
   * 清掉会话与权限，不请求后端吊销
   * 记下会话是谁的：标签页、分屏与收藏先留着，下次登录时换了人才清（见 afterLogin）
   */
  function clear(): void {
    if (session.value)
      writeExpiredUser(session.value.user.id)
    store(null)
  }

  /**
   * 登录失效（刷新令牌也换不回、会话被吊销、被强制下线）：清掉会话回登录页，带上当前地址供登录后跳回；已经在登录页就不再跳
   * 与注销不同，标签页、分屏与收藏留着，同一个人重新登录接着做
   */
  async function expire(): Promise<void> {
    clear()
    const router = await useAppContext().getRouter()
    const current = router.currentRoute.value
    // 首次导航还没落定时不跳：路由守卫发现没有会话会回登录页，带的才是真正要去的地址
    if (current === START_LOCATION || current.path === LOGIN_PATH)
      return
    await router.replace({
      path: LOGIN_PATH,
      query: { redirect: current.fullPath },
    })
  }

  /**
   * 会话在别处没了：当场清掉，留在原来的页面说明原因，本人确认后才回登录页（同登录失效，标签页留着）
   * 说明开着的工夫本人已在别的标签页重新登录、会话接了过来，确认就只收起说明
   */
  async function explainOffline(reason: string): Promise<void> {
    // 先清再说明：说明开着时刷新页面也不能接着操作
    clear()
    if (explainingOffline)
      return
    explainingOffline = true
    try {
      // 没有第二条路：只有一颗确认钮，按 Esc 关掉也当确认处理
      await dialog.info({
        title: $t('page.signalr.force_logout_title'),
        content: reason,
        okText: $t('page.signalr.force_logout_confirm'),
      })
    }
    finally {
      explainingOffline = false
    }
    if (!session.value)
      await expire()
  }

  /**
   * 被强制下线（会话被吊销，或被别处登录挤下线）：说明原因，确认后回登录页
   * 原因先于清会话写下，别的标签页发现会话没了时才读得到；`reason` 为空即已在其他设备登录
   */
  function forceOffline(reason?: string | null): void {
    const content = reason || $t('page.signalr.force_logout_reason')
    if (session.value)
      writeOfflineReason(session.value.sessionId, content)
    void explainOffline(content)
  }

  /**
   * 切换上下文：进入某个租户，或平台账号回到平台（`tenantId` 为 null）
   * 后端在目标上下文续接同一会话、签发新令牌（旧令牌随即失效）；存下后整页重建（壳层状态属于上一上下文），由守卫重取权限、重装菜单路由
   */
  async function switchTenant(tenantId: null | string): Promise<void> {
    store(await useAppContext().apis.tenantApi.switchTenant({ tenantId }))
    announce(SESSION_CONTEXT_KEY)
    relaunchApp()
  }

  // ---- 切换角色（壳层入口；接口经应用上下文注入）----
  /** 本会话可以激活的角色 */
  function sessionRoles(): Promise<SessionRoleOption[]> {
    return useAppContext().apis.sessionRoleApi.list()
  }

  /** 换本会话激活的角色：后端续接会话并签发新令牌，存下后整页重建（同切换租户） */
  async function activateRoles(roleIds: string[]): Promise<void> {
    store(await useAppContext().apis.sessionRoleApi.activate(roleIds))
    announce(SESSION_CONTEXT_KEY)
    relaunchApp()
  }

  // ---- 模仿登录（壳层入口；接口经应用上下文注入）----
  const impersonationLoading = ref(false)

  /** 能模仿的用户，供选择框检索 */
  function impersonationCandidates(input: ImpersonationCandidateQuery): Promise<ImpersonationCandidate[]> {
    return useAppContext().apis.impersonationApi.candidates(input)
  }

  /** 选模仿对象时可选的租户 */
  function impersonationTenants(): Promise<ImpersonationTenantOption[]> {
    return useAppContext().apis.impersonationApi.tenants()
  }

  /**
   * 模仿 / 退出模仿：换上拿回的新会话后整页重建（同切换租户）
   * 失败时放开加载态，把错误抛给调用方提示
   */
  async function applyImpersonation(run: () => Promise<Session>): Promise<void> {
    if (impersonationLoading.value)
      return
    impersonationLoading.value = true
    const previous = session.value?.user.id
    try {
      store(await run())
      announce(SESSION_CONTEXT_KEY)
      // 偏好属于人：上一身份还没发出去的回写不能带着新令牌写进新身份
      resetPreferenceBackendSync()
      if (previous)
        forgetSyncedFavorites(previous)
      try {
        sessionStorage.setItem(IDENTITY_SWITCHED_KEY, '1')
      }
      catch {}
      relaunchApp()
    }
    catch (error) {
      impersonationLoading.value = false
      throw error
    }
  }

  /** 开始模仿：换成对方的会话后整页重建 */
  function startImpersonation(input: StartImpersonationParams): Promise<void> {
    return applyImpersonation(() => useAppContext().apis.impersonationApi.start(input))
  }

  /** 退出模仿：换回自己的会话后整页重建 */
  function stopImpersonation(): Promise<void> {
    return applyImpersonation(() => useAppContext().apis.impersonationApi.stop())
  }

  return {
    session,
    permissions,
    permissionsStale,
    menus,
    isAuthenticated,
    accessToken,
    user,
    tenantId,
    mustChangePassword,
    can,
    login,
    loginLoading,
    startOAuthLogin,
    startOAuthBind,
    handleOAuthCallback,
    loginByPhoneCode,
    loginByEmailCode,
    loginByPasskey,
    takePendingTwoFactor,
    refresh,
    stepUp,
    loadPermissions,
    logout,
    leaveAccount,
    expire,
    forceOffline,
    loadMe,
    markPasswordChanged,
    applyUser,
    clear,
    switchTenant,
    sessionRoles,
    activateRoles,
    impersonationLoading,
    impersonationCandidates,
    impersonationTenants,
    startImpersonation,
    stopImpersonation,
  }
})
