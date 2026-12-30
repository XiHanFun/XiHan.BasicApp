<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import { XhButton, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhSortableItem, XhSortableLiveRegion, XhSortableRoot } from '@xihan-ui/vue'
import { computed, nextTick, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import XIconButton from '~/components/common/XIconButton.vue'
import { ensurePinyin, getPinyinIndex, usePinyinReady } from '~/composables/usePinyin'
import { usePageScrollLock } from '~/composables/useScrollLock'
import { Icon } from '~/iconify'
import { useLayoutBridgeStore, useSplitViewStore, useTabbarStore } from '~/stores'
import { useTabClose } from '../composables'

/**
 * 标签总览：铺满视口的玻璃遮罩，把已打开的标签摆成卡片网格，可搜索、跳转、关闭与拖拽排序
 *
 * 布局里常驻一个，标签栏的总览钮与全局快捷键经 layoutBridgeStore 请求，开着时再请求一次即关
 */
defineOptions({ name: 'AppTabOverview' })

const route = useRoute()
const router = useRouter()
const { t, te } = useI18n()
const tabbarStore = useTabbarStore()
const splitViewStore = useSplitViewStore()
const layoutBridgeStore = useLayoutBridgeStore()
const { closeTabs } = useTabClose()
const pinyinReady = usePinyinReady()

const visible = ref(false)
const keyword = ref('')
const activeIndex = ref(0)
const inputRef = ref<HTMLInputElement | null>(null)
const gridHostRef = ref<{ $el?: HTMLElement } | null>(null)
/** 网格的根节点。ref 落在组件上得到的是实例，键盘导航要的是它渲染出的那个元素 */
const gridRef = computed<HTMLElement | null>(() => gridHostRef.value?.$el ?? null)

// 总览铺满视口期间背后的内容不该还能滚
usePageScrollLock(visible)

/** 标题是 i18n 键就翻译，不是原样显示 */
function tr(title: string): string {
  return te(title)
    ? t(title)
    : title
}

/** 没有图标的给文件图标，没带图标集前缀的按 lucide 认 */
function resolveIcon(icon?: string): string {
  if (!icon) {
    return 'lucide:file'
  }
  return icon.includes(':')
    ? icon
    : `lucide:${icon}`
}

interface OverviewCard {
  key: string
  path: string
  title: string
  icon: string
  pinned: boolean
  closable: boolean
  active: boolean
  /** 分屏锚定标签的副标题（合并展示） */
  splitWith?: string
}

/** 卡片源：隐藏被合并的分屏副标签；锚定标签合并展示双标题 */
const cards = computed<OverviewCard[]>(() =>
  tabbarStore.tabs
    .filter(tab => !splitViewStore.isMergedTab(tab.path))
    .map((tab) => {
      let splitWith: string | undefined
      if (splitViewStore.isSplitTab(tab.path)) {
        const right = tabbarStore.tabs.find(item => item.path === splitViewStore.rightPath)
        splitWith = right
          ? tr(right.title)
          : undefined
      }
      return {
        key: tab.path,
        path: tab.path,
        title: tr(tab.title),
        icon: resolveIcon(tab.meta?.icon as string | undefined),
        pinned: Boolean(tab.pinned),
        closable: tab.closable,
        active: route.fullPath === tab.path,
        splitWith,
      }
    }),
)

/** 搜索过滤：标题 / 路径 / 拼音全拼 / 首字母 */
const filteredCards = computed<OverviewCard[]>(() => {
  void pinyinReady.value
  const q = keyword.value.trim().toLowerCase()
  if (!q) {
    return cards.value
  }
  return cards.value.filter((card) => {
    if (card.title.toLowerCase().includes(q) || card.path.toLowerCase().includes(q)) {
      return true
    }
    const idx = getPinyinIndex(card.title)
    return !!idx && (idx.full.includes(q) || idx.initials.includes(q))
  })
})

// 搜索词变了，选中回到第一张
watch(keyword, () => {
  activeIndex.value = 0
})

// ── 打开 / 关闭 ──────────────────────────────────────────────────
/** 打开总览：清掉上次的搜索词，焦点落到搜索框 */
function open(): void {
  visible.value = true
  keyword.value = ''
  // 默认选中当前激活标签
  activeIndex.value = Math.max(0, cards.value.findIndex(card => card.active))
  void ensurePinyin()
  void nextTick(() => inputRef.value?.focus())
}

/** 关闭总览 */
function close(): void {
  visible.value = false
}

// 每请求一次就在开与关之间切换
watch(
  () => layoutBridgeStore.tabOverviewVersion,
  () => {
    if (visible.value) {
      close()
    }
    else {
      open()
    }
  },
)

// ── 交互 ─────────────────────────────────────────────────────────
/** 跳到卡片对应的标签并关闭总览 */
function jumpTo(card: OverviewCard): void {
  close()
  tabbarStore.setActiveTab(card.path)
  if (route.fullPath !== card.path) {
    void router.push(card.path)
  }
}

/** 关掉一张卡片对应的标签，固定等不可关闭的不动 */
async function closeTab(card: OverviewCard, e?: Event): Promise<void> {
  e?.stopPropagation()
  // 关正在看的标签要离开那个页面，页面可能弹确认框，而总览的层级比对话框高、会盖住它：先收起总览
  if (card.active) {
    close()
  }
  await closeTabs('self', card.path)
  // 少了一张卡片，别让选中位置越界
  activeIndex.value = Math.min(activeIndex.value, Math.max(0, filteredCards.value.length - 1))
}

/** 拖拽排序（仅未过滤时启用，避免子集排序歧义）；固定/非固定不互换 */
const dragEnabled = computed(() => keyword.value.trim() === '')
/** 拖拽落定后保存新的顺序 */
function onSort(details: { from: number, to: number }): void {
  const list = filteredCards.value
  const move = details
  // 固定的与非固定的不能互换位置，跨界的拖放不作数
  if (list[move.from]?.pinned !== list[move.to]?.pinned) {
    return
  }
  const from = list[move.from]
  const to = list[move.to]
  if (from && to && from.path !== to.path) {
    tabbarStore.moveTab(from.path, to.path)
  }
}

// ── 键盘导航：↑↓ 按列步进、←→ 线性、Enter 跳转、Esc 关闭 ──────────
/** 网格此刻一行有几张：与第一张等高的算同一行；上下键按它换行 */
function columnsCount(): number {
  const grid = gridRef.value
  if (!grid) {
    return 1
  }
  const items = [
    ...grid.querySelectorAll<HTMLElement>('[data-overview-card]'),
  ]
  if (items.length <= 1) {
    return 1
  }
  const firstTop = items[0]!.offsetTop
  let count = 0
  for (const item of items) {
    if (item.offsetTop !== firstTop) {
      break
    }
    count++
  }
  return Math.max(1, count)
}

/** 键盘选中挪动若干张，到头为止，并滚进可视区 */
function moveActive(delta: number): void {
  const max = filteredCards.value.length - 1
  if (max < 0) {
    return
  }
  activeIndex.value = Math.min(max, Math.max(0, activeIndex.value + delta))
  void nextTick(() => {
    gridRef.value
      ?.querySelectorAll<HTMLElement>('[data-overview-card]')[activeIndex.value]
      ?.scrollIntoView({ block: 'nearest' })
  })
}

/** 总览里的键盘操作：方向键选卡片、回车跳转、Esc 关闭；只挂在最外层，搜索框与卡片上的按键冒泡上来 */
function onKeydown(e: KeyboardEvent): void {
  if (e.key === 'Escape') {
    e.preventDefault()
    close()
    return
  }
  if (e.key === 'Enter') {
    // 焦点在关闭钮上：回车按的是那个钮，不跳转
    if ((e.target as HTMLElement).closest('button'))
      return
    e.preventDefault()
    const card = filteredCards.value[activeIndex.value]
    if (card) {
      jumpTo(card)
    }
    return
  }
  if (e.key === 'ArrowDown') {
    e.preventDefault()
    moveActive(columnsCount())
  }
  else if (e.key === 'ArrowUp') {
    e.preventDefault()
    moveActive(-columnsCount())
  }
  // 有搜索词时左右键留给输入框移动光标
  else if (e.key === 'ArrowRight' && !keyword.value) {
    e.preventDefault()
    moveActive(1)
  }
  else if (e.key === 'ArrowLeft' && !keyword.value) {
    e.preventDefault()
    moveActive(-1)
  }
}
</script>

<template>
  <Teleport to="body">
    <Transition name="tab-ov">
      <div v-if="visible" class="tab-ov" @click.self="close" @keydown="onKeydown">
        <div class="tab-ov__panel">
          <!-- 头部：标题 + 搜索 + 关闭 -->
          <div class="tab-ov__head">
            <span class="tab-ov__title">
              {{ t('tabbar.overview') }}
              <span class="tab-ov__count">{{ filteredCards.length }}</span>
            </span>
            <div class="tab-ov__search">
              <Icon icon="lucide:search" width="14" height="14" class="opacity-50" />
              <input
                ref="inputRef"
                v-model="keyword"
                class="tab-ov__input"
                :placeholder="t('tabbar.overview_search')"
                spellcheck="false"
              >
            </div>
            <XIconButton icon="lucide:x" :label="t('tabbar.close')" class="tab-ov__close-btn" @click="close" />
          </div>

          <!-- 卡片网格 -->
          <XhSortableRoot
            ref="gridHostRef"
            :ids="filteredCards.map(c => c.path)"
            orientation="both"
            :disabled="!dragEnabled"
            class="tab-ov__grid"
            style="--xh-sortable-gap: 0"
            @sort="onSort"
          >
            <XhSortableItem
              v-for="(card, index) in filteredCards"
              :key="card.path"
              :item-id="card.path"
              data-overview-card="true"
              class="tab-ov-card"
              :class="{ 'is-active': card.active, 'is-focused': index === activeIndex }"
              :style="{ animationDelay: `${Math.min(index * 18, 240)}ms` }"
              role="button"
              tabindex="0"
              @click="jumpTo(card)"
              @mousemove="activeIndex = index"
              @keydown.enter.self.stop.prevent="jumpTo(card)"
            >
              <span class="tab-ov-card__icon">
                <Icon :icon="card.splitWith ? 'lucide:columns-2' : card.icon" width="22" height="22" />
              </span>
              <span class="tab-ov-card__title" :title="card.splitWith ? `${card.title} | ${card.splitWith}` : card.title">
                {{ card.title }}<template v-if="card.splitWith"> | {{ card.splitWith }}</template>
              </span>
              <span class="tab-ov-card__path">{{ card.path }}</span>
              <span v-if="card.pinned" class="tab-ov-card__pin">
                <Icon icon="lucide:pin" width="11" height="11" />
              </span>
              <!-- 悬停或聚焦卡片才露出：显隐与定位落在外层，不在组件库按钮的根上写过渡 -->
              <span v-if="card.closable" class="tab-ov-card__close">
                <XhButton variant="ghost" size="sm" icon-only class="x-icon-btn tab-ov-card__close-btn" :aria-label="t('tabbar.close')" @click="(e: MouseEvent) => closeTab(card, e)">
                  <Icon icon="lucide:x" />
                </XhButton>
              </span>
            </XhSortableItem>

            <XhEmptyStateRoot v-if="!filteredCards.length" class="tab-ov__empty">
              <XhEmptyStateIndicator>
                <Icon :icon="keyword.trim() ? 'lucide:search-x' : 'lucide:app-window'" width="28" height="28" />
              </XhEmptyStateIndicator>
              <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
              <XhEmptyStateDescription>{{ t('tabbar.overview_empty') }}</XhEmptyStateDescription>
            </XhEmptyStateRoot>

            <XhSortableLiveRegion />
          </XhSortableRoot>

          <!-- 底部提示 -->
          <div class="tab-ov__footer">
            <span><kbd>↑↓←→</kbd> {{ t('header.search.footer.select') }}</span>
            <span><kbd>↵</kbd> {{ t('header.search.footer.open') }}</span>
            <span><kbd>esc</kbd> {{ t('header.search.footer.close') }}</span>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<style scoped>
.tab-ov {
  position: fixed;
  inset: 0;
  z-index: 2450;
  display: flex;
  justify-content: center;
  align-items: flex-start;
  padding: 0 var(--xh-space-6) var(--xh-space-6);
  /* 遮罩与组件库对话框同一层（自带 alpha，深浅两态都是暗的）；落在遮罩上的字、钮与键帽一律取「暗色衬底上的前景」，
     半透明的那几块按它兑透明 */
  --tab-ov-ink: var(--xh-fg-on-media-chrome);

  background: var(--xh-bg-overlay);
  /* 压暗层自带底色，只取统一的玻璃模糊（ui.css 的 --app-glass-backdrop） */
  -webkit-backdrop-filter: var(--app-glass-backdrop);
  backdrop-filter: var(--app-glass-backdrop);
  overflow-y: auto;
}

.tab-ov__panel {
  width: min(96vw, 1080px);
  margin-block-start: 8vh;
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.tab-ov__head {
  display: flex;
  align-items: center;
  gap: var(--xh-space-3);
}

.tab-ov__title {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-2);
  font-size: var(--xh-font-size-lg);
  font-weight: var(--xh-font-weight-semibold);
  color: var(--tab-ov-ink);
  text-shadow: 0 1px 8px var(--xh-bg-media-chrome);
  white-space: nowrap;
}

.tab-ov__count {
  min-width: 22px;
  padding: var(--xh-space-0_5) var(--xh-space-1_5);
  border-radius: var(--xh-shape-pill);
  background: color-mix(in oklab, var(--tab-ov-ink) 18%, transparent);
  font-size: var(--xh-font-size-xs);
  font-weight: var(--xh-font-weight-semibold);
  text-align: center;
}

.tab-ov__search {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  flex: 1;
  max-width: 360px;
  height: 36px;
  padding: 0 var(--xh-space-3);
  border-radius: var(--xh-shape-pill);
  background: color-mix(in srgb, var(--xh-bg-surface) 92%, transparent);
  border: 1px solid var(--xh-border-default);
}

.tab-ov__input {
  flex: 1;
  min-width: 0;
  height: 100%;
  border: none;
  outline: none;
  background: transparent;
  color: var(--xh-fg-default);
  font-size: var(--xh-font-size-md);
}

.tab-ov__grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(180px, 1fr));
  gap: var(--xh-space-3);
}

