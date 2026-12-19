<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type {
  ChatMemberItem,
  ChatMessageAttachment,
} from '../types'
import type { ChatMessageType } from '~/contracts'
import type { AppDropdownOption } from '~/types'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhPopoverContent, XhPopoverPositioner, XhPopoverRoot, XhPopoverTrigger, XhProgress, XhSpinner } from '@xihan-ui/vue'
import { computed, defineAsyncComponent, h, nextTick, onBeforeUnmount, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import XDropdown from '~/components/common/XDropdown.vue'
import XIconButton from '~/components/common/XIconButton.vue'
import XInput from '~/components/common/XInput.vue'
import XUserAvatar from '~/components/common/XUserAvatar.vue'

import { toast } from '~/composables'
import { Icon } from '~/iconify'
import { useUserStore } from '~/stores'
import { LocalStorage } from '~/utils'
import { getChatApi } from '../api-contract'
import { useVoiceRecorder } from '../composables/useVoiceRecorder'
import {
  CHAT_PERMISSIONS,
  CHAT_SEND_KEY_STORAGE_KEY,
} from '../constants'
import { useChatStore } from '../store'
import {
  CHAT_MAX_CONTENT_LENGTH,
  CHAT_MAX_MENTION_COUNT,
} from '../types'
import { chatErrorText, messageBodyLabel } from './chat-helpers'

/**
 * 聊天输入区：正文、表情、@ 成员、图片与文件附件、语音消息，挂在消息区底部
 *
 * 草稿按会话存在聊天 store，待发附件只留在内存、发送时才上传；回复与编辑由消息区经 store 交进来
 * 对外交出 acceptsFiles 与 addFiles，消息区把拖进来的文件交给它暂存
 */
defineOptions({ name: 'ChatComposer' })

const props = defineProps<{
  conversationId: string
}>()

// emoji-mart 及其数据（~600KB）异步拆包：首次点开表情按钮才加载
const ChatEmojiPicker = defineAsyncComponent(() => import('./ChatEmojiPicker.vue'))

type ChatSendKey = 'ctrl-enter' | 'enter'

/** 待发附件（粘贴/选择后暂存输入区，发送时才上传） */
interface PendingAttachment {
  id: number
  file: File
  messageType: ChatMessageType
  /** 图片的本地预览 objectURL（发送/移除时 revoke） */
  previewUrl: null | string
}

const { t } = useI18n()
const chatStore = useChatStore()
const userStore = useUserStore()

const draft = ref('')
const sending = ref(false)
const uploadingPercent = ref<null | number>(null)
/** 进度条旁那句「上传中 N%」兼作进度条的名字 */
const uploadingLabelId = useId()
const imageInputRef = ref<HTMLInputElement>()
const fileInputRef = ref<HTMLInputElement>()
/** XInput 暴露底层元素与聚焦，插入 @ / 换行时按光标位置改写正文 */
const textInputRef = ref<{ el: HTMLInputElement | HTMLTextAreaElement | null, focus: () => void, blur: () => void } | null>(null)
const showEmojiPicker = ref(false)
const showMentionPicker = ref(false)
const mentionMembers = ref<ChatMemberItem[]>([])
/** 提及列表的容器：名单读回来时要找它的第一行 */
const mentionListRef = ref<HTMLElement | null>(null)
const mentionLoading = ref(false)
/** 打 @ 唤起成员列表时那个 @ 在正文里的位置；点工具条 @ 钮唤起时为 null，选中即插在光标处 */
let mentionAtIndex: null | number = null
/** 正文里插过「@所有人」：发送时这个记号还在正文里才算数 */
let mentionAllToken: null | string = null
/** 已插入的 @ 名单：显示名 → userId（发送时按「@名字仍在正文中」过滤） */
const mentionDrafts = new Map<string, string>()

const pendingAttachments = ref<PendingAttachment[]>([])
/** 会话切换时暂存各会话的待发附件（File 对象仅存内存，不入 localStorage 草稿） */
const pendingStash = new Map<string, PendingAttachment[]>()
let attachmentSeq = 0

/** 发送键偏好（QQ 式可切换：Enter 直发 / Ctrl+Enter 发送），localStorage 持久化 */
const sendKey = ref<ChatSendKey>(LocalStorage.get<ChatSendKey>(CHAT_SEND_KEY_STORAGE_KEY) ?? 'enter')

const canSend = computed(() => userStore.hasPermission(CHAT_PERMISSIONS.send))
const isSilenced = computed(() => chatStore.activeConversation?.isSilenced ?? false)
const trimmedDraft = computed(() => draft.value.trim())
const isEditing = computed(() => chatStore.editTarget?.conversationId === props.conversationId && !!chatStore.editTarget)
const replyTarget = computed(() =>
  chatStore.replyTarget?.conversationId === props.conversationId
    ? chatStore.replyTarget
    : null)
const isGroupLike = computed(() =>
  chatStore.activeConversation?.conversationType === 'Group'
  || chatStore.activeConversation?.conversationType === 'Department')

const placeholder = computed(() =>
  sendKey.value === 'enter'
    ? t('chat.composer.placeholder_enter')
    : t('chat.composer.placeholder_ctrl_enter'))

/** 发送模式下拉（当前项打勾，另一项占位对齐） */
const sendKeyOptions = computed<AppDropdownOption[]>(() => {
  const checkIcon = { icon: 'lucide:check', width: 14, height: 14 }
  /** 当前那一项前面的勾 */
  const check = () => h(Icon, checkIcon)
  // 占位用同一枚图标隐身，宽度天然与勾一致
  const blank = () => h(Icon, { ...checkIcon, style: 'visibility:hidden' })
  return [
    {
      key: 'enter',
      label: t('chat.composer.send_key_enter'),
      icon: sendKey.value === 'enter'
        ? check
        : blank,
    },
    {
      key: 'ctrl-enter',
      label: t('chat.composer.send_key_ctrl_enter'),
      icon: sendKey.value === 'ctrl-enter'
        ? check
        : blank,
    },
  ]
})

/** 换发送键：Enter 直发或 Ctrl+Enter 发送，选择记在本机 */
function handleSendKeySelect(key: number | string) {
  sendKey.value = key === 'ctrl-enter'
    ? 'ctrl-enter'
    : 'enter'
  LocalStorage.set(CHAT_SEND_KEY_STORAGE_KEY, sendKey.value)
}

// 会话切换：恢复草稿与待发附件、清 @ 名单与回复/编辑态残留
watch(() => props.conversationId, (id, oldId) => {
  if (oldId) {
    pendingStash.set(oldId, pendingAttachments.value)
  }
  pendingAttachments.value = pendingStash.get(id) ?? []
  draft.value = chatStore.getDraft(id)
  mentionDrafts.clear()
  // 成员名单按会话取：不清会把上一个群的人列给这个群
  mentionMembers.value = []
  showMentionPicker.value = false
}, { immediate: true })

// 成员列表打开（打 @ 或点 @ 钮）时才取名单；收起时忘掉这次的 @ 位置
watch(showMentionPicker, (open) => {
  if (open) {
    void loadMentionMembers()
  }
  else {
    mentionAtIndex = null
  }
})

// 组件销毁：释放所有会话待发图片的本地预览 URL
onBeforeUnmount(() => {
  exitVoiceMode()
  pendingStash.set(props.conversationId, pendingAttachments.value)
  for (const list of pendingStash.values()) {
    for (const attachment of list) {
      if (attachment.previewUrl) {
        URL.revokeObjectURL(attachment.previewUrl)
      }
    }
  }
})

// 进入/退出编辑态：正文替换为被编辑消息，退出恢复草稿
watch(isEditing, (editing) => {
  if (editing) {
    draft.value = chatStore.editTarget?.content ?? ''
    void nextTick(() => textInputRef.value?.focus())
  }
  else {
    draft.value = chatStore.getDraft(props.conversationId)
  }
})

// 头像菜单「@TA」→ 在光标处插入提及
watch(() => chatStore.mentionRequest, (request) => {
  if (!request || request.conversationId !== props.conversationId || isEditing.value) {
    return
  }
  const name = request.userName || request.userId
  const textarea = textInputRef.value?.el
  const pos = textarea?.selectionStart ?? draft.value.length
  draft.value = `${draft.value.slice(0, pos)}@${name} ${draft.value.slice(pos)}`
  mentionDrafts.set(name, request.userId)
  chatStore.setDraft(props.conversationId, draft.value)
  void nextTick(() => {
    textarea?.focus()
    const caret = pos + name.length + 2
    textarea?.setSelectionRange(caret, caret)
  })
})

/** 回复引用的预览「谁: 内容」，供消息乐观上屏时先显示；没在回复为 null */
function buildReplyPreview(): null | string {
  const target = replyTarget.value
  if (!target) {
    return null
  }
  return `${target.senderUserName ?? ''}: ${messageBodyLabel(target)}`.slice(0, 300)
}

/** 群聊里只有群主与管理员能提及所有人（部门群没有群主与管理员，用不了） */
const canMentionAll = computed(() => {
  const conversation = chatStore.conversations.find(item => item.conversationId === props.conversationId)
  return conversation?.conversationType === 'Group'
    && (conversation.memberRole === 'Owner' || conversation.memberRole === 'Admin')
})

/**
 * 插入「@所有人 」，打 @ 唤起时替换从 @ 到光标的一段；焦点的交接同 insertMention
 */
function insertMentionAll() {
  const textarea = textInputRef.value?.el
  const caret = textarea?.selectionStart ?? draft.value.length
  // 打 @ 唤起的从那个 @ 开始替换，点工具条唤起的插在光标处
  const start = mentionAtIndex !== null && mentionAtIndex < caret && draft.value[mentionAtIndex] === '@'
    ? mentionAtIndex
    : caret
  const token = `@${t('chat.composer.mention_all')}`
  textarea?.focus()
  draft.value = `${draft.value.slice(0, start)}${token} ${draft.value.slice(caret)}`
  // 记下记号：发送时它还在正文里才算提及所有人
  mentionAllToken = token
  chatStore.setDraft(props.conversationId, draft.value)
  // 等正文渲染出来，再把光标放到插入内容之后
  void nextTick(() => {
    const next = start + token.length + 1
    textarea?.setSelectionRange(next, next)
  })
}

/** 指针移到哪一行，焦点就跟到哪一行：当前行只有一个，键盘与指针说的是同一个 */
function focusMentionRow(event: MouseEvent) {
  (event.currentTarget as HTMLElement | null)?.focus()
}

/** 收集仍存在于正文中的 @ 名单 */
function collectMentionIds(content: string): string[] {
  const ids: string[] = []
  for (const [name, userId] of mentionDrafts) {
    // 名字已被删掉的不算；同一个人只收一次
    if (content.includes(`@${name}`) && !ids.includes(userId)) {
      ids.push(userId)
    }
  }
  // 超出单条提及上限的不带
  return ids.slice(0, CHAT_MAX_MENTION_COUNT)
}

/** 正文变了：存草稿、上报正在输入、看要不要唤起成员选择 */
function handleInput() {
  // 编辑态里改的是已发出的消息，不写进草稿
  if (!isEditing.value) {
    chatStore.setDraft(props.conversationId, draft.value)
  }
  chatStore.sendTyping(props.conversationId)
  detectMentionTrigger()
}

/** 在光标处插入换行（Enter 直发模式下 Ctrl+Enter 换行，textarea 默认不插入需手动） */
function insertNewlineAtCursor() {
  const textarea = textInputRef.value?.el
  const start = textarea?.selectionStart ?? draft.value.length
  const end = textarea?.selectionEnd ?? draft.value.length
  // 有选中内容时用换行替换它
  draft.value = `${draft.value.slice(0, start)}\n${draft.value.slice(end)}`
  if (!isEditing.value) {
    chatStore.setDraft(props.conversationId, draft.value)
  }
  // 等正文渲染出来，再把光标放到换行之后
  void nextTick(() => {
    textarea?.focus()
    textarea?.setSelectionRange(start + 1, start + 1)
  })
}

/** 键盘分发：回车发送还是换行随偏好切换 */
function handleKeydown(event: KeyboardEvent) {
  if (event.key === 'Enter') {
    // 中文输入法组合态的回车是选词，不发送
    if (event.isComposing) {
      return
    }
    if (sendKey.value === 'ctrl-enter') {
      // Ctrl+Enter 发送模式：普通回车默认换行
      if (event.ctrlKey || event.metaKey) {
        event.preventDefault()
        void handleSendText()
      }
      return
    }
    // Enter 直发模式
    if (event.shiftKey || event.altKey) {
      return
    }
    if (event.ctrlKey || event.metaKey) {
      event.preventDefault()
      insertNewlineAtCursor()
      return
    }
    event.preventDefault()
    void handleSendText()
    return
  }
  if (event.key === 'Escape') {
    if (isEditing.value) {
      cancelEdit()
    }
    else {
      showMentionPicker.value = false
    }
  }
}

/** 群聊中输入 @ 唤起成员选择 */
function detectMentionTrigger() {
  // 只有群聊与部门群能 @ 人；编辑已发出的消息时不唤起
  if (!isGroupLike.value || isEditing.value) {
    return
  }
  const textarea = textInputRef.value?.el
  const pos = textarea?.selectionStart ?? draft.value.length
  // 光标前刚打出 @：记下它的位置，选中成员时从这里替换
  if (pos > 0 && draft.value[pos - 1] === '@') {
    mentionAtIndex = pos - 1
    showMentionPicker.value = true
  }
}

/** 取当前会话的成员名单（不含本人），同一会话只取一次 */
async function loadMentionMembers() {
  // 已有名单或正在取：不重复请求
  if (mentionMembers.value.length || mentionLoading.value) {
    return
  }
  const conversationId = props.conversationId
  mentionLoading.value = true
  try {
    const members = await getChatApi().members(conversationId)
    // 请求在途时切了会话：这份名单属于上一个会话，不能留给当前这个
    if (conversationId !== props.conversationId) {
      return
    }
    const me = userStore.userInfo?.basicId
    mentionMembers.value = members.filter(member => member.userId !== me)
  }
  catch {
    // 取不到就留空名单，下次打开再取
    mentionMembers.value = []
  }
  finally {
    mentionLoading.value = false
    void nextTick(focusFirstMentionRow)
  }
}

/**
 * 名单读回来时列表已经开着：浮层打开那一刻里面还没有能聚焦的行，焦点落在了浮层自己身上
 * 这时把它交给第一行，与名单已经在手时打开是同一个样子（当前行是第一行，回车即选中）
 */
function focusFirstMentionRow() {
  const list = mentionListRef.value
  const active = document.activeElement
  // 焦点在包着列表的浮层上才接手：在正文框里、在某一行上、已经不在这儿了的都不动
  if (!list || !showMentionPicker.value || !active || active === document.body || !active.contains(list)) {
    return
  }
  list.querySelector<HTMLElement>('.chat-mention-item')?.focus()
}

/**
 * 插入「@名字 」，打 @ 唤起时替换从 @ 到光标的一段
 * 先把焦点交给正文框再改正文：浮层见焦点已交出，就不还给 @ 钮
 * 先收浮层的话焦点会回到触发器，正文框就接不着往下打字
 */
function insertMention(member: ChatMemberItem) {
  const textarea = textInputRef.value?.el
  const caret = textarea?.selectionStart ?? draft.value.length
  // 打 @ 唤起的从那个 @ 开始替换，点工具条唤起的插在光标处
  const start = mentionAtIndex !== null && mentionAtIndex < caret && draft.value[mentionAtIndex] === '@'
    ? mentionAtIndex
    : caret
  const name = member.userName || member.userId
  textarea?.focus()
  draft.value = `${draft.value.slice(0, start)}@${name} ${draft.value.slice(caret)}`
  // 记下名字对应的用户，发送时据此得出提及名单
  mentionDrafts.set(name, member.userId)
  chatStore.setDraft(props.conversationId, draft.value)
  void nextTick(() => {
    const next = start + name.length + 2
    textarea?.setSelectionRange(next, next)
  })
}

/** 在光标处插入表情（超长丢弃；插入后回焦并把光标落在表情后，面板保持打开支持连选） */
function insertEmoji(emoji: string) {
  if (draft.value.length + emoji.length > CHAT_MAX_CONTENT_LENGTH) {
    return
  }
  const textarea = textInputRef.value?.el
  // 有选中内容时用表情替换它
  const start = textarea?.selectionStart ?? draft.value.length
  const end = textarea?.selectionEnd ?? draft.value.length
  draft.value = draft.value.slice(0, start) + emoji + draft.value.slice(end)
  if (!isEditing.value) {
    chatStore.setDraft(props.conversationId, draft.value)
  }
  void nextTick(() => {
    textarea?.focus()
    const caret = start + emoji.length
    textarea?.setSelectionRange(caret, caret)
  })
}

/** 发送：编辑态保存改动；否则先传附件、图片与文件各发一条，最后发正文 */
async function handleSendText() {
  const content = trimmedDraft.value
  const attachments = pendingAttachments.value
  // 没有可发的内容，或上一次还没发完
  if ((!content && !attachments.length) || sending.value) {
    return
  }
  if (content.length > CHAT_MAX_CONTENT_LENGTH) {
    toast.warning(t('chat.composer.too_long', { max: CHAT_MAX_CONTENT_LENGTH }))
    return
  }

  // 编辑态只处理正文；无正文（仅附件）不进入编辑分支
  if (isEditing.value && chatStore.editTarget) {
    if (!content) {
      return
    }
    sending.value = true
    try {
      await chatStore.editMessage(props.conversationId, chatStore.editTarget.messageId, content)
      // 改好了：正文框换回编辑之前的草稿
      draft.value = chatStore.getDraft(props.conversationId)
    }
    catch (error) {
      toast.danger(chatErrorText(error) || t('common.messages.operation_failed'))
    }
    finally {
      sending.value = false
    }
    return
  }

  sending.value = true
  try {
    // 阶段一：上传全部待发附件并按类型分组（失败保留待发列表可重试）；成功后清空输入区
    if (attachments.length) {
      let images: ChatMessageAttachment[] = []
      let files: ChatMessageAttachment[] = []
      try {
        ({ images, files } = await uploadPending(attachments))
      }
      catch (error) {
        toast.danger(chatErrorText(error) || t('chat.composer.upload_failed'))
        return
      }
      clearPendingAttachments()
      // 阶段二：图片合一条、文件合一条发送（发送失败以可重发气泡留在消息流）
      if (images.length) {
        await chatStore.sendMessage({
          conversationId: props.conversationId,
          messageType: 'Image',
          content: null,
          attachments: images,
        }).catch(() => {})
      }
      if (files.length) {
        await chatStore.sendMessage({
          conversationId: props.conversationId,
          messageType: 'File',
          content: null,
          attachments: files,
        }).catch(() => {})
      }
    }

    if (!content) {
      return
    }
    // 阶段三：先取出回复与提及，再清空输入区，最后发正文
    const replyPreview = buildReplyPreview()
    const replyToMessageId = replyTarget.value?.messageId ?? null
    const mentionedUserIds = collectMentionIds(content)
    const mentionAll = canMentionAll.value && mentionAllToken !== null && content.includes(mentionAllToken)
    draft.value = ''
    chatStore.setDraft(props.conversationId, '')
    chatStore.replyTarget = null
    mentionDrafts.clear()
    mentionAllToken = null
    await chatStore.sendMessage({
      conversationId: props.conversationId,
      messageType: 'Text',
      content,
      replyToMessageId,
      mentionedUserIds: mentionedUserIds.length ? mentionedUserIds : null,
      mentionAll,
    }, { replyPreview }).catch(() => {})
  }
  finally {
    sending.value = false
  }
}

/** 退出编辑态；正文框随 isEditing 的监听恢复成草稿 */
function cancelEdit() {
  chatStore.editTarget = null
}

/** 取消回复，收起引用条 */
function cancelReply() {
  chatStore.replyTarget = null
}

// ── 语音消息：进入独立的「按住说话」面板，按住空格/按钮录音，松开即发 ────
const voice = useVoiceRecorder()
const voiceMode = ref(false)
/** 正按着说话（按钮或空格）：录满 60 秒会自己停，是不是还按着不能看录音状态 */
let talking = false

const voiceElapsedText = computed(() => {
  const seconds = voice.elapsed.value
  return `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`
})

/** 进入语音面板，开始在窗口上听空格与 Esc */
function enterVoiceMode(): void {
  voiceMode.value = true
  // 面板接管键盘，输入框留着焦点会让空格打进草稿
  textInputRef.value?.blur()
  window.addEventListener('keydown', handleVoiceKeydown)
  window.addEventListener('keyup', handleVoiceKeyup)
}

/** 退出语音面板：丢弃没录完的、停止听键盘；组件卸载时也走这里 */
function exitVoiceMode(): void {
  talking = false
  voice.cancel()
  voiceMode.value = false
  window.removeEventListener('keydown', handleVoiceKeydown)
  window.removeEventListener('keyup', handleVoiceKeyup)
}

/** 开始说话：麦克风被拒绝时退出面板，免得停在一个按了没反应的界面 */
async function startTalking(): Promise<void> {
  if (voice.recording.value || voice.starting.value || sending.value) {
    return
  }
  talking = true
  try {
    await voice.start()
  }
  catch {
    // getUserMedia 被拒绝或无可用设备；也可能是非安全上下文（HTTPS 之外）
    toast.danger(t('chat.composer.voice_denied'))
    exitVoiceMode()
  }
}

/** 松开发送：太短当误触，留在面板可重来；录满自动停了的，松手时照样把那段发出去 */
async function stopTalking(): Promise<void> {
  // 没按着的松手与滑出不算；按一次只处理一次
  if (!talking) {
    return
  }
  talking = false
  // 还在等麦克风授权就松了手（多半是去点浏览器的弹窗）：这次不录，也不当成说得太短
  if (voice.starting.value) {
    voice.cancel()
    return
  }
  const result = await voice.stop()
  if (!result) {
    toast.warning(t('chat.composer.voice_too_short'))
    return
  }
  sending.value = true
  try {
    const uploaded = await getChatApi().uploadAttachment(result.file)
    await chatStore.sendMessage({
      conversationId: props.conversationId,
      messageType: 'Voice',
      content: null,
      attachments: [
        {
          fileId: uploaded.fileId,
          fileName: uploaded.fileName,
          fileSize: uploaded.fileSize,
          durationSeconds: result.durationSeconds,
        },
      ],
    })
    // 发完留在面板：连着说几条是常态，退出交给 Esc 或「退出」
  }
  catch (error) {
    toast.danger(chatErrorText(error) || t('chat.composer.voice_failed'))
  }
  finally {
    sending.value = false
  }
}

/** 语音面板的按键：Esc 退出，按住空格开始录音 */
function handleVoiceKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape') {
    exitVoiceMode()
    return
  }
  // 按住不放会连着触发，只认第一次
  if (event.code !== 'Space' || event.repeat) {
    return
  }
  // 阻止空格滚动页面；面板期间输入框已失焦，不会打进草稿
  event.preventDefault()
  void startTalking()
}

