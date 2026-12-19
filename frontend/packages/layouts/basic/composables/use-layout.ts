/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Ref } from 'vue'
import type { LayoutMode } from '../contracts'
import { computed, toRef } from 'vue'

/** 判定当前是哪种布局，并给出由它推出的几条通用条件 */
export function useLayout(layoutModeRef: Ref<string> | (() => string)) {
  const currentLayout
    = typeof layoutModeRef === 'function'
      ? computed(layoutModeRef)
      : toRef(layoutModeRef)

  const isSideNav = computed(() => currentLayout.value === 'side')
  const isSideMixedNav = computed(() => currentLayout.value === 'side-mixed')
  const isHeaderNav = computed(() => currentLayout.value === 'top')
  // 顶栏横跨整屏、侧栏在它下面的两种混合布局
  const isMixedNav = computed(
    () => currentLayout.value === 'mix' || currentLayout.value === 'header-sidebar',
  )
  const isHeaderMixedNav = computed(() => currentLayout.value === 'header-mix')
  const isHeaderSidebarNav = computed(() => currentLayout.value === 'header-sidebar')
  const isFullContent = computed(() => currentLayout.value === 'full')

  // 顶部导航、两种混合布局与顶栏混排都算
  const showHeaderNav = computed(
    () => isHeaderNav.value || isMixedNav.value || isHeaderMixedNav.value,
  )

  // 带侧栏的布局
  const isSideMode = computed(
    () =>
      isMixedNav.value
      || isSideMixedNav.value
      || isSideNav.value
      || isHeaderMixedNav.value
      || isHeaderSidebarNav.value,
  )

  // 侧栏分主栏与副栏两列的布局
  const isDualColumnMode = computed(() => isSideMixedNav.value || isHeaderMixedNav.value)

  return {
    currentLayout: currentLayout as Ref<LayoutMode>,
    isSideNav,
    isSideMixedNav,
    isHeaderNav,
    isMixedNav,
    isHeaderMixedNav,
    isHeaderSidebarNav,
    isFullContent,
    showHeaderNav,
    isSideMode,
    isDualColumnMode,
  }
}
