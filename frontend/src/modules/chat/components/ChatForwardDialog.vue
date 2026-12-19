<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ChatLocalMessage } from '../store'
import { XhDialogBody, XhDialogCloseTrigger, XhDialogContent, XhDialogHeader, XhDialogRoot, XhDialogTitle, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle } from '@xihan-ui/vue'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import XInput from '~/components/common/XInput.vue'
import { playNotificationSound, toast } from '~/composables'
import { Icon } from '~/iconify'
import { getChatApi } from '../api-contract'
import { useChatStore } from '../store'
import { chatErrorText } from './chat-helpers'
import ChatConversationAvatar from './ChatConversationAvatar.vue'

/**
 * 转发对话框：选一个会话，把同一会话里的一条或多条消息转过去
 *
 * 由服务端复制到目标会话，可逐条转或合并成一条聊天记录；原会话不在候选里
 */
defineOptions({ name: 'ChatForwardDialog' })

const props = withDefaults(defineProps<{
  /** 待转发的消息：同一个会话里的一条或多条（服务端复制到目标会话，不带「转发自」） */
  messages: ChatLocalMessage[]
  /** 合并成一条聊天记录转发；否则按原来的先后逐条转发 */
  merge?: boolean
}>(), {
  merge: false,
})

const emit = defineEmits<{
  /** 转发出去了 */
  forwarded: []
}>()

const show = defineModel<boolean>('show', { default: false })

const { t } = useI18n()
const chatStore = useChatStore()

const keyword = ref('')
/** 正在转发到哪个会话；没在转发为 null */
const sendingTo = ref<null | string>(null)

const candidates = computed(() => {
  const key = keyword.value.trim().toLowerCase()
  return chatStore.conversations.filter(c =>
    // 不能转发回原会话（无意义）；隐藏的会话与会话列表一样，按名字搜才列出
    c.conversationId !== props.messages[0]?.conversationId
    && (key
      ? c.displayName.toLowerCase().includes(key)
      : !c.isHidden))
})

// 每次打开从头选：清掉上次的关键字与转发中的标记
watch(show, (visible) => {
  if (visible) {
    keyword.value = ''
    sendingTo.value = null
  }
})

const title = computed(() => {
  if (props.merge) {
    return t('chat.forward.title_merged', { n: props.messages.length })
  }
  return props.messages.length > 1
    ? t('chat.forward.title_many', { n: props.messages.length })
    : t('chat.forward.title')
})

/** 转发到选中的会话：一次只转一个，成了收起对话框，失败留着可重选 */
async function handleForward(conversationId: string) {
  if (!props.messages.length || sendingTo.value) {
    return
  }
  sendingTo.value = conversationId
  try {
    // 转发是服务端操作（方案 H1）：附件须是发送人自己上传的，前端原样重发转不了别人的附件；
    // 转出的消息经推送回到各会话（含本人的其他端）
    await getChatApi().forwardMessages(props.messages.map(message => message.messageId), [conversationId], props.merge)
    // 转发即发送，发出去了响一声
    playNotificationSound('send')
    show.value = false
    toast.success(t('chat.forward.sent'))
    emit('forwarded')
  }
  catch (error) {
    toast.danger(chatErrorText(error) || t('common.messages.operation_failed'))
  }
  finally {
    sendingTo.value = null
  }
}
</script>

<template>
  <XhDialogRoot v-model:open="show">
    <XhDialogContent class="max-w-md">
      <XhDialogHeader>
        <XhDialogTitle>{{ title }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger />
      <XhDialogBody>
        <XInput
          v-model:value="keyword"
          size="sm"
          clearable
          :placeholder="t('chat.list.search_placeholder')"
        >
          <template #prefix>
            <Icon icon="lucide:search" width="14" height="14" class="text-muted-foreground" />
          </template>
        </XInput>

        <div v-if="!candidates.length" class="py-8">
          <XhEmptyStateRoot size="sm">
            <XhEmptyStateIndicator>
              <Icon :icon="keyword.trim() ? 'lucide:search-x' : 'lucide:inbox'" width="24" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ keyword.trim() ? t('common.no_result') : t('common.empty') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ t('chat.list.empty') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
        </div>
        <div v-else class="xh-scroll-area mt-2 max-h-91">
          <button
            v-for="conv in candidates"
            :key="conv.conversationId"
            type="button"
            class="chat-forward-item"
            :disabled="sendingTo !== null"
            @click="handleForward(conv.conversationId)"
          >
            <ChatConversationAvatar :conversation-id="conv.conversationId" :conversation-type="conv.conversationType" :avatar="conv.avatar" :name="conv.displayName" :size="32" />
            <span class="min-w-0 flex-1 truncate text-left text-secondary text-foreground">{{ conv.displayName }}</span>
            <Icon
              v-if="sendingTo === conv.conversationId"
              icon="lucide:loader-circle"
              width="14"
              height="14"
              class="animate-spin text-primary"
            />
          </button>
        </div>
      </XhDialogBody>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style scoped>
.chat-forward-item {
  display: flex;
  gap: var(--xh-space-2_5);
  align-items: center;
  width: 100%;
  padding: var(--xh-space-1_5) var(--xh-space-2);
  border: none;
  border-radius: var(--xh-shape-control);
  background: transparent;
  cursor: pointer;
  transition: background var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.chat-forward-item:hover:not(:disabled) {
  background: var(--xh-bg-subtle-hover);
}

.chat-forward-item:disabled {
  cursor: not-allowed;
  opacity: 0.7;
}
</style>