/** 松开空格：停止录音并发送 */
function handleVoiceKeyup(event: KeyboardEvent): void {
  if (event.code !== 'Space') {
    return
  }
  event.preventDefault()
  void stopTalking()
}

/** 上传全部待发附件并按类型分组（整批统一进度）；任一失败即上抛，调用方保留待发列表 */
async function uploadPending(attachments: PendingAttachment[]) {
  const images: ChatMessageAttachment[] = []
  const files: ChatMessageAttachment[] = []
  uploadingPercent.value = 0
  try {
    for (const [index, attachment] of attachments.entries()) {
      // 逐个上传；进度按「已传完的个数 + 当前这个的百分比」折算成整批的
      const uploaded = await getChatApi().uploadAttachment(attachment.file, (percent) => {
        uploadingPercent.value = Math.round(((index + percent / 100) / attachments.length) * 100)
      })
      const entry: ChatMessageAttachment = {
        fileId: uploaded.fileId,
        fileName: uploaded.fileName,
        fileSize: uploaded.fileSize,
      }
      // 图片与文件分开收：发送时各合成一条消息
      ;(attachment.messageType === 'Image'
        ? images
        : files).push(entry)
    }
    return { images, files }
  }
  finally {
    uploadingPercent.value = null
  }
}

/** 清空待发列表并释放本地预览 URL */
function clearPendingAttachments() {
  for (const attachment of pendingAttachments.value) {
    if (attachment.previewUrl) {
      URL.revokeObjectURL(attachment.previewUrl)
    }
  }
  pendingAttachments.value = []
}

