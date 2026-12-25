<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { ComponentPublicInstance } from 'vue'
import type { LayoutRouteRecord } from '../contracts'
import type { AppDropdownOption, AppMenuOption } from '~/types'

import { XhKbd } from '@xihan-ui/vue'
import { computed, h, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { GLOBAL_HOTKEYS, toast, useIsMobile } from '~/composables'
import { useTheme } from '~/hooks'
import { Icon } from '~/iconify'
import { useAppContext, useAppStore, useAuthStore, useLayoutBridgeStore, useNotificationStore, useUserStore } from '~/stores'
import { NotificationStatus } from '~/types/enums'
import { MENU_TRAILING_ICONS, useContextSwitch, useEffectiveLayoutMode, useHeaderSqueeze, useLayoutMenuDomain, useWidgetPlacement } from '../composables'
import AppIconButton from './AppIconButton.vue'
import DemoReadOnlyBadge from './header/DemoReadOnlyBadge.vue'
import HeaderNav from './header/HeaderNav.vue'
import HeaderToolbar from './header/HeaderToolbar.vue'
import HeaderTopMenu from './header/HeaderTopMenu.vue'
import ImpersonationDialog from './ImpersonationDialog.vue'
import { renderHorizontalBadgeLabel } from './MenuBadge.vue'
import SwitchRolesDialog from './SwitchRolesDialog.vue'

interface Props {
  theme?: string
}

/**
 * 顶栏主体：左侧后退、前进与刷新，中间面包屑或横向菜单，右侧工具区与用户菜单
 *
 * 根是并列的多个节点，由布局摆进顶栏里侧栏开关与收藏夹之后的那一截
 * 站内信在这里拉取、标记并随推送节流重拉，交给工具区的通知浮层展示；模仿登录与切换角色的对话框也挂在这里
 */
defineOptions({ name: 'AppHeader' })
withDefaults(defineProps<Props>(), { theme: 'light' })

const appStore = useAppStore()
const userStore = useUserStore()
const authStore = useAuthStore()
const layoutBridgeStore = useLayoutBridgeStore()
const notificationStore = useNotificationStore()
const appContext = useAppContext()
const { t, te } = useI18n()
// 小屏（<768）不放后退 / 前进与刷新：手机浏览器与系统手势自带，标签栏右端也有刷新，省下的位置留给右上角的账号入口
const { isMobile } = useIsMobile()
const { isDark, toggleThemeWithTransition } = useTheme()
const showImpersonationDialog = ref(false)
const showSwitchRolesDialog = ref(false)
const {
  route,
  router,
  baseMenuSource,
  toLayoutMeta,
  resolveFullPath,
  resolveFirstNavigablePath,
  buildMenuOptionsFromRoutes,
  findMatchedRoutePath,
  openExternalIfMatch,
} = useLayoutMenuDomain()

// 偏好设置入口与顶栏工具一样按位置落到顶栏或悬浮组，二者互斥
const widgetPlacement = useWidgetPlacement()
const showPreferencesInHeader = computed(() => widgetPlacement.preference.value === 'header')

// 顶栏挤不下时先把命令面板收成图标钮，再把「自动」的工具从左往右依次让到悬浮组，面包屑最后才截断：
// 量的是右侧工具区所在的这一行
const toolbarRef = ref<ComponentPublicInstance | null>(null)
const breadcrumbRef = ref<HTMLElement | null>(null)
const menuAreaRef = ref<HTMLElement | null>(null)
const toolbarEl = computed(() => toolbarRef.value?.$el as HTMLElement | undefined)
const headerRowEl = computed(() => toolbarEl.value?.parentElement)
useHeaderSqueeze(headerRowEl, toolbarEl, breadcrumbRef, menuAreaRef)

const hasBack = ref(false)
const hasForward = ref(false)

/** 按路由写进 history.state 的前后地址，判断能不能后退、前进 */
function updateHistoryState() {
  const state = window.history.state
  hasBack.value = state?.back != null
  hasForward.value = state?.forward != null
}

const canGoBack = computed(() => hasBack.value)
const canGoForward = computed(() => hasForward.value)

const isFullscreen = ref(false)

const effectiveLayoutMode = useEffectiveLayoutMode()
const isTopNavLayout = computed(() => effectiveLayoutMode.value === 'top')
const isMixedNavLayout = computed(() => effectiveLayoutMode.value === 'mix')
const isHeaderMixedLayout = computed(() => effectiveLayoutMode.value === 'header-mix')
const showTopMenu = computed(
  () => isTopNavLayout.value || isMixedNavLayout.value || isHeaderMixedLayout.value,
)
const showBreadcrumb = computed(() => !showTopMenu.value && appStore.breadcrumbEnabled)

/**
 * 顶栏空间先给横向菜单：菜单一行装不下就把命令面板收成图标钮，让出它那一截宽度
 * 展开与收起用同一把尺量，避免来回抖动——收起后要再展开，富余量必须够放回展开态与图标态的差值
 */
const SEARCH_ICON_WIDTH = 32
const SEARCH_RESTORE_SPARE = 8
const searchCompact = ref(false)
/** 展开态比图标态多占的宽度：收起前量一次记住（文案随语言变，不能写死） */
const searchExpandedGain = ref(0)

/** 横向菜单量完内容与空档后，决定命令面板收成图标还是铺开 */
function onTopMenuFitChange(metrics: { content: number, available: number }) {
  // 窄屏（<lg）横向菜单整条不显示，没有要让的对象，命令面板照常铺开
  if (metrics.available <= 0) {
    searchCompact.value = false
    return
  }
  // 此刻铺开着：先量出收起能省多少宽度，菜单装不下就收起
  if (!searchCompact.value) {
    const trigger = document.querySelector<HTMLElement>('header .search-trigger')
    if (trigger) {
      searchExpandedGain.value = Math.max(trigger.offsetWidth - SEARCH_ICON_WIDTH, 0)
    }
    searchCompact.value = metrics.content > metrics.available
    return
  }
  // 此刻收着：富余的宽度放得回铺开态才铺开
  if (metrics.available - metrics.content >= searchExpandedGain.value + SEARCH_RESTORE_SPARE) {
    searchCompact.value = false
  }
}

// 换到没有横向菜单的布局：命令面板恢复完整形态
watch(showTopMenu, (value) => {
  if (!value) {
    searchCompact.value = false
  }
})

/** 拆分菜单的布局：顶栏只放一级目录，下级由侧栏展示 */
const isSplitMode = computed(
  () => (appStore.navigationSplit && isMixedNavLayout.value) || isHeaderMixedLayout.value,
)

const topMenuSource = computed<LayoutRouteRecord[]>(() => baseMenuSource.value)

/** 没带图标集前缀的按 lucide 认，空的原样返回 */
function resolveIcon(icon: string) {
  if (!icon)
    return icon
  return icon.includes(':')
    ? icon
    : `lucide:${icon}`
}

/** 菜单项图标的渲染函数 */
function renderRouteIcon(icon: string) {
  return () => h(Icon, {
    icon: resolveIcon(icon),
  })
}

/** 菜单标题是 i18n 键就翻译，不是原样显示 */
function translateMenuTitle(title: string, _fallback: string) {
  return te(title)
    ? t(title)
    : title
}

const topMenuOptions = computed<AppMenuOption[]>(() => {
  const options = buildMenuOptionsFromRoutes(topMenuSource.value, {
    keyBy: 'path',
    translate: translateMenuTitle,
    iconRenderer: renderRouteIcon,
    badgeLabelRenderer: renderHorizontalBadgeLabel,
    trailingIcon: kind => h(Icon, {
      icon: MENU_TRAILING_ICONS[kind],
      width: 13,
      height: 13,
      style: 'opacity:0.5;flex-shrink:0',
    }),
  })
  // 下级归侧栏，顶栏的入口不带子菜单
  if (isSplitMode.value) {
    return options.map(item => ({ ...item, children: undefined }))
  }
  return options
})

/** 顶栏高亮的入口：拆分布局取当前页所在的一级目录，其余布局取路由自己的菜单路径 */
const topMenuActive = computed(() => {
  if (!isSplitMode.value) {
    return String(route.meta?.activePath || route.path || '')
  }
  return (
    findMatchedRoutePath(topMenuSource.value)
    ?? resolveFullPath(topMenuSource.value.find(item => !toLayoutMeta(item).hidden)?.path ?? '')
  )
})

/** 面包屑各层，每层带上同级页面供下拉切换；只有一层时可按偏好整条不显示 */
const breadcrumbs = computed(() => {
  const matched = route.matched.filter(item => item.meta?.title && !item.meta?.hidden)
  if (appStore.breadcrumbHideOnlyOne && matched.length <= 1) {
    return []
  }
  return matched.map((item, index) => {
    const parent = index > 0
      ? matched[index - 1]
      : null
    const siblings = (parent?.children ?? [])
      .filter(sibling => sibling.meta?.title && !sibling.meta?.hidden)
      .map((sibling) => {
        const siblingTitle = String(sibling.meta?.title ?? '')
        const siblingIcon = sibling.meta?.icon as string | undefined
        return {
          key: resolveFullPath(sibling.path, parent?.path ?? ''),
          label: te(siblingTitle)
            ? t(siblingTitle)
            : siblingTitle,
          icon: siblingIcon
            ? () => h(Icon, {
                icon: resolveIcon(siblingIcon),
              })
            : undefined,
        }
      })
    const titleKey = String(item.meta?.title)
    return {
      title: te(titleKey)
        ? t(titleKey)
        : titleKey,
      path: item.path,
      icon: appStore.breadcrumbShowIcon ? (item.meta?.icon as string | undefined) : undefined,
      siblings,
    }
  })
})

const shortcutLabelStyle = 'display:inline-flex;align-items:center;gap:var(--xh-space-1_5)'

/** 菜单行尾的快捷键：小号等宽字、细描边的扁键帽，键与键之间隔一个字宽 */
const shortcutKbdStyle = {
  '--xh-kbd-h': 'var(--xh-space-5)',
  '--xh-kbd-min-w': 'auto',
  '--xh-kbd-px': 'var(--xh-space-1_5)',
  '--xh-kbd-gap': '1ch',
  '--xh-kbd-radius': 'var(--xh-shape-inset)',
  '--xh-kbd-border': 'hsl(var(--border))',
  '--xh-kbd-bg': 'hsl(var(--muted))',
  '--xh-kbd-fg': 'hsl(var(--muted-foreground))',
  '--xh-kbd-font': 'var(--xh-font-family-mono)',
  '--xh-kbd-font-size': 'var(--xh-text-caption-size)',
}

// 只有一处可去时，顶栏不出上下文切换
const { canSwitchContext } = useContextSwitch()

/**
 * 当前上下文的显示名：平台侧是平台管理，租户侧是租户名；没有别处可去（见 useContextSwitch）时不展示
 * 平台侧用短文案：控制中心切换页标题的全称在长文本语言下放不进顶栏钮的最大宽
 */
const contextLabel = computed(() => {
  if (!canSwitchContext.value || !userStore.userInfo) {
    return null
  }
  return userStore.userInfo.isPlatform
    ? t('header.context.platform')
    : (userStore.userInfo.tenantName || null)
})

const userOptions = computed<AppDropdownOption[]>(() => [
  // 个人中心的路由由应用注册（appContext.shellRoutes）；未配置则不展示该项，免得留一个点了没反应的死菜单
  // 控制中心（切换租户 / 进入平台）不在这里：顶栏的上下文切换按钮就是它的入口
  ...(appContext.shellRoutes.profile
    ? [
        {
          label: t('header.user.profile'),
          key: 'profile',
          icon: () => h(Icon, { icon: 'lucide:user' }),
        },
      ]
    : []),
  // 切换本会话激活的角色；模仿态的会话服务端不让切，这里也不出
  ...(!userStore.userInfo?.isImpersonating && appContext.apis.sessionRoleApi
    ? [
        {
          label: t('header.switch_roles.entry'),
          key: 'switch-roles',
          icon: () => h(Icon, { icon: 'lucide:users-round' }),
        },
      ]
    : []),
  // 能否发起模仿由服务端判定后随用户信息下发；模仿态下服务端恒返回 false，此时只出「退出模仿」
  ...(userStore.userInfo?.canImpersonate
    ? [
        {
          label: t('header.impersonation.entry'),
          key: 'impersonate',
          icon: () => h(Icon, { icon: 'lucide:user-round-cog' }),
        },
      ]
    : []),
  ...(userStore.userInfo?.isImpersonating
    ? [
        {
          label: t('header.impersonation.stop'),
          key: 'stop-impersonation',
          icon: () => h(Icon, { icon: 'lucide:user-round-x' }),
        },
      ]
    : []),
  ...(appStore.widgetLockScreen
    ? [
        {
          label: () =>
            h('span', { style: shortcutLabelStyle }, [
              h('span', t('header.user.lock')),
              ...(appStore.shortcutEnable && appStore.shortcutLock
                ? [
                    h(XhKbd, {
                      keys: [...GLOBAL_HOTKEYS.lock],
                      style: shortcutKbdStyle,
                    }),
                  ]
                : []),
            ]),
          key: 'lock',
          icon: () => h(Icon, { icon: 'lucide:lock' }),
        },
      ]
    : []),
  { key: 'divider', type: 'divider' },
  {
    label: () =>
      h('span', { style: shortcutLabelStyle }, [
        h('span', t('header.user.logout')),
        ...(appStore.shortcutEnable && appStore.shortcutLogout
          ? [
              h(XhKbd, {
                keys: [...GLOBAL_HOTKEYS.logout],
                style: shortcutKbdStyle,
              }),
            ]
          : []),
      ]),
    key: 'logout',
    icon: () => h(Icon, { icon: 'lucide:log-out' }),
  },
])

/** 用户菜单各项的动作：退出、跳转、开对话框、锁屏 */
async function handleUserAction(key: string) {
  if (key === 'logout') {
    await authStore.logout()
    return
  }
  if (key === 'profile' && appContext.shellRoutes.profile) {
    router.push(appContext.shellRoutes.profile)
    return
  }
  if (key === 'control-center' && appContext.shellRoutes.controlCenter) {
    router.push(appContext.shellRoutes.controlCenter)
    return
  }
  if (key === 'impersonate') {
    showImpersonationDialog.value = true
    return
  }
  if (key === 'switch-roles') {
    showSwitchRolesDialog.value = true
    return
  }
  // 退出模仿成功会整页重建，只有失败才留在这里提示
  if (key === 'stop-impersonation') {
    try {
      await authStore.stopImpersonation()
    }
    catch (error) {
      toast.danger((error as Error)?.message || t('header.impersonation.stop_failed'))
    }
    return
  }
  if (key === 'lock') {
    layoutBridgeStore.requestLockScreen()
  }
}

/** 切换明暗，动画从点击处扩散 */
function handleThemeToggle(event: MouseEvent) {
  toggleThemeWithTransition(event)
}

/** 点面包屑的某一层或它的同级页面，跳过去 */
function handleBreadcrumbSelect(path: string) {
  if (path && path !== route.path) {
    router.push(path)
  }
}

/** 点横向菜单的入口 */
function handleTopMenuSelect(path: string) {
  if (!path || path === route.path) {
    return
  }
  // 外链另开窗口，不走路由
  if (openExternalIfMatch(path)) {
    return
  }
  // 没有拆分：入口就是页面，直接去
  if (!isSplitMode.value) {
    router.push(path)
    return
  }
  // 拆分布局：入口是一级目录，去它下面第一个能到的页面，侧栏随之换成它的下级
  const rootMenu = topMenuSource.value.find(item => resolveFullPath(item.path) === path)
  if (!rootMenu) {
    return
  }
  const targetPath = resolveFirstNavigablePath(rootMenu)
  if (targetPath && targetPath !== route.path) {
    router.push(targetPath)
  }
}

/** 整页刷新（等效浏览器刷新 / F5），区别于标签页级的软刷新 */
function handleReloadPage() {
  window.location.reload()
}

/** 打开偏好设置抽屉 */
function openPreferenceDrawer() {
  layoutBridgeStore.requestOpenPreferenceDrawer()
}

// ===== 通知弹窗 =====
const NOTIFICATION_RECEIVED_EVENT = 'xihan:notification-received'
let signalRThrottleTimer: ReturnType<typeof setTimeout> | null = null

/** 拉取站内信列表；没有登录用户时不拉 */
async function loadNotifications() {
  const userId = userStore.userInfo?.basicId
  if (!userId)
    return
  notificationStore.loading = true
  try {
    const list = await appContext.apis.userInboxApi.list(userId, true, userStore.userInfo?.tenantId)
    notificationStore.setItems(list.map(n => ({
      basicId: n.basicId,
      title: n.title,
      content: n.content ?? undefined,
      contentFormat: n.contentFormat,
      notificationType: n.notificationType,
      notificationStatus: n.notificationStatus,
      sendTime: n.sendTime,
      readTime: n.readTime ?? undefined,
      confirmTime: n.confirmTime ?? undefined,
      isGlobal: n.isGlobal,
      needConfirm: n.needConfirm,
      icon: n.icon ?? undefined,
      link: n.link ?? undefined,
    })))
  }
  catch {
    // 静默失败，不阻塞主流程
  }
  finally {
    notificationStore.loading = false
  }
}

/** 标记一条已读：先在界面上生效，失败再还原 */
async function handleNotificationMarkRead(id: string) {
  const userId = userStore.userInfo?.basicId
  if (!userId)
    return
  const prev = notificationStore.items.find(n => n.basicId === id)
  const prevStatus = prev?.notificationStatus
  const prevReadTime = prev?.readTime
  notificationStore.markItemRead(id)
  try {
    await appContext.apis.userInboxApi.markRead(id, userId, userStore.userInfo?.tenantId)
  }
  catch {
    // 没标成：放回原来的状态与阅读时间
    if (prev && prevStatus !== undefined) {
      prev.notificationStatus = prevStatus
      prev.readTime = prevReadTime
    }
  }
}

/** 确认一条需确认的通知：先在界面上生效，失败就重新拉取 */
async function handleNotificationConfirm(id: string) {
  const userId = userStore.userInfo?.basicId
  if (!userId)
    return
  notificationStore.markItemConfirmed(id)
  try {
    await appContext.apis.userInboxApi.confirm(id, userId, userStore.userInfo?.tenantId)
  }
  catch {
    await loadNotifications()
  }
}

/** 全部标为已读：先记下未读的几条，失败时逐条还原 */
async function handleNotificationMarkAllRead() {
  const userId = userStore.userInfo?.basicId
  if (!userId)
    return
  const snapshot = notificationStore.items
    .filter(n => n.notificationStatus === NotificationStatus.Unread)
    .map(n => ({ id: n.basicId, status: n.notificationStatus, readTime: n.readTime }))
  notificationStore.markAllRead()
  try {
    await appContext.apis.userInboxApi.markAllRead(userId, userStore.userInfo?.tenantId)
  }
  catch {
    // 没标成：等待期间列表可能重拉过，按 id 找还在的逐条放回
    for (const s of snapshot) {
      const item = notificationStore.items.find(n => n.basicId === s.id)
      if (item) {
        item.notificationStatus = s.status
        item.readTime = s.readTime
      }
    }
  }
}

/** 去站内信页面；应用没注册这个页面就不跳 */
function handleNotificationViewAll() {
  if (appContext.shellRoutes.inbox) {
    router.push(appContext.shellRoutes.inbox)
  }
}

/** 收到实时推送：2 秒内来多少条都只全量重拉一次 */
function handleSignalRNotification() {
  if (signalRThrottleTimer)
    return
  signalRThrottleTimer = setTimeout(() => {
    signalRThrottleTimer = null
    loadNotifications()
  }, 2000)
}

/** 按浏览器的实际状态更新，按 Esc 退出全屏时图标也跟着变 */
function syncFullscreenState() {
  isFullscreen.value = Boolean(document.fullscreenElement)
}

/** 进入或退出全屏 */
function toggleFullscreen() {
  if (document.fullscreenElement) {
    document.exitFullscreen()
    return
  }
  document.documentElement.requestFullscreen()
}

onMounted(() => {
  syncFullscreenState()
  document.addEventListener('fullscreenchange', syncFullscreenState)
  updateHistoryState()
  window.addEventListener('popstate', updateHistoryState)
  // 加载通知 & 监听 SignalR 推送
  loadNotifications()
  window.addEventListener(NOTIFICATION_RECEIVED_EVENT, handleSignalRNotification)
})

// 卸载：摘掉挂载时加的监听
onBeforeUnmount(() => {
  document.removeEventListener('fullscreenchange', syncFullscreenState)
  window.removeEventListener('popstate', updateHistoryState)
  window.removeEventListener(NOTIFICATION_RECEIVED_EVENT, handleSignalRNotification)
})

// 换了页面重新判断能不能后退、前进；等这次导航写完 history 再看
watch(() => route.fullPath, () => {
  nextTick(() => updateHistoryState())
})
</script>

<template>
  <!-- Back / Forward buttons（小屏隐藏） -->
  <template v-if="appStore.breadcrumbNavButtons && !isMobile">
    <AppIconButton
      class="my-0 rounded-md"
      data-guide="shell.history"
      :tooltip="t('header.toolbar.nav_back')"
      :disabled="!canGoBack"
      @click="router.back()"
    >
      <Icon icon="lucide:arrow-left" class="size-4" />
    </AppIconButton>
    <AppIconButton
      class="my-0 rounded-md"
      :tooltip="t('header.toolbar.nav_forward')"
      :disabled="!canGoForward"
      @click="router.forward()"
    >
      <Icon icon="lucide:arrow-right" class="size-4" />
    </AppIconButton>
  </template>

  <!-- Refresh button (left widget，小屏隐藏) — 整页刷新，等效浏览器 F5 -->
  <AppIconButton
    v-if="appStore.widgetRefresh && !isMobile"
    class="my-0 mr-1 rounded-md"
    data-guide="shell.refresh"
    :tooltip="t('header.toolbar.refresh_page')"
    @click="handleReloadPage"
  >
    <Icon icon="lucide:refresh-cw" class="size-4" />
  </AppIconButton>

  <!-- Breadcrumb：允许被压缩（min-w-0），但顶栏挤压时排在最后让：命令面板收成图标、「自动」的工具让到悬浮组之后，
       才由 HeaderNav 单行截断，不折成两行 -->
  <div v-if="showBreadcrumb" ref="breadcrumbRef" class="hidden min-w-0 lg:block" data-guide="shell.breadcrumb">
    <HeaderNav
      :app-store="appStore"
      :breadcrumbs="breadcrumbs"
      @breadcrumb-select="handleBreadcrumbSelect"
    />
  </div>

  <!-- Menu area：弹性区，放得下时多出来的宽度都在它身上，顶栏挤压按它量空档 -->
  <div ref="menuAreaRef" class="flex flex-1 items-center min-w-0">
    <!-- 菜单铺满整条空档：排得下时按对齐方式摆，排不下时在里面横向滚动 -->
    <div v-if="showTopMenu" class="hidden min-w-0 flex-1 items-center xihan-top-menu lg:flex" data-guide="shell.top-menu">
      <HeaderTopMenu
        :options="topMenuOptions"
        :active-key="topMenuActive"
        :align="appStore.headerMenuAlign"
        @select="handleTopMenuSelect"
        @fit-change="onTopMenuFitChange"
      />
    </div>
  </div>

  <DemoReadOnlyBadge />

  <!-- Right toolbar widgets -->
  <HeaderToolbar
    ref="toolbarRef"
    :app-store="appStore"
    :user-store="userStore"
    :is-dark="isDark"
    :is-fullscreen="isFullscreen"
    :show-preferences-in-header="showPreferencesInHeader"
    :search-compact="searchCompact || widgetPlacement.searchSqueezed.value"
    :user-options="userOptions"
    :context-label="contextLabel"
    :context-is-platform="userStore.userInfo?.isPlatform ?? false"
    :notification-all-items="notificationStore.allItems"
    :notification-mentioned-items="notificationStore.mentionedItems"
    :notification-unread-all="notificationStore.unreadAll"
    :notification-unread-mentioned="notificationStore.unreadMentioned"
    :notification-unread-count="notificationStore.unreadCount"
    :notification-loading="notificationStore.loading"
    @theme-toggle="handleThemeToggle"
    @notification-mark-read="handleNotificationMarkRead"
    @notification-confirm="handleNotificationConfirm"
    @notification-mark-all-read="handleNotificationMarkAllRead"
    @notification-view-all="handleNotificationViewAll"
    @notification-refresh="loadNotifications"
    @fullscreen-toggle="toggleFullscreen"
    @preferences-open="openPreferenceDrawer"
    @user-action="handleUserAction"
  />

  <!-- 模仿登录：由用户菜单打开，选中目标即以其身份重建会话 -->
  <ImpersonationDialog v-model:show="showImpersonationDialog" />
  <SwitchRolesDialog v-model:show="showSwitchRolesDialog" />
</template>
