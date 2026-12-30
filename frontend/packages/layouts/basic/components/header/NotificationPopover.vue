<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { Tone } from '@xihan-ui/core'
import type { NotificationItem } from '~/stores'
import {
  XhBadge,
  XhButton,
  XhEmptyStateDescription,
  XhEmptyStateIndicator,
  XhEmptyStateRoot,
  XhEmptyStateTitle,
  XhPopoverContent,
  XhPopoverPositioner,
  XhPopoverRoot,
  XhPopoverTitle,
  XhPopoverTrigger,
  XhSpinner,
  XhTabsContent,
  XhTabsIndicator,
  XhTabsList,
  XhTabsRoot,
  XhTabsTrigger,
  XhTagLabel,
  XhTagRoot,
  XhTooltipArrow,
  XhTooltipContent,
  XhTooltipPositioner,
  XhTooltipRoot,
  XhTooltipTrigger,
} from '@xihan-ui/vue'
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { NotificationContent } from '~/components'
import { Icon } from '~/iconify'
import { NotificationStatus, NotificationType } from '~/types/enums'
import AppIconButton from '../AppIconButton.vue'

/**
 * 通知浮层：顶栏的铃铛与未读角标，点开分「站内信」「提及我」两页列出通知
 *
 * 只管展示，列表由 AppHeader 拉取后传入；点开未读的一条即标已读，需确认的另有确认钮，读写都以事件交回
 */
defineOptions({ name: 'NotificationPopover' })

const props = defineProps<{
  allItems: NotificationItem[]
  mentionedItems: NotificationItem[]
  unreadAll: NotificationItem[]
  unreadMentioned: NotificationItem[]
  unreadCount: number
  loading: boolean
}>()

const emit = defineEmits<{
  markRead: [id: string]
  confirm: [id: string]
  markAllRead: []
  viewAll: []
  refresh: []
}>()

const { t } = useI18n()

/** 通知类型的显示名走壳层文案，不调后端的枚举元数据接口 */
function typeLabel(type: NotificationType): string {
  switch (type) {
    case NotificationType.System:
      return t('header.notification.type_system')
    case NotificationType.Security:
      return t('header.notification.type_security')
    case NotificationType.Business:
      return t('header.notification.type_business')
    case NotificationType.Todo:
      return t('header.notification.type_todo')
    case NotificationType.Emergency:
      return t('header.notification.type_emergency')
    default:
      return t('header.notification.type_default')
  }
}

const showPopover = ref(false)
const activeTab = ref('inbox')

/** 铃铛的名字：零则只念钮名，有未读时把未读数接在后面 */
const bellLabel = computed(() =>
  props.unreadCount > 0
    ? `${t('header.notification.bell')} ${t('header.notification.unread_label', { n: props.unreadCount })}`
    : t('header.notification.bell'))

/** 通知类型的标签色调 */
function getTypeTag(type: NotificationType): Tone {
  switch (type) {
    case NotificationType.System:
      return 'info'
    case NotificationType.Security:
      return 'warning'
    case NotificationType.Business:
      return 'success'
    case NotificationType.Todo:
      return 'neutral'
    case NotificationType.Emergency:
      return 'danger'
    default:
      return 'neutral'
  }
}

/** 类型标签要的名称与色调 */
function getTypeInfo(type: NotificationType) {
  return {
    label: typeLabel(type),
    type: getTypeTag(type),
  }
}

const inboxTabLabel = computed(() => {
  const count = props.unreadAll.length
  return count > 0
    ? t('header.notification.tab.inbox_count', { n: count })
    : t('header.notification.tab.inbox')
})

const mentionTabLabel = computed(() => {
  const count = props.unreadMentioned.length
  return count > 0
    ? t('header.notification.tab.mention_count', { n: count })
    : t('header.notification.tab.mention')
})

