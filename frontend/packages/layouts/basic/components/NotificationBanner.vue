<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { BannerTone } from '../composables/use-banner-notices'
import type { AppUserInboxDisplayItem } from '~/types'
import { XhButton, XhButtonLabel, XhButtonSuffix } from '@xihan-ui/vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { Icon } from '~/iconify'
import { notificationSummary } from '~/utils'
import { resolveBannerTone, useBannerNotices } from '../composables/use-banner-notices'

/**
 * 横幅公告：正文区顶部紧贴标签栏的一条，多条时轮播并带圆点切换，悬停暂停
 *
 * 取数、排序、轮播与关闭记忆都在 useBannerNotices，这里只管展示；关掉的公告只记在本机
 */
defineOptions({ name: 'NotificationBanner' })

const { t } = useI18n()
const router = useRouter()
const { banners, active, activeIndex, paused, dismiss } = useBannerNotices()

/** 语气 → 默认图标（公告项自带 icon 时优先） */
const TONE_ICON: Record<BannerTone, string> = {
  info: 'lucide:info',
  success: 'lucide:check-circle-2',
  warning: 'lucide:alert-triangle',
  danger: 'lucide:alert-circle',
  brand: 'lucide:megaphone',
}

/** 公告自带图标就用它（没带图标集前缀的按 lucide 认），没带按语气取 */
function resolveIcon(item: AppUserInboxDisplayItem): string {
  const icon = item.icon
  if (!icon) {
    return TONE_ICON[resolveBannerTone(item)]
  }
  return icon.includes(':')
    ? icon
    : `lucide:${icon}`
}

/** 横幅只展示一句话摘要（去掉 Markdown / HTML 记号），详情走跳转 */
function contentFirstLine(item: AppUserInboxDisplayItem): string {
  return notificationSummary(item.content, item.contentFormat, 80)
}

/** 详情跳转：外链新窗口、内链路由 */
function onDetail(item: AppUserInboxDisplayItem): void {
  if (!item.link) {
    return
  }
  if (/^https?:\/\//.test(item.link)) {
    window.open(item.link, '_blank', 'noopener,noreferrer')
    return
  }
  void router.push(item.link)
}
</script>

<template>
  <Transition name="banner-slide">
    <div
      v-if="active"
      class="notif-banner-wrap"
      @mouseenter="paused = true"
      @mouseleave="paused = false"
    >
      <Transition name="banner-fade" mode="out-in">
        <div
          :key="active.basicId"
          class="notif-banner"
          :class="`notif-banner--${resolveBannerTone(active)}`"
        >
          <Icon :icon="resolveIcon(active)" width="16" height="16" class="notif-banner__icon" />
          <div class="notif-banner__body">
            <span class="notif-banner__title">{{ active.title }}</span>
            <span v-if="contentFirstLine(active)" class="notif-banner__text">
              {{ contentFirstLine(active) }}
            </span>
          </div>
          <!-- 多条：圆点指示 + 点击切换（自动 5s 轮播，悬停暂停） -->
          <div v-if="banners.length > 1" class="notif-banner__dots">
            <button
              v-for="(item, index) in banners"
              :key="item.basicId"
              type="button"
              class="notif-banner__dot"
              :class="{ 'is-active': index === activeIndex }"
              :aria-label="item.title"
              :title="item.title"
              @click="activeIndex = index"
            />
          </div>
          <XhButton v-if="active.link" variant="ghost" size="sm" class="notif-banner__action" @click="onDetail(active)">
            <XhButtonLabel>{{ t('header.notification.gate.banner_detail') }}</XhButtonLabel>
            <XhButtonSuffix><Icon icon="lucide:arrow-right" /></XhButtonSuffix>
          </XhButton>
          <XhButton
            variant="ghost"
            size="sm"
            icon-only
            class="x-icon-btn notif-banner__close"
            :aria-label="t('header.notification.gate.banner_close')"
            @click="dismiss(active)"
          >
            <Icon icon="lucide:x" />
          </XhButton>
        </div>
      </Transition>
    </div>
  </Transition>
