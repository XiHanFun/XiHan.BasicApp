<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { TabItem } from '~/types'
import { useDebounceFn } from '@vueuse/core'
import { resolveMotionPreference } from '@xihan-ui/motion'
import { XhButton, XhSortableLiveRegion, XhSortableRoot } from '@xihan-ui/vue'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { GLOBAL_HOTKEYS } from '~/composables/useGlobalShortcuts'
import { usePlatform } from '~/composables/usePlatform'
import { useContentMaximize, useRefresh } from '~/hooks'
import { Icon } from '~/iconify'
import { useAppStore, useFavoritesStore, useGuideStore, useLayoutBridgeStore, useSplitViewStore, useTabbarPreferences, useTabbarStore } from '~/stores'
import {
  buildTabContextOptions,
  flyToFavorites,
  getTabByPath,
  openTabInNewWindow,
} from '../composables'
import TabbarContextMenu from './tabbar/TabbarContextMenu.vue'
import TabbarTabItem from './tabbar/TabbarTabItem.vue'

/**
 * 标签栏：已打开页面的标签，右端是页面引导、更多、标签总览、刷新与最大化
 *
 * 右键标签与「更多」钮打开同一份菜单（关闭、固定、分屏、收藏、新窗口打开等）；拖拽排序时固定与非固定的标签不互换
 * 并进分屏的右侧标签不单独出现，由锚定标签显示成双标题；分屏两侧任一标签不在了就收起分屏
 */
defineOptions({ name: 'AppTabbar' })

const route = useRoute()
const router = useRouter()
const { t, te } = useI18n()
const appStore = useAppStore()
const tabbarPreferences = useTabbarPreferences()
const tabbarStore = useTabbarStore()
const favoritesStore = useFavoritesStore()
const splitViewStore = useSplitViewStore()
const layoutBridgeStore = useLayoutBridgeStore()
/** 页面引导：当前页登记了引导才出入口 */
const guideStore = useGuideStore()
const { formatShortcut } = usePlatform()
// 标签总览按钮 title 里的键位提示，键位取自全局快捷键声明
const tabOverviewShortcut = formatShortcut(GLOBAL_HOTKEYS.tabOverview.join('+'))

// 隐藏被合并到右侧分屏的标签（视为已并入分屏锚定标签）
const visibleTabs = computed(() => tabbarStore.tabs.filter(tab => !splitViewStore.isMergedTab(tab.path)))
const localizedTabs = computed(() => {
  return visibleTabs.value.map((tab) => {
    const translated = te(tab.title)
      ? t(tab.title)
      : tab.title
    // 分屏锚定标签：视觉合并为「左icon 左标题 | 右icon 右标题」（顺序跟随视觉反转）
    if (splitViewStore.isSplitTab(tab.path)) {
      const right = tabbarStore.tabs.find(item => item.path === splitViewStore.rightPath)
      if (right) {
        const rightTitle = te(right.title)
          ? t(right.title)
          : right.title
        const rightIcon = right.meta?.icon as string | undefined
        const anchorIcon = tab.meta?.icon as string | undefined
        const rev = splitViewStore.reversed
        return {
          ...tab,
          meta: {
            ...tab.meta,
            icon: rev ? rightIcon : anchorIcon,
          },
          displayTitle: rev ? rightTitle : translated,
          splitRight: {
            title: rev ? translated : rightTitle,
            icon: rev ? anchorIcon : rightIcon,
          },
        }
      }
    }
    return {
      ...tab,
      displayTitle: translated,
    }
  })
})
const { contentIsMaximize: isContentMaximized, toggleMaximize } = useContentMaximize()
const { refresh: refreshCurrentTab } = useRefresh()
const contextMenuVisible = ref(false)
const contextMenuX = ref(0)
const contextMenuY = ref(0)
const contextTabPath = ref('')
const contextTabClosable = ref(false)
const contextTabPinned = ref(false)
// 收藏「飞入」动画的起点矩形（右键时捕获被点中标签的 DOM 位置）
const contextTabRect = ref<DOMRect | null>(null)
const scrollViewportRef = ref<HTMLElement | null>(null)