/** 相对时间：七天内写多久以前，再早写「月/日」；时间无效为空 */
function formatTime(time: string) {
  if (!time)
    return ''
  const date = new Date(time)
  if (Number.isNaN(date.getTime()))
    return ''
  const now = new Date()
  const diff = now.getTime() - date.getTime()
  const minutes = Math.floor(diff / 60000)
  if (minutes < 1)
    return t('header.notification.time.just_now')
  if (minutes < 60)
    return t('header.notification.time.minutes_ago', { n: minutes })
  const hours = Math.floor(minutes / 60)
  if (hours < 24)
    return t('header.notification.time.hours_ago', { n: hours })
  const days = Math.floor(hours / 24)
  if (days < 7)
    return t('header.notification.time.days_ago', { n: days })
  return `${date.getMonth() + 1}/${date.getDate()}`
}

/** 判断是否需要关注：未读 或 需确认但未确认 */
function itemNeedsAttention(item: NotificationItem) {
  if (item.notificationStatus === NotificationStatus.Unread)
    return true
  return Boolean(item.needConfirm) && !item.confirmTime
}

/** 点开一条：未读的顺带标为已读 */
function handleItemClick(item: NotificationItem) {
  if (item.notificationStatus === NotificationStatus.Unread) {
    emit('markRead', item.basicId)
  }
}
</script>