/** 暂存到待发列表，发送时才上传 */
function addAttachments(files: File[], forcedType?: ChatMessageType) {
  for (const file of files) {
    // 没指定类型的（粘贴、拖放）按内容类型分图片与文件
    const messageType = forcedType ?? (file.type.startsWith('image/')
      ? 'Image'
      : 'File')
    pendingAttachments.value.push({
      id: ++attachmentSeq,
      file,
      messageType,
      previewUrl: messageType === 'Image'
        ? URL.createObjectURL(file)
        : null,
    })
  }
}

/** 移除一个待发附件，图片的本地预览一并释放 */
function removeAttachment(id: number) {
  const target = pendingAttachments.value.find(attachment => attachment.id === id)
  if (target?.previewUrl) {
    URL.revokeObjectURL(target.previewUrl)
  }
  pendingAttachments.value = pendingAttachments.value.filter(attachment => attachment.id !== id)
}

/** 从选文件的框里选了一个：暂存待发 */
function handlePickedFile(event: Event, messageType: ChatMessageType) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  // 先清空输入框：下次选同一个文件才会再触发 change
  input.value = ''
  if (!file) {
    return
  }
  addAttachments([file], messageType)
}

/** 剪贴板带文件（截图、复制的文件）时暂存待发，纯文本走默认粘贴 */
function handlePaste(event: ClipboardEvent) {
  // 编辑态只能改正文，不收附件
  if (isEditing.value) {
    return
  }
  const files = [
    ...(event.clipboardData?.files ?? []),
  ]
  if (!files.length) {
    return
  }
  event.preventDefault()
  addAttachments(files)
}

