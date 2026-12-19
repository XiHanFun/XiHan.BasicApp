/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

export interface NavigableRouteLike {
  path?: string
  redirect?: unknown
  // 索引签名：兼容 vue-router 的 RouteMeta（辅助函数仅读取 hidden，其余字段透传），避免弱类型不匹配
  meta?: {
    hidden?: boolean
    [key: string]: unknown
  } | null
  children?: NavigableRouteLike[]
}

/** 拼出路由的完整路径；路径以 / 开头时本身就是完整路径 */
export function resolveRouteFullPath(path = '', parentPath = ''): string {
  if (!path) {
    return parentPath || '/'
  }
  if (path.startsWith('/')) {
    return path
  }
  return `${parentPath.replace(/\/$/, '')}/${path}`.replace(/\/{2,}/g, '/')
}

/** 路由是否在导航里隐藏 */
function isRouteHidden(route: NavigableRouteLike): boolean {
  return Boolean(route.meta?.hidden)
}

/** 路由树里有没有这个路径，且那一条自己没隐藏 */
export function routeListContainsVisiblePath(
  routes: NavigableRouteLike[] | undefined,
  targetPath: string,
  parentPath = '',
): boolean {
  return (routes ?? []).some((route) => {
    const fullPath = resolveRouteFullPath(route.path, parentPath)
    if (!isRouteHidden(route) && fullPath === targetPath) {
      return true
    }

    return routeListContainsVisiblePath(route.children, targetPath, fullPath)
  })
}

/** 点开一个路由该落到哪：有效的重定向优先，否则沿第一个可见子级往下，到底即自身 */
export function resolveFirstNavigableRoutePath(
  route: NavigableRouteLike,
  parentPath = '',
): string {
  const fullPath = resolveRouteFullPath(route.path, parentPath)
  const visibleChildren = route.children?.filter(child => !isRouteHidden(child)) ?? []
  const redirect = typeof route.redirect === 'string'
    ? route.redirect
    : ''

  // 重定向指向可见的下级才用
  if (
    redirect
    && redirect !== fullPath
    && routeListContainsVisiblePath(visibleChildren, redirect, fullPath)
  ) {
    return redirect
  }

  const firstVisibleChild = visibleChildren[0]
  if (!firstVisibleChild) {
    return fullPath
  }

  return resolveFirstNavigableRoutePath(firstVisibleChild, fullPath)
}

/** 路由列表里第一个能打开的路径；没有即空串 */
export function resolveFirstNavigableRouteListPath(
  routes: NavigableRouteLike[] | undefined,
  parentPath = '',
): string {
  for (const route of routes ?? []) {
    const fullPath = resolveRouteFullPath(route.path, parentPath)
    // 隐藏的自己不算，但往它的子级里找
    if (isRouteHidden(route)) {
      const childPath = resolveFirstNavigableRouteListPath(route.children, fullPath)
      if (childPath) {
        return childPath
      }
      continue
    }

    const routePath = resolveFirstNavigableRoutePath(route, parentPath)
    if (routePath) {
      return routePath
    }
  }

  return ''
}
