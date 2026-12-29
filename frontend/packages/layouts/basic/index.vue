<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { SplitterPanelProps, SplitterSizesChangeDetails } from '@xihan-ui/headless'
import {
  XhButton,
  XhScrollAreaContent,
  XhScrollAreaCorner,
  XhScrollAreaRoot,
  XhScrollAreaScrollbar,
  XhScrollAreaThumb,
  XhScrollAreaTrack,
  XhScrollAreaViewport,
} from '@xihan-ui/vue'
import { computed, defineAsyncComponent, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { XDropdown, XIconButton } from '~/components'
import { attachDesktopNotificationPrompt } from '~/composables/desktop-notification'
import { isLockedState, SESSION_LOCK_CHANGED_EVENT } from '~/composables/session-lock'
import { setupContainerTransform } from '~/composables/useContainerTransform'
import { APP_LINKS, FOUNDATION_PROJECTS } from '~/constants'
import { useRefresh, useTheme } from '~/hooks'
import { Icon } from '~/iconify'
import { useShellExtensions, useSiteStore, useSplitViewStore, useTabbarStore, useWelcomeStore } from '~/stores'
import AppBackTop from './components/AppBackTop.vue'
import AppFavorites from './components/AppFavorites.vue'
import AppFloatToolbar from './components/AppFloatToolbar.vue'
import AppGlobalSearch from './components/AppGlobalSearch.vue'
import AppGuide from './components/AppGuide.vue'
import AppHeader from './components/AppHeader.vue'
import AppIconButton from './components/AppIconButton.vue'
import AppPreferenceDrawer from './components/AppPreferenceDrawer.vue'
import AppSidebar from './components/AppSidebar.vue'
import AppTabbar from './components/AppTabbar.vue'
import AppTabOverview from './components/AppTabOverview.vue'
import { registerShellGuide } from './components/guide/shell-guide'
import ImpersonationBanner from './components/ImpersonationBanner.vue'
import NotificationBanner from './components/NotificationBanner.vue'
import NotificationGate from './components/NotificationGate.vue'
import SplitPane from './components/SplitPane.vue'
import { registerShellWelcomeHighlights } from './components/welcome/highlights'
import { openTabInNewWindow, useLayoutShellAdapter } from './composables'
import { useCheckUpdates } from './composables/use-check-updates'
import { useSignalRIntegration } from './composables/use-signalr-integration'
import { LayoutContentRenderer } from './core'

defineOptions({ name: 'BasicLayout' })

const { isDark } = useTheme()
const shell = useLayoutShellAdapter()
/** 页脚的版权与备案：站点设置（租户侧是租户的品牌） */
const site = useSiteStore()
const route = useRoute()
const router = useRouter()
const { t, te } = useI18n()
const splitView = useSplitViewStore()
const tabbarStore = useTabbarStore()

// 初始化 SignalR 连接（实时通知 + 踢下线）
useSignalRIntegration()

// 桌面通知：偏好开着、浏览器还没问过授权的，借进入壳层后的第一下操作请浏览器问一次
onBeforeUnmount(attachDesktopNotificationPrompt(() => shell.appStore.notifyDesktop))

// 壳层扩展：可选模块注册的布局集成钩子在 setup 顶层逐个调用（如聊天实时链路），浮层组件在模板尾部渲染
const shellExtensions = useShellExtensions()
for (const extension of shellExtensions) {
  for (const integration of extension.integrations ?? [])
    integration()
}
const shellOverlays = computed(() => shellExtensions.flatMap(extension => extension.overlays ?? []))

// 定时检查前端资源更新
useCheckUpdates()

// 新版欢迎页：进入壳层时看一眼这条版本线看过没有，没看过就打开；开着的时候壳层整体不接键盘与读屏
// 锁屏、强制改密的遮罩盖着时不看：等解锁了（锁定态变更事件）再看；一次进入只看一次，之后锁屏开合、退出时清锁定标记都不再看
const welcome = useWelcomeStore()
// 壳层自己的几屏亮点在这里登记：布局挂载时应用上下文（个人中心的路由）已经就绪
registerShellWelcomeHighlights()
// 界面导览：步骤指向壳层各处的 data-guide 锚点，自动播放的时机由 AppGuide 管
registerShellGuide()
// 欢迎层按需加载：没轮到它出现的人不必下载沙粒画面那部分代码；出现过一次就留着，重看不用再等
const AppWelcome = defineAsyncComponent(() => import('./components/AppWelcome.vue'))
const welcomeLoaded = ref(false)
/** 欢迎层打开之前焦点在哪（「关于」页的重看按钮）；得在壳层停接操作之前记下，那之后焦点就被移走了 */
let welcomeReturnFocus: HTMLElement | null = null
watch(() => welcome.open, (open) => {
  if (open) {
    welcomeLoaded.value = true
    const active = document.activeElement
    welcomeReturnFocus = active instanceof HTMLElement && active !== document.body
      ? active
      : null
    return
  }
  const origin = welcomeReturnFocus
  welcomeReturnFocus = null
  if (!origin)
    return
  // 壳层要等这一轮更新完才重新接操作，焦点在那之后才还得回去；这期间别处接了焦点就不抢
  void nextTick(() => {
    if (origin.isConnected && (document.activeElement === null || document.activeElement === document.body))
      origin.focus({ preventScroll: true })
  })
}, { immediate: true })
let welcomeChecked = false
/** 看这条版本线的欢迎页看过没有，没看过就打开 */
function checkWelcome(): void {
  // 一次进入只看一次；锁着时不记成看过，等解锁的事件再进来
  if (welcomeChecked || isLockedState())
    return
  welcomeChecked = true
  void welcome.check()
}
// 挂载后先看一次，锁着的等锁定态变更事件再看
onMounted(() => {
  checkWelcome()
  window.addEventListener(SESSION_LOCK_CHANGED_EVENT, checkWelcome)
})
onBeforeUnmount(() => window.removeEventListener(SESSION_LOCK_CHANGED_EVENT, checkWelcome))

// 容器变形转场：点击的行/按钮「长大」成弹窗、关闭收回原位（跟随「页面切换动画」偏好）
setupContainerTransform({
  enabled: () => shell.appStore.transitionEnable,
})

// 仅当「当前路由 === 分屏锚定标签」且视口足够宽时显示分屏（右标签已并入、从标签栏隐藏）；
// 小屏禁用分屏（store 会自动关闭，此处 canSplit 再兜一道防抖动）
const showSplit = computed(() => splitView.canSplit && splitView.active && route.fullPath === splitView.leftPath)

// 路由变化时对齐分屏状态（pre-flush，渲染前完成 → 不闪烁）：
// - 抵达副标签路径（用户经菜单直接导航）→ 锚定/副互换
// - 抵达「替换锚定页」的目标路径 → 把锚定切到新页
const pendingAnchorSwitch = ref('')
watch(() => route.fullPath, (path) => {
  if (!splitView.active) {
    return
  }
  if (path === splitView.rightPath) {
    splitView.swapPaths()
    return
  }
  if (pendingAnchorSwitch.value && path === pendingAnchorSwitch.value) {
    splitView.setLeftPath(path)
    pendingAnchorSwitch.value = ''
  }
})

const splitRowRef = ref<HTMLElement | null>(null)

/** 两栏各自的百分比区间，与 store 对视觉左侧占比 [0.2, 0.8] 的夹取一致 */
const splitPanels: SplitterPanelProps[] = [
  { id: 'anchor', min: 20, max: 80 },
  { id: 'secondary', min: 20, max: 80 },
]

/** 受控布局：DOM 顺序恒为「锚定块、分隔条、副块」，reversed 时锚定块的占比取视觉右侧那一份 */
const splitSizes = computed(() => {
  const anchor = (splitView.reversed
    ? 1 - splitView.ratio
    : splitView.ratio) * 100
  return [anchor, 100 - anchor]
})

/** 分隔条推动（拖拽或方向键）后回写视觉左侧占比 */
function onSplitSizesChange(details: SplitterSizesChangeDetails): void {
  const anchor = (details.sizes[0] ?? 50) / 100
  splitView.setRatio(splitView.reversed
    ? 1 - anchor
    : anchor)
}

// ── 分割线悬浮工具组（左右页面各自的替换/刷新/新窗口，分组显示）────
const splitPaneRef = ref<InstanceType<typeof SplitPane> | null>(null)
const { refresh: refreshCurrentTab } = useRefresh()

/** 标签标题是文案键就翻译，运营自定的名称原样显示 */
function trTab(title: string): string {
  return te(title)
    ? t(title)
    : title
}

/** 可替换为的标签：其它已打开标签（排除分屏中的两个页面） */
const splitTabOptions = computed(() =>
  tabbarStore.tabs
    .filter(item => item.path !== splitView.leftPath && item.path !== splitView.rightPath)
    .map(item => ({
      key: item.path,
      label: trTab(item.title),
    })),
)

/** 视觉侧 → 是否为锚定 pane（锚定默认在左，reversed 后在右） */
function sideIsAnchor(side: 'left' | 'right'): boolean {
  return side === 'left'
    ? !splitView.reversed
    : splitView.reversed
}

/** 某一视觉侧此刻显示的页面路径 */
function sidePath(side: 'left' | 'right'): string {
  return sideIsAnchor(side)
    ? splitView.leftPath
    : splitView.rightPath
}

/** 替换某一侧页面：锚定侧需导航（watcher 在路由抵达时对齐）；副侧直接换渲染组件 */
function onSideSelect(side: 'left' | 'right', key: string | number): void {
  const path = String(key)
  if (sideIsAnchor(side)) {
    // 先记下目标，路由抵达后由上面的 watch 把锚定换过去
    pendingAnchorSwitch.value = path
    void router.push(path)
  }
  else {
    splitView.setRightPath(path)
  }
}

/** 刷新某一侧：锚定侧走标签刷新机制（当前路由），副侧重建渲染组件 */
function onSideReload(side: 'left' | 'right'): void {
  if (sideIsAnchor(side)) {
    refreshCurrentTab()
  }
  else {
    splitPaneRef.value?.reload()
  }
}

/** 新窗口打开某一侧页面 */
function onSideOpen(side: 'left' | 'right'): void {
  openTabInNewWindow(sidePath(side))
}

/**
 * 工具组上的按下转交给分隔条，照旧能拖
 * 工具组不在分隔条里，冒泡不到它；按钮自己拦了 pointerdown，点按钮不会顺带拖动
 */
function forwardSplitDrag(event: PointerEvent): void {
  const divider = splitRowRef.value?.querySelector<HTMLElement>('[data-scope="splitter"][data-part="resize-trigger"]')
  // 只转交左键
  if (!divider || event.button !== 0) {
    return
  }
  event.preventDefault()
  divider.dispatchEvent(new PointerEvent('pointerdown', event))
}

// ── 左右互换（收缩成页面大图标 → 图标交叉飞行 → 展开为交换后内容）──
// 互换 = 翻转视觉顺序（CSS order），两侧组件实例原地保留——不导航、不重挂载、不刷新
// shrink：两屏向中心收缩淡出、各自中央弹出页面大图标 → fly：两枚图标互飞对方位置
// →（翻转 order，幕后瞬时完成）→ expand：图标弹出消失、两屏展开
const swapPhase = ref<'idle' | 'shrink' | 'fly' | 'expand'>('idle')
const swapCenters = ref({
  left: { x: 0, y: 0 },
  right: { x: 0, y: 0 },
})
const swapIcons = ref({ left: 'lucide:file', right: 'lucide:file' })

/** 标签页的图标名：没登记图标用文件图标，没写图标集前缀的按 lucide 取 */
function resolveTabIcon(path: string): string {
  const icon = tabbarStore.tabs.find(tab => tab.path === path)?.meta?.icon as string | undefined
  if (!icon) {
    return 'lucide:file'
  }
  return icon.includes(':')
    ? icon
    : `lucide:${icon}`
}

/** 取 pane 中心点（相对分屏行），作为图标的停靠/飞行坐标 */
function paneCenter(selector: string): { x: number, y: number } {
  const row = splitRowRef.value
  const el = row?.querySelector(selector)
  if (!row || !el) {
    return { x: 0, y: 0 }
  }
  const rowRect = row.getBoundingClientRect()
  const rect = el.getBoundingClientRect()
  return { x: rect.left - rowRect.left + rect.width / 2, y: rect.top - rowRect.top + rect.height / 2 }
}

/** 图标位置：shrink 停在本侧中心，fly / expand 飞到对侧中心 */
function swapIconTransform(side: 'left' | 'right'): string {
  const own = swapCenters.value[side]
  const other = swapCenters.value[side === 'left'
    ? 'right'
    : 'left']
  const pos = swapPhase.value === 'shrink'
    ? own
    : other
  return `translate(${pos.x}px, ${pos.y}px)`
}

/** 等一个动画阶段播完 */
function wait(ms: number): Promise<void> {
  return new Promise(resolve => setTimeout(resolve, ms))
}

/** 左右互换两屏：收缩 → 图标对飞 → 翻转顺序并展开 */
async function swapSplitPanes(): Promise<void> {
  // 正在互换，或没有副屏可换
  if (swapPhase.value !== 'idle' || !splitView.rightPath) {
    return
  }
  // 视觉侧中心/图标（锚定 pane 可能在视觉右侧）
  const anchorCenter = paneCenter('.split-anchor')
  const secondaryCenter = paneCenter('.split-secondary')
  const visualLeftIsAnchor = anchorCenter.x <= secondaryCenter.x
  swapCenters.value = visualLeftIsAnchor
    ? { left: anchorCenter, right: secondaryCenter }
    : { left: secondaryCenter, right: anchorCenter }
  swapIcons.value = {
    left: resolveTabIcon(visualLeftIsAnchor ? splitView.leftPath : splitView.rightPath),
    right: resolveTabIcon(visualLeftIsAnchor ? splitView.rightPath : splitView.leftPath),
  }
  // 位置与图标备好后逐个阶段往下走，播完一段再换下一段
  swapPhase.value = 'shrink'
  await wait(260)
  swapPhase.value = 'fly'
  await wait(360)
  // 纯视觉交换：翻转 order，两侧实例原地保留（零刷新）
  splitView.toggleReversed()
  swapPhase.value = 'expand'
  await wait(260)
  swapPhase.value = 'idle'
}

const appVersion = __APP_VERSION__
const appBuildTime = __APP_BUILD_TIME__
const appName = __APP_NAME__

const sidebarForceDark = computed(() => shell.appStore.sidebarDark && !isDark.value)
const headerForceDark = computed(() => shell.appStore.headerDark && !isDark.value)
const sidebarTheme = computed(() => (isDark.value || shell.appStore.sidebarDark
  ? 'dark'
  : 'light'))
const sidebarSubTheme = computed(() =>
  isDark.value || shell.appStore.sidebarSubDark
    ? 'dark'
    : 'light',
)
const headerTheme = computed(() => (isDark.value || shell.appStore.headerDark
  ? 'dark'
  : 'light'))

// 顶栏开关收起侧栏、内容最大化都不卸载侧栏：它照原宽度整块滑出画面，
// 是否露出由 show-sidebar 决定，见 AppSidebar 的 stowed
const sidebarEnableState = computed(
  () =>
    shell.isMobile.value
    || (!shell.isHeaderNav.value && !shell.isFullContent.value),
)

/** 页脚眼下占掉的高度：关掉页脚、整页内容或内容最大化时页脚不在画面里，算 0 */
const visibleFooterHeight = computed(() =>
  shell.appStore.footerEnable && !shell.isFullContent.value && !shell.contentMaximized.value
    ? shell.footerHeight.value
    : 0)
</script>

<template>
  <div class="relative flex h-full w-full" :inert="welcome.open || undefined">
    <!-- ==================== Sidebar ==================== -->
    <div
      v-if="sidebarEnableState"
      :class="{ dark: sidebarForceDark }"
      :data-theme="sidebarForceDark ? 'dark' : undefined"
    >
      <AppSidebar
        v-model:collapse="shell.sidebarCollapse.value"
        v-model:expand-on-hovering="shell.sidebarExpandOnHovering.value"
        v-model:extra-visible="shell.sidebarExtraVisible.value"
        v-model:extra-collapse="shell.sidebarExtraCollapse.value"
        :is-mobile="shell.isMobile.value"
        :is-narrow-screen="shell.isNarrowScreen.value"
        :mobile-sidebar-open="shell.mobileSidebarOpen.value"
        :show-sidebar="shell.showSider.value"
        :sidebar-width="shell.isMobile.value ? shell.siderWidth.value : shell.sidebarShownWidth.value"
        :sidebar-collapse-width="shell.getSideCollapseWidth.value"
        :sidebar-margin-top="shell.sidebarMarginTop.value"
        :sidebar-z-index="shell.sidebarZIndex.value"
        :sidebar-extra-width="shell.sidebarExtraWidth.value"
        :header-height="shell.isMixedNav.value ? 0 : shell.headerHeight.value"
        :is-side-mode="shell.isSideMode.value"
        :is-mixed-nav="shell.isMixedNav.value"
        :is-dual-column="shell.isDualColumnMode.value"
        :floating-mode="shell.floatingSidebarMode.value"
        :floating-expand="shell.floatingSidebarExpand.value"
        :expanded-width="shell.expandedSidebarWidth.value"
        :effective-collapsed="shell.effectiveCollapsed.value"
        :sidebar-theme="sidebarTheme"
        :sidebar-sub-theme="sidebarSubTheme"
        @sidebar-mouse-enter="shell.handleSidebarMouseEnter"
        @sidebar-mouse-leave="shell.handleSidebarMouseLeave"
      />
    </div>

    <!-- ==================== Main Content ==================== -->
    <div class="flex flex-1 flex-col overflow-hidden">
      <!-- Header + Tabbar wrapper：固定顶栏的位置与宽度随侧栏收放同步过渡 -->
      <div class="layout-motion" :style="shell.headerWrapperStyle.value">
        <!-- Header -->
        <!-- 内容最大化时顶栏带着标签栏用负 margin-top 滑出画面（200ms），滑出后打 inert
             退出键盘与读屏；不用 v-show，否则只能一帧消失 -->
        <header
          v-if="shell.appStore.headerShow"
          v-show="!shell.isFullContent.value"
          :class="headerTheme"
          :inert="shell.contentMaximized.value || undefined"
          :style="{
            height: `${shell.headerHeight.value}px`,
            right: !shell.isSideMode.value ? 0 : undefined,
            marginTop: shell.contentMaximized.value ? `-${shell.headerHeight.value}px` : '0',
          }"
          class="layout-motion top-0 flex w-full flex-[0_0_auto] items-center border-b border-border bg-header pl-2"
        >
          <!-- Logo in header (for header-nav / mixed-nav / mobile) -->
          <div
            v-if="shell.showHeaderLogo.value"
            :style="{ minWidth: `${shell.headerLogoMinWidth.value}px` }"
          >
            <div
              :class="{ dark: headerForceDark }"
              :data-theme="headerForceDark ? 'dark' : undefined"
            >
              <AppSidebar mode="header-logo" :effective-collapsed="shell.isMobile.value" />
            </div>
          </div>

          <!-- Toggle sidebar button -->
          <AppIconButton
            v-if="shell.showHeaderToggleButton.value"
            class="my-0 mr-1"
            data-guide="shell.sidebar-toggle"
            :tooltip="shell.showSider.value ? t('header.toolbar.sidebar_collapse') : t('header.toolbar.sidebar_expand')"
            @click="shell.handleHeaderToggle"
          >
            <span class="icon-swap">
              <Transition name="icon-swap">
                <Icon
                  :key="shell.showSider.value ? 'close' : 'open'"
                  :icon="shell.showSider.value ? 'lucide:panel-left-close' : 'lucide:panel-left-open'"
                  width="16"
                  height="16"
                />
              </Transition>
            </span>
          </AppIconButton>

          <!-- 收藏夹（收藏常用菜单，跨端同步；可在偏好设置中开关） -->
          <AppFavorites v-if="shell.appStore.widgetFavorites" />

          <!-- Header content (flex-1 fills remaining header space) -->
          <div
            class="flex min-w-0 flex-1 items-center" :class="[{ dark: headerForceDark }]"
            :data-theme="headerForceDark ? 'dark' : undefined"
          >
            <AppHeader :theme="headerTheme" />
          </div>
        </header>

        <!-- Tabbar：随「深色顶栏」一起暗化（与 header 同款：本地 dark class + 组件库暗色） -->
        <div
          v-if="shell.appStore.tabbarEnabled && !shell.isFullContent.value"
          :class="headerTheme"
          :style="shell.tabbarStyle.value"
        >
          <div
            :class="{ dark: headerForceDark }"
            :data-theme="headerForceDark ? 'dark' : undefined"
          >
            <AppTabbar />
          </div>
        </div>
      </div>

      <!-- Page content -->
      <div class="layout-motion flex min-h-0 flex-1 flex-col overflow-hidden" :style="shell.contentStyle.value">
        <!-- 通知横幅：置于正文容器内（容器已按固定顶栏做 margin-top 让位），
             紧贴标签栏下方、块级推下页面内容；放容器外会被固定顶栏遮住并顶出空白条 -->
        <ImpersonationBanner />

        <NotificationBanner />

        <!-- 普通内容：root 由 flex 定高并承载紧凑布局的居中与最大宽度，viewport 是真正 overflow:auto 的那层 -->
        <XhScrollAreaRoot
          v-if="!showSplit"
          class="xh-content-scroll min-h-0 flex-1"
          data-guide="shell.content"
          :class="{ 'xihan-compact-layout': shell.appStore.contentCompact }"
          :style="
            shell.appStore.contentCompact
              ? { maxWidth: `${shell.appStore.contentMaxWidth}px`, margin: '0 auto' }
              : {}
          "
        >
          <XhScrollAreaViewport :ref="shell.setContentScrollEl">
            <!-- content 撑满视口高度，LayoutContentRenderer 的 height:100% 照旧解析得到高度 -->
            <XhScrollAreaContent class="h-full">
              <LayoutContentRenderer :transition-name="shell.transitionName.value" />
            </XhScrollAreaContent>
          </XhScrollAreaViewport>
          <!-- 滑块的行程按轨道节点量：少了 Track 这层，拖滑块与点轨道都会变成空操作 -->
          <XhScrollAreaScrollbar orientation="vertical">
            <XhScrollAreaTrack>
              <XhScrollAreaThumb />
            </XhScrollAreaTrack>
            <XhScrollAreaCorner />
          </XhScrollAreaScrollbar>
          <XhScrollAreaScrollbar orientation="horizontal">
            <XhScrollAreaTrack>
              <XhScrollAreaThumb />
            </XhScrollAreaTrack>
          </XhScrollAreaScrollbar>
        </XhScrollAreaRoot>
        <!-- 分屏对照：锚定标签（主视图）+ 副标签（应用内直接渲染）；reversed 时仅交换视觉顺序 -->
        <div
          v-else
          ref="splitRowRef"
          class="relative flex min-h-0 w-full flex-1 overflow-hidden"
          data-guide="shell.content"
          :class="{ 'split-collapsed': swapPhase === 'shrink' || swapPhase === 'fly' }"
        >
          <!-- reversed 时用 dir 让指针位移与方向键跟着视觉顺序一起翻转 -->
          <XhSplitterRoot
            class="split-row relative h-full min-w-0 flex-1"
            :sizes="splitSizes"
            :panels="splitPanels"
            :dir="splitView.reversed ? 'rtl' : 'ltr'"
            @sizes-change="onSplitSizesChange"
          >
            <template #default="{ dragging }">
              <XhSplitterPanel
                :index="0"
                class="split-anchor h-full"
                :style="{ order: splitView.reversed ? 3 : 1 }"
              >
                <XhScrollAreaRoot class="xh-content-scroll h-full w-full">
                  <XhScrollAreaViewport :ref="shell.setContentScrollEl">
                    <XhScrollAreaContent class="h-full">
                      <LayoutContentRenderer :transition-name="shell.transitionName.value" />
                    </XhScrollAreaContent>
                  </XhScrollAreaViewport>
                  <XhScrollAreaScrollbar orientation="vertical">
                    <XhScrollAreaTrack>
                      <XhScrollAreaThumb />
                    </XhScrollAreaTrack>
                    <XhScrollAreaCorner />
                  </XhScrollAreaScrollbar>
                  <XhScrollAreaScrollbar orientation="horizontal">
                    <XhScrollAreaTrack>
                      <XhScrollAreaThumb />
                    </XhScrollAreaTrack>
                  </XhScrollAreaScrollbar>
                </XhScrollAreaRoot>
              </XhSplitterPanel>

              <XhSplitterResizeTrigger
                :index="0"
                class="split-divider"
                :aria-label="t('tabbar.split_divider')"
                :style="{ order: 2 }"
              />

              <!-- 分割线悬浮工具组：左/右页面各自的替换、刷新、新窗口 + 中部共享操作
                   放在分隔条外面：分隔条是 role=separator，子孙对读屏一律按展示处理，按钮放进去就没人念得到
                   这里是排在分隔条后面的一个零宽锚点，工具组从它那儿居中压在分隔条上 -->
              <div class="split-tools-anchor" :style="{ order: 2 }">
                <div class="split-tools" @pointerdown="forwardSplitDrag">
                  <span class="split-tools__label">{{ t('tabbar.split_left_label') }}</span>
                  <XDropdown :options="splitTabOptions" placement="bottom-start" @select="(key: string) => onSideSelect('left', key)">
                    <XhButton variant="ghost" size="sm" icon-only class="split-tools__btn" :aria-label="t('tabbar.split_switch_left')" @pointerdown.stop>
                      <Icon icon="lucide:replace" width="16" height="16" />
                    </XhButton>
                  </XDropdown>
                  <XIconButton icon="lucide:rotate-cw" :label="t('tabbar.split_reload_left')" class="split-tools__btn" @pointerdown.stop @click="onSideReload('left')" />
                  <XIconButton icon="lucide:external-link" :label="t('tabbar.split_open_left')" class="split-tools__btn" @pointerdown.stop @click="onSideOpen('left')" />

                  <span class="split-tools__sep" />
                  <span class="split-tools__grip">
                    <Icon icon="lucide:grip-vertical" width="16" height="16" />
                  </span>
                  <XIconButton icon="lucide:arrow-left-right" :label="t('tabbar.split_swap')" class="split-tools__btn" @pointerdown.stop @click="swapSplitPanes" />
                  <XIconButton icon="lucide:x" :label="t('tabbar.split_close')" class="split-tools__btn" @pointerdown.stop @click="splitView.close()" />
                  <span class="split-tools__sep" />

                  <span class="split-tools__label">{{ t('tabbar.split_right_label') }}</span>
                  <XDropdown :options="splitTabOptions" placement="bottom-start" @select="(key: string) => onSideSelect('right', key)">
                    <XhButton variant="ghost" size="sm" icon-only class="split-tools__btn" :aria-label="t('tabbar.split_switch_right')" @pointerdown.stop>
                      <Icon icon="lucide:replace" width="16" height="16" />
                    </XhButton>
                  </XDropdown>
                  <XIconButton icon="lucide:rotate-cw" :label="t('tabbar.split_reload_right')" class="split-tools__btn" @pointerdown.stop @click="onSideReload('right')" />
                  <XIconButton icon="lucide:external-link" :label="t('tabbar.split_open_right')" class="split-tools__btn" @pointerdown.stop @click="onSideOpen('right')" />
                </div>
              </div>

              <XhSplitterPanel
                :index="1"
                class="split-secondary h-full"
                :style="{ order: splitView.reversed ? 1 : 3 }"
              >
                <SplitPane ref="splitPaneRef" />
              </XhSplitterPanel>

              <!-- 拖拽遮罩：拖拽期间接管指针，拖动丝滑 -->
              <div v-if="dragging" class="split-drag-overlay" />
            </template>
          </XhSplitterRoot>

          <!-- 互换动画：两枚页面大图标（收缩时弹出 → 交叉飞行 → 展开时消散） -->
          <template v-if="swapPhase !== 'idle'">
            <div class="swap-icon" :style="{ transform: swapIconTransform('left') }">
              <div class="swap-icon__center">
                <div class="swap-icon__card" :class="swapPhase === 'expand' ? 'is-out' : 'is-in'">
                  <Icon :icon="swapIcons.left" width="30" height="30" />
                </div>
              </div>
            </div>
            <div class="swap-icon" :style="{ transform: swapIconTransform('right') }">
              <div class="swap-icon__center">
                <div class="swap-icon__card" :class="swapPhase === 'expand' ? 'is-out' : 'is-in'">
                  <Icon :icon="swapIcons.right" width="30" height="30" />
                </div>
              </div>
            </div>
          </template>
        </div>
      </div>

      <!-- Footer -->
      <!-- 内容最大化时页脚向下滑出画面并让出高度，滑出后打 inert -->
      <footer
        v-if="shell.appStore.footerEnable"
        data-guide="shell.footer"
        :inert="shell.contentMaximized.value || undefined"
        :style="{
          minHeight: `${shell.footerHeight.value}px`,
          marginBottom: shell.isFullContent.value || shell.contentMaximized.value ? `-${shell.footerHeight.value}px` : '0',
          transform: shell.contentMaximized.value ? 'translateY(100%)' : undefined,
          position: shell.appStore.footerFixed ? 'fixed' : 'static',
          width: shell.footerWidth.value,
          zIndex: shell.appStore.footerFixed ? 199 : undefined,
        }"
        class="footer-bar layout-motion bottom-0 flex w-full border-t border-border bg-background text-xs text-muted-foreground"
        :class="shell.isMobile.value ? 'flex-col items-center justify-center gap-0.5 px-3 py-1' : 'flex-row items-center px-4'"
      >
        <!-- Left: Dev version info -->
        <div v-if="shell.appStore.footerShowDevInfo" class="footer-section-left" :class="{ 'text-center': shell.isMobile.value }">
          <a :href="APP_LINKS.github" target="_blank" class="hover:underline">{{ appName }}</a>
          v{{ appVersion }}({{ appBuildTime }})
          · Powered by
          <template v-for="(p, i) in FOUNDATION_PROJECTS" :key="p.name">
            <span v-if="i > 0"> &amp; </span>
            <a :href="p.url" target="_blank" class="hover:underline">{{ p.name }}</a>
          </template>
        </div>
        <div v-else-if="!shell.isMobile.value" class="footer-section-left" />

        <!-- Center: Copyright -->
        <div v-if="shell.appStore.footerShowCopyright && site.copyright.owner" class="footer-section-center">
          <span>
            Copyright &copy; {{ site.copyright.years }}
            <a
              v-if="site.copyright.url"
              :href="site.copyright.url"
              target="_blank"
              class="hover:underline"
            >{{ site.copyright.owner }}</a>
            <span v-else>{{ site.copyright.owner }}</span>.
            All Rights Reserved.
          </span>
        </div>
        <div v-else-if="!shell.isMobile.value" class="footer-section-center" />

        <!-- Right: ICP -->
        <div v-if="shell.appStore.footerShowCopyright && site.copyright.icp" :class="shell.isMobile.value ? '' : 'footer-section-right'">
          <a
            :href="site.copyright.icpUrl || undefined"
            target="_blank"
            class="hover:underline"
          >{{ site.copyright.icp }}</a>
        </div>
        <div v-else-if="!shell.isMobile.value" class="footer-section-right" />
      </footer>
    </div>

    <!-- ==================== Extra ==================== -->
    <AppPreferenceDrawer />
    <AppGlobalSearch />
    <AppFloatToolbar />
    <!-- 壳层扩展浮层（可选模块注册的抽屉/全局对话框） -->
    <component :is="overlay" v-for="(overlay, index) in shellOverlays" :key="index" />
    <AppTabOverview />
    <AppBackTop :footer-height="visibleFooterHeight" />

    <!-- 通知展示分级：登录后弹窗 + 强制阅读拦截（teleport 到 body，位置不敏感） -->
    <NotificationGate />

    <!-- 界面与页面引导（浮层 teleport 到 body）：首次进入时播没看过的章节，入口在标签栏右侧与帮助中心 -->
    <AppGuide />

    <!-- 新版欢迎页（teleport 到 body 的全屏层，首次进入新的版本线时出现一次） -->
    <AppWelcome v-if="welcomeLoaded" />

    <!-- Mobile mask：随移动端侧栏抽屉淡入淡出 -->
    <Transition name="layout-mask">
      <div
        v-if="shell.maskVisible.value"
        class="fixed left-0 top-0 h-full w-full bg-overlay"
        :style="{ zIndex: 200 }"
        @click="shell.handleClickMask"
      />
    </Transition>
  </div>