/** 这会儿收不收文件：能发言、没在改消息、没在语音输入 */
const acceptsFiles = computed(() => canSend.value && !isSilenced.value && !isEditing.value && !voiceMode.value)

/** 外面交进来的文件（拖到消息流上的）：与粘贴一样暂存待发 */
function addFiles(files: File[]) {
  if (acceptsFiles.value && files.length) {
    addAttachments(files)
  }
}

defineExpose({ acceptsFiles, addFiles })
</script>

<template>
  <div class="border-t border-border">
    <div v-if="!canSend" class="py-3 text-center text-xs text-muted-foreground">
      {{ t('chat.composer.no_permission') }}
    </div>
    <div v-else-if="isSilenced" class="py-3 text-center text-xs text-muted-foreground">
      <Icon icon="lucide:mic-off" width="12" height="12" class="mr-1 inline-block align-[-1px]" />
      {{ t('chat.composer.silenced') }}
    </div>
    <!-- 语音输入面板：接管整个输入区，按住空格或按钮说话，松开或按着滑出即发 -->
    <div v-else-if="voiceMode" class="chat-voice-panel">
      <button
        type="button"
        class="chat-voice-orb"
        :class="{ 'is-recording': voice.recording.value }"
        :aria-label="t('chat.composer.voice')"
        :disabled="sending"
        @pointerdown.prevent="startTalking"
        @pointerup.prevent="stopTalking"
        @pointerleave="stopTalking"
      >
        <Icon icon="lucide:mic" width="26" height="26" />
      </button>
      <div class="chat-voice-panel__hint">
        <template v-if="sending">
          {{ t('chat.composer.voice_sending') }}
        </template>
        <template v-else-if="voice.recording.value">
          {{ t('chat.composer.voice_release') }} · {{ voiceElapsedText }}
        </template>
        <template v-else>
          {{ t('chat.composer.voice_hold_tip') }}
          <XhButton variant="link" size="sm" class="xh-link-button" @click="exitVoiceMode">
            {{ t('chat.composer.voice_exit') }}
          </XhButton>
        </template>
      </div>
    </div>

    <template v-else>
      <!-- 编辑态横条 -->
      <div v-if="isEditing" class="mx-2.5 mt-2 flex items-center gap-2 rounded bg-primary/8 px-2 py-1">
        <Icon icon="lucide:pencil" width="12" height="12" class="shrink-0 text-primary" />
        <span class="min-w-0 flex-1 truncate text-xs text-muted-foreground">{{ t('chat.composer.editing') }}</span>
        <XhButton variant="ghost" size="sm" icon-only class="chat-composer-inline-btn" :aria-label="t('common.actions.cancel')" @click="cancelEdit">
          <Icon icon="lucide:x" />
        </XhButton>
      </div>

      <!-- 回复引用条 -->
      <div v-else-if="replyTarget" class="mx-2.5 mt-2 flex items-center gap-2 rounded bg-muted/50 px-2 py-1">
        <Icon icon="lucide:reply" width="12" height="12" class="shrink-0 text-primary" />
        <span class="min-w-0 flex-1 truncate text-xs text-muted-foreground">
          {{ t('chat.composer.reply_to', { name: replyTarget.senderUserName ?? '' }) }}：{{ messageBodyLabel(replyTarget) }}
        </span>
        <XhButton variant="ghost" size="sm" icon-only class="chat-composer-inline-btn" :aria-label="t('common.actions.cancel')" @click="cancelReply">
          <Icon icon="lucide:x" />
        </XhButton>
      </div>

      <!-- 附件上传进度 -->
      <div v-if="uploadingPercent != null" class="mx-2.5 mt-2 flex items-center gap-2">
        <XhProgress
          :value="uploadingPercent"
          variant="line"
          size="sm"
          class="flex-1"
          :aria-labelledby="uploadingLabelId"
        />
        <span :id="uploadingLabelId" class="shrink-0 text-caption text-muted-foreground">
          {{ t('chat.composer.uploading', { percent: uploadingPercent }) }}
        </span>
      </div>

      <!-- 工具条（QQ 式：表情/图片/文件在输入区上方一排） -->
      <div class="flex items-center gap-0.5 px-2 pt-1.5">
        <XhPopoverRoot v-model:open="showEmojiPicker" placement="top-start">
          <!-- as-child：触发器合到纯图标钮上，与同排的图标钮同款 -->
          <XhPopoverTrigger as-child>
            <XhButton variant="ghost" size="sm" icon-only class="x-icon-btn" :aria-label="t('chat.composer.emoji')">
              <Icon icon="lucide:smile" />
            </XhButton>
          </XhPopoverTrigger>
          <XhPopoverPositioner>
            <!-- 表情面板自带完整卡片相，浮层这层只当容器：去掉内边距、放开高度上限 -->
            <XhPopoverContent class="chat-emoji-popover" :aria-label="t('chat.composer.emoji')">
              <ChatEmojiPicker @select="insertEmoji" />
            </XhPopoverContent>
          </XhPopoverPositioner>
        </XhPopoverRoot>
        <!-- 群聊 @ 成员：列表挂在这颗钮上。点钮打开，正文里打 @ 也由内容驱动打开；
             浮层触发器按组件库契约是一颗按钮，不能拿输入框的外层当锚点 -->
        <XhPopoverRoot v-if="isGroupLike" v-model:open="showMentionPicker" placement="top-start">
          <XhPopoverTrigger as-child>
            <XhButton variant="ghost" size="sm" icon-only class="x-icon-btn" :aria-label="t('chat.composer.mention')" :disabled="isEditing">
              <Icon icon="lucide:at-sign" />
            </XhButton>
          </XhPopoverTrigger>
          <XhPopoverPositioner>
            <XhPopoverContent :aria-label="t('chat.composer.mention')">
              <div ref="mentionListRef" class="flex max-h-52 w-52 flex-col overflow-y-auto">
                <div v-if="mentionLoading" class="flex justify-center py-3">
                  <XhSpinner size="sm" />
                </div>
                <div v-else-if="!mentionMembers.length && !canMentionAll" class="py-3 text-center text-xs text-muted-foreground">
                  {{ t('chat.composer.mention_empty') }}
                </div>
                <button v-if="canMentionAll && !mentionLoading" type="button" class="chat-mention-item" @mouseenter="focusMentionRow" @click="insertMentionAll">
                  <span class="chat-mention-item__all">
                    <Icon icon="lucide:users" width="14" height="14" />
                  </span>
                  <span class="min-w-0 flex-1 truncate text-left text-secondary">{{ t('chat.composer.mention_all') }}</span>
                </button>
                <button
                  v-for="member in mentionMembers"
                  :key="member.userId"
                  type="button"
                  class="chat-mention-item"
                  @mouseenter="focusMentionRow"
                  @click="insertMention(member)"
                >
                  <XUserAvatar :name="member.userName" :size="24" />
                  <span class="min-w-0 flex-1 truncate text-left text-secondary">{{ member.userName }}</span>
                </button>
              </div>
            </XhPopoverContent>
          </XhPopoverPositioner>
        </XhPopoverRoot>
        <XIconButton icon="lucide:image" :label="t('chat.composer.image')" :disabled="uploadingPercent != null || isEditing" @click="imageInputRef?.click()" />
        <XIconButton icon="lucide:paperclip" :label="t('chat.composer.file')" :disabled="uploadingPercent != null || isEditing" @click="fileInputRef?.click()" />
        <XIconButton
          v-if="voice.supported.value"
          icon="lucide:mic"
          :label="t('chat.composer.voice')"
          :disabled="uploadingPercent != null || isEditing || sending"
          @click="enterVoiceMode"
        />
        <input
          ref="imageInputRef"
          type="file"
          accept="image/*"
          class="hidden"
          @change="handlePickedFile($event, 'Image')"
        >
        <input
          ref="fileInputRef"
          type="file"
          class="hidden"
          @change="handlePickedFile($event, 'File')"
        >
      </div>

      <!-- 待发附件（粘贴/选择暂存，发送时才上传）；编辑态下隐藏 -->
      <div v-if="pendingAttachments.length && !isEditing" class="mx-2.5 mt-1.5 flex flex-wrap gap-2">
        <div v-for="attachment in pendingAttachments" :key="attachment.id" class="chat-attach-item">
          <img
            v-if="attachment.previewUrl"
            :src="attachment.previewUrl"
            :alt="attachment.file.name"
            class="chat-attach-thumb"
          >
          <template v-else>
            <Icon icon="lucide:file" width="14" height="14" class="shrink-0 text-muted-foreground" />
            <span class="max-w-40 truncate text-xs">{{ attachment.file.name }}</span>
          </template>
          <XhButton variant="solid" tone="neutral" size="sm" icon-only class="chat-attach-remove" :aria-label="t('chat.thread.remove')" @click="removeAttachment(attachment.id)">
            <Icon icon="lucide:x" />
          </XhButton>
        </div>
      </div>

      <!-- 正文框：组件库的多行文本字段，描边与聚焦环照常；群聊打 @ 唤起工具条上的成员列表 -->
      <div class="px-2.5 pt-1">
        <XInput
          ref="textInputRef"
          v-model:value="draft"
          type="textarea"
          :autosize="{ minRows: 5, maxRows: 10 }"
          :max-length="CHAT_MAX_CONTENT_LENGTH"
          :placeholder="placeholder"
          @input="handleInput"
          @keydown="handleKeydown"
          @paste="handlePaste"
        />
      </div>

      <!-- 底部：发送按钮 + 发送模式下拉（QQ 式分体按钮） -->
      <div class="flex items-center justify-end px-2.5 pt-2 pb-2.5">
        <div class="chat-send-group">
          <XhButton
            variant="subtle"
            tone="brand"
            size="sm"
            :disabled="(!trimmedDraft && !pendingAttachments.length) || sending"
            :loading="sending"
            class="chat-send-main"
            @click="handleSendText"
          >
            <XhButtonIndicator />
            <XhButtonLabel>{{ isEditing ? t('chat.composer.save_edit') : t('chat.composer.send') }}</XhButtonLabel>
          </XhButton>
          <!-- 发送方式菜单钮只有箭头：名字取当前的发送方式，读屏念出的是它控制的那件事 -->
          <XDropdown :options="sendKeyOptions" placement="top-end" @select="handleSendKeySelect">
            <XhButton
              variant="subtle"
              tone="brand"
              size="sm"
              icon-only
              class="chat-send-arrow"
              :aria-label="sendKey === 'enter' ? t('chat.composer.send_key_enter') : t('chat.composer.send_key_ctrl_enter')"
            >
              <Icon icon="lucide:chevron-up" width="14" height="14" />
            </XhButton>
          </XDropdown>
        </div>
      </div>
    </template>
  </div>
