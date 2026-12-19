<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { NavigationMenuNode } from '@xihan-ui/headless'
import type { AppMenuOption } from '~/types'
import { useDebounceFn } from '@vueuse/core'
import { resolveMotionPreference } from '@xihan-ui/motion'
import {
  XhButton,
  XhNavigationMenuContent,
  XhNavigationMenuItem,
  XhNavigationMenuLink,
  XhNavigationMenuList,
  XhNavigationMenuRoot,
  XhNavigationMenuTrigger,
  XhNavigationMenuViewport,
} from '@xihan-ui/vue'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { VNodeRender } from '~/components'
import { Icon } from '~/iconify'
import { useMenuExternalLinks } from '../sidebar/menu-links'
import HeaderTopMenuPanel from './HeaderTopMenuPanel.vue'

/**
 * 顶栏横向菜单
 *
 * 顶级入口与面板都由导航菜单负责（键盘横向遍历、浮层落位、指示条、子级展开），但整套结构是手摆的
 * 而不是喂 collection 让它自动铺：collection 里的 label 只能是纯串，而顶栏标签要带角标与外链图标
 * 入口之下的目录是一层层子级，贴着开关侧向弹出（branch-popout），路由菜单再深面板也不会越铺越长
 *
 * 入口一行排不下时横向滚动（与标签栏同款：箭头 + 滚轮），而不是折行把顶栏撑高
 * 面板因此不能再留在各自那一项里——列表成了滚动容器会把它裁掉——改放进组件库的共享外壳
 * （viewport）：它挂在根上、在滚动容器之外，水平落位由下面按当前入口算好写进 --panel-inset-start
 */
defineOptions({ name: 'HeaderTopMenu' })

const props = withDefaults(defineProps<{
  options: AppMenuOption[]
  /** 当前选中项 */
  activeKey?: string
  /** 入口排得下时的对齐方式（顶栏菜单对齐偏好） */
  align?: 'start' | 'center' | 'end'
}>(), { activeKey: undefined, align: 'start' })

const emit = defineEmits<{
  select: [key: string]
  /** 入口一行装不装得下：顶栏据此决定是否把命令面板收成图标钮，先保菜单显示 */
  fitChange: [metrics: { content: number, available: number }]
}>()

/** 面板与视口右缘至少留这么多间距，贴边的入口才不会把面板顶出屏幕 */
const PANEL_EDGE_GAP = 8
/** 点一次箭头滚过的距离：一屏减去这一段，留出重叠便于对照 */
const SCROLL_OVERLAP = 120

const router = useRouter()
const externalLinkOf = useMenuExternalLinks()

/**
 * 无子级条目的真实地址：外链取外链本身，站内取路由解析的地址
 * 中键、Ctrl+点击与「在新标签页打开」靠它落到对的页面
 */
function linkOf(key: string): { href: string, external: boolean } {
  const external = externalLinkOf(key)
  return { href: external ?? router.resolve(key).href, external: external != null }
}

/**
 * collection 仍要给：它是入口身份、禁用与键盘序列的事实源
 * 无子级的入口带上真实地址，与标记里那枚链接同一个 href
 */
const entries = computed<NavigationMenuNode[]>(() =>
  props.options.map<NavigationMenuNode>(option => ({
    value: option.key,
    label: typeof option.label === 'string'
      ? option.label
      : option.key,
    ...(option.disabled
      ? { disabled: true }
      : {}),
    ...(option.children?.length
      ? {}
      : {
          href: linkOf(option.key).href,
        }),
    ...(option.key === props.activeKey
      ? { current: true }
      : {}),
  })),
)

/** 当前页落在哪个入口之下（入口本身或它的子树）：滚动定位认它，标记打在入口的 li 上 */
function holdsActive(option: AppMenuOption): boolean {
  return option.key === props.activeKey || (option.children ?? []).some(holdsActive)
}

/** 排得下时入口按偏好对齐；排不下时列表宽过滚动区，对齐自然失效、改为从头滚 */
const listJustify = computed(() => (props.align === 'center'
  ? 'center'
  : props.align === 'end'
    ? 'flex-end'
    : 'flex-start'))

/** 带子级的入口：面板统一铺在共享外壳里，顺序与入口一致 */
const panelOptions = computed(() => props.options.filter(option => option.children?.length))

/**
 * 左键点无子级的入口或面板条目时拦下整页跳转，交给上层走路由
 * 拦在根上：在链接上 preventDefault 会让组件库跳过自己的 click（收起已展开面板），冒泡到这里时它已做完
 * 带修饰键或非主键的点击交给浏览器，按真实地址开新标签；禁用的条目没有地址，点了什么都不做
 */