</template>

<style scoped>
/* 分屏容器：与内容区齐平，四角不圆。分隔条粗细放在这一层，工具组的锚点也要读它 */
.split-row {
  --xh-splitter-radius: 0;
  --xh-splitter-trigger-thickness: 6px;
}

/* 分屏分隔条：配色经组件库皮肤的自定义属性接入本站主题色 */
.split-divider {
  --xh-splitter-trigger-bg: var(--xh-border-default);
  --xh-splitter-trigger-bg-hover: color-mix(in srgb, var(--xh-fg-brand) 50%, transparent);
  --xh-splitter-trigger-bg-dragging: color-mix(in srgb, var(--xh-fg-brand) 50%, transparent);
}

/* 工具组的锚点：零宽的一列，紧跟分隔条，再往回拉半条分隔条宽——正好落在分隔条中线上
   两侧外边距一负一正、合计为零，不占面板的宽度；逻辑方向属性让 rtl（左右互换）下照样对齐 */
.split-tools-anchor {
  position: relative;
  flex: none;
  inline-size: 0;
  margin-inline: calc(var(--xh-splitter-trigger-thickness) / -2) calc(var(--xh-splitter-trigger-thickness) / 2);
}

/* 分割线悬浮工具组：垂直胶囊，悬浮在分隔条中央，不占两侧空间
   默认隐藏，悬停分割线或工具组自身、分隔条获得焦点、工具组内有焦点或拖拽中才显示 */
