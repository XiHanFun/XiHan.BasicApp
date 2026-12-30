<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { TabItem } from '~/types'
import { XhButton, XhSortableItem } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'

interface Props {
  item: TabItem & {
    displayTitle: string
    /** 分屏合并标签的右侧信息（存在时渲染「左icon 左标题 | 右icon 右标题」结构） */
    splitRight?: { title: string, icon?: string }
  }
  index: number
  active: boolean
  isLast: boolean
  draggable: boolean
  showIcon?: boolean
  middleCloseEnabled?: boolean
  styleType?: string
}

/**
 * 标签栏里的一枚标签：chrome、plain、card、brisk 四种风格共用，同时是标签栏拖拽排序的一项
 *
 * 跳转、右键、关闭、取消固定与中键关闭都以事件交给 AppTabbar 处理
 */
defineOptions({ name: 'TabbarTabItem' })

const props = withDefaults(defineProps<Props>(), {
  styleType: 'chrome',
})

const emit = defineEmits<{
  jump: [path: string]
  close: [path: string, event: MouseEvent]
  contextmenu: [event: MouseEvent, tab: TabItem]
  togglePin: [path: string]
  middleClose: [path: string]
}>()

const { t } = useI18n()

/** 没带图标集前缀的按 lucide 认，空的原样返回 */
function resolveIcon(icon: string) {
  if (!icon) {
    return icon
  }
  return icon.includes(':')
    ? icon
    : `lucide:${icon}`
}

const tabClass = computed(() => {
  if (props.styleType === 'chrome') {
    return [
      'chrome-tab -mr-3 h-9 items-center',
      {
        'is-active': props.active,
        'is-last-tab': props.isLast,
        'affix-tab': Boolean(props.item.pinned),
        'draggable': props.draggable,
      },
    ]
  }

  return [
    `flat-tab flat-tab--${props.styleType}`,
    {
      'is-active': props.active,
      'affix-tab': Boolean(props.item.pinned),
      'draggable': props.draggable,
      'has-left-divider': props.index > 0 && props.styleType !== 'card',
      'is-last': props.isLast && props.styleType !== 'card',
    },
  ]
})

/** 中键点标签即关闭；不可关闭或偏好里关掉时不动 */
function onAuxClick(event: MouseEvent) {
  if (event.button === 1 && props.item.closable && props.middleCloseEnabled !== false) {
    emit('middleClose', props.item.path)
  }
}

/**
 * 悬停提示：首行是标签名（标题会被 120px 截断，悬停第一眼要看得到全名），
 * 次行逐条列出这枚标签当前真正可用的鼠标手势
 */
const tabHint = computed(() => {
  const parts: string[] = []
  if (props.draggable) {
    parts.push(t('tabbar.tab_hint_drag'))
  }
  if (props.item.closable && props.middleCloseEnabled !== false) {
    parts.push(t('tabbar.tab_hint_middle'))
  }
  parts.push(t('tabbar.tab_hint_context'))
  return `${props.item.displayTitle}
${parts.join(t('tabbar.tab_hint_sep'))}`
})
</script>

