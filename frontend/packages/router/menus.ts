/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { MenuNode } from '~/stores'

/**
 * 登录后的落点：深度优先第一个在导航里显示的页面
 * 都隐藏时取第一个页面；没有页面即 null
 */
export function firstRoute(menus: readonly MenuNode[]): string | null {
  const pages: MenuNode[] = []
  /** 深度优先收下全部带路由的页面 */
  const walk = (nodes: readonly MenuNode[]) => {
    for (const node of nodes) {
      if (node.kind === 'Page' && node.route)
        pages.push(node)
      walk(node.children)
    }
  }
  walk(menus)
  return (pages.find(page => !page.hidden) ?? pages[0])?.route ?? null
}