.split-tools {
  position: absolute;
  top: 50%;
  inset-inline-start: 0;
  z-index: 21;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-0_5);
  padding: var(--xh-space-2) var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background: var(--xh-bg-surface);
  border: 1px solid var(--xh-border-default);
  box-shadow: 0 6px 22px color-mix(in srgb, var(--xh-fg-default) 12%, transparent);
  transform: translate(-50%, -50%);
  cursor: col-resize;
  opacity: 0;
  pointer-events: none;
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.split-divider:is(:hover, :focus, [data-dragging]) + .split-tools-anchor .split-tools,
.split-tools:is(:hover, :focus-within) {
  opacity: 1;
  pointer-events: auto;
}

/* 左/右分组小标签 */
.split-tools__label {
  padding: var(--xh-space-0_5) 0;
  font-size: var(--xh-font-size-xs);
  line-height: 1;
  color: var(--xh-fg-muted);
  user-select: none;
}

/* 分组分隔线 */
.split-tools__sep {
  width: 20px;
  height: 1px;
  margin: 4px 0;
  background: var(--xh-border-default);
}

/* 拖拽手柄：按下由工具组转交给分隔条，工具组里也能拖 */
.split-tools__grip {
  display: inline-flex;
  padding: var(--xh-space-0_5) 0;
  color: var(--xh-fg-muted);
  cursor: col-resize;
}

