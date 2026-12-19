/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type {
  ChatAssistantCompletedPushPayload,
  ChatAssistantDeltaPushPayload,
  ChatCallItem,
  ChatCallSignalPushPayload,
  ChatConversationChangedPushPayload,
  ChatMessageEditedPushPayload,
  ChatMessagePushPayload,
  ChatPresenceChangedPushPayload,
  ChatReactionChangedPushPayload,
  ChatReadPositionChangedPushPayload,
  ChatRecalledPushPayload,
  ChatTypingPushPayload,
} from '../types'
import { onMounted, onUnmounted, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { islandStart, playNotificationSound, setDocumentTitleBadge, showDesktopNotification, toast, useSignalR } from '~/composables'
import { RealtimeHubs, RealtimeMethods } from '~/contracts'
import { useAccessStore, useAppStore, useUserStore } from '~/stores'
import { useChatCallStore } from '../call/call-store'
import { previewText } from '../components/chat-helpers'
import { CHAT_PAGE_PATH, CHAT_PERMISSIONS } from '../constants'
import { useChatStore } from '../store'
import { chatDesktopNotificationText, conversationGoneNotice, shouldAlertChatMessage } from './chat-alert'

/** 没连上时多久重试一次 */
const CHAT_RECONNECT_INTERVAL_MS = 15000

/**
 * 在 BasicLayout 中初始化聊天实时链路（RealtimeHubs.Chat 独立连接）
 * 推送回灌 chat store 与通话 store，并预取会话列表供顶栏未读角标；未读合计另写进页面标题
 * 没有会话读权限（chat.chat-conversations.read）时整条链路静默关闭
 */
export function useChatIntegration() {
  const accessStore = useAccessStore()
  const userStore = useUserStore()
  const appStore = useAppStore()
  const chatStore = useChatStore()
  const callStore = useChatCallStore()
  const signalR = useSignalR(RealtimeHubs.Chat)
  const route = useRoute()
  const router = useRouter()
  const { t } = useI18n()

  /**
   * 提醒他人发来的消息；提示音、桌面通知与岛提示各看各的场合
   * 提示音：只有正开着这条会话且窗口在前台才不响，否则会漏掉
   * 桌面通知：偏好开着、页面看不到才发，点了回到这个会话
   * 岛提示：在聊天页就不弹，消息就在眼前
   */
  function notifyIncomingMessage(payload: ChatMessagePushPayload) {
    const { message, conversation } = payload
    const muted = chatStore.conversations.find(c => c.conversationId === message.conversationId)?.isMuted ?? false
    if (!shouldAlertChatMessage(message, userStore.userInfo?.basicId ?? '', muted)) {
      return
    }

    const onChatPage = route.path.startsWith(CHAT_PAGE_PATH)
    const watchingThisConversation = onChatPage
      && chatStore.activeConversationId === message.conversationId
      && typeof document !== 'undefined' && document.hasFocus()

    if (!watchingThisConversation) {
      playNotificationSound('receive')
    }

    const sender = message.senderUserName || conversation.conversationName || t('chat.island_new_message_fallback')
    const preview = previewText(conversation.conversationType, conversation.lastMessagePreview?.trim() || message.content?.trim() || '')

    if (appStore.notifyDesktop) {
      showDesktopNotification({
        ...chatDesktopNotificationText(conversation, sender, preview),
        // 同一个会话只留最新一条
        tag: `chat:${message.conversationId}`,
        onClick: () => {
          void router.push(CHAT_PAGE_PATH)
          chatStore.openConversation(message.conversationId).catch(() => {})
        },
      })
    }

    if (onChatPage) {
      return
    }

    // 卡片形态：标题给发送人、副文本给消息正文，与手机通知一致
    // islandStart 只建条目，要靠句柄置终态才会安排移除；此处随即 info() 收尾，
    // 否则这条通知会一直挂在岛上不消失
    // id 带上 messageId：按会话取 id 会让同一会话的后续消息复用同一条目（更新而非新增），
    // 岛上永远只有一条，既排不了队也堆不起来
    islandStart(`chat:msg:${message.conversationId}:${message.messageId}`, sender, {
      leading: { type: 'avatar', name: sender },
      detail: preview,
      link: CHAT_PAGE_PATH,
    }).info()
  }

  /** 所在的群被解散了、自己被移出了：告诉一声是哪个群，免得它从列表里不声不响地没了 */
  function notifyGone(payload: ChatConversationChangedPushPayload) {
    const notice = conversationGoneNotice(t, payload.changeType, chatStore.conversations.find(c => c.conversationId === payload.conversationId))
    if (notice) {
      toast.info(notice)
    }
  }

  /** 推送监听挂上了没有：登出时连接与监听一起销毁，下次登录重新挂 */
  let isListenersBound = false
  let reconnectTimer: ReturnType<typeof setInterval> | null = null

  /** 已登录且有会话读权限 */
  function canUseChat() {
    return Boolean(accessStore.accessToken) && userStore.hasPermission(CHAT_PERMISSIONS.read)
  }

  /** 挂上全部推送监听（只挂一次）：消息与会话交给聊天 store，通话交给通话 store */
  function setupListeners() {
    if (isListenersBound) {
      return
    }
    // 新消息：先进 store，再决定要不要提醒
    signalR.on(RealtimeMethods.ReceiveChatMessage, (payload) => {
      chatStore.applyIncomingMessage(payload as ChatMessagePushPayload)
      notifyIncomingMessage(payload as ChatMessagePushPayload)
    })
    signalR.on(RealtimeMethods.ChatMessageRecalled, payload =>
      chatStore.applyMessageRecalled(payload as ChatRecalledPushPayload))
    signalR.on(RealtimeMethods.ChatConversationChanged, (payload) => {
      // 先认出是哪个群再交给 store：store 一收到就把它从列表里拿掉了
      notifyGone(payload as ChatConversationChangedPushPayload)
      chatStore.applyConversationChanged(payload as ChatConversationChangedPushPayload)
    })
    signalR.on(RealtimeMethods.ChatTyping, payload =>
      chatStore.applyTyping(payload as ChatTypingPushPayload))
    signalR.on(RealtimeMethods.ChatMessageEdited, payload =>
      chatStore.applyMessageEdited(payload as ChatMessageEditedPushPayload))
    signalR.on(RealtimeMethods.ChatReactionChanged, payload =>
      chatStore.applyReactionChanged(payload as ChatReactionChangedPushPayload))
    signalR.on(RealtimeMethods.ChatReadPositionChanged, payload =>
      chatStore.applyReadPositionChanged(payload as ChatReadPositionChangedPushPayload))
    signalR.on(RealtimeMethods.ChatPresenceChanged, payload =>
      chatStore.applyPresenceChanged(payload as ChatPresenceChangedPushPayload))
    signalR.on(RealtimeMethods.ChatAssistantDelta, payload =>
      chatStore.applyAssistantDelta(payload as ChatAssistantDeltaPushPayload))
    signalR.on(RealtimeMethods.ChatAssistantCompleted, payload =>
      chatStore.applyAssistantCompleted(payload as ChatAssistantCompletedPushPayload))
    signalR.on(RealtimeMethods.ChatCallChanged, payload =>
      callStore.applyCallChanged(payload as ChatCallItem))
    signalR.on(RealtimeMethods.ChatCallSignal, payload =>
      callStore.applyCallSignal(payload as ChatCallSignalPushPayload))
    isListenersBound = true
  }

  /** 停掉定时重连 */
  function clearReconnectTimer() {
    if (reconnectTimer) {
      clearInterval(reconnectTimer)
      reconnectTimer = null
    }
  }

  /** 没连上就定时重试；已经在重试或没有权限的不起 */
  function ensureReconnectTimer() {
    if (reconnectTimer || !canUseChat()) {
      return
    }
    reconnectTimer = setInterval(() => {
      void connect()
    }, CHAT_RECONNECT_INTERVAL_MS)
  }

  /** 连接聊天的实时通道：连上了停掉重试，没连上转入定时重试 */
  async function connect() {
    if (!canUseChat()) {
      return
    }
    setupListeners()
    await signalR.start()
    if (signalR.connected.value) {
      clearReconnectTimer()
    }
    else {
      ensureReconnectTimer()
    }
  }

  // 连接断过又连上：断开期间的上下线没收到，把在线状态重取一遍
  // 第一次连上也可能要：会话列表若在连接建好之前就读了（或正在读），这之间的上下线同样没收到；还没开始读的不用，随后读到的就是连上之后的状态
  // 通话每次连上都与服务端对一遍：还在响的来电认回来，断线期间结束了的收场，刷新前占着的那一通替自己挂断
  let everConnected = false
  const stopConnectedWatch = watch(signalR.connected, (connected) => {
    if (!connected) {
      return
    }
    if (everConnected || chatStore.conversationsLoaded || chatStore.conversationsLoading) {
      chatStore.resyncPresence()
    }
    everConnected = true
    callStore.restore().catch(() => {})
  })

  // 未读合计写进页面标题：标签页不在眼前也看得到（免打扰的会话不计，与顶栏角标一致）
  const stopUnreadWatch = watch(() => chatStore.totalUnread, count => setDocumentTitleBadge(count), { immediate: true })

  // 登录：连上并取会话列表；登出：断开、停掉重试，清空聊天与通话的状态
  const stopTokenWatch = watch(
    () => accessStore.accessToken,
    async (token) => {
      if (token) {
        await connect()
        chatStore.ensureConversations().catch(() => {})
      }
      else {
        clearReconnectTimer()
        await signalR.destroy()
        isListenersBound = false
        everConnected = false
        callStore.reset()
        chatStore.$reset()
      }
    },
  )

  /**
   * 窗口重新聚焦或回到页面：消费活跃会话在失焦期间积累的未读
   * 收消息时仅在「活跃且聚焦」才自动已读，失焦期间的未读需要这个触发点
   */
  function handleWindowFocus() {
    if (canUseChat()) {
      chatStore.consumeActiveUnread()
    }
  }

  /** 页面切回前台：与窗口重新聚焦同样处理 */
  function handleVisibilityChange() {
    if (document.visibilityState === 'visible') {
      handleWindowFocus()
    }
  }

  // 挂载：连接、预取会话列表，开始听窗口聚焦与页面切换
  onMounted(() => {
    void connect()
    if (canUseChat()) {
      chatStore.ensureConversations().catch(() => {})
    }
    window.addEventListener('focus', handleWindowFocus)
    document.addEventListener('visibilitychange', handleVisibilityChange)
  })

  // 卸载：停掉全部监听与重试，清掉标题上的未读数，断开连接
  onUnmounted(() => {
    stopTokenWatch()
    stopConnectedWatch()
    stopUnreadWatch()
    setDocumentTitleBadge(0)
    clearReconnectTimer()
    isListenersBound = false
    window.removeEventListener('focus', handleWindowFocus)
    document.removeEventListener('visibilitychange', handleVisibilityChange)
    void signalR.destroy()
  })
}
