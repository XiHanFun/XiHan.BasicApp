/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { defineStore } from 'pinia'
import { ref } from 'vue'

/** 布局组件之间传一次性的请求：发起方把版本号加一，负责的组件监听到变化就动手 */
export const useLayoutBridgeStore = defineStore('layout-bridge', () => {
  const sidebarToggleVersion = ref(0)
  const preferenceDrawerVersion = ref(0)
  const globalSearchVersion = ref(0)
  const lockScreenVersion = ref(0)
  const tabOverviewVersion = ref(0)

  /** 请求切换侧栏 */
  function requestSidebarToggle() {
    sidebarToggleVersion.value += 1
  }

  /** 请求打开偏好设置抽屉 */
  function requestOpenPreferenceDrawer() {
    preferenceDrawerVersion.value += 1
  }

  /** 请求打开全局搜索 */
  function requestOpenGlobalSearch() {
    globalSearchVersion.value += 1
  }

  /** 请求锁屏 */
  function requestLockScreen() {
    lockScreenVersion.value += 1
  }

  /** 请求打开标签总览 */
  function requestOpenTabOverview() {
    tabOverviewVersion.value += 1
  }

  return {
    sidebarToggleVersion,
    preferenceDrawerVersion,
    globalSearchVersion,
    lockScreenVersion,
    tabOverviewVersion,
    requestSidebarToggle,
    requestOpenPreferenceDrawer,
    requestOpenGlobalSearch,
    requestLockScreen,
    requestOpenTabOverview,
  }
})
