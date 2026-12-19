/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { RouteLocationRaw } from 'vue-router'
import type { MenuRoute } from '~/types'
import { computed } from 'vue'
import { useAccessStore } from '~/stores'
import { resolveRouteFullPath } from '~/utils'

/**
 * 菜单条目的去处。条目渲染成真链接：点击、Enter、中键与 Ctrl+点击都走浏览器的链接语义
 * 站内页面给 to，交给 RouterLink；外链菜单（meta.link）不生成路由，给 href 走原生新标签
 */
export type MenuLinkTarget = { to: RouteLocationRaw, href?: undefined } | { href: string, to?: undefined }

/** 菜单键 → 去处 */
export type MenuLinkResolver = (key: string) => MenuLinkTarget

/**
 * 菜单键 → 外链地址，无副作用（渲染 href 用）
 * 口径同菜单域开外链那张表；菜单域只给了查到即打开的入口
 */
export function useMenuExternalLinks(): (key: string) => string | undefined {
  const accessStore = useAccessStore()
  const linkByKey = computed(() => {
    const map = new Map<string, string>()
    /** 逐层走菜单树，把带外链的条目按完整路径记下来 */
    const walk = (nodes: MenuRoute[], parentPath = '') => {
      for (const node of nodes) {
        const fullPath = resolveRouteFullPath(node.path, parentPath)
        if (node.meta?.link && fullPath) {
          map.set(fullPath, node.meta.link)
        }
        if (node.children?.length) {
          walk(node.children, fullPath)
        }
      }
    }
    walk(accessStore.accessRoutes)
    return map
  })
  return key => linkByKey.value.get(key)
}
