/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { onBeforeUnmount, onMounted, ref } from 'vue'
import { isLockedState, SESSION_LOCK_CHANGED_EVENT } from '~/composables/session-lock'
import { useAppContext, useUserStore } from '~/stores'

/**
 * 顶栏的上下文切换要不要出现：除了此刻所在的，还有别处可去才出现
 *
 * 能去的地方是能进入的租户，平台账号再加上平台：平台账号只进了一个租户也算两处，回平台全靠这个入口
 * 查询结果回来之前按没有处理，只有一处可去的人不会看到它闪一下；中途被加进新租户的，刷新页面后才出现
 */
export function useContextSwitch() {
  const appContext = useAppContext()
  const userStore = useUserStore()

  const canSwitchContext = ref(false)
  /** 已经查到结果或正在查：锁定态来回变也只查一次 */
  let settled = false

  /** 查一次能进入的租户，判定还有没有别处可去 */
  async function check() {
    // 应用没有控制中心就没有可去的入口；锁着时服务端一律拒绝，等解锁的事件再进来
    if (settled || !appContext.shellRoutes.controlCenter || !userStore.userInfo || isLockedState()) {
      return
    }
    settled = true
    try {
      const tenants = await appContext.apis.tenantApi.myAvailableTenants()
      const { canAccessPlatform, isPlatform } = userStore.userInfo ?? {}
      // 按「不是当前的那些」判断，不数总数：所在的租户已停用、不在列表里时，剩下的一处也要去得了
      canSwitchContext.value = tenants.some(tenant => !tenant.isCurrent) || (!!canAccessPlatform && !isPlatform)
    }
    catch {
      settled = false
      // 查询途中会话被锁上：不下结论，解锁后再查；其余失败照常显示，免得丢了唯一的入口
      canSwitchContext.value = !isLockedState()
    }
  }

  // 挂载后查一次；登录即被锁（如强制改密）的，解锁时再查
  onMounted(() => {
    void check()
    window.addEventListener(SESSION_LOCK_CHANGED_EVENT, check)
  })
  onBeforeUnmount(() => window.removeEventListener(SESSION_LOCK_CHANGED_EVENT, check))

  return { canSwitchContext }
}
