/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { RouteRecordRaw } from 'vue-router'
import type { MenuRoute } from '~/types'
import {
  resolveFirstNavigableRouteListPath,
  routeListContainsVisiblePath,
} from '~/utils'
import { resolveView } from './views'

/** 组件找不到时顶上的 404 页 */
const fallbackView = () => import('~/views/_core/fallback/not-found.vue')
/** 内嵌外部页面的壳层视图 */
const embedView = () => import('~/views/_core/embed/index.vue')

/**
 * 按页面登记的组件路径取视图加载器，取不到返回 null
 * 组件路径形如 `<包>/<路径>/index`；null 由调用方套兜底视图
 * 配了却找不到说明菜单与前端模块不一致，必须报错，否则点进去是 404 却无从查起
 */
function loadView(component?: string): (() => Promise<unknown>) | null {
  // 目录没有组件，属正常
  if (!component) {
    return null
  }
  try {
    return resolveView(component)
  }
  catch (error) {
    console.error('[router] 菜单的组件在前端模块里找不到，该页面回落到 404', component, error)
    return null
  }
}

/** 菜单树里要解析视图的组件路径（内嵌与外链不解析） */
export function menuComponents(menuRoutes: readonly MenuRoute[]): string[] {
  return menuRoutes.flatMap(item => [
    ...(item.component && !item.meta?.iframeSrc && !item.meta?.link
      ? [item.component]
      : []),
    ...menuComponents(item.children ?? []),
  ])
}

/**
 * 壳层菜单模型（accessStore.accessRoutes）转成路由记录
 * 目录重定向到第一个可导航子页，页面按组件路径解析视图，内嵌（meta.iframeSrc）挂壳层的 iframe 视图，外链不生成路由
 */
export function mapMenuToRoutes(menuRoutes: MenuRoute[]): RouteRecordRaw[] {
  return menuRoutes
    // 外链菜单（meta.link）不生成路由——由侧边栏/顶栏菜单点击新标签直接打开
    .filter(item => !!item.path && !item.meta?.link)
    .map((item) => {
      const component = item.meta?.iframeSrc
        ? embedView
        : loadView(item.component)
      const route = {
        path: item.path,
        name: item.name,
        meta: item.meta as unknown as Record<string, unknown>,
      } as unknown as RouteRecordRaw

      if (item.children?.length) {
        route.children = mapMenuToRoutes(item.children)
      }

      // 目录：配置的重定向指向可见子页才用，否则到第一个可导航的子页
      if (route.children?.length) {
        const firstChildPath = resolveFirstNavigableRouteListPath(route.children)
        const redirect = item.redirect && item.redirect !== item.path
          && routeListContainsVisiblePath(route.children, item.redirect)
          ? item.redirect
          : firstChildPath
        if (redirect && redirect !== item.path) {
          route.redirect = redirect
        }
      }
      else if (item.redirect && item.redirect !== item.path) {
        route.redirect = item.redirect
      }

      if (component) {
        route.component = component as RouteRecordRaw['component']
      }

      // 没有组件也没有子页：落到 404 页
      if (!route.component && (!route.children || route.children.length === 0) && fallbackView) {
        route.component = fallbackView
      }

      return route
    })
}
