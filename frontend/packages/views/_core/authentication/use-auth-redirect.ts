/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ComputedRef } from 'vue'
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'

/**
 * 登录后要回到的地址：被守卫拦到登录页时记在地址的 redirect 参数上，没有即 undefined
 * 各登录方式都把它交给认证 store，由 store 核对是不是站内路径再跳，这里不判断
 */
export function useAuthRedirect(): ComputedRef<string | undefined> {
  const route = useRoute()
  return computed(() => {
    const redirect = route.query.redirect
    // 同名参数写了多个时是数组，当作没有
    return typeof redirect === 'string' && redirect
      ? redirect
      : undefined
  })
}

/** 在登录、注册与找回密码之间跳转：地址上的参数原样带过去，转一圈回来登录后仍回到原来要去的页面 */
export function useAuthPageJump(): (path: string) => void {
  const route = useRoute()
  const router = useRouter()
  return (path) => {
    void router.push({ path, query: route.query })
  }
}