/* 卡片 */
.tab-ov-card {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1_5);
  padding: var(--xh-space-4) var(--xh-space-3) var(--xh-space-3);
  border-radius: calc(var(--xh-shape-control) * 2);
  background: var(--xh-bg-surface);
  border: 1.5px solid var(--xh-border-default);
  cursor: pointer;
  user-select: none;
  transition:
    transform var(--xh-motion-duration-nudge) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    box-shadow var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
  animation: tab-ov-card-in var(--xh-motion-duration-slide) var(--xh-motion-ease-enter-strong) both;
}

.tab-ov-card:hover,
.tab-ov-card.is-focused {
  transform: translateY(-3px);
  border-color: color-mix(in srgb, var(--xh-fg-brand) 55%, transparent);
  box-shadow: 0 10px 28px color-mix(in srgb, var(--xh-fg-default) 14%, transparent);
}

.tab-ov-card.is-active {
  border-color: var(--xh-fg-brand);
  box-shadow: 0 0 0 2px color-mix(in srgb, var(--xh-fg-brand) 25%, transparent);
}

.tab-ov-card__icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 42px;
  height: 42px;
  border-radius: var(--xh-shape-sheet);
  background: color-mix(in srgb, var(--xh-fg-brand) 10%, transparent);
  color: var(--xh-fg-brand);
}