// ---- 溢出滚动按钮 ----
const showScrollBtn = ref(false)
const scrollAtLeft = ref(true)
const scrollAtRight = ref(false)
let resizeObserver: null | ResizeObserver = null
let mutationObserver: null | MutationObserver = null

const tabThemeVars = computed(() => {
  const color = appStore.themeColor
  return {
    '--tab-active-color': color,
    '--tab-active-bg': `color-mix(in srgb, ${color} 18%, hsl(var(--background)))`,
  }
})
const contextMenuOptions = computed(() => {
  // 分屏子菜单候选：其它已打开标签（排除被右键的标签自身）
  const splitTargets = localizedTabs.value
    .filter(tab => tab.path !== contextTabPath.value)
    .map(tab => ({ path: tab.path, title: tab.displayTitle }))
  return buildTabContextOptions({
    path: contextTabPath.value,
    closable: contextTabClosable.value,
    pinned: contextTabPinned.value,
    favorited: favoritesStore.has(contextTabPath.value),
    favoritesEnabled: appStore.widgetFavorites,
    isSplitTab: splitViewStore.isSplitTab(contextTabPath.value),
    splitEnabled: splitViewStore.canSplit,
    splitTargets,
    tabs: visibleTabs.value,
    isContentMaximized: isContentMaximized.value,
    t,
  })
})

/** 切到某个标签，已经在那一页就只更新选中 */
function handleJump(path: string) {
  tabbarStore.setActiveTab(path)
  if (route.fullPath !== path) {
    router.push(path)
  }
}

/** 点标签上的关闭钮；关的是当前页就跳到接替它的标签 */
function handleClose(path: string, e: MouseEvent) {
  e.stopPropagation()
  // 关闭分屏锚定标签 → 一并关闭分屏（右标签随后恢复可见，再被本次关闭逻辑处理）
  if (splitViewStore.isSplitTab(path)) {
    splitViewStore.close()
  }
  tabbarStore.removeTab(path)
  if (route.fullPath === path) {
    router.push(tabbarStore.activeTab)
  }
}

/** 关掉其余标签；当前页可能也在其中，跳到留下的这一个 */
function handleCloseOthers(path: string) {
  tabbarStore.closeOthers(path)
  if (route.fullPath !== path) {
    router.push(path)
  }
}

/** 执行一次批量关闭；正在看的页面的标签也在其中时，跳到接替它的标签 */
function closeBatch(close: () => void) {
  // 当前页可能本来就没有标签，那就不算被关掉
  const wasOpen = Boolean(getTabByPath(tabbarStore.tabs, route.fullPath))
  close()
  if (wasOpen && !getTabByPath(tabbarStore.tabs, route.fullPath)) {
    router.push(tabbarStore.activeTab)
  }
}

/** 右键菜单与「更多」菜单各项的动作，都作用在 tabPath 那个标签上 */
function handleContextMenuSelect(key: string, tabPath: string) {
  // 分屏：选择某个已打开标签 → 与当前标签合并为分屏（左=当前标签，右=所选标签）
  if (key.startsWith('split:')) {
    const right = key.slice('split:'.length)
    splitViewStore.open(tabPath, right)
    tabbarStore.setActiveTab(tabPath)
    if (route.fullPath !== tabPath) {
      router.push(tabPath)
    }
    return
  }
  switch (key) {
    case 'close':
      tabbarStore.removeTab(tabPath)
      // 关的是当前页，跳到接替它的标签
      if (route.fullPath === tabPath) {
        router.push(tabbarStore.activeTab)
      }
      break
    case 'closeLeft':
      closeBatch(() => tabbarStore.closeLeft(tabPath))
      break
    case 'closeRight':
      closeBatch(() => tabbarStore.closeRight(tabPath))
      break
    case 'closeOthers':
      handleCloseOthers(tabPath)
      break
    case 'closeAll':
      // 不可关闭的会留下，跳到留下的第一个，一个都没有就回首页
      tabbarStore.closeAll()
      router.push(tabbarStore.activeTab)
      break
    case 'pin':
      tabbarStore.togglePin(tabPath)
      break
    case 'maximize':
      toggleMaximize()
      break
    case 'reload':
      // 让那个标签的页面重建；不在那一页的顺便切过去
      tabbarStore.refreshTab(tabPath)
      if (route.fullPath !== tabPath) {
        router.push(tabPath)
      }
      break
    case 'open':
      openTabInNewWindow(tabPath)
      break
    case 'splitClose':
      splitViewStore.close()
      break
    case 'favorite': {
      const target = getTabByPath(visibleTabs.value, tabPath)
      // 收藏要带上标题与图标，标签已经不在就算了
      if (!target) {
        break
      }
      const wasFavorited = favoritesStore.has(tabPath)
      favoritesStore.toggle({
        key: tabPath,
        path: tabPath,
        title: target.title,
        icon: target.meta?.icon as string | undefined,
      })
      // 仅「新增收藏」时播放飞入动画（取消收藏不播）
      if (!wasFavorited) {
        flyToFavorites(contextTabRect.value, {
          label: te(target.title)
            ? t(target.title)
            : target.title,
        })
      }
      break
    }
  }
}