<template>
  <div class="notification-popover-wrapper" @click.stop>
    <!-- 定位、消解层、焦点归还、贴边收起全归组件库；这里只出内容 -->
    <XhPopoverRoot v-model:open="showPopover" placement="bottom-end" :offset="8">
      <!-- 铃铛：气泡属性合到浮层触发器那颗按钮上，不再多套一层 -->
      <XhTooltipRoot>
        <XhTooltipTrigger as-child>
          <!-- 气泡只是描述，图标钮的名字自己给；未读数随名字一起念 -->
          <XhPopoverTrigger as-child>
            <AppIconButton class="mr-1" data-guide="shell.notifications" :aria-label="bellLabel">
              <!-- 数字、99+、「零则收起」与贴角定位都归组件库算 -->
              <XhBadge
                size="sm"
                tone="danger"
                :count="props.unreadCount"
                :label="t('header.notification.unread_label', { n: props.unreadCount })"
              >
                <Icon icon="lucide:bell" width="16" height="16" />
              </XhBadge>
            </AppIconButton>
          </XhPopoverTrigger>
        </XhTooltipTrigger>
        <XhTooltipPositioner>
          <XhTooltipContent>
            {{ t('header.notification.bell') }}
            <XhTooltipArrow />
          </XhTooltipContent>
        </XhTooltipPositioner>
      </XhTooltipRoot>

      <XhPopoverPositioner>
        <XhPopoverContent class="notification-panel">
          <div class="notification-panel-header">
            <!-- 标题部件给浮层起名（content 的 aria-labelledby 指向它） -->
            <XhPopoverTitle class="notification-panel-title">
              {{ t('header.notification.title') }}
            </XhPopoverTitle>
            <div class="notification-panel-actions">
              <XhTooltipRoot>
                <XhTooltipTrigger class="notification-header-btn" :aria-label="t('header.notification.refresh')" @click="emit('refresh')">
                  <Icon icon="lucide:refresh-cw" width="14" height="14" />
                </XhTooltipTrigger>
                <XhTooltipPositioner>
                  <XhTooltipContent>
                    {{ t('header.notification.refresh') }}
                    <XhTooltipArrow />
                  </XhTooltipContent>
                </XhTooltipPositioner>
              </XhTooltipRoot>
              <XhButton
                v-if="unreadCount > 0"
                variant="ghost"
                size="sm"
                tone="brand"
                @click="emit('markAllRead')"
              >
                {{ t('header.notification.mark_all_read') }}
              </XhButton>
            </div>
          </div>

          <div class="notification-stage">
            <Transition name="app-fade">
              <div v-if="props.loading" class="notification-loading">
                <XhSpinner :label="t('header.notification.title')" />
              </div>
            </Transition>
            <XhTabsRoot v-model:value="activeTab" variant="line" size="sm" class="notification-tabs">
              <XhTabsList>
                <XhTabsTrigger value="inbox">
                  {{ inboxTabLabel }}
                </XhTabsTrigger>
                <XhTabsTrigger value="mention">
                  {{ mentionTabLabel }}
                </XhTabsTrigger>
                <XhTabsIndicator />
              </XhTabsList>
              <XhTabsContent value="inbox">
                <div class="notification-scroll">
                  <div v-if="allItems.length === 0" class="notification-empty">
                    <XhEmptyStateRoot size="sm">
                      <XhEmptyStateIndicator>
                        <Icon icon="lucide:inbox" width="24" />
                      </XhEmptyStateIndicator>
                      <XhEmptyStateTitle>{{ t('common.empty') }}</XhEmptyStateTitle>
                      <XhEmptyStateDescription>{{ t('header.notification.empty.inbox') }}</XhEmptyStateDescription>
                    </XhEmptyStateRoot>
                  </div>
                  <div
                    v-for="item in allItems"
                    :key="item.basicId"
                    class="notification-item"
                    :class="{ 'notification-item--unread': itemNeedsAttention(item) }"
                    @click="handleItemClick(item)"
                  >
                    <div class="notification-item-dot" :class="{ 'notification-item-dot--active': itemNeedsAttention(item) }" />
                    <div class="notification-item-body">
                      <div class="notification-item-header">
                        <span class="notification-item-title">{{ item.title }}</span>
                        <XhTagRoot :tone="getTypeInfo(item.notificationType).type" size="sm" variant="subtle">
                          <XhTagLabel>
                            {{ getTypeInfo(item.notificationType).label }}
                          </XhTagLabel>
                        </XhTagRoot>
                      </div>
                      <div v-if="item.content" class="notification-item-content">
                        <NotificationContent :content="item.content" :format="item.contentFormat" />
                      </div>
                      <div class="notification-item-footer">
                        <span class="notification-item-time">{{ formatTime(item.sendTime) }}</span>
                        <XhButton
                          v-if="item.needConfirm && !item.confirmTime"
                          size="sm"
                          tone="warning"
                          variant="subtle"
                          @click.stop="emit('confirm', item.basicId)"
                        >
                          {{ t('header.notification.confirm') }}
                        </XhButton>
                      </div>
                    </div>
                  </div>
                </div>
              </XhTabsContent>

              <XhTabsContent value="mention">
                <div class="notification-scroll">
                  <div v-if="mentionedItems.length === 0" class="notification-empty">
                    <XhEmptyStateRoot size="sm">
                      <XhEmptyStateIndicator>
                        <Icon icon="lucide:inbox" width="24" />
                      </XhEmptyStateIndicator>
                      <XhEmptyStateTitle>{{ t('common.empty') }}</XhEmptyStateTitle>
                      <XhEmptyStateDescription>{{ t('header.notification.empty.mention') }}</XhEmptyStateDescription>
                    </XhEmptyStateRoot>
                  </div>
                  <div
                    v-for="item in mentionedItems"
                    :key="item.basicId"
                    class="notification-item"
                    :class="{ 'notification-item--unread': itemNeedsAttention(item) }"
                    @click="handleItemClick(item)"
                  >
                    <div class="notification-item-dot" :class="{ 'notification-item-dot--active': itemNeedsAttention(item) }" />
                    <div class="notification-item-body">
                      <div class="notification-item-header">
                        <span class="notification-item-title">{{ item.title }}</span>
                        <XhTagRoot :tone="getTypeInfo(item.notificationType).type" size="sm" variant="subtle">
                          <XhTagLabel>
                            {{ getTypeInfo(item.notificationType).label }}
                          </XhTagLabel>
                        </XhTagRoot>
                      </div>
                      <div v-if="item.content" class="notification-item-content">
                        <NotificationContent :content="item.content" :format="item.contentFormat" />
                      </div>
                      <div class="notification-item-footer">
                        <span class="notification-item-time">{{ formatTime(item.sendTime) }}</span>
                        <XhButton
                          v-if="item.needConfirm && !item.confirmTime"
                          size="sm"
                          tone="warning"
                          variant="subtle"
                          @click.stop="emit('confirm', item.basicId)"
                        >
                          {{ t('header.notification.confirm') }}
                        </XhButton>
                      </div>
                    </div>
                  </div>
                </div>
              </XhTabsContent>
            </XhTabsRoot>
          </div>

          <div class="notification-panel-footer">
            <XhButton variant="ghost" tone="brand" size="sm" @click="emit('viewAll'); showPopover = false">
              {{ t('header.notification.view_all') }}
            </XhButton>
          </div>
        </XhPopoverContent>
      </XhPopoverPositioner>
    </XhPopoverRoot>
  </div>