function onEntryClick(event: MouseEvent): void {
  const link = (event.target as Element | null)?.closest<HTMLAnchorElement>('a[data-top-menu-key]')
  if (!link || event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
    return
  }
  // 到这里是普通左键点击：不整页跳，交给上层走路由
  event.preventDefault()
  if (link.getAttribute('aria-disabled') !== 'true') {
    emit('select', link.dataset.topMenuKey!)
  }
}

// ── 横向滚动（与标签栏同款：箭头 + 滚轮，滚动条本身藏起来） ──────────
const scrollViewportRef = ref<HTMLElement | null>(null)
const showScrollBtn = ref(false)
const scrollAtStart = ref(true)
const scrollAtEnd = ref(false)

/** 减少动效时改为瞬时滚动 */
function scrollBehavior(): ScrollBehavior {
  return resolveMotionPreference() === 'reduce'
    ? 'instant'
    : 'smooth'
}

/**
 * 入口排成一行所需的宽度
 * 不用 scrollWidth：列表带 min-width:100%，装得下时它恒等于可视宽，看不出富余，顶栏判不出能否放回命令面板
 */
function measureContentWidth(list: HTMLElement): number {
  const items = [...list.children] as HTMLElement[]
  const gap = Number.parseFloat(getComputedStyle(list).columnGap) || 0
  const total = items.reduce((sum, item) => sum + item.getBoundingClientRect().width, 0)
  return total + gap * Math.max(items.length - 1, 0)
}

/** 入口一行排不下时出箭头，并把内容宽与可用宽报给顶栏 */
function calcShowScrollBtn() {
  const vp = scrollViewportRef.value
  const list = vp?.firstElementChild as HTMLElement | null
  if (!vp || !list) {
    return
  }
  const content = measureContentWidth(list)
  showScrollBtn.value = content > vp.clientWidth + 1
  emit('fitChange', { content, available: vp.clientWidth })
}

/** 看两端还有没有可滚的距离，滚到头的一侧箭头置灰 */
function updateScrollEdge() {
  const vp = scrollViewportRef.value
  if (!vp) {
    return
  }
  // RTL 下 scrollLeft 为负值（现代引擎口径），取绝对值即可当作「离起点多远」
  const offset = Math.abs(vp.scrollLeft)
  scrollAtStart.value = offset <= 1
  scrollAtEnd.value = offset + vp.clientWidth >= vp.scrollWidth - 1
}

/** 点箭头朝起点或终点滚一屏，留一段重叠 */
function scrollDirection(dir: 'start' | 'end') {
  const vp = scrollViewportRef.value
  if (!vp) {
    return
  }
  // RTL 下滚动方向相反，位移取反
  const isRtl = getComputedStyle(vp).direction === 'rtl'
  const step = Math.max(vp.clientWidth - SCROLL_OVERLAP, SCROLL_OVERLAP)
  const toEnd = dir === 'end'
    ? 1
    : -1
  vp.scrollBy({
    behavior: scrollBehavior(),
    left: (isRtl
      ? -toEnd
      : toEnd) * step,
  })
}

/** 当前页所在的入口滚进可视区：切路由后不必自己找 */
async function scrollToActive() {
  const vp = scrollViewportRef.value
  if (!vp || !props.activeKey) {
    return
  }
  await nextTick()
  // 排得下时全都看得见，不用滚
  if (vp.clientWidth >= vp.scrollWidth) {
    return
  }
  const active = vp.querySelector<HTMLElement>('[data-top-menu-active]')
  active?.scrollIntoView({
    behavior: scrollBehavior(),
    inline: 'nearest',
    block: 'nearest',
  })
}

/** 滚轮横向滚动入口；排得下时不拦，让外面照常滚 */
function handleWheel(event: WheelEvent) {
  const vp = scrollViewportRef.value
  if (!vp || vp.scrollWidth <= vp.clientWidth) {
    return
  }
  event.preventDefault()
  vp.scrollBy({
    left: event.deltaY !== 0
      ? event.deltaY * 3
      : event.deltaX * 3,
  })
}

// ── 面板落位：共享外壳挂在根上，水平位置跟着当前入口走 ────────────────
const openValue = ref<string | null>(null)
const panelInsetStart = ref(0)

/** 导航菜单的根元素，共享外壳挂在它下面 */
function rootElement(): HTMLElement | null {
  return scrollViewportRef.value?.closest<HTMLElement>('[data-scope="navigation-menu"][data-part="root"]') ?? null
}

