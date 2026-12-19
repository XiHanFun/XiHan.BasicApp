/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type {
  ChatAssistantCompletedPushPayload,
  ChatAssistantDeltaPushPayload,
  ChatConversationChangedPushPayload,
  ChatConversationListItem,
  ChatMessageEditedPushPayload,
  ChatMessageItem,
  ChatMessagePushPayload,
  ChatMessageSendInput,
  ChatPresenceChangedPushPayload,
  ChatReactionChangedPushPayload,
  ChatReadPositionChangedPushPayload,
  ChatRecalledPushPayload,
  ChatTypingPushPayload,
} from './types'
import type { RealtimeInvocation } from '~/contracts'
import { defineStore } from 'pinia'
import { computed, ref, shallowRef } from 'vue'
import { playNotificationSound } from '~/composables/useNotificationSound'
import { useSignalR } from '~/composables/useSignalR'
import { RealtimeHubs, RealtimeInvocations } from '~/contracts'
import { $t } from '~/locales'
import { ApiError } from '~/request'
import { getChatAssistantProvider, useUserStore } from '~/stores'
import { LocalStorage } from '~/utils'
import { getChatApi } from './api-contract'
import { isMissedCallRecord } from './call/call-helpers'
import { messageBodyLabel } from './components/chat-helpers'
import {
  CHAT_ASSISTANT_UNAVAILABLE_CODE,
  CHAT_DRAFTS_STORAGE_KEY,
  CHAT_VOICE_PLAYED_CAP,
  CHAT_VOICE_PLAYED_STORAGE_KEY,
} from './constants'

/** 本地消息：在契约消息上叠加乐观上屏状态（仅前端可见） */
export interface ChatLocalMessage extends ChatMessageItem {
  /** 乐观上屏中（REST 尚未返回） */
  pending?: boolean
  /** 发送失败（可重发或移除） */
  failed?: boolean
}

/** 助手回复流：生成期间的临时气泡状态（落库消息到达后丢弃） */
export interface ChatAssistantStream {
  replyId: string
  /** 已收到的增量拼接结果 */
  text: string
  /** 仍在生成（false 表示已结束，仅剩错误待展示） */
  streaming: boolean
  error?: null | string
}

/** 乐观消息的本地占位 ID 前缀（REST/推送回执到达后被正式 messageId 替换） */
const LOCAL_MESSAGE_ID_PREFIX = 'local:'
/** 历史每页取几条 */
const HISTORY_PAGE_SIZE = 30
/** 已读上报的防抖时长 */
const MARK_READ_DEBOUNCE_MS = 800
/** 「正在输入」没有后续时显示多久 */
const TYPING_DISPLAY_MS = 4000
/** 「正在输入」最快多久上报一次 */
const TYPING_SEND_THROTTLE_MS = 3000

/** 前端自己的唯一标识：消息的回执与推送据它认出乐观占位，助手回复拿它作本轮 ID */
function generateClientMessageId(): string {
  if (typeof crypto !== 'undefined' && 'randomUUID' in crypto) {
    return crypto.randomUUID()
  }
  // 非安全上下文没有 randomUUID：用时间加随机数凑一个
  return `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`
}

/** 本地乐观占位（还没有正式 messageId 与 seq） */
function isLocalMessage(message: ChatMessageItem): boolean {
  return message.messageId.startsWith(LOCAL_MESSAGE_ID_PREFIX)
}

/**
 * 按会话内序号把已落库消息插进列表
 * 本地占位与发送失败的条目始终留在最下方；主键是 GUID，先后只看 seq
 */
function insertBySeq(list: ChatLocalMessage[], item: ChatLocalMessage): void {
  // 有序号更大的已落库消息：插在它前面
  const before = list.findIndex(m => !isLocalMessage(m) && m.seq > item.seq)
  if (before >= 0) {
    list.splice(before, 0, item)
    return
  }
  // 它就是最新的：放在最后一条已落库消息之后，仍在本地占位之前
  let lastPersisted = -1
  for (let index = list.length - 1; index >= 0; index -= 1) {
    if (!isLocalMessage(list[index]!)) {
      lastPersisted = index
      break
    }
  }
  list.splice(lastPersisted + 1, 0, item)
}

/**
 * 聊天状态 store —— 会话列表（含未读合计供顶栏角标）+ 按会话的消息缓存 +
 * 乐观上屏/撤回/已读/typing。数据经本模块注入缝（api-contract）的 ChatApiContract，实时事件由
 * 壳层扩展的集成钩子 use-chat-integration 订阅后回灌本 store
 */