/* 工具组里的钮是组件库的纯图标 ghost 钮；正方盒排在竖直胶囊里取圆形，经按钮的公开槽给 */
.split-tools__btn {
  --xh-button-radius: var(--xh-shape-circle);
}

/* 拖拽遮罩：覆盖整个分屏行，拖拽期间接管指针避免卡顿 */
.split-drag-overlay {
  position: absolute;
  inset: 0;
  z-index: 20;
  cursor: col-resize;
}

/* 左右互换动画：两屏向中心收缩淡出（split-collapsed），expand 时过渡回原状 */
.split-anchor,
.split-secondary {
  transform-origin: center;
  transition:
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-sweep),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-sweep);
}

.split-collapsed .split-anchor,
.split-collapsed .split-secondary {
  transform: scale(0.62);
  opacity: 0;
  pointer-events: none;
}

/* 飞行图标：外层（.swap-icon）负责定位与飞行（transition transform），
   内层卡片（__card）负责弹入/消散动画——分层避免 animation 覆盖 transform 定位 */
.swap-icon {
  position: absolute;
  inset-inline-start: 0;
  top: 0;
  z-index: 22;
  pointer-events: none;
  transition: transform var(--xh-motion-duration-slide) var(--xh-motion-ease-sweep);
}

.swap-icon__center {
  transform: translate(-50%, -50%);
}

