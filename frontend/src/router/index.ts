/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { createRouter, createWebHashHistory, createWebHistory } from 'vue-router'
import { staticRoutes } from './routes'

// 部署在子路径下时用 VITE_BASE；地址缺省是 hash 模式（带 #），VITE_ROUTER_HISTORY 设为 history 才去掉
const base = import.meta.env.VITE_BASE || '/'
const history = import.meta.env.VITE_ROUTER_HISTORY === 'history'
  ? createWebHistory(base)
  : createWebHashHistory(base)

export const router = createRouter({
  history,
  routes: staticRoutes,
  /** 每次导航后窗口都回到左上角，前进、后退也不恢复原来的滚动位置 */
  scrollBehavior() {
    return { left: 0, top: 0 }
  },
})

export { staticRoutes }
