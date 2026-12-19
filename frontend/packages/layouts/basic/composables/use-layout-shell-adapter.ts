/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ComponentPublicInstance, CSSProperties } from 'vue'
import type { HeaderMode } from '../contracts'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { MOBILE_BREAKPOINT } from '~/composables/useIsMobile'
import { setScrollRoot } from '~/composables/useScrollRoot'
import { useContentMaximize } from '~/hooks'
import { useAppStore, useLayoutBridgeStore } from '~/stores'
import { useEffectiveLayoutMode } from './use-effective-layout-mode'
import { useLayout } from './use-layout'

/** 顶栏高度（px）：布局偏移按它算，侧栏品牌区与它等高 */
export const LAYOUT_HEADER_HEIGHT = 50

/** 布局外壳的尺寸与开合：由布局模式、偏好、视口和滚动算出侧栏、顶栏、标签栏、正文与页脚各占多大、摆在哪 */
export function useLayoutShellAdapter() {
  const SIDEBAR_COLLAPSE_WIDTH = 60
  const SIDEBAR_MIXED_WIDTH = 80
  const HEADER_TRIGGER_DISTANCE = 12
  const Z_INDEX_BASE = 200

  const appStore = useAppStore()
  const layoutBridgeStore = useLayoutBridgeStore()
  const route = useRoute()
  const { contentIsMaximize: contentMaximized } = useContentMaximize()

  const viewportWidth = ref(typeof window !== 'undefined'
    ? window.innerWidth
    : 1200)
  const isMobile = computed(() => viewportWidth.value < MOBILE_BREAKPOINT)
  const isNarrowScreen = computed(() => viewportWidth.value < 960)

  const {
    currentLayout,
    isFullContent,
    isHeaderNav,
    isMixedNav,
    isSideMixedNav,
    isHeaderMixedNav,
    isHeaderSidebarNav,
    isSideMode,
    isDualColumnMode,
    showHeaderNav,
  } = useLayout(useEffectiveLayoutMode())

  const sidebarCollapse = ref(appStore.sidebarCollapsed)
  const sidebarExpandOnHovering = ref(false)
  const headerIsHidden = ref(false)
  const mobileSidebarOpen = ref(false)
  const scrollY = ref(0)
  const contentScrollEl = ref<HTMLElement | null>(null)
  const mouseY = ref(0)

  const sidebarExtraVisible = ref(false)
  const sidebarExtraCollapse = ref(false)

  const headerMode = computed<HeaderMode>(() => appStore.headerMode as HeaderMode)
  const isHeaderAutoMode = computed(() => headerMode.value === 'auto')
  const isHeaderAutoScrollMode = computed(() => headerMode.value === 'auto-scroll')

  const headerHeight = computed(() => LAYOUT_HEADER_HEIGHT)
  const tabbarHeight = computed(() => 40)
  const footerHeight = computed(() => {
    if (isNarrowScreen.value) {
      return appStore.footerShowDevInfo ? 36 : 24
    }
    return 32
  })

  // 顶部外壳的高度：顶栏加标签栏，不显示的那块不算
  const headerWrapperHeight = computed(() => {
    let height = 0
    if (appStore.headerShow && !isFullContent.value && !contentMaximized.value) {
      height += headerHeight.value
    }
    if (appStore.tabbarEnabled && !isFullContent.value) {
      height += tabbarHeight.value
    }
    return height
  })

  const sidebarWidth = computed(() => appStore.sidebarWidth)

  const getSideCollapseWidth = computed(() => {
    return SIDEBAR_MIXED_WIDTH
  })

  const sidebarEnableState = computed(() => {
    if (isMobile.value)
      return true
    return !isHeaderNav.value && appStore.sidebarShow
  })

  const sidebarMarginTop = computed(() => {
    return isMixedNav.value && !isMobile.value
      ? headerHeight.value
      : 0
  })

  /**
   * 侧栏露出来时该有多宽。内容最大化、顶栏开关藏起侧栏期间，侧栏照这个宽度整块滑出画面
   * （translate3d(-100%)），不是先把宽度收成 0 再藏
   */
  const sidebarShownWidth = computed(() => {
    if (!isMobile.value && isHeaderNav.value)
      return 0
    if ((isHeaderMixedNav.value || isSideMixedNav.value) && !isMobile.value) {
      return SIDEBAR_MIXED_WIDTH
    }
    if (sidebarCollapse.value) {
      return isMobile.value ? 0 : getSideCollapseWidth.value
    }
    return sidebarWidth.value
  })

  /** 侧栏实际占据的宽度：收起期间为 0，正文直接占满 */
  const getSidebarWidth = computed(() => {
    if (contentMaximized.value)
      return 0
    if (!appStore.sidebarShow)
      return 0
    if (!sidebarEnableState.value)
      return 0
    return sidebarShownWidth.value
  })

  const sidebarExtraWidth = computed(() => {
    return sidebarExtraCollapse.value ? SIDEBAR_COLLAPSE_WIDTH : sidebarWidth.value
  })

  const headerFixed = computed(() => {
    return (
      isMixedNav.value
      || headerMode.value === 'fixed'
      || isHeaderAutoScrollMode.value
      || isHeaderAutoMode.value
    )
  })

  const showSidebar = computed(() => {
    return isSideMode.value && sidebarEnableState.value && !appStore.sidebarShow === false
  })

  const maskVisible = computed(() => mobileSidebarOpen.value && isMobile.value)

  // 侧栏占掉多宽、右边还剩多宽：固定的顶栏与页脚按它让开侧栏；顶部导航与混合布局的外壳横跨整屏，不扣
  const mainStyle = computed(() => {
    let width = '100%'
    let sidebarAndExtraWidth = '0'

    if (
      headerFixed.value
      && currentLayout.value !== 'top'
      && currentLayout.value !== 'mix'
      && currentLayout.value !== 'header-sidebar'
      && showSidebar.value
      && !isMobile.value
    ) {
      const isSideNavEffective
        = (isSideMixedNav.value || isHeaderMixedNav.value)
          && appStore.sidebarExpandOnHover
          && sidebarExtraVisible.value

      // 副栏钉住并开着：主栏与副栏一起让
      if (isSideNavEffective) {
        const sideCollapseW = sidebarCollapse.value
          ? getSideCollapseWidth.value
          : SIDEBAR_MIXED_WIDTH
        const sideW = sidebarExtraCollapse.value ? SIDEBAR_COLLAPSE_WIDTH : sidebarWidth.value
        sidebarAndExtraWidth = `${sideCollapseW + sideW}px`
        width = `calc(100% - ${sidebarAndExtraWidth})`
      }
      else {
        // 其余只让主栏；没钉住时悬停展开浮在正文上，仍按收起的宽度让
        sidebarAndExtraWidth
          = sidebarExpandOnHovering.value && !appStore.sidebarExpandOnHover
            ? `${getSideCollapseWidth.value}px`
            : `${getSidebarWidth.value}px`
        width = `calc(100% - ${sidebarAndExtraWidth})`
      }
    }
    return { sidebarAndExtraWidth, width }
  })

  const tabbarStyle = computed((): CSSProperties => {
    let width = ''
    let marginLeft = 0
    const maximized = contentMaximized.value

    // 只有混合布局的外壳横跨整屏，标签栏要自己让开侧栏；其余情况占满即可
    if (maximized || !isMixedNav.value || !appStore.sidebarShow) {
      width = '100%'
    }
    else if (sidebarEnableState.value) {
      const onHoveringWidth = appStore.sidebarExpandOnHover
        ? sidebarWidth.value
        : getSideCollapseWidth.value

      marginLeft = sidebarCollapse.value ? getSideCollapseWidth.value : onHoveringWidth

      width = `calc(100% - ${sidebarCollapse.value ? getSidebarWidth.value : onHoveringWidth}px)`
    }
    else {
      width = '100%'
    }

    return { marginLeft: `${marginLeft}px`, width }
  })

  // 正文让出顶部：内容最大化只让标签栏；顶栏固定且露着时让整个外壳，自动隐藏模式下滚过这段高度就不再让
  const contentStyle = computed((): CSSProperties => {
    const fixed = headerFixed.value
    const maximized = contentMaximized.value
    const marginTop = maximized
      ? (appStore.tabbarEnabled && !isFullContent.value
          ? `${tabbarHeight.value}px`
          : '0')
      : (
          fixed
          && !isFullContent.value
          && !headerIsHidden.value
          && (!isHeaderAutoMode.value || scrollY.value < headerWrapperHeight.value)
            ? `${headerWrapperHeight.value}px`
            : '0'
        )
    return {
      marginTop,
      paddingBottom: `${appStore.footerEnable && appStore.footerFixed && !maximized
        ? footerHeight.value
        : 0}px`,
    }
  })

  const headerZIndex = computed(() => {
    const offset = isMixedNav.value ? 1 : 0
    return Z_INDEX_BASE + offset
  })

  const headerWrapperStyle = computed((): CSSProperties => {
    const fixed = headerFixed.value
    const maximized = contentMaximized.value
    // 整页内容时把外壳收成 0 高并裁掉溢出；其余时候必须放开，否则顶栏横向菜单的下拉面板
    // （绝对定位在顶栏内，不走 portal）会被这层按外壳高度切掉。内容最大化也不裁：顶栏要带着
    // 标签栏一起用负 margin-top 滑出画面，外壳先收到标签栏的高度，裁了标签栏就先没了
    return {
      height: isFullContent.value
        ? '0'
        : `${headerWrapperHeight.value}px`,
      overflow: isFullContent.value ? 'hidden' : 'visible',
      left: maximized
        ? '0'
        : (isMixedNav.value ? '0' : mainStyle.value.sidebarAndExtraWidth),
      position: fixed || maximized
        ? 'fixed'
        : 'static',
      top: maximized
        ? '0'
        : (headerIsHidden.value || isFullContent.value
            ? `-${headerWrapperHeight.value}px`
            : '0'),
      transition: maximized ? 'none' : undefined,
      width: maximized ? '100%' : mainStyle.value.width,
      zIndex: maximized
        ? Z_INDEX_BASE + 10
        : headerZIndex.value,
    }
  })

  // 有侧栏时比顶栏高一层，没有侧栏的布局沉到下面；混合布局的顶栏自己高一层，侧栏跟着加
  const sidebarZIndex = computed(() => {
    let offset = isMobile.value || isSideMode.value
      ? 1
      : -1
    if (isMixedNav.value)
      offset += 1
    return Z_INDEX_BASE + offset
  })

  const footerWidth = computed(() => {
    if (!appStore.footerFixed)
      return '100%'
    return mainStyle.value.width
  })

  const showHeaderToggleButton = computed(() => {
    return (
      isMobile.value
      || (appStore.widgetSidebarToggle
        && isSideMode.value
        && !isSideMixedNav.value
        && !isMixedNav.value
        && !isMobile.value)
    )
  })

  const showHeaderLogo = computed(() => {
    return !isSideMode.value || isMixedNav.value || isMobile.value
  })

  const headerHasShadow = computed(() => scrollY.value > 20)
  const transitionName = computed(() => (appStore.transitionEnable ? appStore.transitionName : ''))

  // 菜单按不按收起渲染：移动端抽屉与双列布局从不收起，没钉住时悬停期间算展开
  const effectiveCollapsed = computed(() => {
    if (isMobile.value || isDualColumnMode.value)
      return false
    if (!appStore.sidebarExpandOnHover && sidebarCollapse.value) {
      return !sidebarExpandOnHovering.value
    }
    return sidebarCollapse.value
  })

  const floatingSidebarMode = computed(() => {
    return (
      !appStore.sidebarExpandOnHover
      && sidebarCollapse.value
      && !isMobile.value
      && !isDualColumnMode.value
    )
  })

  const floatingSidebarExpand = computed(() => {
    return floatingSidebarMode.value && sidebarExpandOnHovering.value
  })

  const expandedSidebarWidth = computed(() => {
    return currentLayout.value === 'mix'
      ? 224
      : sidebarWidth.value
  })

  const siderWidth = computed(() => {
    if (isMobile.value)
      return expandedSidebarWidth.value
    if (isDualColumnMode.value)
      return SIDEBAR_MIXED_WIDTH + appStore.sidebarWidth
    if (floatingSidebarMode.value && floatingSidebarExpand.value)
      return expandedSidebarWidth.value
    if (floatingSidebarMode.value)
      return getSideCollapseWidth.value
    if (effectiveCollapsed.value)
      return getSideCollapseWidth.value
    return currentLayout.value === 'mix'
      ? 224
      : sidebarWidth.value
  })

  // 侧栏露不露：移动端看抽屉开没开；桌面端在内容最大化、整页内容、顶部导航或偏好里关掉时藏起
  const showSider = computed(() => {
    if (isMobile.value)
      return mobileSidebarOpen.value
    return (
      !contentMaximized.value
      && !isFullContent.value
      && currentLayout.value !== 'top'
      && appStore.sidebarShow
    )
  })

  /**
   * 顶栏 Logo 位要占多宽：有侧栏在下面时按侧栏宽预留，两者才对得齐；
   * 纯顶部导航没有侧栏可对齐，占着这一截只会把横向菜单挤窄，改为按内容宽
   */
  const headerLogoMinWidth = computed(() => {
    if (isMobile.value) {
      return 40
    }
    return showSider.value ? appStore.sidebarWidth : 0
  })

  // --- Header auto-hide ---
  /** 顶栏「自动隐藏」：指针靠近顶端才露出，移开就收起 */
  function handleAutoHideHeader() {
    // 不是这个模式或布局不适用：放出顶栏；「随滚动隐藏」的显隐归下面那个函数管，不动它
    if (!isHeaderAutoMode.value || isMixedNav.value || isFullContent.value) {
      if (headerMode.value !== 'auto-scroll') {
        headerIsHidden.value = false
      }
      return
    }
    // 进到顶端触发区，或还停在露出的顶栏上，都算要看顶栏
    const isInTriggerZone = mouseY.value <= HEADER_TRIGGER_DISTANCE
    const isInHeaderZone = !headerIsHidden.value && mouseY.value <= headerWrapperHeight.value
    headerIsHidden.value = !(isInTriggerZone || isInHeaderZone)
  }

  // 上一次滚动的方向与位置，用来判断方向变没变
  let lastScrollDirection: 'down' | 'up' | null = null
  let lastScrollY = 0

  /** 顶栏「随滚动隐藏」：往下滚收起，往上滚放出 */
  function handleAutoScrollHeader() {
    if (headerMode.value !== 'auto-scroll' || isMixedNav.value || isFullContent.value)
      return

    // 还没滚过顶部外壳的高度：一直露着
    if (scrollY.value < headerWrapperHeight.value) {
      headerIsHidden.value = false
      return
    }

    const direction = scrollY.value > lastScrollY
      ? 'down'
      : 'up'
    lastScrollY = scrollY.value

    // 方向变了才切换显隐，同向继续滚不重复设
    if (direction !== lastScrollDirection) {
      lastScrollDirection = direction
      headerIsHidden.value = direction === 'down'
    }
  }

  // --- Event handlers ---
  /** 指针进到侧栏：没钉住的临时展开 */
  function handleSidebarMouseEnter() {
    // 钉住时开合只听收起按钮，悬停不管
    if (appStore.sidebarExpandOnHover)
      return
    if (!sidebarExpandOnHovering.value) {
      sidebarCollapse.value = false
    }
    sidebarExpandOnHovering.value = true
  }

  /** 指针离开侧栏：没钉住的收回去，副栏一并收起 */
  function handleSidebarMouseLeave() {
    if (appStore.sidebarExpandOnHover)
      return
    sidebarExpandOnHovering.value = false
    sidebarCollapse.value = true
    sidebarExtraVisible.value = false
  }

  /** 点遮罩关掉移动端抽屉 */
  function handleClickMask() {
    sidebarCollapse.value = true
    mobileSidebarOpen.value = false
  }

  /** 顶栏上的侧栏按钮：移动端开合抽屉，桌面端整个藏起或放出侧栏 */
  function handleHeaderToggle() {
    if (isMobile.value) {
      mobileSidebarOpen.value = !mobileSidebarOpen.value
    }
    else {
      appStore.setSidebarShow(!appStore.sidebarShow)
    }
  }

  /** 命令面板发来的折叠 / 展开请求：移动端侧栏是抽屉，开合抽屉；其余宽度切换收起并记进偏好 */
  function handleSidebarToggleRequest() {
    if (isMobile.value) {
      mobileSidebarOpen.value = !mobileSidebarOpen.value
      return
    }
    sidebarCollapse.value = !sidebarCollapse.value
    appStore.setSidebarCollapsed(sidebarCollapse.value)
  }

  function closeMobileSidebar() {
    mobileSidebarOpen.value = false
  }

  /** 记下视口宽度；变宽后顺手关掉抽屉 */
  function updateViewportWidth() {
    viewportWidth.value = window.innerWidth
    if (!isNarrowScreen.value) {
      mobileSidebarOpen.value = false
    }
  }

  /** 记下正文滚到哪，并让「随滚动隐藏」跟着算一次 */
  function handleScroll() {
    scrollY.value = contentScrollEl.value?.scrollTop ?? 0
    handleAutoScrollHeader()
  }

  // 内容滚动容器由布局通过 :ref 注入；滚动搬入容器后，滚动源改读容器 scrollTop（back-top/顶栏阴影/自动隐藏都依赖它）
  // 组件实例取 $el 拿到它的根元素，收到的必须是真正 overflow:auto 的那层
  function setContentScrollEl(el: ComponentPublicInstance | Element | null) {
    const host = el && '$el' in el
      ? (el.$el as HTMLElement | null)
      : el
    const next = (host as HTMLElement | null) ?? null
    if (next === contentScrollEl.value)
      return
    contentScrollEl.value?.removeEventListener('scroll', handleScroll)
    contentScrollEl.value = next
    next?.addEventListener('scroll', handleScroll, { passive: true })
    // 组件库的滚动锁默认探 body，本应用的滚动在容器里，得把它指过去
    setScrollRoot(next)
    handleScroll()
  }

  /** 记下指针高度，并让「自动隐藏」跟着算一次 */
  function handleMouseMove(e: MouseEvent) {
    mouseY.value = e.clientY
    handleAutoHideHeader()
  }

  // --- Watchers ---
  // 偏好在别处改了，收起状态跟着变
  watch(
    () => appStore.sidebarCollapsed,
    (v) => {
      sidebarCollapse.value = v
    },
  )

  watch(sidebarCollapse, (v) => {
    // 移动端强制折叠不写回持久化偏好，否则会覆盖桌面端的展开/折叠选择
    if (!isMobile.value && v !== appStore.sidebarCollapsed) {
      appStore.setSidebarCollapsed(v)
    }
    if (v) {
      sidebarExpandOnHovering.value = false
    }
  })

  // 进入移动端前的桌面折叠态快照，回到桌面端时据此恢复
  let desktopSidebarCollapse = appStore.sidebarCollapsed

  watch(
    () => isMobile.value,
    (val, oldVal) => {
      if (val) {
        // 进入移动端：先记录桌面折叠态，再强制折叠（仅本地状态，不持久化）
        if (oldVal === false)
          desktopSidebarCollapse = sidebarCollapse.value
        sidebarCollapse.value = true
      }
      else {
        // 回到桌面端：恢复进入移动端前的折叠态
        sidebarCollapse.value = desktopSidebarCollapse
      }
    },
    { immediate: true },
  )

  watch(
    () => route.fullPath,
    () => {
      if (isNarrowScreen.value)
        mobileSidebarOpen.value = false
      // 滚动搬入内容容器后，路由切换手动重置到顶（原 router window scrollBehavior 已失效）
      contentScrollEl.value?.scrollTo({ top: 0 })
    },
  )

  // 命令面板经布局桥发来开合请求
  watch(
    () => layoutBridgeStore.sidebarToggleVersion,
    () => {
      handleSidebarToggleRequest()
    },
  )

  // 挂载：量一次视口，开始听窗口大小与指针位置
  onMounted(() => {
    updateViewportWidth()
    window.addEventListener('resize', updateViewportWidth)
    window.addEventListener('mousemove', handleMouseMove, { passive: true })
  })

  // 卸载：摘掉各处监听，滚动锁改回默认容器
  onBeforeUnmount(() => {
    window.removeEventListener('resize', updateViewportWidth)
    contentScrollEl.value?.removeEventListener('scroll', handleScroll)
    setScrollRoot(null)
    window.removeEventListener('mousemove', handleMouseMove)
  })

  return {
    appStore,
    contentMaximized,
    currentLayout,
    isFullContent,
    isHeaderNav,
    isMixedNav,
    isSideMixedNav,
    isHeaderMixedNav,
    isHeaderSidebarNav,
    isSideMode,
    isDualColumnMode,
    showHeaderNav,

    isMobile,
    isNarrowScreen,
    mobileSidebarOpen,
    sidebarCollapse,
    sidebarExpandOnHovering,
    sidebarExtraVisible,
    sidebarExtraCollapse,
    headerIsHidden,
    scrollY,
    setContentScrollEl,

    headerHeight,
    tabbarHeight,
    footerHeight,
    headerWrapperHeight,
    headerFixed,
    headerZIndex,
    headerWrapperStyle,
    headerHasShadow,
    headerLogoMinWidth,
    showHeaderToggleButton,
    showHeaderLogo,

    getSideCollapseWidth,
    getSidebarWidth,
    sidebarShownWidth,
    sidebarMarginTop,
    sidebarZIndex,
    sidebarExtraWidth,
    showSidebar,
    showSider,
    siderWidth,
    effectiveCollapsed,
    floatingSidebarMode,
    floatingSidebarExpand,
    expandedSidebarWidth,
    maskVisible,

    mainStyle,
    tabbarStyle,
    contentStyle,
    footerWidth,
    transitionName,

    handleSidebarMouseEnter,
    handleSidebarMouseLeave,
    handleClickMask,
    handleHeaderToggle,
    closeMobileSidebar,
  }
}
