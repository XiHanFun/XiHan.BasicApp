/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { useRoute, useRouter } from 'vue-router'
import { useTabbarStore } from '~/stores'

/** 页面对自己所在标签的操作 */
export function useTabs() {
  const route = useRoute()
  const router = useRouter()
  const tabbarStore = useTabbarStore()

  /**
   * 用掉一次性的路由参数（深链里打开详情、切页签这类意图）
   *
   * 标签按完整地址区分，参数留着会在切回或刷新时再触发；故换成去掉参数的地址，带参标签并入目标标签
   * @param keys 用掉的参数名
   */
  async function consumeQuery(keys: readonly string[]) {
    const from = route.fullPath
    const query = { ...route.query }
    for (const key of keys)
      delete query[key]
    await router.replace({ path: route.path, query, hash: route.hash })
    // 地址真的变了，才关掉带参数的那个标签
    if (route.fullPath !== from)
      tabbarStore.removeTab(from)
  }

  return { consumeQuery }
}