</template>

<style scoped>
/* 加载态：在内容之上叠一层居中旋转标记 */
.notification-stage {
  position: relative;
}

.notification-loading {
  position: absolute;
  inset: 0;
  z-index: 1;
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--xh-bg-surface);
  opacity: 0.7;
}

/* 列表定高内部滚动 */
.notification-scroll {
  max-block-size: 360px;
  overflow-y: auto;
}

.notification-popover-wrapper {
  position: relative;
  display: inline-flex;
  align-items: center;
}

/*
 * 浮层的面、描边、圆角、投影、层级与进出场都由 popover 皮肤给，这里只调它开放的几个令牌：
 * 内缩归零（头、尾、列表各自带内缩），限高交给内部那块滚动区，
 * 面板本身不滚——滚的话头尾会跟着走
 */
.notification-panel {
  --xh-popover-px: 0;
  --xh-popover-py: 0;
  --xh-popover-gap: 0;
  --xh-popover-max-w: none;
  --xh-popover-max-h: none;

  inline-size: min(420px, calc(100vw - 24px));
  overflow: hidden;
}

.notification-panel-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: var(--xh-space-3) var(--xh-space-4) var(--xh-space-1_5);
}

.notification-panel-title {
  font-size: var(--xh-font-size-md);
  font-weight: var(--xh-font-weight-semibold);
  color: var(--xh-fg-default);
}

.notification-panel-actions {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
}

.notification-header-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 26px;
  height: 26px;
  padding: 0;
  border: none;
  border-radius: var(--xh-shape-control);
  background: transparent;
  color: var(--xh-fg-muted);
  cursor: pointer;
  transition:
    background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.notification-header-btn:hover {
  background: var(--xh-bg-subtle-hover);
  color: var(--xh-fg-default);
}

.notification-tabs {
  padding: 0 var(--xh-space-1);
}

.notification-tabs :deep([data-scope='tabs'][data-part='list']) {
  padding: 0 var(--xh-space-3);
}

.notification-empty {
  padding: var(--xh-space-8) 0;
}

.notification-item {
  display: flex;
  gap: var(--xh-space-2_5);
  align-items: flex-start;
  padding: var(--xh-space-2_5) var(--xh-space-4);
  cursor: pointer;
  transition: background var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
  border-bottom: 1px solid color-mix(in srgb, var(--xh-border-default) 50%, transparent);
}

.notification-item:last-child {
  border-bottom: none;
}

.notification-item:hover {
  background: color-mix(in srgb, var(--xh-bg-subtle-hover) 60%, transparent);
}

.notification-item--unread {
  background: color-mix(in srgb, var(--xh-fg-brand) 4%, transparent);
}

.notification-item-dot {
  flex-shrink: 0;
  width: 8px;
  height: 8px;
  margin-top: 6px;
  border-radius: 50%;
  background: transparent;
}

.notification-item-dot--active {
  background: var(--xh-bg-brand);
}

.notification-item-body {
  flex: 1;
  min-width: 0;
}

.notification-item-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: var(--xh-space-2);
}

.notification-item-title {
  flex: 1;
  min-width: 0;
  font-size: var(--xh-font-size-sm);
  font-weight: var(--xh-font-weight-medium);
  color: var(--xh-fg-default);
  line-height: 1.45;
  white-space: normal;
  word-break: break-word;
}

/* 类型标记不跟着标题被挤扁：这一行是 space-between 的 flex */
.notification-item-header :deep([data-scope='tag'][data-part='root']) {
  flex-shrink: 0;
}

.notification-item-content {
  margin-top: 4px;
  max-height: 96px;
  overflow: hidden;
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
  line-height: 1.5;
  white-space: pre-wrap;
  word-break: break-word;
}

.notification-item-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-top: 4px;
  gap: var(--xh-space-2);
}

.notification-item-time {
  font-size: var(--xh-font-size-xs);
  color: color-mix(in srgb, var(--xh-fg-muted) 70%, transparent);
}

.notification-panel-footer {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: var(--xh-space-2);
  background: color-mix(in srgb, var(--xh-bg-subtle) 25%, transparent);
  border-top: 1px solid var(--xh-border-default);
}
</style>