<template>
  <XhSortableItem
    :item-id="item.path"
    :disabled="!draggable"
    data-tab-item="true"
    class="tab-item group relative flex shrink-0 select-none"
    :class="tabClass"
    role="button"
    tabindex="0"
    :title="tabHint"
    @click="emit('jump', item.path)"
    @mousedown.middle.prevent
    @auxclick.prevent="onAuxClick"
    @contextmenu.prevent="emit('contextmenu', $event, item)"
    @keydown.enter.prevent="emit('jump', item.path)"
  >
    <!--
      单一根 <div>，内容通过 <template v-if> 区分 chrome 与 flat 风格
      TransitionGroup 始终看到同一 DOM 节点类型，切换风格时只做原地 patch，
      不触发 leave/enter 动画，彻底消除切换闪烁
      data-tab-item：标签栏按它数标签、找右键目标，钉在自己的根上，不靠调用方透传
      这段注释写在根内：写在根外，开发模式保留注释会让组件根变成 Fragment，卸载时不走离场钩子
    -->
    <!-- ======== Chrome 风格内容 ======== -->
    <template v-if="styleType === 'chrome'">
      <div class="relative size-full px-1">
        <div
          v-if="index > 0 && !active"
          class="chrome-tab__divider absolute left-[7px] top-1/2 z-0 h-4 w-[1px] -translate-y-1/2"
        />
        <div class="chrome-tab__background absolute inset-0 z-0 px-[6px] py-0">
          <div class="chrome-tab__background-content h-full rounded-tl-[7px] rounded-tr-[7px]" />
          <svg
            class="chrome-tab__background-before absolute bottom-0 left-[-1px]"
            height="7"
            width="7"
          >
            <path d="M 0 7 A 7 7 0 0 0 7 0 L 7 7 Z" />
          </svg>
          <svg
            class="chrome-tab__background-after absolute bottom-0 right-[-1px]"
            height="7"
            width="7"
          >
            <path d="M 0 0 A 7 7 0 0 0 7 7 L 0 7 Z" />
          </svg>
        </div>
        <div
          class="chrome-tab__main relative z-[2] mx-(--xh-space-3) flex h-full min-w-17 items-center gap-1 pr-1"
        >
          <span v-if="showIcon && item.meta?.icon" class="flex-shrink-0 opacity-70" style="display: inline-flex; font-size: var(--xh-glyph-size-text)">
            <Icon :icon="resolveIcon(item.meta.icon as string)" />
          </span>
          <span class="chrome-tab__title">{{ item.displayTitle }}</span>
          <template v-if="item.splitRight">
            <span class="split-tab-sep">|</span>
            <span v-if="showIcon && item.splitRight.icon" class="flex-shrink-0 opacity-70" style="display: inline-flex; font-size: var(--xh-glyph-size-text)">
              <Icon :icon="resolveIcon(item.splitRight.icon)" />
            </span>
            <span class="chrome-tab__title">{{ item.splitRight.title }}</span>
          </template>
          <XhButton
            v-if="item.closable && !item.pinned"
            variant="ghost"
            size="sm"
            icon-only
            class="tab-action-btn chrome-tab__action"
            :aria-label="t('tabbar.close_tab')"
            :title="t('tabbar.close_tab')"
            @click.stop="emit('close', item.path, $event)"
          >
            <Icon icon="lucide:x" />
          </XhButton>
          <XhButton
            v-else-if="item.pinned && !item.affix"
            variant="ghost"
            size="sm"
            icon-only
            class="tab-action-btn chrome-tab__action"
            :aria-label="t('tabbar.unpin')"
            :title="t('tabbar.unpin')"
            @click.stop="emit('togglePin', item.path)"
          >
            <Icon icon="lucide:pin" />
          </XhButton>
          <!-- 菜单固定的标签：只读锁图标（由菜单决定、不可取消，纯展示不触发 togglePin） -->
          <span
            v-else-if="item.affix"
            class="chrome-tab__lock chrome-tab__action flex h-5 w-5 items-center justify-center rounded-full"
            :aria-label="t('tabbar.pinned')"
            :title="t('tabbar.pinned')"
          >
            <Icon width="12" height="12" icon="lucide:lock" />
          </span>
        </div>
      </div>
    </template>

    <!-- ======== Plain / Card / Brisk 风格内容 ======== -->
    <template v-else>
      <div class="flat-tab__inner relative flex h-full items-center gap-1 px-4">
        <span v-if="showIcon && item.meta?.icon" class="flex-shrink-0 opacity-70" style="display: inline-flex; font-size: var(--xh-glyph-size-text)">
          <Icon :icon="resolveIcon(item.meta.icon as string)" />
        </span>
        <span class="flat-tab__title">{{ item.displayTitle }}</span>
        <template v-if="item.splitRight">
          <span class="split-tab-sep">|</span>
          <span v-if="showIcon && item.splitRight.icon" class="flex-shrink-0 opacity-70" style="display: inline-flex; font-size: var(--xh-glyph-size-text)">
            <Icon :icon="resolveIcon(item.splitRight.icon)" />
          </span>
          <span class="flat-tab__title">{{ item.splitRight.title }}</span>
        </template>
        <XhButton
          v-if="item.closable && !item.pinned"
          variant="ghost"
          size="sm"
          icon-only
          class="tab-action-btn flat-tab__action"
          :aria-label="t('tabbar.close_tab')"
          :title="t('tabbar.close_tab')"
          @click.stop="emit('close', item.path, $event)"
        >
          <Icon icon="lucide:x" />
        </XhButton>
        <XhButton
          v-else-if="item.pinned && !item.affix"
          variant="ghost"
          size="sm"
          icon-only
          class="tab-action-btn flat-tab__action"
          :aria-label="t('tabbar.unpin')"
          :title="t('tabbar.unpin')"
          @click.stop="emit('togglePin', item.path)"
        >
          <Icon icon="lucide:pin" />
        </XhButton>
        <!-- 菜单固定的标签：只读锁图标（由菜单决定、不可取消，纯展示不触发 togglePin） -->
        <span
          v-else-if="item.affix"
          class="flat-tab__lock flat-tab__action flex h-5 w-5 items-center justify-center rounded-full"
          :aria-label="t('tabbar.pinned')"
          :title="t('tabbar.pinned')"
        >
          <Icon width="12" height="12" icon="lucide:lock" />
        </span>
      </div>
    </template>
  </XhSortableItem>
