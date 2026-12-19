/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

// 与 useLockScreen 分开：这里是与 Vue 无关的纯锁定状态读写，
// 供请求层（会话锁定时的回调）和入口调用；useLockScreen 才是绑定组件生命周期的那一层
import { LOCK_REASON_KEY, LOCK_STATE_KEY } from '~/constants'

/**
 * 会话锁定原因：**锁定不等于锁屏**，锁屏只是其中一种
 * 与后端 `SessionLockReasons` 对齐；将来若加入风控挂起、强制改密等，
 * 应各自引导对应的解锁方式，而不是一律弹锁屏口令框
 */
export const SESSION_LOCK_REASON_SCREEN = 'ScreenLock'

/**
 * 强制改密：密码由他人设置且开启强制改密时，登录成功即锁定会话（服务端仅放行改密/登出/刷新端点），
 * 修改密码成功自动解锁。与后端 SessionLockReasons.PasswordChangeRequired 对齐
 */
export const SESSION_LOCK_REASON_PASSWORD_CHANGE = 'PasswordChangeRequired'

/**
 * 强制双因素：平台（系统参数 identity.two-factor）或角色要求开启、账号还没开时，登录或切进这一侧即锁定会话
 * （服务端只放行读个人资料、绑定认证器、发码与开启），开启成功自动解锁。与后端 SessionLockReasons.TwoFactorEnrollmentRequired 对齐
 */
export const SESSION_LOCK_REASON_TWO_FACTOR_ENROLLMENT = 'TwoFactorEnrollmentRequired'

/** 前端有对应引导的锁定原因 */
const KNOWN_REASONS: ReadonlySet<string> = new Set([SESSION_LOCK_REASON_SCREEN, SESSION_LOCK_REASON_PASSWORD_CHANGE, SESSION_LOCK_REASON_TWO_FACTOR_ENROLLMENT])

/**
 * 本标签页内的锁定态变更事件
 *
 * `storage` 事件只在**其他**标签页触发，所以同一个标签页里改动 localStorage 后
 * UI 不会自己跟着变——强制登出清锁定标记正是这种情况，不广播就会留下一个刷新也去不掉的遮罩
 */
export const SESSION_LOCK_CHANGED_EVENT = 'xihan:session-lock-changed'

/** 告诉本标签页锁定标记变了 */
function notifyLockChanged() {
  window.dispatchEvent(new CustomEvent(SESSION_LOCK_CHANGED_EVENT))
}

/** 当前是否处于锁定 UI 态 */
export function isLockedState() {
  return localStorage.getItem(LOCK_STATE_KEY) === '1'
}

/** 当前锁定原因（ScreenLock / PasswordChangeRequired / TwoFactorEnrollmentRequired），未锁定或未知返回 null */
export function lockedReason(): string | null {
  return localStorage.getItem(LOCK_REASON_KEY)
}

/** 清除锁定 UI 标记（登出/强制登出/改密成功后调用） */
export function clearLockState() {
  localStorage.removeItem(LOCK_STATE_KEY)
  localStorage.removeItem(LOCK_REASON_KEY)
  notifyLockChanged()
}

/**
 * 请求因会话锁定（IDENTITY_DENIED_002）被拒时由请求层调用，把本标签页拉回锁定态；只接管已知原因
 * 其它原因（风控挂起等）弹一个打不开的口令框会把用户困死，交由调用方的错误提示
 * localStorage 标记只是 UI 状态，**不是安全边界**：锁定原因存在 `SysUserSession.LockReason`，服务端拒绝该会话的一切请求
 */
export function markLockedFromServer(reason?: string | null) {
  // 只接管已知原因：锁屏 → 口令解锁框；强制改密 → 改密表单；强制双因素 → 开启双因素的表单。未知原因不接管，交由调用方错误提示
  if (!reason || !KNOWN_REASONS.has(reason)) {
    return
  }
  localStorage.setItem(LOCK_STATE_KEY, '1')
  localStorage.setItem(LOCK_REASON_KEY, reason)
  notifyLockChanged()
}