</template>

<style scoped>
/* 表情浮层：卡片相（面/描边/投影/圆角）一律交给浮层皮肤，面板自己不再画一层，
   否则既是两层卡片，硬编码的 10px 圆角与自制阴影也和站内其他浮层不是一套
   这里只做两件事：
   ① 内边距归零，让面板贴着浮层的边；
   ② 抬高度上限——皮肤缺省是 --xh-overlay-max-h（16rem=256px），而表情面板固定 320px，
      缺省值会把底部裁掉半行。写 px 不写 rem：面板是第三方定的像素高，
      而根字号是用户可调偏好，用 rem 卡在 12px 档下又会被裁
      仍写具体值而不是 none，是为了留住皮肤那条 min(上限, 可用高)，继续按视口可用高度收口 */
.chat-emoji-popover {
  --xh-popover-max-h: 336px;
  --xh-popover-px: 0px;
  --xh-popover-py: 0px;

  /* 宽度上限撤掉：皮肤缺省是 --xh-overlay-max-w（20rem=320px），比表情面板窄，
     面板被压窄后最右一列表情与搜索框都会溢出、再被下面那条 overflow 裁掉
     皮肤给的是 inline-size:max-content，撤掉上限即按面板实宽站好；
     视口方向的收口由面板自己的 max-width: calc(100vw - 24px) 兜着 */
  --xh-popover-max-w: none;

  /* 面板内部是自定义元素、自带方角背景，浮层不裁就会从圆角处顶出来 */
  overflow: hidden;
}

