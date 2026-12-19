/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { clearLockState } from '~/composables/session-lock'
import { destroyAllSignalRConnections } from '~/composables/useSignalR'
import { TABS_LIST_KEY } from '~/constants'

/**
 * 换了上下文（切换租户 / 进入平台）或身份（模仿 / 退出模仿）后整页重建
 * 标签栏、锁屏标记与实时连接属于上一上下文，先清掉；回到入口后守卫按新会话重取权限、重装菜单路由
 */
export function relaunchApp(): void {
  try {
    // 标签栏列表两处存储都清，免得重建后还原出上一上下文的标签
    sessionStorage.removeItem(TABS_LIST_KEY)
    localStorage.removeItem(TABS_LIST_KEY)
  }
  catch {}
  clearLockState()
  void destroyAllSignalRConnections()
  window.location.assign(import.meta.env.BASE_URL || '/')
}