.tab-ov-card__title {
  font-size: var(--xh-font-size-md);
  font-weight: var(--xh-font-weight-semibold);
  color: var(--xh-fg-default);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.tab-ov-card__path {
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.tab-ov-card__pin {
  position: absolute;
  top: 10px;
  inset-inline-end: 12px;
  color: var(--xh-fg-muted);
}

.tab-ov-card:hover .tab-ov-card__close,
.tab-ov-card.is-focused .tab-ov-card__close,
.tab-ov-card__close:focus-within {
  opacity: 1;
}

/* 拖拽中 */
.tab-ov-card[data-dragging] {
  z-index: 2;
  opacity: 0.6;
  cursor: grabbing;
}

/* 空态整行占满网格；文字与图标改亮色，落在暗色遮罩上保持可读 */
.tab-ov__empty {
  grid-column: 1 / -1;
  padding: var(--xh-space-6) 0;

  --xh-empty-state-title-fg: var(--tab-ov-ink);
  --xh-empty-state-description-fg: color-mix(in oklab, var(--tab-ov-ink) 70%, transparent);
  --xh-empty-state-indicator-fg: color-mix(in oklab, var(--tab-ov-ink) 60%, transparent);
}

.tab-ov__footer {
  display: flex;
  gap: var(--xh-space-4);
  justify-content: center;
  font-size: var(--xh-font-size-xs);
  color: color-mix(in oklab, var(--tab-ov-ink) 65%, transparent);
}

.tab-ov__footer kbd {
  padding: var(--xh-space-0_5) var(--xh-space-1);
  margin-inline-end: 3px;
  border-radius: var(--xh-shape-inset);
  background: color-mix(in oklab, var(--tab-ov-ink) 16%, transparent);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-xs);
}

/* 进出场 */
.tab-ov-enter-active {
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.tab-ov-leave-active {
  transition: opacity var(--xh-motion-duration-exit) var(--xh-motion-ease-exit);
}

.tab-ov-enter-from,
.tab-ov-leave-to {
  opacity: 0;
}

@keyframes tab-ov-card-in {
  from {
    opacity: 0;
    transform: translateY(14px) scale(0.94);
  }
}

/* 总览右上角的关闭钮：组件库纯图标钮，推到这一行末尾 */
.tab-ov__close-btn {
  margin-inline-start: auto;
}

/* 卡片角上的关闭：外层定位、悬停露出 */
.tab-ov-card__close {
  position: absolute;
  inset-block-start: var(--xh-space-2);
  inset-inline-end: var(--xh-space-2);
  display: inline-flex;
  opacity: 0;
  transition: opacity var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

/* 组件库纯图标钮压小一档：盒取 lg 字形档、字形取 xs 档，经按钮的公开槽给 */
.tab-ov-card__close-btn {
  --xh-button-h: var(--xh-glyph-size-lg);
  --xh-button-icon-size: var(--xh-glyph-size-xs);
}
</style>
