<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhBadge } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import XTooltip from '~/components/common/XTooltip.vue'
import { Icon } from '~/iconify'
import AppIconButton from '~/layouts/basic/components/AppIconButton.vue'
import { useUserStore } from '~/stores'
import { CHAT_PERMISSIONS } from '../constants'
import { useChatStore } from '../store'

/**
 * 顶栏的聊天按钮：带未读角标，点开浮动聊天面板
 *
 * 经壳层扩展登记进顶栏工具条；没有聊天查看权限时不渲染
 */
defineOptions({ name: 'ChatHeaderButton' })

const { t } = useI18n()
const chatStore = useChatStore()
const userStore = useUserStore()

// 无查看权限直接不渲染（会话预取与实时链路也在集成层被同一权限关闭）
const visible = computed(() => userStore.hasPermission(CHAT_PERMISSIONS.read))
const unread = computed(() => chatStore.totalUnread)
/** 图标钮的名字：气泡只是描述，未读数随名字一起念，零则只念钮名 */
const buttonLabel = computed(() =>
  unread.value > 0
    ? `${t('chat.bell')} ${t('chat.unread_label', { n: unread.value })}`
    : t('chat.bell'))
</script>

<template>
  <XTooltip :content="t('chat.bell')">
    <AppIconButton
      v-if="visible"
      class="chat-header-btn mr-1"
      :aria-label="buttonLabel"
      @click="(event: MouseEvent) => chatStore.requestOpenChatPanel(event.currentTarget as HTMLElement)"
    >
      <!-- 数字、99+、「零则收起」与贴角定位都归组件库算；与通知铃铛同一写法
           不在角标里再嵌数字动画：它会继承角标语气的文字色（深色压在同色底上看不见），行高也和角标不是一档 -->
      <XhBadge
        size="sm"
        tone="danger"
        :count="unread"
        :label="t('chat.unread_label', { n: unread })"
      >
        <Icon icon="lucide:messages-square" width="16" height="16" />
      </XhBadge>
    </AppIconButton>
  </XTooltip>
</template>

<style scoped>
/* 顶栏图标钮（AppIconButton）；角标的定位与尺寸归组件库的 Badge，这里不再另画一套 */
.chat-header-btn {
  position: relative;
}
</style>