/** 右键标签：记下点的是哪一个，在指针处打开菜单 */
function openContextMenu(e: MouseEvent, tab: TabItem) {
  e.preventDefault()
  contextTabPath.value = tab.path
  contextTabClosable.value = tab.closable
  contextTabPinned.value = Boolean(tab.pinned)
  // 捕获被右键的标签 DOM 矩形，作为「飞入收藏夹」动画起点
  const tabEl = (e.target as HTMLElement | null)?.closest('[data-tab-item]') as HTMLElement | null
  contextTabRect.value = tabEl?.getBoundingClientRect() ?? null
  contextMenuX.value = e.clientX
  contextMenuY.value = e.clientY
  contextMenuVisible.value = true
}

// 工具栏「网格」按钮：打开当前选中标签的上下文菜单（与右键标签一致），而非罗列已打开标签
function openActiveTabMenu(e: MouseEvent) {
  const activeTab = getTabByPath(visibleTabs.value, route.fullPath)
  if (!activeTab) {
    return
  }
  contextTabPath.value = activeTab.path
  contextTabClosable.value = activeTab.closable
  contextTabPinned.value = Boolean(activeTab.pinned)
  // 菜单与收藏「飞入」动画都以按钮自身矩形为锚点
  const btnRect = (e.currentTarget as HTMLElement | null)?.getBoundingClientRect() ?? null
  contextTabRect.value = btnRect
  contextMenuX.value = btnRect ? btnRect.right : e.clientX
  contextMenuY.value = btnRect
    ? btnRect.bottom + 4
    : e.clientY
  contextMenuVisible.value = true
}

/** 菜单里选了一项：对打开菜单时记下的标签执行，再收起菜单 */
function handleDropdownSelect(key: string) {
  if (!contextTabPath.value) {
    return
  }
  handleContextMenuSelect(key, contextTabPath.value)
  contextMenuVisible.value = false
}

/** 中键关闭标签，不可关闭的不动 */
function handleMiddleClose(path: string) {
  const target = getTabByPath(visibleTabs.value, path)
  if (!target || !target.closable) {
    return
  }
  tabbarStore.removeTab(path)
  if (route.fullPath === path) {
    router.push(tabbarStore.activeTab)
  }
}

// ---- 标签入场 / 离场动画（JS hooks + 内联 transition，绕开 scoped CSS 跨组件边界问题） ----
// 流程：@before-enter 设初始态 → @enter 强制 reflow + 设 transition 动到终态
// 时长与曲线取组件库的语义令牌：入场整段走 slide（减弱动效下 1ms，直接出现）；
// 离场是「列表移除」，淡出走 exit（减弱动效下仍保留 120ms），位移量取幅度令牌 distance-lg——
// 减弱动效下它归零，只剩淡出。不能把位移挂在 enter / exit 时长上：这两支在减弱动效下不降到 1ms，标签照样滑
// 下面两个毫秒数只用作兜底定时器的上限
const TAB_ENTER = 'var(--xh-motion-duration-slide) var(--xh-motion-ease-enter-strong)'
const TAB_LEAVE = 'var(--xh-motion-duration-exit) var(--xh-motion-ease-exit)'
const TAB_SHIFT = 'translateX(calc(-1 * var(--xh-motion-distance-lg)))'
// 离场同时把宽度收到 0，右边的标签跟着平移过去，不在淡出结束时一下跳位；几何走 move，减弱动效下 1ms
// chrome 风格靠负的右外边距叠放，它也一起收到 0，否则移除那一刻右邻会弹回这段叠放量
const TAB_COLLAPSE = 'var(--xh-motion-duration-move) var(--xh-motion-ease-continuous)'
const TAB_ENTER_DURATION = 320
const TAB_LEAVE_DURATION = 200