.swap-icon__card {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 64px;
  height: 64px;
  border-radius: calc(var(--xh-shape-control) * 2);
  background: var(--xh-bg-surface);
  border: 1px solid var(--xh-border-default);
  box-shadow: 0 12px 32px color-mix(in srgb, var(--xh-fg-default) 15%, transparent);
  color: var(--xh-fg-brand);
}

.swap-icon__card.is-in {
  animation: swap-card-in var(--xh-motion-duration-move) var(--xh-motion-ease-settle) both;
}

.swap-icon__card.is-out {
  animation: swap-card-out var(--xh-motion-duration-move) var(--xh-motion-ease-exit) both;
}

@keyframes swap-card-in {
  from {
    transform: scale(0.3);
    opacity: 0;
  }
}

@keyframes swap-card-out {
  to {
    transform: scale(0.4);
    opacity: 0;
  }
}

/* 移动端侧栏遮罩：只动不透明度，退场比进场快 */
.layout-mask-enter-active {
  transition: opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.layout-mask-leave-active {
  transition: opacity var(--xh-motion-duration-exit) var(--xh-motion-ease-exit);
}

.layout-mask-enter-from,
.layout-mask-leave-to {
  opacity: 0;
}

.footer-bar {
  gap: var(--xh-space-2);
}

.footer-bar.flex-col {
  gap: var(--xh-space-1);
}

.footer-section-left {
  flex: 1;
  min-width: 0;
  text-align: left;
}

.footer-section-center {
  flex: 0 0 auto;
  text-align: center;
  white-space: nowrap;
}

.footer-section-right {
  flex: 1;
  min-width: 0;
  text-align: right;
}

.footer-bar :deep(a) {
  color: var(--xh-fg-default);
  text-decoration: none;
}
</style>