</template>

<style scoped>
/* ============ Chrome 风格 ============ */
/* 标签文字与侧栏、面包屑同取 medium：Windows 的中文字体没有这一档会落到常规，semibold 又落到粗体、太重 */
/*
 * 标签根是排序项：拖动时邻项的让位靠组件库皮肤给项根的 translate 过渡，根上再写 transition 会把它盖掉、让位变成瞬移
 * 所以各风格的根都不写 transition，底色、描边与它们的过渡落在内层（chrome 的 __background / __main，平铺的 __inner）
 */
.chrome-tab {
  font-size: var(--xh-font-size-sm);
  font-weight: var(--xh-font-weight-medium);
}

.chrome-tab:not(.chrome-tab--dragging) {
  cursor: default;
}

.chrome-tab.is-active {
  z-index: 2;
  margin-bottom: -1px;
  padding-bottom: var(--xh-space-0_5);
}

.chrome-tab__divider {
  background: var(--xh-border-default);
  transition: opacity var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.chrome-tab__background-content {
  background: transparent;
  transition: background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-sweep);
}

.chrome-tab__background-before,
.chrome-tab__background-after {
  fill: transparent;
  transition: fill var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

/* 未选中的标签字取正文色的 85%：字形细，用更淡的次要色在换了主题色、底色带色时看不清 */
.chrome-tab__main {
  color: color-mix(in srgb, var(--xh-fg-default) 85%, transparent);
  border-radius: var(--xh-shape-control);
  transition:
    color var(--xh-motion-duration-micro) var(--xh-motion-ease-sweep),
    background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-sweep),
    box-shadow var(--xh-motion-duration-micro) var(--xh-motion-ease-sweep);
}

