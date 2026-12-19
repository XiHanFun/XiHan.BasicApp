/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { TwoFactorSetupResult } from '~/types'
import { onMounted, onUnmounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { HOME_PATH, LOCK_STATE_KEY } from '~/constants'
import { ApiError } from '~/request'
import { useAccessStore, useAppContext, useAppStore, useAuthStore, useLayoutBridgeStore } from '~/stores'
import {
  clearLockState,
  isLockedState,
  lockedReason,
  SESSION_LOCK_CHANGED_EVENT,
  SESSION_LOCK_REASON_PASSWORD_CHANGE,
  SESSION_LOCK_REASON_TWO_FACTOR_ENROLLMENT,
} from './session-lock'

export type LockMode = 'off' | 'setting' | 'locked' | 'password-change' | 'two-factor-enrollment'

/** 强制双因素可选的方式：壳层的位标志 1 = 认证器、2 = 邮箱、4 = 手机 */
export const ENROLL_TOTP = 1
export const ENROLL_EMAIL = 2
export const ENROLL_PHONE = 4

/** 服务端解锁之后要收起的锁定引导 */
const SERVER_LOCK_MODES: ReadonlySet<LockMode> = new Set(['locked', 'password-change', 'two-factor-enrollment'])

/** 后端错误只显示文案（不带错误码前缀），其他错误照旧显示消息 */
function errorText(error: unknown): string | undefined {
  return error instanceof ApiError
    ? error.detail
    : (error as Error)?.message
}

/** 锁屏密码错误，服务端计一次失败，提示里带剩余次数 */
const UNLOCK_PASSWORD_WRONG = 'IDENTITY_DENIED_013'
/** 锁屏密码连错用完次数，服务端已吊销会话 */
const UNLOCK_EXHAUSTED = 'IDENTITY_DENIED_014'

/** 锁屏口令的长度范围：后端 auth.lock 只要求不为空、最长 128，这里收得更紧 */
const LOCK_PWD_MIN_LENGTH = 4
const LOCK_PWD_MAX_LENGTH = 64

/**
 * 锁屏遮罩的状态与动作：设密码锁定、解锁、强制改密、强制开启两步验证
 *
 * 锁定由**服务端强制**：原因存在 `SysUserSession.LockReason`，服务端以 IDENTITY_DENIED_002 拒绝该会话的一切请求
 * （仅放行解锁/登出/刷新）。所以改 DOM、开新标签页、乃至绕过前端直接 curl 调 API，都取不到数据
 *
 * 客户端这份 localStorage 标记**只是 UI 状态**，不是安全边界：它的作用是让本标签页
 * 立刻显示遮罩、并让其它标签页跟着同步，免得每个标签页都要先被拒一次才知道该锁
 * 即便有人手动删掉它，服务端照样拒绝
 */
export function useLockScreen() {
  const { t } = useI18n()
  const accessStore = useAccessStore()
  const appStore = useAppStore()
  const authStore = useAuthStore()
  const layoutBridgeStore = useLayoutBridgeStore()
  const ctx = useAppContext()

  const lockMode = ref<LockMode>('off')
  const lockPwdNew = ref('')
  const lockPwdConfirm = ref('')
  const lockPwdError = ref('')
  const lockLoading = ref(false)
  const unlockPwd = ref('')
  const unlockError = ref('')
  const unlockLoading = ref(false)
  const logoutLoading = ref(false)
  // 服务端强制锁屏必须有口令，因此锁屏态下永远需要输入密码
  const hasLockPwd = ref(true)
  // 强制改密态：当前密码 / 新密码 / 确认密码
  const changePwdOld = ref('')
  const changePwdNew = ref('')
  const changePwdConfirm = ref('')
  const changePwdError = ref('')
  const changePwdLoading = ref(false)
  // 强制双因素态：可选方式（认证器总在，邮箱、手机要已验证）、当前方式、认证器的待确认密钥与六位码
  const enrollMethods = ref<number[]>([ENROLL_TOTP])
  const enrollMethod = ref(ENROLL_TOTP)
  const enrollTotp = ref<TwoFactorSetupResult | null>(null)
  const enrollCode = ref<string[]>([])
  const enrollCodeSent = ref(false)
  const enrollError = ref('')
  const enrollLoading = ref(false)

  /** 打开设锁屏密码的框，此时会话还没锁 */
  function doLock() {
    lockMode.value = 'setting'
    lockPwdNew.value = ''
    lockPwdConfirm.value = ''
    lockPwdError.value = ''
  }

  /** 设置锁屏口令并请求服务端置位 */
  async function confirmLock() {
    if (!lockPwdNew.value) {
      // 不收空口令：没有口令的锁屏，拿到令牌的人调一次解锁接口就打开了
      lockPwdError.value = t('component.lock_screen.password_required')
      return
    }
    // 长度先在前端拦一道，否则要撞一次后端 400 才知道口令太短
    if (
      lockPwdNew.value.length < LOCK_PWD_MIN_LENGTH
      || lockPwdNew.value.length > LOCK_PWD_MAX_LENGTH
    ) {
      lockPwdError.value = t('component.lock_screen.password_length', {
        min: LOCK_PWD_MIN_LENGTH,
        max: LOCK_PWD_MAX_LENGTH,
      })
      return
    }
    if (lockPwdNew.value !== lockPwdConfirm.value) {
      lockPwdError.value = t('component.lock_screen.password_mismatch')
      return
    }

    lockLoading.value = true
    try {
      // 服务端锁上了才写本地标记、换成锁定遮罩；失败则留在设密码这一步
      await ctx.apis.lockSessionApi({ password: lockPwdNew.value })
      localStorage.setItem(LOCK_STATE_KEY, '1')
      lockMode.value = 'locked'
      lockPwdNew.value = ''
      lockPwdConfirm.value = ''
      lockPwdError.value = ''
      unlockPwd.value = ''
      unlockError.value = ''
    }
    catch (error) {
      lockPwdError.value = errorText(error) || t('component.lock_screen.lock_failed')
    }
    finally {
      lockLoading.value = false
    }
  }

  /** 取消设置（此刻服务端还没置位，遮罩收起即可） */
  function cancelLock() {
    lockMode.value = 'off'
    lockPwdNew.value = ''
    lockPwdConfirm.value = ''
    lockPwdError.value = ''
  }

  /** 解锁：口令与连错次数都由服务端核对，本地不持有哈希、也不自己计次 */
  async function doUnlock() {
    if (!unlockPwd.value) {
      unlockError.value = t('component.lock_screen.password_required')
      return
    }

    unlockLoading.value = true
    try {
      await ctx.apis.unlockSessionApi({ password: unlockPwd.value })
      releaseLock()
      // 锁定中整页刷新过：权限与菜单在锁定期间拿不到（守卫放行挂壳），解锁后在当前地址重走一次守卫装载；同一地址要 force（不然停在 404）
      if (!accessStore.isRoutesLoaded) {
        const router = await ctx.getRouter()
        const { path, query, hash } = router.currentRoute.value
        await router.replace({ path, query, hash, force: true })
      }
    }
    catch (error) {
      // 会话本身已失效（被其它设备登出、令牌过期）：请求层收到 401 已强制登出并跳登录页
      // 此时把「登录已过期」写进锁屏框，只会让用户对着一个永远打不开的锁——直接收起遮罩
      if (!accessStore.accessToken) {
        releaseLock()
        return
      }
      const code = error instanceof ApiError
        ? error.code
        : undefined
      // 连错次数用完，服务端已吊销会话：直接登出，避免停留在一个已失效的锁屏页
      if (code === UNLOCK_EXHAUSTED) {
        releaseLock()
        void authStore.logout()
        return
      }
      // 密码错了清空重输；断网、超时、服务端出错没核对过密码，输入留着再试
      if (code === UNLOCK_PASSWORD_WRONG)
        unlockPwd.value = ''
      unlockError.value = errorText(error) || t('component.lock_screen.unlock_failed')
    }
    finally {
      unlockLoading.value = false
    }
  }

  /** 强制改密：改密成功即由服务端解除会话锁定，前端随后收起引导 */
  async function doChangePassword() {
    if (!changePwdOld.value || !changePwdNew.value || !changePwdConfirm.value) {
      changePwdError.value = t('component.lock_screen.change_password_fields_required')
      return
    }
    if (changePwdNew.value !== changePwdConfirm.value) {
      changePwdError.value = t('component.lock_screen.password_mismatch')
      return
    }

    changePwdLoading.value = true
    try {
      await ctx.apis.changePasswordApi({
        oldPassword: changePwdOld.value,
        newPassword: changePwdNew.value,
      })
      // 服务端已解锁会话；收起引导。锁定期间用户信息/动态路由都被挡下没加载，
      // 重新导航让守卫完整引导一遍（拉用户信息、装路由），壳层恢复正常；登录后本来就落在首页，同一地址要 force
      releaseLock()
      const router = await ctx.getRouter()
      await router.replace({ path: HOME_PATH, force: true })
    }
    catch (error) {
      // 会话已失效（被其它设备登出、令牌过期）：请求层 401 已强制登出并清令牌，直接收起引导
      if (!accessStore.accessToken) {
        releaseLock()
        return
      }
      changePwdError.value = errorText(error) || t('component.lock_screen.change_password_failed')
    }
    finally {
      changePwdLoading.value = false
    }
  }

  /** 进入强制双因素：按个人资料列出可选方式，先备好认证器的密钥 */
  async function startEnrollment() {
    enrollMethods.value = [ENROLL_TOTP]
    enrollTotp.value = null
    enrollError.value = ''
    try {
      const profile = await ctx.apis.getProfileApi()
      enrollMethods.value = [
        ENROLL_TOTP,
        ...(profile.emailVerified
          ? [ENROLL_EMAIL]
          : []),
        ...(profile.phoneVerified
          ? [ENROLL_PHONE]
          : []),
      ]
    }
    catch (error) {
      // 会话已失效：请求层已强制登出，直接收起引导
      if (!accessStore.accessToken) {
        releaseLock()
        return
      }
      enrollError.value = errorText(error) || t('component.lock_screen.two_factor_enroll_failed')
    }
    await selectEnrollMethod(ENROLL_TOTP)
  }

  /** 换一种方式：认证器第一次选中时取密钥，邮箱与手机等用户点发码 */
  async function selectEnrollMethod(method: number) {
    enrollMethod.value = method
    enrollCode.value = []
    enrollCodeSent.value = false
    // 邮箱与手机等用户点发码；认证器的密钥取过就沿用，免得换掉已经扫过的二维码
    if (method !== ENROLL_TOTP || enrollTotp.value)
      return
    enrollLoading.value = true
    try {
      enrollTotp.value = await ctx.apis.setup2FAApi()
    }
    catch (error) {
      enrollError.value = errorText(error) || t('component.lock_screen.two_factor_enroll_failed')
    }
    finally {
      enrollLoading.value = false
    }
  }

  /** 给已验证的邮箱或手机发开启用的验证码 */
  async function sendEnrollCode() {
    enrollLoading.value = true
    enrollError.value = ''
    try {
      await ctx.apis.send2FASetupCodeApi(enrollMethod.value)
      enrollCodeSent.value = true
    }
    catch (error) {
      enrollError.value = errorText(error) || t('component.lock_screen.two_factor_enroll_failed')
    }
    finally {
      enrollLoading.value = false
    }
  }

  /** 强制双因素：开启成功即由服务端解除会话锁定，前端随后收起引导（与强制改密同一条路） */
  async function doEnroll() {
    const code = enrollCode.value.join('')
    if (code.length < 6) {
      enrollError.value = t('component.lock_screen.two_factor_code_required')
      return
    }

    enrollLoading.value = true
    enrollError.value = ''
    try {
      // 开启成功即已解锁：收起引导，回首页让守卫补上锁定期间没装载的权限与菜单
      await ctx.apis.enable2FAApi(enrollMethod.value, code)
      releaseLock()
      const router = await ctx.getRouter()
      await router.replace({ path: HOME_PATH, force: true })
    }
    catch (error) {
      // 会话已失效：请求层已强制登出，直接收起引导
      if (!accessStore.accessToken) {
        releaseLock()
        return
      }
      // 码不对：清空重填
      enrollCode.value = []
      enrollError.value = errorText(error) || t('component.lock_screen.two_factor_enroll_failed')
    }
    finally {
      enrollLoading.value = false
    }
  }

  /** 锁屏页的「退出登录」：不解锁，直接结束会话回登录页 */
  async function logoutAndRelogin() {
    logoutLoading.value = true
    try {
      // 先收起遮罩：logout 内部会走接口 + 清路由 + 跳转，中途一直挂着锁屏很难看，
      // 而且失败时也不该把用户继续困在锁屏上（会话是否结束由服务端说了算）
      releaseLock()
      await authStore.logout()
    }
    finally {
      logoutLoading.value = false
    }
  }

  /** 收起遮罩：清掉本地锁定标记与填过的密码 */
  function releaseLock() {
    clearLockState()
    lockMode.value = 'off'
    lockPwdNew.value = ''
    lockPwdConfirm.value = ''
    lockPwdError.value = ''
    unlockPwd.value = ''
    unlockError.value = ''
    changePwdOld.value = ''
    changePwdNew.value = ''
    changePwdConfirm.value = ''
    changePwdError.value = ''
  }

  /** 以 localStorage 为准同步本标签页的锁屏 UI 态 */
  function syncFromStorage() {
    const locked = isLockedState()
    // 未登录就没有会话可锁：被其它设备顶下线、令牌过期后本地令牌已被清空，
    // 此时若仍按标记挂上遮罩，用户会看到「登录页上盖着一层怎么刷新都去不掉的锁屏」
    // 这个残留标记顺手清掉，免得下次进来又撞上
    if (locked && !accessStore.accessToken) {
      releaseLock()
      return
    }
    if (locked && !SERVER_LOCK_MODES.has(lockMode.value)) {
      // 按锁定原因分派引导：锁屏 → 口令框；强制改密 → 改密表单；强制双因素 → 开启双因素的表单
      if (lockedReason() === SESSION_LOCK_REASON_TWO_FACTOR_ENROLLMENT) {
        lockMode.value = 'two-factor-enrollment'
        void startEnrollment()
      }
      else if (lockedReason() === SESSION_LOCK_REASON_PASSWORD_CHANGE) {
        lockMode.value = 'password-change'
        changePwdOld.value = ''
        changePwdNew.value = ''
        changePwdConfirm.value = ''
        changePwdError.value = ''
      }
      else {
        lockMode.value = 'locked'
        unlockPwd.value = ''
        unlockError.value = ''
      }
    }
    else if (locked && lockMode.value === 'password-change' && lockedReason() === SESSION_LOCK_REASON_TWO_FACTOR_ENROLLMENT) {
      // 改完密码紧接着要开双因素：服务端把锁换成了强制双因素
      lockMode.value = 'two-factor-enrollment'
      void startEnrollment()
    }
    // 别的标签页已经解锁，这里跟着收起
    else if (!locked && SERVER_LOCK_MODES.has(lockMode.value)) {
      lockMode.value = 'off'
      unlockPwd.value = ''
      unlockError.value = ''
    }
  }

  /** 跨标签页同步锁定态：storage 事件只在其他标签页触发，一处锁或解锁，其余跟着变 */
  function handleStorage(e: StorageEvent) {
    if (e.key === null || e.key === LOCK_STATE_KEY) {
      syncFromStorage()
    }
  }

  /**
   * 本标签页内锁定态变更回到 UI：请求因会话锁定被拒时置位、强制登出清位
   * 同标签页的 localStorage 改动不触发 storage 事件，只能靠这条自定义事件
   */
  function handleLockChanged() {
    syncFromStorage()
  }

  // 快捷键或菜单要求锁屏时打开设密码的框；锁屏功能关着时不理
  watch(
    () => layoutBridgeStore.lockScreenVersion,
    () => {
      if (appStore.widgetLockScreen) {
        doLock()
      }
    },
  )

  // 令牌没了 = 会话结束（强制登出/主动登出），锁屏必须一并收起，
  // 否则遮罩会盖在登录页上，且刷新后又被 localStorage 标记拉回来
  watch(
    () => accessStore.accessToken,
    (token) => {
      if (!token && lockMode.value !== 'off') {
        releaseLock()
      }
    },
  )

  onMounted(() => {
    window.addEventListener('storage', handleStorage)
    window.addEventListener(SESSION_LOCK_CHANGED_EVENT, handleLockChanged)
    // 新标签页/刷新时恢复锁屏态。真正的兜底是服务端拒绝——即使这里被绕过，请求也拿不到数据
    syncFromStorage()
  })

  // 摘掉两个锁定态监听
  onUnmounted(() => {
    window.removeEventListener('storage', handleStorage)
    window.removeEventListener(SESSION_LOCK_CHANGED_EVENT, handleLockChanged)
  })

  return {
    lockMode,
    lockPwdNew,
    lockPwdConfirm,
    lockPwdError,
    lockLoading,
    unlockPwd,
    unlockError,
    unlockLoading,
    logoutLoading,
    hasLockPwd,
    changePwdOld,
    changePwdNew,
    changePwdConfirm,
    changePwdError,
    changePwdLoading,
    enrollMethods,
    enrollMethod,
    enrollTotp,
    enrollCode,
    enrollCodeSent,
    enrollError,
    enrollLoading,
    confirmLock,
    cancelLock,
    doUnlock,
    doChangePassword,
    selectEnrollMethod,
    sendEnrollCode,
    doEnroll,
    logoutAndRelogin,
    releaseLock,
  }
}