/** 给标签写内联样式 */
function setTabStyle(el: HTMLElement, styles: Partial<CSSStyleDeclaration>) {
  Object.assign(el.style, styles)
}

/** 撤掉动画期间写的内联样式，交还给样式表 */
function clearTabTransition(el: HTMLElement) {
  setTabStyle(el, {
    transition: '',
    opacity: '',
    transform: '',
    width: '',
    minWidth: '',
    marginRight: '',
    overflow: '',
  })
}

/**
 * 等这枚标签自己列出的几项过渡都走完再收尾，超时兜底只收一次
 * 子元素的过渡结束也会冒泡，只认本元素：减弱动效下位移与宽度 1ms 就结束，淡变还在走
 */
function afterOwnTransitions(el: HTMLElement, properties: string[], timeoutMs: number, finish: () => void) {
  const listening = new AbortController()
  const timer = setTimeout(settle, timeoutMs)
  const pending = new Set(properties)
  // 自己的过渡结束一项划掉一项，划完才收尾
  el.addEventListener('transitionend', (event) => {
    if (event.target === el && pending.delete(event.propertyName) && pending.size === 0) {
      settle()
    }
  }, { signal: listening.signal })

  /** 收尾：先撤掉兜底计时与监听，保证只走一次 */
  function settle() {
    clearTimeout(timer)
    listening.abort()
    finish()
  }
}

/** 入场起点：透明，并往前偏一小段 */
function onTabBeforeEnter(el: Element) {
  setTabStyle(el as HTMLElement, { opacity: '0', transform: TAB_SHIFT })
}

/** 入场：滑到原位并淡入 */
function onTabEnter(el: Element, done: () => void) {
  const htmlEl = el as HTMLElement
  // 读一次尺寸，逼浏览器先认下起点，后面的过渡才会播
  void htmlEl.offsetHeight
  setTabStyle(htmlEl, {
    transition: `opacity ${TAB_ENTER}, transform ${TAB_ENTER}`,
    opacity: '1',
    transform: 'translateX(0px)',
  })
  /** 入场走完：撤掉内联样式并通知 Vue */
  const cleanup = () => {
    clearTabTransition(htmlEl)
    done()
  }
  afterOwnTransitions(htmlEl, ['opacity'], TAB_ENTER_DURATION + 40, cleanup)
}

/** 离场起点：停在原位 */
function onTabBeforeLeave(el: Element) {
  setTabStyle(el as HTMLElement, { opacity: '1', transform: 'translateX(0px)' })
}

/** 离场：淡出、滑开，同时宽度收到 0，后面的标签跟着补上来 */
function onTabLeave(el: Element, done: () => void) {
  const htmlEl = el as HTMLElement
  // 宽度先定成此刻的像素值，从 auto 过渡不起来
  setTabStyle(htmlEl, { width: `${htmlEl.getBoundingClientRect().width}px`, minWidth: '0', overflow: 'hidden' })
  void htmlEl.offsetHeight
  setTabStyle(htmlEl, {
    transition: `opacity ${TAB_LEAVE}, transform ${TAB_LEAVE}, width ${TAB_COLLAPSE}, margin-right ${TAB_COLLAPSE}`,
    opacity: '0',
    transform: TAB_SHIFT,
    width: '0px',
    marginRight: '0px',
  })
  afterOwnTransitions(htmlEl, ['opacity', 'width'], TAB_LEAVE_DURATION + 40, done)
}

/** 入场中途被打断（刚开就关）：撤掉内联样式 */
function onTabEnterCancelled(el: Element) {
  clearTabTransition(el as HTMLElement)
}

/** 离场中途被打断（标签又回来了）：撤掉内联样式，恢复原样 */
function onTabLeaveCancelled(el: Element) {
  clearTabTransition(el as HTMLElement)
}