/** 共享外壳挪到当前入口下方，按视口右缘回拉免得顶出屏幕 */
async function syncPanelInset() {
  const value = openValue.value
  const root = rootElement()
  const vp = scrollViewportRef.value
  if (!value || !root || !vp) {
    return
  }
  await nextTick()
  const trigger = vp.querySelector<HTMLElement>(`[data-part="trigger"][data-value="${CSS.escape(value)}"]`)
  const panel = root.querySelector<HTMLElement>('[data-scope="navigation-menu"][data-part="viewport"]')
  if (!trigger || !panel) {
    return
  }
  const rootRect = root.getBoundingClientRect()
  const triggerRect = trigger.getBoundingClientRect()
  const panelWidth = panel.offsetWidth
  const isRtl = getComputedStyle(root).direction === 'rtl'
  // 内联起点：LTR 量左缘到左缘，RTL 量右缘到右缘
  const raw = isRtl
    ? rootRect.right - triggerRect.right
    : triggerRect.left - rootRect.left
  const rootStart = isRtl
    ? window.innerWidth - rootRect.right
    : rootRect.left
  const maxInset = window.innerWidth - rootStart - panelWidth - PANEL_EDGE_GAP
  panelInsetStart.value = Math.max(0, Math.min(raw, Math.max(maxInset, 0)))
}

/** 记下展开的是哪个入口，并把面板挪到它下方 */
function onValueChange(details: { value: string | null }) {
  openValue.value = details.value
  void syncPanelInset()
}

const debouncedCalc = useDebounceFn(calcShowScrollBtn, 80)
const debouncedEdge = useDebounceFn(updateScrollEdge, 80)

/** 滚动时面板跟着入口走：不跟的话它会停在原处，与入口对不上 */
function onViewportScroll() {
  debouncedEdge()
  void syncPanelInset()
}

let resizeObserver: ResizeObserver | null = null

// 挂载：等入口渲染出来再量一遍，盯住宽度变化，接上滚动与滚轮
onMounted(async () => {
  await nextTick()
  const vp = scrollViewportRef.value
  calcShowScrollBtn()
  updateScrollEdge()
  void scrollToActive()
  if (vp) {
    resizeObserver = new ResizeObserver(() => {
      debouncedCalc()
      debouncedEdge()
    })
    resizeObserver.observe(vp)
    vp.addEventListener('scroll', onViewportScroll, { passive: true })
    vp.addEventListener('wheel', handleWheel, { passive: false })
  }
})

// 卸载：撤掉观察与监听
onBeforeUnmount(() => {
  resizeObserver?.disconnect()
  const vp = scrollViewportRef.value
  vp?.removeEventListener('scroll', onViewportScroll)
  vp?.removeEventListener('wheel', handleWheel)
})

// 菜单项增减（切租户 / 权限变化）后重算箭头；当前页变化时把它滚进可视区
watch(() => props.options.length, () => {
  void nextTick(() => {
    calcShowScrollBtn()
    updateScrollEdge()
  })
})

watch(() => props.activeKey, () => {
  void scrollToActive()
})
</script>

<template>
  <XhNavigationMenuRoot
    class="header-top-menu"
    :collection="entries"
    branch-popout
    @value-change="onValueChange"
    @click="onEntryClick"
  >
    <XhButton
      v-show="showScrollBtn"
      class="header-top-menu__arrow-btn"
      variant="ghost"
      size="sm"
      icon-only
      :disabled="scrollAtStart"
      :aria-label="$t('header.toolbar.menu_scroll_prev')"
      @click="scrollDirection('start')"
    >
      <Icon icon="lucide:chevrons-left" width="14" />
    </XhButton>

    <!-- 入口列表：一行排不下就横向滚动，滚动条藏起来交给箭头与滚轮 -->
    <div ref="scrollViewportRef" class="header-top-menu__viewport">
      <XhNavigationMenuList class="header-top-menu__list" :style="{ justifyContent: listJustify }">
        <XhNavigationMenuItem
          v-for="option in options"
          :key="option.key"
          :data-top-menu-active="holdsActive(option) || undefined"
        >
          <!-- 有子级：入口是浮层触发器，面板铺在下面的共享外壳里 -->
          <XhNavigationMenuTrigger v-if="option.children?.length" :value="option.key">
            <span class="header-top-menu__entry">
              <VNodeRender v-if="typeof option.label === 'function'" :content="option.label()" />
              <template v-else>{{ option.label }}</template>
              <Icon icon="lucide:chevron-down" class="header-top-menu__arrow" />
            </span>
          </XhNavigationMenuTrigger>
          <!-- 无子级：入口即去处。as-child 借一枚带真实地址的 <a>，普通左键由根上的 click 交给上层走路由 -->
          <XhNavigationMenuLink v-else as-child :current="option.key === activeKey">
            <a
              :href="linkOf(option.key).href"
              :rel="linkOf(option.key).external ? 'noopener noreferrer' : undefined"
              :data-top-menu-key="option.key"
            >
              <span class="header-top-menu__entry">
                <VNodeRender v-if="typeof option.label === 'function'" :content="option.label()" />
                <template v-else>{{ option.label }}</template>
              </span>
            </a>
          </XhNavigationMenuLink>
        </XhNavigationMenuItem>
      </XhNavigationMenuList>
    </div>

    <XhButton
      v-show="showScrollBtn"
      class="header-top-menu__arrow-btn"
      variant="ghost"
      size="sm"
      icon-only
      :disabled="scrollAtEnd"
      :aria-label="$t('header.toolbar.menu_scroll_next')"
      @click="scrollDirection('end')"
    >
      <Icon icon="lucide:chevrons-right" width="14" />
    </XhButton>

    <!-- 共享面板外壳：挂在根上（滚动容器之外），横向落位跟着当前入口 -->
    <XhNavigationMenuViewport
      class="header-top-menu__panel-shell"
      :style="{ '--panel-inset-start': `${panelInsetStart}px` }"
    >
      <XhNavigationMenuContent
        v-for="option in panelOptions"
        :key="option.key"
        :value="option.key"
        class="header-top-menu__panel"
      >
        <HeaderTopMenuPanel :nodes="option.children!" :active-key="activeKey" :link-of="linkOf" />
      </XhNavigationMenuContent>
    </XhNavigationMenuViewport>
  </XhNavigationMenuRoot>
