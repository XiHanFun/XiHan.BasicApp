/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { RuntimeConfig } from '@xihan-ui/core'
import type { MaybeRefOrGetter } from 'vue'
import { createRuntimeConfig } from '@xihan-ui/core'
import { useScrollLock } from '@xihan-ui/vue/behavior'
import { getScrollRoot } from './useScrollRoot'

/**
 * 自建全屏浮层期间锁住页面滚动
 *
 * 锁计数按文档维护，与组件库自己那些浮层（对话框、抽屉）共用同一份，
 * 两边同时开着时后收的那个才真正解锁。锁哪个元素由 scrollRoot 决定：
 * 本应用把滚动搬进了内容容器，body 自己不滚
 */

let runtimeConfig: RuntimeConfig | null = null

/** 滚动锁的运行配置：告诉组件库真正在滚的是哪个元素，只建一次 */
function scrollLockConfig(): RuntimeConfig {
  runtimeConfig ??= createRuntimeConfig({ scrollRoot: getScrollRoot })
  return runtimeConfig
}

/** active 为真期间锁住页面滚动，变假或作用域销毁时放开 */
export function usePageScrollLock(active: MaybeRefOrGetter<boolean>): void {
  useScrollLock(active, scrollLockConfig)
}
