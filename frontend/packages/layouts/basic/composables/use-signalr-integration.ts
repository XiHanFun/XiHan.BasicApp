/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { NotificationTone } from '@xihan-ui/headless'
import type { ServerTaskProgressPayload } from '~/composables'
import type { UserSettingChangedPayload } from '~/constants'
import type { NotificationContentFormat } from '~/types/enums'
import { onMounted, onUnmounted, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { applyRemotePageSetting } from '~/components/schema'
import { applyServerTaskProgress, dialog, islandStatus, notification, playNotificationSound, showDesktopNotification, useSignalR } from '~/composables'
import { FAVORITES_SETTING_KEY, PREFERENCE_SETTING_KEY, USER_SETTING_CLIENT_ID } from '~/constants'
import { RealtimeMethods } from '~/contracts'
import { applyRemotePreferenceSnapshot, useAccessStore, useAppStore, useAuthStore, useFavoritesStore } from '~/stores'
import { notificationSummary } from '~/utils'

/**
 * 实时 Hub 路径，取 VITE_REALTIME_HUB（仓库缺省 /hubs/notification）
 * 为空即不建连接、不起重连定时器
 */
const REALTIME_HUB_PATH = (import.meta.env.VITE_REALTIME_HUB ?? '').trim()
const SIGNALR_RECONNECT_INTERVAL_MS = 15000
// 断开提示宽限期：持续断开超过此时长仍未恢复才弹横幅，避免自动重连期间的瞬断噪音（频繁显示）
const REALTIME_LOST_GRACE_MS = 12000
const NOTIFICATION_RECEIVED_EVENT = 'xihan:notification-received'

/**
 * 从 JWT payload 中提取会话 ID（访问令牌声明为 sid）
 */
function getSessionIdFromToken(token: string | null): string | null {
  if (!token)
    return null
  try {
    // 载荷在第二段，Base64URL 先换成 atob 认的字符再解
    const parts = token.split('.')
    if (parts.length < 2)
      return null
    const payload = JSON.parse(atob(parts[1]!.replace(/-/g, '+').replace(/_/g, '/')))
    return payload?.sid ?? null
  }
  catch {
    // 解不开的令牌当作没有会话 ID
    return null
  }
}

/** 在 BasicLayout 中初始化 SignalR，处理实时通知与踢下线 */
export function useSignalRIntegration() {
  if (!REALTIME_HUB_PATH)
    return
  const { t } = useI18n()
  const accessStore = useAccessStore()
  const authStore = useAuthStore()
  const appStore = useAppStore()
  const signalR = useSignalR(REALTIME_HUB_PATH)

  let isHandlingForceLogout = false
  let isListenersBound = false
  let reconnectTimer: ReturnType<typeof setInterval> | null = null

  /** 会话被吊销或被别处登录挤下线：清掉登录状态，弹窗说明原因，确认后回登录页；标签页留着，本人重新登录接着做 */
  function handleForceLogout(payload: { reason?: string, targetSessionIds?: string[] }) {
    // 弹窗已经开着，不再叠一个
    if (isHandlingForceLogout)
      return

    // 如果后端指定了目标会话列表，当前会话不在列表中则忽略
    if (payload?.targetSessionIds?.length) {
      const mySessionId = getSessionIdFromToken(accessStore.accessToken)
      if (mySessionId && !payload.targetSessionIds.includes(mySessionId))
        return
    }

    isHandlingForceLogout = true

    // 立即清除登录状态，防止刷新浏览器后仍可操作
    signalR.stop()
    accessStore.$reset()

    // 被强制登出没有第二条路：只有一颗确认钮，关掉也当确认处理
    void dialog
      .info({
        title: t('page.signalr.force_logout_title'),
        content: payload?.reason || t('page.signalr.force_logout_reason'),
        okText: t('page.signalr.force_logout_confirm'),
        onOk: async () => {
          isHandlingForceLogout = false
          // 提示开着的工夫本人已在别的标签页重新登录，会话接了过来：只收起提示，不再清
          if (!accessStore.accessToken)
            await authStore.expire()
        },
      })
      .finally(() => {
        isHandlingForceLogout = false
      })
  }

  // 载荷形态由后端 NotificationRealtimePayload 统一投影：枚举一律发名称，与 REST 接口一致
  function handleReceiveNotification(payload: {
    type?: string
    title?: string
    content?: string
    contentFormat?: NotificationContentFormat
  }) {
    const toneMap: Record<string, NotificationTone> = {
      Info: 'info',
      Success: 'success',
      Warning: 'warning',
      Error: 'danger',
    }
    const tone = toneMap[payload?.type ?? 'Info'] ?? 'info'
    const title = payload?.title || t('page.signalr.new_notification')
    const summary = notificationSummary(payload?.content, payload?.contentFormat)

    // 卡片只出一句纯文本摘要：命令式通知的 description 是 string，承不了富文本；
    // 整篇公告原样塞进来会露出 Markdown 记号、把卡片撑到整屏高。完整正文在消息中心按原格式渲染
    notification.create({
      tone,
      title,
      description: summary,
      placement: 'bottom-end',
      duration: 5000,
      closable: false,
    })

    playNotificationSound('notification')
    // 页面看不到（最小化、切到别的标签页）时卡片也看不到，另发一条系统通知
    if (appStore.notifyDesktop) {
      showDesktopNotification({ title, body: summary })
    }
    window.dispatchEvent(new CustomEvent(NOTIFICATION_RECEIVED_EVENT, { detail: payload }))
  }

  /** 停掉兜底重连的定时器 */
  function clearReconnectTimer() {
    if (reconnectTimer) {
      clearInterval(reconnectTimer)
      reconnectTimer = null
    }
  }

  /** 没连上时起兜底重连：每隔一段时间试一次，直到连上 */
  function ensureReconnectTimer() {
    // 已经在重连，或已登出不必再连
    if (reconnectTimer || !accessStore.accessToken) {
      return
    }

    reconnectTimer = setInterval(() => {
      void connect()
    }, SIGNALR_RECONNECT_INTERVAL_MS)
  }

  /**
   * 应用同账号其它设备推送的设置变更，按场景分发
   * 本端自己的回显（sourceClientId 是本端标识）忽略，本端已是最新值
   */
  function handleUserSettingChanged(payload: UserSettingChangedPayload) {
    if (!payload || payload.sourceClientId === USER_SETTING_CLIENT_ID) {
      return
    }
    if (payload.scene === 'Preference') {
      if (payload.settingKey === PREFERENCE_SETTING_KEY) {
        void applyRemotePreferenceSnapshot(payload.settingValue, payload.origin)
      }
      else if (payload.settingKey === FAVORITES_SETTING_KEY) {
        useFavoritesStore().applyRemote(payload.settingValue)
      }
    }
    else if (payload.scene === 'Page') {
      // 页面设置（列设置、搜索、视图、看板布局）：settingKey 是页面码，按分区分发给已打开的页面
      applyRemotePageSetting(payload.settingKey, payload.settingValue)
    }
  }

  /** 订阅服务端推送；已订阅过就跳过，免得同一条推送处理两遍 */
  function setupListeners() {
    if (isListenersBound) {
      return
    }
    signalR.on(RealtimeMethods.ForceLogout, handleForceLogout)
    signalR.on(RealtimeMethods.ReceiveNotification, handleReceiveNotification)
    // 服务端后台任务进度 → 灵动岛（同 taskId 复用同一条，刷新后由会话级持久化恢复）
    signalR.on(RealtimeMethods.TaskProgress, payload => applyServerTaskProgress(payload as ServerTaskProgressPayload))
    // 用户设置多端实时同步（偏好/收藏夹/页面设置）
    signalR.on(RealtimeMethods.UserSettingChanged, payload => handleUserSettingChanged(payload as UserSettingChangedPayload))
    isListenersBound = true
  }

  /** 订阅并建立连接，没登录时什么也不做 */
  async function connect() {
    if (accessStore.accessToken) {
      setupListeners()
      await signalR.start()
      // 连上就停掉兜底重连，没连上交给定时器接着试
      if (signalR.connected.value) {
        clearReconnectTimer()
      }
      else {
        ensureReconnectTimer()
      }
    }
  }

  // 监听 token 变化：登录后连接，登出后断开
  const stopTokenWatch = watch(
    () => accessStore.accessToken,
    async (token) => {
      if (token) {
        await connect()
      }
      else {
        clearReconnectTimer()
        await signalR.destroy()
        // destroy 连同订阅一起清掉了，复位标记，下次登录才会重新订阅
        isListenersBound = false
      }
    },
  )

  // 实时连接状态进灵动岛：仅在「持续断开超过宽限期仍未恢复」时出现，避免自动重连期间瞬断导致的频繁提示
  let realtimeHandle: ReturnType<typeof islandStatus> | null = null
  let realtimeLostTimer: ReturnType<typeof setTimeout> | null = null

  /** 撤掉宽限计时：已恢复或已登出，不必再提示断开 */
  function clearRealtimeLostTimer() {
    if (realtimeLostTimer) {
      clearTimeout(realtimeLostTimer)
      realtimeLostTimer = null
    }
  }

  // 连接状态变化：连上收起断开提示，断开起兜底重连并开始宽限计时
  const stopConnectedWatch = watch(
    () => signalR.connected.value,
    (isConnected) => {
      // 已登出：断开是正常的，撤掉计时与提示
      if (!accessStore.accessToken) {
        clearReconnectTimer()
        clearRealtimeLostTimer()
        realtimeHandle?.dismiss()
        realtimeHandle = null
        return
      }
      if (isConnected) {
        clearReconnectTimer()
        clearRealtimeLostTimer()
        // 断开提示已经出来了，换成「已恢复」
        if (realtimeHandle) {
          realtimeHandle.success(t('island.realtime_restored'))
          realtimeHandle = null
        }
        return
      }
      // 断开：启动重连兜底；延后宽限期再判断，仍未恢复才提示（瞬断/自动重连期间不弹）
      ensureReconnectTimer()
      if (realtimeHandle || realtimeLostTimer) {
        return
      }
      realtimeLostTimer = setTimeout(() => {
        realtimeLostTimer = null
        if (!signalR.connected.value && accessStore.accessToken) {
          realtimeHandle = islandStatus('sys:realtime', t('island.realtime_lost'), {
            state: 'error',
            icon: 'lucide:plug-zap',
            detail: t('island.realtime_lost_detail'),
          })
        }
      }, REALTIME_LOST_GRACE_MS)
    },
  )

  onMounted(() => {
    void connect()
  })

  // 布局卸载：停掉监听与定时器、收起断开提示，再断开连接
  onUnmounted(() => {
    stopTokenWatch()
    stopConnectedWatch()
    clearReconnectTimer()
    clearRealtimeLostTimer()
    realtimeHandle?.dismiss()
    realtimeHandle = null
    isListenersBound = false
    void signalR.destroy()
  })
}