export const useChatStore = defineStore('chat', () => {
  const conversations = ref<ChatConversationListItem[]>([])
  const conversationsLoading = ref(false)
  const conversationsLoaded = ref(false)
  const activeConversationId = ref<null | string>(null)
  const messages = ref<Record<string, ChatLocalMessage[]>>({})
  const hasMoreOlder = ref<Record<string, boolean>>({})
  const historyLoading = ref<Record<string, boolean>>({})
  const typingIndicators = ref<Record<string, ChatTypingPushPayload>>({})
  // 用户此刻在不在线：读接口带回来的状态与之后推来的变化都记在这里，界面一律从这里取
  const presence = ref<Record<string, boolean>>({})
  // 会话的变更次数（成员、角色、禁言、群信息的推送各加一）：开着的成员列表据此重取
  const conversationRevisions = ref<Record<string, number>>({})
  /** 会话成员已读位：conversationId → (userId → lastReadSeq，没读过为 0) */
  const readPositions = ref<Record<string, Record<string, number>>>({})
  /** 会话内 Pin 消息缓存 */
  const pinnedMessages = ref<Record<string, ChatMessageItem[]>>({})
  /** [有人@我] 提示（进入会话即清） */
  const mentionsPending = ref<Record<string, boolean>>({})
  /** 回复目标（composer 引用条） */
  const replyTarget = ref<ChatLocalMessage | null>(null)
  /** 编辑目标（composer 进入编辑态） */
  const editTarget = ref<ChatLocalMessage | null>(null)
  /** @提及请求（头像菜单「@TA」→ composer 监听后插入，seq 保证同人可重复触发） */
  const mentionRequest = ref<null | { conversationId: string, seq: number, userId: string, userName: string }>(null)
  let mentionSeq = 0
  /** 会话草稿（localStorage 持久化） */
  const drafts = ref<Record<string, string>>(LocalStorage.get<Record<string, string>>(CHAT_DRAFTS_STORAGE_KEY) ?? {})
  /**
   * 语音「已听」记录，仅存本机（localStorage）
   * 条目形如 `用户ID:消息ID`：同一浏览器换账号登录时不会互相染色
   * 服务端不留痕，因此换设备/清缓存后旧语音会重新显示未听红点
   */
  const playedVoiceKeys = ref<string[]>(LocalStorage.get<string[]>(CHAT_VOICE_PLAYED_STORAGE_KEY) ?? [])
  const playedVoiceSet = computed(() => new Set(playedVoiceKeys.value))
  /** 正在出声的那段媒体（语音是消息 ID，视频是 `video:<文件 ID>`）：同一时刻只许一段，其余的监听到不是自己就自行暂停 */
  const playingMediaId = ref<null | string>(null)
  /** 视口分离态：搜索定位后 bucket 停留在历史上下文，不再追加新消息（回到最新后解除） */
  const detachedConversations = ref<Record<string, boolean>>({})
  /** 搜索命中定位后的高亮消息（3s 自清） */
  const highlightMessageId = ref<null | string>(null)
  let highlightTimer: ReturnType<typeof setTimeout> | null = null
  /** 助手回复流：conversationId → 本轮增量（落库推送到达后清空，换成正式消息） */
  const assistantStreams = ref<Record<string, ChatAssistantStream>>({})
  /** 后端关掉了 AI（前端 AI 模块还在）：助手入口据此隐藏 */
  const assistantsUnavailable = ref(false)
  let assistantsProbed = false

  /** 聊天浮动面板打开请求（版本计数器：顶栏按钮递增、面板组件 watch 响应） */
  const chatPanelVersion = ref(0)
  /**
   * 发起本次打开请求的元素（顶栏聊天按钮）：面板首次贴着它落位，关闭后焦点送回它
   * 显式传入而不取 document.activeElement——Safari 点按钮不给焦点，页面自动聚焦的输入框也会被误当锚点
   */
  const chatPanelOrigin = shallowRef<HTMLElement | null>(null)

  /** 各会话等着发出的已读上报 */
  const markReadTimers = new Map<string, ReturnType<typeof setTimeout>>()
  /** 各会话「正在输入」的到点清除 */
  const typingClearTimers = new Map<string, ReturnType<typeof setTimeout>>()
  /** 各会话上次上报「正在输入」的时刻（毫秒） */
  const typingSentAt = new Map<string, number>()

  /** 请求打开浮动聊天面板：记下来源元素，版本加一，由面板监听后打开 */
  function requestOpenChatPanel(origin: HTMLElement) {
    chatPanelOrigin.value = origin
    chatPanelVersion.value += 1
  }

  /** 聊天接口，每次用时从注入缝取 */
  function api() {
    return getChatApi()
  }

  /** 当前用户的主键；还没有用户资料时为空串 */
  function currentUserId(): string {
    return useUserStore().userInfo?.basicId ?? ''
  }

  // 未读合计（免打扰与隐藏的会话不计入顶栏角标）
  const totalUnread = computed(() =>
    conversations.value.filter(c => !c.isMuted && !c.isHidden).reduce((sum, c) => sum + c.unreadCount, 0),
  )
  const activeConversation = computed(() =>
    conversations.value.find(c => c.conversationId === activeConversationId.value) ?? null,
  )
  const activeMessages = computed(() =>
    activeConversationId.value
      ? messages.value[activeConversationId.value] ?? []
      : [],
  )
  const activeTyping = computed(() =>
    activeConversationId.value
      ? typingIndicators.value[activeConversationId.value] ?? null
      : null,
  )
  const activeAssistantStream = computed(() =>
    activeConversationId.value
      ? assistantStreams.value[activeConversationId.value] ?? null
      : null,
  )

  /** 按界面上的次序重排会话列表 */
  function sortConversations() {
    conversations.value.sort((a, b) => {
      // 置顶优先，再按最后消息时间倒序
      if (a.isPinned !== b.isPinned) {
        return a.isPinned
          ? -1
          : 1
      }
      const ta = a.lastMessageAt
        ? Date.parse(a.lastMessageAt)
        : 0
      const tb = b.lastMessageAt
        ? Date.parse(b.lastMessageAt)
        : 0
      return tb - ta
    })
  }

  /** 列表正在读的时候又有人要补取在线状态：等这次读完再读一遍（路上的这次可能是实时连接建好之前拍下的） */
  let reloadAfterLoad = false

  /** 重取会话列表：排好序、记下单聊对端的在线状态，活跃会话已不在其中就退回列表 */
  async function loadConversations() {
    if (conversationsLoading.value) {
      return
    }
    conversationsLoading.value = true
    try {
      conversations.value = await api().myConversations()
      sortConversations()
      notePresence(conversations.value
        .filter(c => c.conversationType === 'Single' && c.peerUserId)
        .map(c => ({ userId: c.peerUserId!, isOnline: c.peerOnline })))
      conversationsLoaded.value = true
      // 活跃会话已被移出/解散：收敛回列表态
      if (
        activeConversationId.value
        && !conversations.value.some(c => c.conversationId === activeConversationId.value)
      ) {
        activeConversationId.value = null
      }
    }
    finally {
      conversationsLoading.value = false
      // 读的期间有人要补取：再读一遍
      if (reloadAfterLoad) {
        reloadAfterLoad = false
        loadConversations().catch(() => {})
      }
    }
  }

  /** 还没取过会话列表才取 */
  async function ensureConversations() {
    if (!conversationsLoaded.value) {
      await loadConversations()
    }
  }

  /** 合并一页历史：与推送先行到达 / 乐观消息按 messageId 去重，按 seq 插到各自的位置 */
  function mergeHistory(conversationId: string, items: ChatMessageItem[]) {
    const merged = [
      ...(messages.value[conversationId] ?? []),
    ]
    const known = new Set(merged.map(m => m.messageId))
    for (const item of items) {
      // 已有的留原来那条，只补没有的
      if (!known.has(item.messageId)) {
        known.add(item.messageId)
        insertBySeq(merged, item)
      }
    }
    messages.value[conversationId] = merged
  }

  /** 取最新一页历史；这个会话正在取时不另发 */
  async function loadHistory(conversationId: string) {
    if (historyLoading.value[conversationId]) {
      return
    }
    historyLoading.value[conversationId] = true
    try {
      const result = await api().messageHistory({ conversationId, take: HISTORY_PAGE_SIZE })
      mergeHistory(conversationId, result.items)
      hasMoreOlder.value[conversationId] = result.hasMore
    }
    finally {
      historyLoading.value[conversationId] = false
    }
  }

  /** 往上补一页更早的历史 */
  async function loadOlder(conversationId: string) {
    const list = messages.value[conversationId]
    // 还没有消息、正在取，或已经到头：不取
    if (!list?.length || historyLoading.value[conversationId] || hasMoreOlder.value[conversationId] === false) {
      return
    }
    // 以最早的一条已落库消息为界往前取；全是本地占位就没有界可用
    const firstPersisted = list.find(m => !isLocalMessage(m))
    if (!firstPersisted) {
      return
    }
    historyLoading.value[conversationId] = true
    try {
      const result = await api().messageHistory({
        conversationId,
        beforeMessageId: firstPersisted.messageId,
        take: HISTORY_PAGE_SIZE,
      })
      mergeHistory(conversationId, result.items)
      hasMoreOlder.value[conversationId] = result.hasMore
    }
    finally {
      historyLoading.value[conversationId] = false
    }
  }

  /** Hub 组操作失败静默降级：消息仍按 userId 点发，仅 typing 组播不可用 */
  async function invokeHub(method: RealtimeInvocation, conversationId: string) {
    try {
      await useSignalR(RealtimeHubs.Chat).invoke(method, conversationId)
    }
    catch {
      // 未连接/断线中，忽略
    }
  }

  /** 打开会话：退出上一个、清掉回复与编辑、没有缓存就取历史，然后标为已读 */
  async function openConversation(conversationId: string) {
    if (activeConversationId.value === conversationId) {
      // 重复点击当前会话：仍消费未读（窗口失焦期间积累的未读需要一个触发点）
      consumeActiveUnread()
      showHiddenConversation(conversationId)
      return
    }
    // 换会话：先退出上一个的实时组，不再收它的组播（正在输入等）
    if (activeConversationId.value) {
      void invokeHub(RealtimeInvocations.LeaveConversation, activeConversationId.value)
    }
    activeConversationId.value = conversationId
    replyTarget.value = null
    editTarget.value = null
    delete mentionsPending.value[conversationId]
    showHiddenConversation(conversationId)
    void invokeHub(RealtimeInvocations.JoinConversation, conversationId)
    // 打开过的会话直接用缓存，第一次打开才取历史
    if (!messages.value[conversationId]) {
      try {
        await loadHistory(conversationId)
      }
      catch {
        // 历史加载失败不阻塞打开，进入后可下拉重试
      }
    }
    markConversationRead(conversationId)
    // 已读回执与 Pin 列表 best-effort 预取
    loadReadPositions(conversationId).catch(() => {})
    loadPinnedMessages(conversationId).catch(() => {})
  }

  /** 退回列表：退出实时组，清掉当前会话与回复、编辑目标 */
  function closeActiveConversation() {
    if (activeConversationId.value) {
      void invokeHub(RealtimeInvocations.LeaveConversation, activeConversationId.value)
    }
    activeConversationId.value = null
    replyTarget.value = null
    editTarget.value = null
  }

  /** 消费活跃会话未读（窗口重新聚焦/回到页面/重复点击当前会话时调用） */
  function consumeActiveUnread() {
    const id = activeConversationId.value
    if (!id) {
      return
    }
    const conv = conversations.value.find(c => c.conversationId === id)
    if (conv && conv.unreadCount > 0) {
      markConversationRead(id)
    }
  }

  /** 本地立即清零 + 防抖上报（null 表示读到最新） */
  function markConversationRead(conversationId: string) {
    const conv = conversations.value.find(c => c.conversationId === conversationId)
    if (conv) {
      conv.unreadCount = 0
    }
    // 短时间内连着来的合成一次上报
    const pendingTimer = markReadTimers.get(conversationId)
    if (pendingTimer) {
      clearTimeout(pendingTimer)
    }
    markReadTimers.set(conversationId, setTimeout(() => {
      markReadTimers.delete(conversationId)
      api().markRead(conversationId, null).catch(() => {})
    }, MARK_READ_DEBOUNCE_MS))
  }

  /** 会话列表上的一行预览，超过 60 字截断 */
  function previewOf(message: ChatMessageItem): string {
    // 与回复引用、搜索命中同一个标签：通话记录与聊天记录的正文是 JSON，附件按类型与数量
    const text = messageBodyLabel(message)
    return text.length > 60
      ? `${text.slice(0, 60)}…`
      : text
  }

  /**
   * 回执或推送到达后收敛：乐观占位换成正式消息，按 seq 落位
   * messageId 已在的不重复插入，保留已有那条（历史里带的表情回应推送不带）
   */
  function reconcileSaved(saved: ChatMessageItem) {
    const list = messages.value[saved.conversationId]
    // 没打开过的会话没有缓存，打开时再取历史
    if (!list) {
      return
    }
    // 按前端标识找自己的乐观占位
    const localIndex = saved.clientMessageId
      ? list.findIndex(m => m.clientMessageId === saved.clientMessageId && m.messageId !== saved.messageId)
      : -1
    const known = list.some(m => m.messageId === saved.messageId)
    // 回执与推送都会带来同一条：后到的那次已无事可做
    if (localIndex < 0 && known) {
      return
    }
    // 先拿掉占位，正式消息还不在列表里才按序号插入
    const next = localIndex >= 0
      ? list.filter((_, index) => index !== localIndex)
      : [...list]
    if (!known) {
      insertBySeq(next, { ...saved })
    }
    messages.value[saved.conversationId] = next
  }

  /** 会话的最后消息冗余随新消息前移（时间、预览与最大序号） */
  function touchConversationBySend(saved: ChatMessageItem) {
    const conv = conversations.value.find(c => c.conversationId === saved.conversationId)
    if (conv) {
      conv.lastMessageAt = saved.createdAt
      conv.lastMessagePreview = previewOf(saved)
      conv.lastSeq = Math.max(conv.lastSeq ?? 0, saved.seq)
      sortConversations()
    }
  }

  /** 发送消息：本地占位先上屏（发送中），回执到了换成正式消息；失败标成可重发并抛出 */
  async function sendMessage(
    input: Omit<ChatMessageSendInput, 'clientMessageId'>,
    localExtras?: { replyPreview?: null | string },
  ) {
    const userStore = useUserStore()
    // 视口分离态（搜索定位中）发消息：先回到最新，保证乐观消息出现在正确位置
    if (detachedConversations.value[input.conversationId]) {
      await reloadLatest(input.conversationId).catch(() => {})
    }
    const clientMessageId = generateClientMessageId()
    const local: ChatLocalMessage = {
      messageId: `${LOCAL_MESSAGE_ID_PREFIX}${clientMessageId}`,
      conversationId: input.conversationId,
      // 序号由服务端分配，回执到达前占位为 0（按 seq 落位时本地占位不参与比较）
      seq: 0,
      senderUserId: currentUserId(),
      senderUserName: userStore.nickname || userStore.username,
      messageType: input.messageType,
      content: input.content,
      attachments: input.attachments ?? [],
      isRecalled: false,
      clientMessageId,
      createdAt: new Date().toISOString(),
      replyToMessageId: input.replyToMessageId,
      replyPreview: localExtras?.replyPreview ?? null,
      mentionedUserIds: input.mentionedUserIds ?? [],
      mentionAll: input.mentionAll ?? false,
      isPinned: false,
      reactions: [],
      pending: true,
    }
    messages.value[input.conversationId] = [
      ...(messages.value[input.conversationId] ?? []),
      local,
    ]
    try {
      const saved = await api().sendMessage({ ...input, clientMessageId })
      reconcileSaved(saved)
      touchConversationBySend(saved)
      // 发出去了才响：失败不响，重发成功时再补这一声；是否发声随偏好「消息提示音」
      playNotificationSound('send')
      // 助手会话：消息落库后由前端单独发起一次回复请求，生成期间增量走推送
      if (conversationTypeOf(input.conversationId) === 'Assistant') {
        void requestAssistantReply(input.conversationId)
      }
    }
    catch (error) {
      // 发送中 → 失败：占位留在列表里，等用户重发或移除
      const item = messages.value[input.conversationId]?.find(m => m.clientMessageId === clientMessageId)
      if (item) {
        item.pending = false
        item.failed = true
      }
      throw error
    }
  }

  /** 重发一条失败的消息；沿用原来的前端标识，回执据它换掉这条占位 */
  async function retryMessage(conversationId: string, clientMessageId: string) {
    const item = messages.value[conversationId]?.find(m => m.clientMessageId === clientMessageId && m.failed)
    if (!item) {
      return
    }
    // 失败 → 发送中；这次又没成就退回失败
    item.failed = false
    item.pending = true
    try {
      const saved = await api().sendMessage({
        conversationId,
        messageType: item.messageType,
        content: item.content,
        attachments: item.attachments,
        replyToMessageId: item.replyToMessageId,
        mentionedUserIds: item.mentionedUserIds,
        mentionAll: item.mentionAll,
        clientMessageId,
      })
      reconcileSaved(saved)
      touchConversationBySend(saved)
      playNotificationSound('send')
    }
    catch (error) {
      item.pending = false
      item.failed = true
      throw error
    }
  }

  /** 编辑消息（REST 成功后本地收敛；推送回执对其他端收敛） */
  async function editMessage(conversationId: string, messageId: string, content: string) {
    const saved = await api().editMessage(messageId, content)
    applyMessageEdited({
      conversationId,
      messageId,
      content: saved.content,
      editedAt: saved.editedAt,
    })
    // 输入框正在编辑的就是这条：退出编辑态
    if (editTarget.value?.messageId === messageId) {
      editTarget.value = null
    }
  }

  /** 语音「已听」记录的键：带上当前用户，同一浏览器换账号不互相染色 */
  function voiceKeyOf(messageId: string): string {
    return `${currentUserId()}:${messageId}`
  }

  /** 该条语音本机是否听过 */
  function isVoicePlayed(messageId: string): boolean {
    return playedVoiceSet.value.has(voiceKeyOf(messageId))
  }

  /** 标记语音已听（首次播放成功时调用），超出上限丢最旧的 */
  function markVoicePlayed(messageId: string): void {
    const key = voiceKeyOf(messageId)
    if (playedVoiceSet.value.has(key)) {
      return
    }
    playedVoiceKeys.value = [key, ...playedVoiceKeys.value].slice(0, CHAT_VOICE_PLAYED_CAP)
    LocalStorage.set(CHAT_VOICE_PLAYED_STORAGE_KEY, playedVoiceKeys.value)
  }

  /** 点一个表情回应：我点过就取消，没点过就加上；先改本地，请求失败再改回去 */
  async function toggleReaction(conversationId: string, messageId: string, emoji: string) {
    const me = currentUserId()
    const userStore = useUserStore()
    const item = messages.value[conversationId]?.find(m => m.messageId === messageId)
    const mine = item?.reactions.find(r => r.userId === me && r.emoji === emoji)
    const hadMine = Boolean(mine)
    // 回滚要把同一个展示名原样放回去：优先沿用被乐观移除的那一项的名字（可能来自服务端），
    // 没有才退回本机昵称——传 null 会让加回来的那一项丢名字，气泡悬浮提示变空白
    const myName = mine?.userName || userStore.nickname || userStore.username
    // 乐观应用：不等服务端，先按点过之后的样子显示
    applyReactionChanged({
      conversationId,
      messageId,
      emoji,
      userId: me,
      userName: myName,
      added: !hadMine,
    })
    try {
      await api().toggleReaction(messageId, emoji)
    }
    catch (error) {
      // 回滚乐观应用
      applyReactionChanged({
        conversationId,
        messageId,
        emoji,
        userId: me,
        userName: myName,
        added: hadMine,
      })
      throw error
    }
  }

  /** 置顶一条消息，并重取置顶列表 */
  async function pinMessage(conversationId: string, messageId: string) {
    await api().pinMessage(messageId)
    // 置顶已经成了：列表刷新失败不算操作失败
    await loadPinnedMessages(conversationId).catch(() => {})
    const item = messages.value[conversationId]?.find(m => m.messageId === messageId)
    if (item) {
      item.isPinned = true
    }
  }

  /** 取消置顶一条消息，并重取置顶列表 */
  async function unpinMessage(conversationId: string, messageId: string) {
    await api().unpinMessage(messageId)
    await loadPinnedMessages(conversationId).catch(() => {})
    const item = messages.value[conversationId]?.find(m => m.messageId === messageId)
    if (item) {
      item.isPinned = false
    }
  }

  /** 取会话的置顶消息放进缓存 */
  async function loadPinnedMessages(conversationId: string) {
    pinnedMessages.value[conversationId] = await api().pinnedMessages(conversationId)
  }

  /** 取每个成员读到第几条，已读人数据此算 */
  async function loadReadPositions(conversationId: string) {
    const positions = await api().readPositions(conversationId)
    const map: Record<string, number> = {}
    for (const position of positions) {
      map[position.userId] = position.lastReadSeq
    }
    readPositions.value[conversationId] = map
  }

  /** 高亮一条消息几秒：定位到它之后让人一眼认出来 */
  function highlightMessage(messageId: string) {
    highlightMessageId.value = messageId
    // 前一条还亮着又定位到别的：重新计时
    if (highlightTimer) {
      clearTimeout(highlightTimer)
    }
    highlightTimer = setTimeout(() => {
      highlightMessageId.value = null
    }, 3000)
  }

  /** 搜索命中跳转：以目标消息为中心重载上下文并高亮（进入视口分离态） */
  async function jumpToMessage(conversationId: string, messageId: string) {
    const result = await api().messageHistory({
      conversationId,
      aroundMessageId: messageId,
      take: HISTORY_PAGE_SIZE,
    })
    // 整段换成目标前后的消息：它与最新一页之间有断档，所以进入分离态
    messages.value[conversationId] = [...result.items]
    hasMoreOlder.value[conversationId] = result.hasMore
    detachedConversations.value[conversationId] = true
    highlightMessage(messageId)
  }

  /** 回到最新：清 bucket 重载最新一页并解除分离态 */
  async function reloadLatest(conversationId: string) {
    delete detachedConversations.value[conversationId]
    delete messages.value[conversationId]
    delete hasMoreOlder.value[conversationId]
    await loadHistory(conversationId)
  }

  /** 列表里的这个会话；不在列表里为 undefined */
  function findConversation(conversationId: string): ChatConversationListItem | undefined {
    return conversations.value.find(c => c.conversationId === conversationId)
  }

  /**
   * 切换会话置顶（个人维度）
   * 接口传新值，取列表里的当前值取反；不在列表里的会话不发请求
   */
  async function togglePinConversation(conversationId: string) {
    const current = findConversation(conversationId)
    if (!current) {
      return
    }
    const result = await api().setConversationPinned(conversationId, !current.isPinned)
    // 等响应的时候列表可能重取过：重新找一次，以服务端返回的值为准
    const conv = findConversation(conversationId)
    if (conv) {
      conv.isPinned = result.isOn
      sortConversations()
    }
  }

  /** 会话免打扰开关（个人维度），同置顶：传当前值取反 */
  async function toggleMuteConversation(conversationId: string) {
    const current = findConversation(conversationId)
    if (!current) {
      return
    }
    const result = await api().setConversationMuted(conversationId, !current.isMuted)
    const conv = findConversation(conversationId)
    if (conv) {
      conv.isMuted = result.isOn
    }
  }

  /**
   * 隐藏会话（个人维度）：从列表里拿掉，正开着就收起；置顶、免打扰与未读都不动
   * 之后来了新消息、或从搜索与资料卡里再打开，它就回到列表
   */
  async function hideConversation(conversationId: string) {
    if (!findConversation(conversationId)) {
      return
    }
    const result = await api().setConversationHidden(conversationId, true)
    const conv = findConversation(conversationId)
    if (conv) {
      conv.isHidden = result.isOn
    }
    if (result.isOn && activeConversationId.value === conversationId) {
      closeActiveConversation()
    }
  }

  /**
   * 打开的是隐藏的会话（搜索命中、资料卡里的共同群、发起单聊找回）：回到列表
   * 本地先放回来；请求失败时服务端仍算隐藏，下次读列表以服务端为准
   */
  function showHiddenConversation(conversationId: string) {
    const conv = findConversation(conversationId)
    if (!conv?.isHidden) {
      return
    }
    conv.isHidden = false
    api().setConversationHidden(conversationId, false).catch(() => {})
  }

  // ===== 草稿（localStorage 持久化） =====

  /** 会话的草稿；没有为空串 */
  function getDraft(conversationId: string): string {
    return drafts.value[conversationId] ?? ''
  }

  /** 存会话的草稿；只剩空白就删掉，不留空条目 */
  function setDraft(conversationId: string, text: string) {
    if (text.trim()) {
      drafts.value[conversationId] = text
    }
    else {
      delete drafts.value[conversationId]
    }
    LocalStorage.set(CHAT_DRAFTS_STORAGE_KEY, drafts.value)
  }

  /**
   * 自己某条消息的已读人数（不含自己），单聊即对端是否已读
   * 成员已读序号不小于这条的 seq 即已读；未落库的占位（seq 0）不算
   */
  function readCountFor(conversationId: string, seq: number): number {
    const positions = readPositions.value[conversationId]
    if (!positions || seq <= 0) {
      return 0
    }
    const me = currentUserId()
    let count = 0
    for (const [userId, lastReadSeq] of Object.entries(positions)) {
      if (userId !== me && lastReadSeq >= seq) {
        count += 1
      }
    }
    return count
  }

  /** 从列表里移除一条没发成的本地消息 */
  function removeLocalMessage(conversationId: string, clientMessageId: string) {
    const list = messages.value[conversationId]
    if (!list) {
      return
    }
    // 只移除发送中与失败的占位，已落库的不动
    messages.value[conversationId] = list.filter(
      m => !(m.clientMessageId === clientMessageId && (m.failed || m.pending)),
    )
  }

  /** 撤回消息：服务端成了再改本地 */
  async function recallMessage(conversationId: string, messageId: string) {
    await api().recallMessage(messageId)
    applyMessageRecalled({ conversationId, messageId })
  }

  // ===== SignalR 事件回灌（由布局层 use-chat-integration 订阅后调用） =====

  /** 来了一条新消息：并进消息缓存、前移会话，再决定标为已读还是记未读 */
  function applyIncomingMessage(payload: ChatMessagePushPayload) {
    const { message, conversation } = payload
    // 视口分离态（搜索定位中）：不追加进 bucket，避免历史上下文与最新消息之间出现空洞
    if (!detachedConversations.value[message.conversationId]) {
      reconcileSaved(message)
    }
    // 他把话发出来了：收起他的「正在输入」
    if (message.senderUserId) {
      clearTyping(conversation.conversationId, message.senderUserId)
    }

    const conv = conversations.value.find(c => c.conversationId === conversation.conversationId)
    if (!conv) {
      // 新会话（他人发起）：整表刷新拿完整列表项
      loadConversations().catch(() => {})
      return
    }
    conv.lastMessageAt = conversation.lastMessageAt ?? message.createdAt
    conv.lastMessagePreview = conversation.lastMessagePreview ?? previewOf(message)
    conv.lastSeq = Math.max(conv.lastSeq ?? 0, message.seq)
    // 隐藏的会话来了新消息即回到列表（与服务端一致，不用另发请求）
    conv.isHidden = false
    const isSelf = message.senderUserId === currentUserId()
    // 系统提示消息（中性提示没有发送人，公告带操作人）：只刷时间线与预览，不计未读（与后端一致）
    // 通话记录只给没接到的人计未读，接通过的、自己拒绝的与没被邀请的不计（与后端一致）
    const silent = message.messageType === 'System'
      || (message.messageType === 'Call' && !isMissedCallRecord(message.content, currentUserId()))
    if (!isSelf && !silent) {
      const isActiveAndVisible = activeConversationId.value === conv.conversationId
        && typeof document !== 'undefined' && document.hasFocus()
      if (isActiveAndVisible) {
        markConversationRead(conv.conversationId)
      }
      else {
        conv.unreadCount += 1
        // [有人@我] 提示（进入会话即清）；提及所有人也算提到我
        if (message.mentionAll || message.mentionedUserIds?.includes(currentUserId())) {
          mentionsPending.value[conv.conversationId] = true
        }
      }
    }
    sortConversations()
  }

  /** 消息被编辑：换成新正文与编辑时间；不在缓存里的不管 */
  function applyMessageEdited(payload: ChatMessageEditedPushPayload) {
    const item = messages.value[payload.conversationId]?.find(m => m.messageId === payload.messageId)
    if (item) {
      item.content = payload.content
      item.editedAt = payload.editedAt
    }
  }

  /** 表情回应变了：按用户与表情加一项或减一项；乐观应用与推送都走这里 */
  function applyReactionChanged(payload: ChatReactionChangedPushPayload) {
    const item = messages.value[payload.conversationId]?.find(m => m.messageId === payload.messageId)
    if (!item) {
      return
    }
    const index = item.reactions.findIndex(r => r.userId === payload.userId && r.emoji === payload.emoji)
    // 已经是这个结果（自己先乐观应用过）的不重复加减
    if (payload.added && index < 0) {
      item.reactions.push({ emoji: payload.emoji, userId: payload.userId, userName: payload.userName })
    }
    else if (!payload.added && index >= 0) {
      item.reactions.splice(index, 1)
    }
  }

  // ===== 在线状态 =====

  /** 记下一批用户此刻的在线状态（会话列表、成员、选人候选读回来的） */
  function notePresence(entries: readonly { userId: string, isOnline: boolean }[]) {
    for (const entry of entries) {
      presence.value[entry.userId] = entry.isOnline
    }
  }

  /** 某个用户此刻在不在线；没读到过的按不在线 */
  function isUserOnline(userId: null | string | undefined): boolean {
    return Boolean(userId && presence.value[userId])
  }

  /** 推来一个人的上线或离线 */
  function applyPresenceChanged(payload: ChatPresenceChangedPushPayload) {
    presence.value[payload.userId] = payload.isOnline
  }

  /**
   * 实时连接刚连上：没连着的时候上下线收不到（断线期间，或列表在连接建好之前就读了）
   * 会话列表重取一遍（带回单聊对端的状态），当前会话记一次变更、开着的成员列表随之重取
   * 列表正在读时等它读完再读一遍：路上的这次可能是连上之前拍下的
   */
  function resyncPresence() {
    if (conversationsLoading.value) {
      reloadAfterLoad = true
    }
    else {
      loadConversations().catch(() => {})
    }
    const id = activeConversationId.value
    if (id) {
      conversationRevisions.value[id] = (conversationRevisions.value[id] ?? 0) + 1
    }
  }

  /**
   * 已读位变了
   * 只前移不回退（后端同）：推送乱序到达时较旧的那条不把已读人数往回拉
   */
  function applyReadPositionChanged(payload: ChatReadPositionChangedPushPayload) {
    const map = readPositions.value[payload.conversationId]
    // 没取过已读位的会话不记，打开时再整份取
    if (map) {
      map[payload.userId] = Math.max(map[payload.userId] ?? 0, payload.lastReadSeq)
    }
  }

  /** 消息被撤回：打上标记并清掉正文 */
  function applyMessageRecalled(payload: ChatRecalledPushPayload) {
    const item = messages.value[payload.conversationId]?.find(m => m.messageId === payload.messageId)
    if (item) {
      item.isRecalled = true
      item.content = null
    }
  }

  /** 会话有变化：按变更种类刷新置顶、从列表里拿掉，或重取整个列表 */
  function applyConversationChanged(payload: ChatConversationChangedPushPayload) {
    // Pin 列表变更：仅刷新该会话的 Pin 缓存（已加载过才刷）
    if (payload.changeType === 'pinned-changed') {
      if (pinnedMessages.value[payload.conversationId]) {
        loadPinnedMessages(payload.conversationId).catch(() => {})
      }
      return
    }
    // 这个会话里已经没有我了（群被解散、被移出、自己退了群）：直接从列表里拿掉（正开着就收起）；不走下面的修订号与重读，读它的成员只会被拒绝
    if (payload.changeType === 'dissolved' || payload.changeType === 'removed' || payload.changeType === 'left') {
      if (activeConversationId.value === payload.conversationId) {
        closeActiveConversation()
      }
      conversations.value = conversations.value.filter(c => c.conversationId !== payload.conversationId)
      return
    }
    // 成员增删/新建会话/个人设置多端同步：整表刷新（含被移出时活跃会话收敛）
    conversationRevisions.value[payload.conversationId] = (conversationRevisions.value[payload.conversationId] ?? 0) + 1
    loadConversations().catch(() => {})
  }

  /** 有人正在输入：显示几秒，没有后续就自动消失；自己的不显示 */
  function applyTyping(payload: ChatTypingPushPayload) {
    if (payload.userId === currentUserId()) {
      return
    }
    typingIndicators.value[payload.conversationId] = payload
    // 还在输入：重新计时
    const oldTimer = typingClearTimers.get(payload.conversationId)
    if (oldTimer) {
      clearTimeout(oldTimer)
    }
    typingClearTimers.set(payload.conversationId, setTimeout(() => {
      typingClearTimers.delete(payload.conversationId)
      clearTyping(payload.conversationId)
    }, TYPING_DISPLAY_MS))
  }

  /** 收起「正在输入」；给了用户时只收他的，眼前显示的是别人就不动 */
  function clearTyping(conversationId: string, userId?: string) {
    const current = typingIndicators.value[conversationId]
    if (!current) {
      return
    }
    if (userId && current.userId !== userId) {
      return
    }
    delete typingIndicators.value[conversationId]
  }

  /** 请求在输入框插入 @提及（composer 监听 mentionRequest 执行插入） */
  function requestMention(conversationId: string, userId: string, userName: string) {
    mentionRequest.value = {
      conversationId,
      userId,
      userName,
      seq: ++mentionSeq,
    }
  }

  /** 输入中提示节流上报（组播给会话内其他成员） */
  function sendTyping(conversationId: string) {
    const last = typingSentAt.get(conversationId) ?? 0
    if (Date.now() - last < TYPING_SEND_THROTTLE_MS) {
      return
    }
    typingSentAt.set(conversationId, Date.now())
    void invokeHub(RealtimeInvocations.Typing, conversationId)
  }

  // ===== 发起会话（成功后刷新列表并进入） =====

  /** 打开与某人的单聊并进入 */
  async function startSingleConversation(peerUserId: string) {
    const result = await api().openSingleConversation(peerUserId)
    await loadConversations()
    await openConversation(result.conversationId)
    return result
  }

  /** 建群并进入 */
  async function startGroupConversation(conversationName: string, memberUserIds: string[]) {
    const result = await api().createGroupConversation(conversationName, memberUserIds)
    await loadConversations()
    await openConversation(result.conversationId)
    return result
  }

  /** 打开部门群并进入 */
  async function startDepartmentConversation(departmentId: string) {
    const result = await api().openDepartmentConversation(departmentId)
    await loadConversations()
    await openConversation(result.conversationId)
    return result
  }

  /** 打开与 AI 助手的会话并进入；AI 模块不在时抛出 */
  async function startAssistantConversation(assistantId: string) {
    const provider = getChatAssistantProvider()
    if (!provider)
      throw new Error($t('chat.start.assistant_unavailable'))
    const result = await provider.openConversation(assistantId)
    await loadConversations()
    await openConversation(result.conversationId)
    return result
  }

  /** 问一次可用助手：只有「助手不可用」才记下，别的错误抛给调用方（下次展开菜单再问） */
  async function probeAssistants() {
    const provider = getChatAssistantProvider()
    // 问过了，或 AI 模块不在：不问
    if (assistantsProbed || !provider) {
      return
    }
    // 先占上标记：问的期间再展开菜单不重复问
    assistantsProbed = true
    try {
      await provider.availableAssistants()
    }
    catch (error) {
      if (error instanceof ApiError && error.code === CHAT_ASSISTANT_UNAVAILABLE_CODE) {
        assistantsUnavailable.value = true
        return
      }
      // 别的错误不算问过，下次展开再问
      assistantsProbed = false
      throw error
    }
  }

  // ===== AI 助手回复 =====

  /** 会话的类型；不在列表里为 null */
  function conversationTypeOf(conversationId: string) {
    return conversations.value.find(c => c.conversationId === conversationId)?.conversationType ?? null
  }

  /**
   * 请求助手回复本轮提问，提供方未注册时空转
   * 增量由 applyAssistantDelta 回灌，落库消息经普通推送到达
   */
  async function requestAssistantReply(conversationId: string) {
    const provider = getChatAssistantProvider()
    if (!provider)
      return
    // 本轮的标识：增量与收尾的推送据它认领，上一轮迟到的不混进来
    const replyId = generateClientMessageId()
    assistantStreams.value[conversationId] = { replyId, text: '', streaming: true }
    try {
      await provider.reply(conversationId, replyId)
    }
    catch (error) {
      // 请求本身失败：气泡停在错误上，等用户关掉
      markAssistantFailed(conversationId, replyId, error instanceof ApiError
        ? error.detail
        : error instanceof Error
          ? error.message
          : String(error))
    }
  }

  /** 本轮回复失败：气泡停止生成并显示原因；已经换了新一轮的不动 */
  function markAssistantFailed(conversationId: string, replyId: string, error: string) {
    const stream = assistantStreams.value[conversationId]
    if (stream?.replyId === replyId) {
      stream.streaming = false
      stream.error = error
    }
  }

  /** 接上一段回复增量；不是当前这一轮的丢弃 */
  function applyAssistantDelta(payload: ChatAssistantDeltaPushPayload) {
    const stream = assistantStreams.value[payload.conversationId]
    if (stream?.replyId !== payload.replyId) {
      return
    }
    stream.text += payload.delta
  }

  /** 本轮回复收尾：失败留下原因，成功丢掉临时气泡；不是当前这一轮的丢弃 */
  function applyAssistantCompleted(payload: ChatAssistantCompletedPushPayload) {
    const stream = assistantStreams.value[payload.conversationId]
    if (stream?.replyId !== payload.replyId) {
      return
    }
    if (payload.error) {
      stream.streaming = false
      stream.error = payload.error
      return
    }
    // 成功时正式消息经 ReceiveChatMessage 到达，临时气泡直接丢弃避免重影
    delete assistantStreams.value[payload.conversationId]
  }

  /** 关闭错误态的助手气泡（用户手动消除） */
  function dismissAssistantStream(conversationId: string) {
    delete assistantStreams.value[conversationId]
  }

  /** 登出时清空：状态归零，定时器一并停掉，免得到点后还去改已清空的状态 */
  function $reset() {
    assistantsUnavailable.value = false
    assistantsProbed = false
    conversations.value = []
    conversationsLoading.value = false
    conversationsLoaded.value = false
    reloadAfterLoad = false
    activeConversationId.value = null
    messages.value = {}
    hasMoreOlder.value = {}
    historyLoading.value = {}
    typingIndicators.value = {}
    presence.value = {}
    conversationRevisions.value = {}
    readPositions.value = {}
    pinnedMessages.value = {}
    mentionsPending.value = {}
    replyTarget.value = null
    editTarget.value = null
    detachedConversations.value = {}
    highlightMessageId.value = null
    assistantStreams.value = {}
    if (highlightTimer) {
      clearTimeout(highlightTimer)
      highlightTimer = null
    }
    for (const timer of markReadTimers.values()) {
      clearTimeout(timer)
    }
    markReadTimers.clear()
    for (const timer of typingClearTimers.values()) {
      clearTimeout(timer)
    }
    typingClearTimers.clear()
    typingSentAt.clear()
  }

  return {
    conversations,
    conversationsLoading,
    conversationsLoaded,
    activeConversationId,
    messages,
    hasMoreOlder,
    historyLoading,
    typingIndicators,
    conversationRevisions,
    readPositions,
    pinnedMessages,
    mentionsPending,
    replyTarget,
    editTarget,
    mentionRequest,
    requestMention,
    detachedConversations,
    highlightMessageId,
    chatPanelVersion,
    chatPanelOrigin,
    requestOpenChatPanel,
    totalUnread,
    activeConversation,
    activeMessages,
    activeTyping,
    loadConversations,
    ensureConversations,
    loadHistory,
    loadOlder,
    openConversation,
    closeActiveConversation,
    markConversationRead,
    consumeActiveUnread,
    sendMessage,
    retryMessage,
    removeLocalMessage,
    recallMessage,
    editMessage,
    isVoicePlayed,
    markVoicePlayed,
    playingMediaId,
    toggleReaction,
    pinMessage,
    unpinMessage,
    loadPinnedMessages,
    loadReadPositions,
    togglePinConversation,
    toggleMuteConversation,
    hideConversation,
    getDraft,
    setDraft,
    readCountFor,
    jumpToMessage,
    highlightMessage,
    reloadLatest,
    sendTyping,
    applyIncomingMessage,
    applyMessageRecalled,
    applyMessageEdited,
    applyReactionChanged,
    applyReadPositionChanged,
    presence,
    notePresence,
    isUserOnline,
    applyPresenceChanged,
    resyncPresence,
    applyConversationChanged,
    applyTyping,
    startSingleConversation,
    startGroupConversation,
    startDepartmentConversation,
    startAssistantConversation,
    assistantStreams,
    activeAssistantStream,
    assistantsUnavailable,
    probeAssistants,
    requestAssistantReply,
    applyAssistantDelta,
    applyAssistantCompleted,
    dismissAssistantStream,
    $reset,
  }
})