/* ── 语音输入面板 ───────────────────────────────────────────────── */
.chat-voice-panel {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: var(--xh-space-4);
  padding: var(--xh-space-7) var(--xh-space-4) var(--xh-space-6);
}

/* 大圆按钮：常态实心带光晕，录音时放大并持续呼吸 */
.chat-voice-orb {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 72px;
  height: 72px;
  border: none;
  border-radius: 50%;
  background: radial-gradient(
    circle at 50% 35%,
    color-mix(in srgb, var(--xh-fg-brand) 92%, transparent),
    var(--xh-bg-brand)
  );
  color: var(--xh-fg-on-brand);
  cursor: pointer;
  box-shadow:
    0 0 0 10px color-mix(in srgb, var(--xh-fg-brand) 10%, transparent),
    0 8px 24px color-mix(in srgb, var(--xh-fg-brand) 35%, transparent);
  transition:
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    box-shadow var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
  /* 按住说话期间不要触发文本选中与长按菜单 */
  user-select: none;
  touch-action: none;
}

.chat-voice-orb:hover:not(:disabled) {
  transform: scale(1.04);
}

.chat-voice-orb:disabled {
  opacity: 0.6;
  cursor: default;
}

.chat-voice-orb.is-recording {
  transform: scale(1.08);
  animation: chat-voice-pulse 1.4s var(--xh-motion-ease-sweep) infinite;
}