.chrome-tab__title {
  flex: 1;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.chrome-tab__action {
  margin-inline-start: 8px;
}

.chrome-tab__lock {
  border: 0;
  background: transparent;
  padding: 0;
  color: currentcolor;
  opacity: 0.72;
  transform: scale(1);
  cursor: default;
  transition:
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.tab-item.chrome-tab:hover .chrome-tab__lock,
.tab-item.chrome-tab.is-active .chrome-tab__lock {
  opacity: 0.92;
  transform: scale(1);
}

.tab-item.chrome-tab:hover:not(.is-active) {
  z-index: 2;
  margin-bottom: -1px;
  padding-bottom: var(--xh-space-0_5);
}

.tab-item.chrome-tab:hover:not(.is-active) .chrome-tab__divider {
  opacity: 0;
}

.tab-item.chrome-tab.is-active .chrome-tab__main,
.tab-item.chrome-tab:hover:not(.is-active) .chrome-tab__main {
  color: var(--tab-active-color);
}

.tab-item.chrome-tab.is-active .chrome-tab__background-content {
  background: var(--tab-active-bg);
}

.tab-item.chrome-tab.is-active .chrome-tab__background-before,
.tab-item.chrome-tab.is-active .chrome-tab__background-after {
  fill: var(--tab-active-bg);
}

.tab-item.chrome-tab:hover:not(.is-active) .chrome-tab__background-content {
  background: color-mix(in srgb, var(--xh-bg-brand) 8%, var(--xh-bg-subtle-hover));
}

.tab-item.chrome-tab:hover:not(.is-active) .chrome-tab__background-before,
.tab-item.chrome-tab:hover:not(.is-active) .chrome-tab__background-after {
  fill: color-mix(in srgb, var(--xh-fg-brand) 8%, var(--xh-bg-subtle-hover));
}

.tab-item.chrome-tab.is-active + .tab-item.chrome-tab .chrome-tab__divider,
.tab-item.chrome-tab:hover + .tab-item.chrome-tab .chrome-tab__divider {
  opacity: 0;
}

/* ============ Flat 通用基础 ============ */
.flat-tab {
  font-size: var(--xh-font-size-sm);
  font-weight: var(--xh-font-weight-medium);
  cursor: default;
  color: color-mix(in srgb, var(--xh-fg-default) 85%, transparent);
}

.flat-tab__inner {
  transition:
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.flat-tab__title {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  max-width: 120px;
}

.flat-tab__action {
  margin-inline-start: 8px;
}

.flat-tab__lock {
  border: 0;
  background: transparent;
  padding: 0;
  color: currentcolor;
  opacity: 0.72;
  transform: scale(1);
  cursor: default;
  flex-shrink: 0;
  transition:
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.tab-item.flat-tab:hover .flat-tab__lock,
.tab-item.flat-tab.is-active .flat-tab__lock {
  opacity: 0.92;
  transform: scale(1);
}

/* ---- Plain 风格 ---- */
.flat-tab--plain {
  height: 100%;
}

.flat-tab--plain.has-left-divider {
  border-left: 1px solid var(--xh-border-default);
}

.flat-tab--plain.is-last {
  border-right: 1px solid var(--xh-border-default);
}

.flat-tab--plain:hover:not(.is-active) {
  color: var(--xh-fg-default);
}

.flat-tab--plain:hover:not(.is-active) > .flat-tab__inner {
  background: color-mix(in srgb, var(--xh-bg-brand) 14%, var(--xh-bg-subtle-hover));
}

.flat-tab--plain.is-active {
  color: var(--tab-active-color);
}

.flat-tab--plain.is-active > .flat-tab__inner {
  background: var(--tab-active-bg);
}

/* ---- Card 风格 ---- */
.flat-tab--card {
  height: calc(100% - 4px);
  margin-top: 2px;
  margin-inline-start: 6px;
}

.flat-tab--card > .flat-tab__inner {
  border-radius: var(--xh-shape-control);
  border: 1px solid var(--xh-border-default);
}

.flat-tab--card:hover:not(.is-active) {
  color: var(--xh-fg-default);
}

.flat-tab--card:hover:not(.is-active) > .flat-tab__inner {
  background: color-mix(in srgb, var(--xh-bg-brand) 14%, var(--xh-bg-subtle-hover));
  border-color: color-mix(in srgb, var(--xh-fg-brand) 30%, transparent);
}

.flat-tab--card.is-active {
  color: var(--tab-active-color);
}

.flat-tab--card.is-active > .flat-tab__inner {
  background: var(--tab-active-bg);
  border-color: color-mix(in srgb, var(--tab-active-color) 50%, transparent);
}

/* ---- Brisk 风格 ---- */
.flat-tab--brisk {
  height: 100%;
  position: relative;
}

.flat-tab--brisk.has-left-divider {
  border-left: 1px solid var(--xh-border-default);
}

.flat-tab--brisk.is-last {
  border-right: 1px solid var(--xh-border-default);
}

.flat-tab--brisk::after {
  content: '';
  position: absolute;
  bottom: 0;
  inset-inline-start: 0;
  width: 100%;
  height: 2px;
  background: var(--tab-active-color);
  transform: scaleX(0);
  transform-origin: left;
  transition: transform var(--xh-motion-duration-slide) var(--xh-motion-ease-sweep);
}

.flat-tab--brisk:hover::after,
.flat-tab--brisk.is-active::after {
  transform: scaleX(1);
}

.flat-tab--brisk:hover:not(.is-active) {
  color: var(--xh-fg-default);
}

.flat-tab--brisk:hover:not(.is-active) > .flat-tab__inner {
  background: color-mix(in srgb, var(--xh-bg-brand) 14%, var(--xh-bg-subtle-hover));
}

.flat-tab--brisk.is-active {
  color: var(--tab-active-color);
}

/* 拖拽中的标签（sortable 在被拖那一项上写 data-dragging） */
.tab-item[data-dragging] {
  --xh-sortable-item-opacity-dragging: 0.6;

  z-index: 3;
  cursor: grabbing;
}

/* 分屏合并标签的左右分隔符 */
.split-tab-sep {
  flex-shrink: 0;
  margin: 0 2px;
  opacity: 0.4;
  font-weight: var(--xh-font-weight-regular);
}

/* 标签上的关闭与取消固定：组件库纯图标钮压到 lg 字形档的小圆，前景随标签字色；
   悬停、按下、聚焦环与过渡都由组件库给，这里不在按钮根上写过渡 */
.tab-action-btn {
  --xh-button-h: var(--xh-glyph-size-lg);
  --xh-button-icon-size: var(--xh-glyph-size-xs);
  --xh-button-radius: var(--xh-shape-circle);
  --xh-button-fg: currentcolor;

  flex-shrink: 0;
}
</style>