</template>

<style scoped>
/* 顶级入口的观感：大档控件高（40px）、左右 10px、圆角 6px、正文字号
   几何与各态配色走组件库的公开槽：展开中的入口套品牌淡底、指向当前页的链接染品牌字，
   悬停 / 按下 / 焦点环由 Collection Item 家族按状态给，这里不再直接盖 background / color
   面板里的链接与子级开关照组件库缺省，不跟顶级入口一样高 */
.header-top-menu {
  --xh-navigation-menu-font-size: var(--xh-text-body-size);
  --xh-navigation-menu-trigger-h: var(--xh-control-h-lg);
  --xh-navigation-menu-trigger-px: 10px;
  --xh-navigation-menu-trigger-radius: 6px;
  --xh-navigation-menu-trigger-bg-open: color-mix(in srgb, var(--xh-fg-brand) 15%, transparent);
  /* 有子级的入口也用正文色，与没子级的链接、侧栏菜单同一档 */
  --xh-navigation-menu-trigger-fg: var(--xh-fg-default);

  /* 根是箭头 + 滚动区一行排开；它同时是共享面板外壳的定位参照系（皮肤已给 relative） */
  display: flex;
  flex: 1;
  align-items: center;
  gap: var(--xh-space-1);
  min-width: 0;
}

/* 无子级的入口（link）与触发器同一副几何，取值直接引触发器那几支 */
.header-top-menu__list {
  --xh-navigation-menu-link-font-size: var(--xh-navigation-menu-font-size);
  --xh-navigation-menu-link-px: var(--xh-navigation-menu-trigger-px);
  --xh-navigation-menu-link-py: 0;
  --xh-navigation-menu-link-radius: var(--xh-navigation-menu-trigger-radius);
}

/* 链接只有内衬槽没有高度槽，高度直接给 */
.header-top-menu__list :deep([data-scope='navigation-menu'][data-part='link']) {
  block-size: var(--xh-navigation-menu-trigger-h);
}

/* 滚动区：藏掉滚动条，滚动交给两端箭头与滚轮 */
.header-top-menu__viewport {
  flex: 1;
  min-width: 0;
  overflow-x: auto;
  overflow-y: hidden;
  scrollbar-width: none;
  overscroll-behavior-x: contain;
}

.header-top-menu__viewport::-webkit-scrollbar {
  display: none;
}

/* 入口不折行、不被压扁：排不下就交给滚动
   min-width:100% 让排得下时列表仍铺满滚动区，对齐方式才有地方生效 */
.header-top-menu__list {
  flex-wrap: nowrap;
  width: max-content;
  min-width: 100%;
}

.header-top-menu__list :deep([data-scope='navigation-menu'][data-part='item']) {
  flex: none;
}

.header-top-menu__arrow-btn {
  flex: none;
}

/* 共享面板外壳：皮肤把它钉在根的内联起点，这里改接上面算好的偏移 */
.header-top-menu__panel-shell {
  inset-inline-start: var(--panel-inset-start, 0);
  padding: var(--xh-space-1_5);
}

.header-top-menu__panel {
  min-inline-size: 180px;
}

/* 有子级的入口带一枚下拉箭头 */
.header-top-menu__arrow {
  flex: none;
  opacity: 0.7;
}

.header-top-menu__entry {
  display: inline-flex;
  gap: var(--xh-space-1);
  align-items: center;
  min-inline-size: 0;
}
</style>