@keyframes chat-voice-pulse {
  0%,
  100% {
    box-shadow:
      0 0 0 10px color-mix(in srgb, var(--xh-fg-brand) 12%, transparent),
      0 8px 24px color-mix(in srgb, var(--xh-fg-brand) 35%, transparent);
  }

  50% {
    box-shadow:
      0 0 0 20px color-mix(in srgb, var(--xh-fg-brand) 6%, transparent),
      0 8px 28px color-mix(in srgb, var(--xh-fg-brand) 45%, transparent);
  }
}

/* 尊重系统的「减少动态效果」：停掉脉冲，录音态仍由放大的球体与光环表示 */
@media (prefers-reduced-motion: reduce) {
  .chat-voice-orb.is-recording {
    animation: none;
  }
}

.chat-voice-panel__hint {
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-muted);
  font-variant-numeric: tabular-nums;
}

.chat-mention-item {
  display: flex;
  gap: var(--xh-space-2);
  align-items: center;
  padding: var(--xh-space-1) var(--xh-space-2);
  border: none;
  border-radius: var(--xh-shape-inset);
  background: transparent;
  cursor: pointer;
  transition: background var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

/* 「所有人」那一行的图标：与成员头像同样大小的圆 */
.chat-mention-item__all {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  inline-size: var(--xh-space-6);
  block-size: var(--xh-space-6);
  border-radius: var(--xh-shape-circle);
  background: var(--xh-bg-brand-subtle);
  color: var(--xh-fg-brand);
}

.chat-mention-item:hover,
.chat-mention-item:focus-visible {
  background: var(--xh-bg-subtle-hover);
}

/* 列表一打开焦点就落在第一行：当前行只铺底，铺的底就是它的焦点指示，不画环也不留浏览器自带的黑框 */
.chat-mention-item:focus-visible {
  outline: none;
}

/* 待发附件条目：图片显示缩略图，文件显示图标+名称，右上角浮动移除按钮 */
.chat-attach-item {
  position: relative;
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  padding: var(--xh-space-1) var(--xh-space-1_5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
  background: color-mix(in srgb, var(--xh-bg-subtle) 40%, transparent);
}

.chat-attach-thumb {
  display: block;
  width: 48px;
  height: 48px;
  object-fit: cover;
  border-radius: var(--xh-shape-inset);
}

/* 发送分体按钮：主按钮 + 模式箭头拼接（QQ 式） */
.chat-send-group {
  display: inline-flex;
  align-items: stretch;
}

.chat-send-group .chat-send-main {
  min-width: 64px;
  border-top-right-radius: 0;
  border-bottom-right-radius: 0;
}

.chat-send-group .chat-send-arrow {
  padding: 0 var(--xh-space-1_5);
  border-top-left-radius: 0;
  border-bottom-left-radius: 0;
  border-left: 1px solid color-mix(in srgb, var(--xh-fg-on-brand) 30%, transparent);
}

/* 编辑、回复横条上的关闭钮：组件库的纯图标钮压小一档，盒取 lg 字形档、字形取 xs 档，经按钮的公开槽给 */
.chat-composer-inline-btn {
  --xh-button-h: var(--xh-glyph-size-lg);
  --xh-button-icon-size: var(--xh-glyph-size-xs);

  flex-shrink: 0;
}

/* 附件角上的移除钮：组件库的实心纯图标钮，压成 sm 字形档的小圆，贴在附件右上角 */
.chat-attach-remove {
  --xh-button-h: var(--xh-glyph-size-sm);
  --xh-button-icon-size: var(--xh-glyph-size-xs);
  --xh-button-radius: var(--xh-shape-circle);

  position: absolute;
  top: -6px;
  inset-inline-end: -6px;
}
</style>
