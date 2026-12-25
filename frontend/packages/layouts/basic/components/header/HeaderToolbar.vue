<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { HeaderToolbarPropsContract } from '../../contracts'
import type { NotificationItem } from '~/stores'

import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { XDropdown, XUserAvatar } from '~/components'
import LocaleSwitcher from '~/components/common/LocaleSwitcher.vue'
import TimezoneSwitcher from '~/components/common/TimezoneSwitcher.vue'
import { useIsMobile } from '~/composables'
import { Icon } from '~/iconify'
import { useShellExtensions } from '~/stores'
import { useWidgetPlacement } from '../../composables'
import AppIconButton from '../AppIconButton.vue'
import HeaderSearchTrigger from './HeaderSearchTrigger.vue'
import NotificationPopover from './NotificationPopover.vue'

/**
 * 顶栏右侧工具区：命令面板入口、语言、时区、主题、全屏、偏好设置、模块注册的按钮、通知、上下文切换与用户菜单
 *
 * 数据由 AppHeader 传入，主题、全屏、偏好、通知与用户菜单的动作以事件交回它处理；语言与时区由各自的切换器直接应用
 */
defineOptions({ name: 'HeaderToolbar' })

const props = defineProps<HeaderToolbarPropsContract & {
  notificationAllItems?: NotificationItem[]
  notificationMentionedItems?: NotificationItem[]
  notificationUnreadAll?: NotificationItem[]
  notificationUnreadMentioned?: NotificationItem[]
  notificationUnreadCount?: number
  notificationLoading?: boolean
}>()

const emit = defineEmits<{
  themeToggle: [event: MouseEvent]
  notificationMarkRead: [id: string]
  notificationConfirm: [id: string]
  notificationMarkAllRead: []
  notificationViewAll: []
  notificationRefresh: []
  fullscreenToggle: []
  preferencesOpen: []
  userAction: [key: string]
}>()

// 壳层扩展按钮（可选模块注册的顶栏入口）
const shellHeaderItems = computed(() => useShellExtensions().flatMap(extension => extension.headerToolbarItems ?? []))

const { t } = useI18n()
// 命令面板、语言、时区、主题、全屏按各自的位置落到顶栏或悬浮组（AppFloatToolbar），只有落到顶栏的在这里画
// 小屏（< 768）顶栏放不下，除隐藏的以外一律回落悬浮组，右上角的账号入口不被挤掉
const placement = useWidgetPlacement()
// 小屏下上下文与账号只留图标和头像、不画分割线：320 宽也放得下整排，名字经 tooltip 进 aria-label
const { isMobile } = useIsMobile()
</script>

