/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { useRoute } from 'vue-router'
import { useTabbarStore } from '~/stores'

/**
 * 不整页刷新地重建当前页面组件
 * 递增 tabbarStore 里该地址的 refreshSeed，由内容区监听重建
 */
export function useRefresh() {
  const route = useRoute()
  const tabbarStore = useTabbarStore()

  /** 刷新当前路由对应的页面；标签与内容区都按完整地址区分，同一页面带不同参数是不同的标签 */
  function refresh() {
    tabbarStore.refreshTab(route.fullPath)
  }

  return { refresh }
}
