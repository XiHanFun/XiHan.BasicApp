/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { InjectionKey } from 'vue'
import { i18n } from '~/locales'
import { useAuthStore } from '~/stores'

/** 插件接口大版本：旁挂清单的 `pluginApi` 与它一致的插件才加载脚本页面 */
export const PLUGIN_API = '1'

/** 脚本页面拿到的插件上下文：调插件自己的操作、判权限、按短名取文案 */
export interface PluginContext {
  /** 插件短名 */
  readonly name: string
  /** 本节点加载的版本 */
  readonly version: string
  /**
   * 调插件自己的一个操作（发布到 HTTP 的）
   * 与内置操作走同一个请求层：认证、区域、错误解包；失败抛出 `ApiError`
   */
  invoke: <TResponse = unknown>(operationId: string, request?: Record<string, unknown>) => Promise<TResponse>
  /** 当前用户是否持有这个权限码；只用来隐藏按钮，授权在后端 */
  can: (permission: string) => boolean
  /** 按短名取文案：键 `board.title` 取的是 `<短名>.board.title` */
  t: (key: string, params?: Record<string, unknown>) => string
}

/** 脚本页面外面那一层把上下文放在这里 */
export const PLUGIN_CONTEXT: InjectionKey<PluginContext> = Symbol('xihan.plugin')

/** 插件接口大版本是否与运行时一致：只比大版本，`1` 与 `1.2` 一致 */
export function supportsPluginApi(version: string): boolean {
  return version.split('.')[0] === PLUGIN_API
}

/**
 * 给一个插件的脚本页面建上下文
 * @param name 插件短名
 * @param version 加载的版本
 * @param invoke 按操作 ID 调插件操作：路由由宿主按 `plugin-views.list` 给出的表找
 */
export function createPluginContext(name: string, version: string, invoke: PluginContext['invoke']): PluginContext {
  const auth = useAuthStore()
  return {
    name,
    version,
    invoke,
    can: permission => auth.can(permission),
    t: (key, params) => params
      ? i18n.global.t(`${name}.${key}`, params)
      : i18n.global.t(`${name}.${key}`),
  }
}