/**
 * 拖拽结束：按路径提交新顺序
 * 固定标签（pinned）在 TabbarTabItem 中已被禁用拖拽，此处再以数据校验「固定 / 非固定不互换」，保证最终顺序不破坏约束
 */
function onTabSort(move: { from: number, to: number }) {
  const tabs = localizedTabs.value
  if (Boolean(tabs[move.from]?.pinned) !== Boolean(tabs[move.to]?.pinned)) {
    return
  }
  const from = tabs[move.from]
  const to = tabs[move.to]
  if (from && to && from.path !== to.path) {
    tabbarStore.moveTab(from.path, to.path)
  }
}

// ---- 滚动按钮逻辑 ----

/** 标签排不下时才出左右箭头 */
function calcShowScrollBtn() {
  const vp = scrollViewportRef.value
  if (!vp)
    return
  showScrollBtn.value = vp.scrollWidth > vp.clientWidth
}

/** 看两端还有没有可滚的距离，滚到头的一侧箭头置灰 */
function updateScrollEdge() {
  const vp = scrollViewportRef.value
  if (!vp)
    return
  scrollAtLeft.value = vp.scrollLeft <= 0
  scrollAtRight.value = vp.scrollLeft + vp.clientWidth >= vp.scrollWidth - 1
}

/** 标签栏宽度变化后重算箭头，并把当前标签滚回可视区 */
const debouncedCalc = useDebounceFn(() => {
  calcShowScrollBtn()
  scrollToActive()
}, 80)

const debouncedEdge = useDebounceFn(updateScrollEdge, 80)

/** 减少动效时改为瞬时滚动 */
function scrollBehavior(): ScrollBehavior {
  return resolveMotionPreference() === 'reduce'
    ? 'instant'
    : 'smooth'
}

/** 点箭头滚一屏，留 distance 像素与上一屏重叠 */
function scrollDirection(dir: 'left' | 'right', distance = 150) {
  const vp = scrollViewportRef.value
  if (!vp)
    return
  vp.scrollBy({
    behavior: scrollBehavior(),
    left: dir === 'left'
      ? -(vp.clientWidth - distance)
      : +(vp.clientWidth - distance),
  })
}

/** 把当前标签滚进可视区，排得下时不用滚 */
async function scrollToActive() {
  const vp = scrollViewportRef.value
  if (!vp)
    return
  await nextTick()
  if (vp.clientWidth >= vp.scrollWidth)
    return
  // 等下一帧再找：刚切换的标签这时才标上选中
  requestAnimationFrame(() => {
    const activeEl = vp.querySelector('.is-active') as HTMLElement | null
    activeEl?.scrollIntoView({
      behavior: scrollBehavior(),
      inline: 'nearest',
    })
  })
}

/** 滚轮横向滚动标签；偏好里关掉时不拦，让外面照常滚 */
function handleTabsWheel(e: WheelEvent) {
  const vp = scrollViewportRef.value
  if (!vp)
    return
  if (appStore.tabbarScrollResponse) {
    e.preventDefault()
    vp.scrollBy({
      left: e.deltaY !== 0
        ? e.deltaY * 3
        : e.deltaX * 3,
    })
  }
}

/** 量一次箭头状态，并盯住宽度与标签数量的变化；重复调用先撤掉上一次的 */
function initScrollObservers() {
  const vp = scrollViewportRef.value
  if (!vp)
    return

  calcShowScrollBtn()
  updateScrollEdge()

  resizeObserver?.disconnect()
  resizeObserver = new ResizeObserver(debouncedCalc)
  resizeObserver.observe(vp)

  let prevCount = vp.querySelectorAll('[data-tab-item]').length
  mutationObserver?.disconnect()
  mutationObserver = new MutationObserver(() => {
    // 多了标签就滚到当前的，数量变了就重算箭头；只是换位置的不处理
    const count = vp.querySelectorAll('[data-tab-item]').length
    if (count > prevCount)
      scrollToActive()
    if (count !== prevCount)
      calcShowScrollBtn()
    prevCount = count
  })
  mutationObserver.observe(vp, { childList: true, subtree: true })
}

// 挂载：等标签渲染出来再量，并接上滚动与滚轮
onMounted(async () => {
  await nextTick()
  initScrollObservers()
  scrollViewportRef.value?.addEventListener('scroll', debouncedEdge, { passive: true })
  scrollViewportRef.value?.addEventListener('wheel', handleTabsWheel, { passive: false })
})

