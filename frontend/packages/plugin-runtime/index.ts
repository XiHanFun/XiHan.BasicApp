/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 插件脚本页面的运行时：`@xihan-basicapp/plugin-runtime` 的公开面
 * 宿主构建时它是一个单独的入口、由 import map 指过去，与应用同一张模块图；大版本见 `PLUGIN_API`，公开面只在大版本之间做不兼容的改动
 */

import type { ComputedRef } from 'vue'
import type { PluginContext } from './context'
import { computed, inject } from 'vue'
import { useAppStore, useAuthStore } from '~/stores'
import { PLUGIN_CONTEXT } from './context'

export { PLUGIN_API } from './context'
export type { PluginContext } from './context'
export { SchemaPage, XEditModal } from '~/components'
export type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, SchemaQueryParams } from '~/components'

/**
 * 取当前脚本页面的插件上下文
 * 只能在脚本页面（及它的子组件）的 setup 里调用
 */
export function usePlugin(): PluginContext {
  const context = inject(PLUGIN_CONTEXT, null)
  if (!context)
    throw new Error('usePlugin() is only available inside a plugin script page')
  return context
}

/** 当前租户：平台一侧为 null */
export function useTenant(): { id: ComputedRef<string | null> } {
  const auth = useAuthStore()
  return {
    id: computed(() => auth.tenantId),
  }
}

/** 当前主题：颜色、间距与圆角直接用组件库的语义令牌（CSS 变量），这里只给明暗 */
export function useTheme(): { isDark: ComputedRef<boolean> } {
  const app = useAppStore()
  return {
    isDark: computed(() => app.isDark),
  }
}