<template>
  <!-- 末端留出内衬：最右的账号入口不贴着视口右缘 -->
  <div class="flex h-full min-w-0 shrink-0 items-center pe-2">
    <!-- 命令面板入口（面板本身由布局层常驻） -->
    <HeaderSearchTrigger v-if="placement.search.value === 'header'" class="mr-1" :compact="props.searchCompact" />

    <!-- 语言切换 -->
    <LocaleSwitcher
      v-if="placement.language.value === 'header'"
      variant="dropdown"
      apply
    >
      <AppIconButton class="mr-1" data-guide="shell.language" :tooltip="t('header.toolbar.switch_language')">
        <Icon icon="lucide:languages" width="16" height="16" />
      </AppIconButton>
    </LocaleSwitcher>

    <!-- 时区切换 -->
    <TimezoneSwitcher
      v-if="placement.timezone.value === 'header'"
      variant="dropdown"
      apply
    >
      <AppIconButton class="mr-1" data-guide="shell.timezone" :tooltip="t('header.toolbar.switch_timezone')">
        <Icon icon="lucide:clock-3" width="16" height="16" />
      </AppIconButton>
    </TimezoneSwitcher>

    <!-- 主题切换 -->
    <AppIconButton
      v-if="placement.theme.value === 'header'"
      class="mr-1"
      data-guide="shell.theme"
      :tooltip="props.isDark ? t('header.toolbar.theme_to_light') : t('header.toolbar.theme_to_dark')"
      @mousedown.prevent
      @click="(event: MouseEvent) => emit('themeToggle', event)"
    >
      <span class="icon-swap">
        <Transition name="icon-swap">
          <Icon
            :key="props.isDark ? 'sun' : 'moon'"
            :icon="props.isDark ? 'lucide:sun' : 'lucide:moon'"
            width="16"
            height="16"
          />
        </Transition>
      </span>
    </AppIconButton>

    <!-- 全屏 -->
    <AppIconButton
      v-if="placement.fullscreen.value === 'header'"
      class="mr-1"
      data-guide="shell.fullscreen"
      :tooltip="props.isFullscreen ? t('header.toolbar.fullscreen_exit') : t('header.toolbar.fullscreen_enter')"
      @click="emit('fullscreenToggle')"
    >
      <span class="icon-swap">
        <Transition name="icon-swap">
          <Icon
            :key="props.isFullscreen ? 'minimize' : 'maximize'"
            :icon="props.isFullscreen ? 'lucide:minimize' : 'lucide:maximize'"
            width="16"
            height="16"
          />
        </Transition>
      </span>
    </AppIconButton>

    <!-- 偏好设置 -->
    <AppIconButton
      v-if="props.showPreferencesInHeader !== false"
      class="mr-1"
      data-guide="shell.preferences"
      :tooltip="t('header.toolbar.preferences')"
      @mousedown.prevent
      @click="emit('preferencesOpen')"
    >
      <Icon icon="lucide:settings-2" width="16" height="16" />
    </AppIconButton>

    <!-- 分割线 -->
    <div v-if="!isMobile" class="mx-1 h-4 w-px bg-border" />

    <!-- 壳层扩展按钮（可选模块注册的顶栏入口，如聊天） -->
    <component :is="item" v-for="(item, index) in shellHeaderItems" :key="index" />

    <!-- 通知弹窗 -->
    <NotificationPopover
      v-if="props.appStore.widgetNotification"
      :all-items="props.notificationAllItems ?? []"
      :mentioned-items="props.notificationMentionedItems ?? []"
      :unread-all="props.notificationUnreadAll ?? []"
      :unread-mentioned="props.notificationUnreadMentioned ?? []"
      :unread-count="props.notificationUnreadCount ?? 0"
      :loading="props.notificationLoading ?? false"
      @mark-read="(id) => emit('notificationMarkRead', id)"
      @confirm="(id) => emit('notificationConfirm', id)"
      @mark-all-read="emit('notificationMarkAllRead')"
      @view-all="emit('notificationViewAll')"
      @refresh="emit('notificationRefresh')"
    />

    <!-- 当前上下文：平台或租户名，点击进控制中心切换；只有一处可去时 AppHeader 不传名字，整颗不出
         它换的是身份与数据范围，不是只改前端的开关：用品牌色虚线描边钮（不铺底）与左边那排工具区分开，并隔一道分割线；
         打开的是控制中心面板、不是下拉菜单，所以不带下拉箭头 -->
    <template v-if="props.contextLabel">
      <div v-if="!isMobile" class="mx-1 h-4 w-px bg-border" />
      <AppIconButton
        :labeled="!isMobile"
        variant="outline"
        tone="brand"
        class="context-switch mx-1"
        data-guide="shell.context"
        :tooltip="t('header.context.switch', { name: props.contextLabel })"
        @click="emit('userAction', 'control-center')"
      >
        <Icon :icon="props.contextIsPlatform ? 'lucide:shield-check' : 'lucide:building-2'" width="16" height="16" class="shrink-0" />
        <span v-if="!isMobile" class="max-w-32 truncate text-sm">{{ props.contextLabel }}</span>
      </AppIconButton>
    </template>

    <!-- 用户菜单：与上下文切换同一颗带文字的顶栏钮，圆角、悬停、按压与焦点环一致 -->
    <XDropdown :options="props.userOptions" @select="(key: string) => emit('userAction', key)">
      <AppIconButton :labeled="!isMobile" class="ml-1" data-guide="shell.user" :tooltip="props.userStore.nickname || props.userStore.username">
        <XUserAvatar
          :size="24"
          :avatar="props.userStore.avatar"
          :name="props.userStore.nickname || props.userStore.username"
        />
        <template v-if="!isMobile">
          <span class="max-w-27 truncate text-sm text-foreground">
            {{ props.userStore.nickname || props.userStore.username }}
          </span>
          <Icon icon="lucide:chevron-down" width="13" height="13" class="toolbar-chevron shrink-0" />
        </template>
      </AppIconButton>
    </XDropdown>
  </div>
</template>

<style scoped>
/* 下拉入口的箭头取正文色的 85%（与命令面板入口同一档）：次要色在换了主题色、底色带色时看不清
   箭头是附在文字后的小记号，取最小一档；按钮按档位给直接子图标定尺，这里要压过那一条 */
.app-icon-btn > .toolbar-chevron {
  inline-size: var(--xh-glyph-size-xs);
  block-size: var(--xh-glyph-size-xs);
  color: color-mix(in srgb, var(--xh-fg-default) 85%, transparent);
}

/* 组件库带色调的描边钮静止时铺一层色调浅底；上下文切换钮只要一圈虚线描边，悬停与按下的底色随顶栏图标钮（.app-icon-btn） */
.context-switch {
  --xh-button-bg: transparent;
  border-style: dashed;
}
</style>