// 卸载：撤掉观察与监听
onBeforeUnmount(() => {
  resizeObserver?.disconnect()
  mutationObserver?.disconnect()
  scrollViewportRef.value?.removeEventListener('scroll', debouncedEdge)
  scrollViewportRef.value?.removeEventListener('wheel', handleTabsWheel)
})

// 换了标签样式，尺寸跟着变，重新量并重新观察
watch(() => appStore.tabbarStyle, () => {
  nextTick(() => {
    initScrollObservers()
  })
})

// 换了页面，把它的标签滚进可视区
watch(() => route.fullPath, () => {
  nextTick(scrollToActive)
})

// 分屏安全收尾：左/右任一标签缺失（关闭标签/「关闭其他/全部」/刷新后标签未持久化）则自动关闭分屏
// immediate：分屏状态会随 SessionStorage 恢复，启动时即校验标签是否齐全
watch(() => tabbarStore.tabs.map(tab => tab.path).join('|'), () => {
  if (!splitViewStore.active) {
    return
  }
  const paths = new Set(tabbarStore.tabs.map(tab => tab.path))
  if (!paths.has(splitViewStore.leftPath) || !paths.has(splitViewStore.rightPath)) {
    splitViewStore.close()
  }
}, { immediate: true })
</script>

<template>
  <div
    v-if="appStore.tabbarEnabled"
    :style="tabThemeVars"
    class="tabbar-root flex items-center bg-header px-2"
    :class="appStore.tabbarStyle === 'chrome' ? 'h-10 pt-(--xh-space-1) pb-0' : 'h-11 py-0'"
  >
    <!-- 左侧滚动箭头 -->
    <XhButton
      v-show="showScrollBtn"
      variant="ghost"
      size="sm"
      icon-only
      :disabled="scrollAtLeft"
      :aria-label="t('tabbar.scroll_prev')"
      @click="scrollDirection('left')"
    >
      <Icon icon="lucide:chevrons-left" width="14" />
    </XhButton>
    <span v-show="showScrollBtn" class="tab-divider" />

    <!-- 标签列表（无滚动条，通过箭头控制） -->
    <div
      class="tabbar-list min-w-0 flex-1 overflow-hidden"
      data-guide="shell.tabs"
      :class="appStore.tabbarStyle !== 'chrome' ? 'h-9' : 'h-full'"
    >
      <div
        ref="scrollViewportRef"
        class="tabbar-viewport h-full overflow-x-auto"
      >
        <XhSortableRoot
          orientation="horizontal"
          :ids="localizedTabs.map(tab => tab.path)"
          class="pr-2"
          :class="appStore.tabbarStyle === 'chrome'
            ? 'h-full min-w-max items-end'
            : 'h-full min-w-max items-stretch'"
          style="--xh-sortable-gap: 0"
          @sort="onTabSort"
        >
          <TransitionGroup
            name="tabs-slide"
            :css="false"
            @before-enter="onTabBeforeEnter"
            @enter="onTabEnter"
            @before-leave="onTabBeforeLeave"
            @leave="onTabLeave"
            @enter-cancelled="onTabEnterCancelled"
            @leave-cancelled="onTabLeaveCancelled"
          >
            <TabbarTabItem
              v-for="(item, index) in localizedTabs"
              :key="item.key"
              :item="item"
              :index="index"
              :active="route.fullPath === item.path"
              :is-last="index === localizedTabs.length - 1"
              :draggable="tabbarPreferences.tabbarDraggable.value && !item.pinned"
              :show-icon="appStore.tabbarShowIcon"
              :middle-close-enabled="appStore.tabbarMiddleClickClose"
              :style-type="appStore.tabbarStyle"
              @jump="handleJump"
              @contextmenu="openContextMenu"
              @close="handleClose"
              @toggle-pin="tabbarStore.togglePin"
              @middle-close="handleMiddleClose"
            />
          </TransitionGroup>
          <XhSortableLiveRegion />
        </XhSortableRoot>
      </div>
    </div>

    <!-- 右侧滚动箭头 -->
    <span v-show="showScrollBtn" class="tab-divider" />
    <XhButton
      v-show="showScrollBtn"
      variant="ghost"
      size="sm"
      icon-only
      :disabled="scrollAtRight"
      :aria-label="t('tabbar.scroll_next')"
      @click="scrollDirection('right')"
    >
      <Icon icon="lucide:chevrons-right" width="14" />
    </XhButton>

    <TabbarContextMenu
      :show="contextMenuVisible"
      :x="contextMenuX"
      :y="contextMenuY"
      :options="contextMenuOptions"
      @close="contextMenuVisible = false"
      @select="handleDropdownSelect"
    />
    <span class="tab-divider" />
    <!-- 页面引导：重看本页的介绍（列表页的通用操作与本页业务） -->
    <template v-if="guideStore.pageAvailable">
      <XhButton
        variant="ghost"
        size="sm"
        icon-only
        data-guide="shell.guide"
        :aria-label="t('guide.entry')"
        :title="t('guide.entry')"
        @click="guideStore.playPage()"
      >
        <Icon icon="lucide:compass" width="14" />
      </XhButton>
      <!-- 后面紧跟的钮自带前导分隔线（标签总览）时不再画一道 -->
      <span
        v-if="tabbarPreferences.tabbarShowMore.value || (!tabbarPreferences.tabbarShowOverview.value && (appStore.widgetRefresh || tabbarPreferences.tabbarShowMaximize.value))"
        class="tab-divider"
      />
    </template>
    <XhButton
      v-if="tabbarPreferences.tabbarShowMore.value"
      variant="ghost"
      size="sm"
      icon-only
      data-guide="shell.tab-more"
      :aria-label="t('tabbar.more')"
      @click="openActiveTabMenu"
    >
      <Icon icon="lucide:layout-grid" width="14" />
    </XhButton>
    <span v-if="tabbarPreferences.tabbarShowOverview.value" class="tab-divider" />
    <XhButton
      v-if="tabbarPreferences.tabbarShowOverview.value"
      variant="ghost"
      size="sm"
      icon-only
      data-guide="shell.tab-overview"
      :aria-label="t('tabbar.overview')"
      :title="`${t('tabbar.overview')} (${tabOverviewShortcut})`"
      @click="layoutBridgeStore.requestOpenTabOverview()"
    >
      <Icon icon="lucide:layers" width="14" />
    </XhButton>
    <span
      v-if="tabbarPreferences.tabbarShowMore.value && (appStore.widgetRefresh || tabbarPreferences.tabbarShowMaximize.value)"
      class="tab-divider"
    />
    <XhButton
      v-if="appStore.widgetRefresh"
      variant="ghost"
      size="sm"
      icon-only
      data-guide="shell.tab-reload"
      :aria-label="t('tabbar.reload')"
      @click="refreshCurrentTab"
    >
      <Icon icon="lucide:rotate-cw" width="14" />
    </XhButton>
    <span v-if="appStore.widgetRefresh && tabbarPreferences.tabbarShowMaximize.value" class="tab-divider" />
    <XhButton
      v-if="tabbarPreferences.tabbarShowMaximize.value"
      variant="ghost"
      size="sm"
      icon-only
      data-guide="shell.tab-maximize"
      :aria-label="isContentMaximized ? t('tabbar.unmaximize') : t('tabbar.maximize')"
      @click="toggleMaximize"
    >
      <span class="icon-swap">
        <Transition name="icon-swap">
          <Icon
            :key="isContentMaximized ? 'minimize' : 'maximize'"
            :icon="isContentMaximized ? 'lucide:minimize' : 'lucide:maximize'"
            width="14"
          />
        </Transition>
      </span>
    </XhButton>
  </div>
</template>

<style scoped>
.tabbar-root {
  border-bottom: 1px solid var(--xh-border-default);
}

/* 按钮间竖杠分隔线 */
.tab-divider {
  display: inline-block;
  flex-shrink: 0;
  width: 1px;
  height: 16px;
  margin: 0 2px;
  background: var(--xh-border-default);
  vertical-align: middle;
}

/* 隐藏内部滚动条，由左右箭头代替 */
.tabbar-viewport {
  scrollbar-width: none;
}

.tabbar-viewport::-webkit-scrollbar {
  display: none;
}
</style>