</template>

<style scoped>
.notif-banner-wrap {
  flex: 0 0 auto;
  overflow: hidden;
  padding: var(--xh-space-1_5) var(--xh-space-3) 0;
}

/* 出现/关闭：slideDown / slideUp */
.banner-slide-enter-active,
.banner-slide-leave-active {
  transition:
    max-height var(--xh-motion-duration-expand) var(--xh-motion-ease-slide),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-slide);
  max-height: 48px;
}

.banner-slide-enter-from,
.banner-slide-leave-to {
  max-height: 0;
  opacity: 0;
  transform: translateY(-8px);
}

/* 多条切换：fade */
.banner-fade-enter-active,
.banner-fade-leave-active {
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.banner-fade-enter-from,
.banner-fade-leave-to {
  opacity: 0;
}

/* 横幅本体：固定 36px 单行 */
.notif-banner {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  width: 100%;
  height: 36px;
  padding: 0 var(--xh-space-2_5);
  border-radius: var(--xh-shape-control);
  /* 配色与组件库提示条同一套兑法：淡底 12%、描边 40%、文字往前景色兑到 60%，深浅两态都跟着主题走 */
  border: var(--xh-stroke-thin) solid color-mix(in oklab, var(--notif-banner-tone) 40%, var(--xh-bg-surface));
  background: color-mix(in oklab, var(--notif-banner-tone) 12%, var(--xh-bg-surface));
  color: color-mix(in oklab, var(--notif-banner-tone) 60%, var(--xh-fg-default));
}

/* 5 种语气（按通知类型/优先级映射） */
.notif-banner--info {
  --notif-banner-tone: var(--xh-color-info-600);
}

.notif-banner--success {
  --notif-banner-tone: var(--xh-color-success-600);
}

.notif-banner--warning {
  --notif-banner-tone: var(--xh-color-warning-600);
}

.notif-banner--danger {
  --notif-banner-tone: var(--xh-color-danger-600);
}

.notif-banner--brand {
  --notif-banner-tone: var(--xh-bg-brand);
}

.notif-banner__icon {
  flex-shrink: 0;
}

.notif-banner__body {
  display: flex;
  min-width: 0;
  flex: 1;
  align-items: baseline;
  gap: var(--xh-space-2);
}

/* 正文的弹性基准是 0，先被挤没；连标题也放不下时（窄屏）标题才省略，不压到关闭钮 */
.notif-banner__title {
  overflow: hidden;
  min-width: 0;
  font-weight: var(--xh-font-weight-semibold);
  font-size: var(--xh-font-size-sm);
  text-overflow: ellipsis;
  white-space: nowrap;
}

.notif-banner__text {
  overflow: hidden;
  flex: 1;
  min-width: 0;
  font-size: var(--xh-font-size-sm);
  opacity: 0.75;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.notif-banner__dots {
  display: flex;
  flex-shrink: 0;
  align-items: center;
  gap: var(--xh-space-1);
}

.notif-banner__dot {
  width: 6px;
  height: 6px;
  padding: 0;
  border: none;
  border-radius: var(--xh-shape-pill);
  background: currentcolor;
  opacity: 0.25;
  cursor: pointer;
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.notif-banner__dot.is-active {
  opacity: 0.9;
  transform: scale(1.25);
}

/* 横幅里的两颗钮是组件库的 ghost 钮，前景随横幅的语气字色，压到横幅的高度里 */
.notif-banner__action {
  --xh-button-fg: currentcolor;
  --xh-button-font-size: var(--xh-font-size-xs);

  flex-shrink: 0;
}

.notif-banner__close {
  --xh-button-h: var(--xh-glyph-size-lg);
  --xh-button-fg: currentcolor;

  flex-shrink: 0;
}
</style>
