/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { MenuNode } from './auth'
import type { MenuRoute } from '~/types'
import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { HOME_PATH } from '~/constants'
import { firstRoute } from '~/router/menus'
import { useAuthStore } from './auth'
import { SetupStoreId } from './store-ids'

/**
 * 后端菜单树（auth.permissions 的 MenuNode）→ 壳层的 MenuRoute
 * 标题：运营改过或建的节点给原文，其余给文案键，由壳层按 te / t 翻译（文案在各能力包语言文件登记）
 * 目录与外链给一条以节点码命名的占位路径（侧栏当展开键 / 外链键，不生成路由记录）；外链经 meta.link 新标签打开
 * 内嵌用后端给的 `/embed/<名>` 路由，经 meta.iframeSrc 挂壳层的 iframe 视图
 */
export function toMenuRoutes(menus: readonly MenuNode[]): MenuRoute[] {
  return menus.map(node => ({
    path: node.route || `/${node.code}`,
    name: node.code,
    component: node.kind === 'Page'
      ? node.component || undefined
      : undefined,
    meta: {
      title: node.title || node.titleKey,
      icon: node.icon ?? undefined,
      order: node.order,
      hidden: node.hidden || undefined,
      keepAlive: node.keepAlive || undefined,
      affixTab: node.affix || undefined,
      link: node.kind === 'Link'
        ? node.externalUrl ?? undefined
        : undefined,
      iframeSrc: node.kind === 'Embed'
        ? node.externalUrl ?? undefined
        : undefined,
      permissions: node.permission
        ? [node.permission]
        : undefined,
      badge: node.badge ?? undefined,
      badgeType: node.badgeType ?? undefined,
      dot: node.badgeDot || undefined,
    },
    children: node.children.length > 0
      ? toMenuRoutes(node.children)
      : undefined,
  }))
}

/**
 * 访问态（壳层视角）：令牌、菜单路由、权限码都是 auth store 的投影，这里不另存一份
 * 真源是 auth.login / auth.permissions（见 auth.ts），壳层只读
 */
export const useAccessStore = defineStore(SetupStoreId.Access, () => {
  const auth = useAuthStore()
  const accessToken = computed(() => auth.accessToken)
  const accessRoutes = computed<MenuRoute[]>(() => toMenuRoutes(auth.menus))
  const accessCodes = computed<string[]>(() => auth.permissions?.permissions ?? [])
  /** 没有单独的按钮码：按钮门控直接用操作的权限码 */
  const accessButtons = computed<string[]>(() => [])
  /** 菜单路由是否已按当前权限装好：还没装载，或刷新令牌后还没重装，都为假，下次导航由路由守卫装载 */
  const isRoutesLoaded = computed(() => auth.permissions !== null && !auth.permissionsStale)
  const loginExpired = ref(false)
  /** 外部账号取后端按类别下发的首页，其余取第一个可访问的菜单页 */
  const homePath = computed(() => auth.permissions?.homePath ?? firstRoute(auth.menus) ?? HOME_PATH)

  /** 标记登录是否已过期 */
  function setLoginExpired(expired: boolean) {
    loginExpired.value = expired
  }

  /** 权限码精确匹配，`*` 不当通配（后端已展开） */
  function hasCode(code: string): boolean {
    return auth.can(code)
  }

  /** 清掉会话与权限，回到未登录 */
  function $reset() {
    loginExpired.value = false
    auth.clear()
  }

  return {
    accessToken,
    accessRoutes,
    accessCodes,
    accessButtons,
    isRoutesLoaded,
    loginExpired,
    homePath,
    setLoginExpired,
    hasCode,
    $reset,
  }
})
