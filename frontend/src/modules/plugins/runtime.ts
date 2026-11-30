/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Component } from 'vue'
import type { ResponseOf } from '~/contracts'
import type { PluginContext } from '~/plugin-runtime/context'
import type { RouteDef } from '~/request'
import type { ViewSource } from '~/router'
import { defineComponent, h, shallowRef, watch } from 'vue'
import { pluginViews } from '~/contracts'
import { i18n } from '~/locales'
import { createPluginContext } from '~/plugin-runtime/context'
import { endpointUrl, invoke } from '~/request'

export type PluginView = ResponseOf<'plugin-views.list'>['plugins'][number]
export type PluginViewPage = PluginView['pages'][number]
export type PluginViewForm = PluginView['forms'][number]

/** 插件页面与审批单据组件的组件路径前缀：`plugins/<短名>/<页>/index`、`plugins/<短名>/approvals/<名>/index` */
const COMPONENT_PREFIX = 'plugins/'

/** 脚本页面的视图种类；其余（`schema`）是声明式页面 */
export const SCRIPT_VIEW = 'script'

/** 本会话能打开的插件页面：装路由之前取一次，换语言时重取（文案随区域） */
const plugins = shallowRef<readonly PluginView[]>([])

let watchingLocale = false

/** 本会话取过插件描述（不论成败）：文案缺失时只补载一次 */
let fetched = false

/** 当前取到的插件页面描述 */
export function loadedPlugins(): readonly PluginView[] {
  return plugins.value
}

/** 按组件路径找插件的审批单据组件 */
export function findPluginForm(component: string): { plugin: PluginView, form: PluginViewForm } | undefined {
  for (const plugin of plugins.value) {
    const form = plugin.forms.find(item => item.component === component)
    if (form)
      return { plugin, form }
  }
  return undefined
}

/** 按组件路径找插件页面 */
export function findPluginPage(component: string): { plugin: PluginView, page: PluginViewPage } | undefined {
  for (const plugin of plugins.value) {
    const page = plugin.pages.find(item => item.component === component)
    if (page)
      return { plugin, page }
  }
  return undefined
}

/**
 * 点号连接的文案键还原成 vue-i18n 的嵌套对象
 * 后端已核对键在短名之下、互不嵌套；`@` 是 vue-i18n 链接消息的保留字符，插件文案里的按字面量写出
 */
export function nestTexts(texts: Readonly<Record<string, string>>): Record<string, unknown> {
  const root: Record<string, unknown> = {}
  for (const [key, text] of Object.entries(texts)) {
    const segments = key.split('.')
    const leaf = segments.pop()
    if (!leaf)
      continue
    let node = root
    for (const segment of segments) {
      const next = node[segment]
      if (typeof next === 'object' && next !== null) {
        node = next as Record<string, unknown>
      }
      else {
        const created: Record<string, unknown> = {}
        node[segment] = created
        node = created
      }
    }
    node[leaf] = text.replaceAll('@', '{\'@\'}')
  }
  return root
}

async function fetchPluginViews(): Promise<void> {
  const locale = i18n.global.locale.value
  const response = await pluginViews.list({})
  for (const plugin of response.plugins)
    i18n.global.mergeLocaleMessage(locale, nestTexts(plugin.texts))
  plugins.value = response.plugins
}

/** 取插件页面描述；取不到时插件页面回落到 404 并记下原因，内置页面照常可用 */
async function refresh(): Promise<void> {
  fetched = true
  watchLocale()
  try {
    await fetchPluginViews()
  }
  catch (error) {
    plugins.value = []
    console.error('[plugins] 插件页面描述取不到，插件页面回落到 404', error)
  }
}

/** 换语言时重取（文案随区域） */
function watchLocale(): void {
  if (watchingLocale)
    return
  watchingLocale = true
  watch(() => i18n.global.locale.value, () => {
    if (plugins.value.length > 0)
      void refresh()
  })
}

/**
 * 文案缺失时补载插件描述：插件的文案键首段是短名，不与壳层和能力包的命名空间重名
 * 审批中心等内置页面也显示插件文案（审批业务的显示名），用户菜单里没有插件页面时描述没取过；只补载一次，取过就不再取
 */
export function loadTextsFor(key: string): void {
  if (fetched)
    return
  const namespace = key.split('.')[0]
  const messages = i18n.global.getLocaleMessage(i18n.global.locale.value) as Record<string, unknown>
  if (!namespace || namespace in messages)
    return
  void refresh()
}

/** 插件页面的路由形状：方法、模板与模板里的路由值；其余字段 GET / DELETE 进查询串，别的进请求体 */
export function pluginRoute(plugin: PluginView, operationId: string): RouteDef {
  const operation = plugin.operations.find(item => item.id === operationId)
  if (!operation)
    throw new Error(`Operation '${operationId}' of plugin '${plugin.name}' is not published over HTTP`)
  const template = operation.path.replace(/\{([^}:]+):[^}]*\}/g, '{$1}')
  return {
    method: operation.method.toUpperCase() as RouteDef['method'],
    template,
    path: [
      ...template.matchAll(/\{([^}]+)\}/g),
    ].map(match => match[1]!),
    query: [],
    success: 200,
  }
}

/** 调插件的一个操作：与内置操作走同一个请求层（认证、区域、错误解包） */
export function invokePlugin<TResponse>(plugin: PluginView, operationId: string, request: Record<string, unknown>): Promise<TResponse> {
  return invoke<Record<string, unknown>, TResponse>(operationId, pluginRoute(plugin, operationId), request)
}

/** 脚本页面的上下文：调插件操作走 `plugin-views.list` 给出的路由表，找不到路由同样以失败的 Promise 给出 */
export function pluginContext(plugin: PluginView): PluginContext {
  return createPluginContext(plugin.name, plugin.version, async <TResponse>(operationId: string, request?: Record<string, unknown>) =>
    invokePlugin<TResponse>(plugin, operationId, request ?? {}))
}

/** 脚本页面模块的完整地址；不是脚本页面为 undefined */
export function scriptUrl(page: PluginViewPage): string | undefined {
  return page.viewKind === SCRIPT_VIEW && page.script
    ? endpointUrl(page.script)
    : undefined
}

/** 动态导入脚本模块；单列出来，测试里替换 */
export const scriptImporter = {
  import: (url: string): Promise<unknown> => import(/* @vite-ignore */ url),
}

/**
 * 加载脚本页面的模块：缺省导出是页面组件
 * 模块地址带版本，浏览器按地址缓存同一个模块实例
 */
export async function loadScriptPage(url: string): Promise<Component> {
  const loaded = await scriptImporter.import(url) as { default?: unknown } | null
  const page = loaded?.default
  if (!page || (typeof page !== 'object' && typeof page !== 'function'))
    throw new Error(`The script page module '${url}' has no default export of a component`)
  return page as Component
}

/** 插件操作要的权限码；没有权限要求为 undefined */
export function pluginPermission(plugin: PluginView, operationId: string | null | undefined): string | undefined {
  if (!operationId)
    return undefined
  return plugin.operations.find(item => item.id === operationId)?.permission ?? undefined
}

/**
 * 插件页面的视图来源：要准备的组件路径里有 `plugins/` 开头、还没认得的才取插件页面描述
 * 装路由之前按菜单准备一次；审批详情打开插件业务的单据前也准备一次（单据组件不在菜单里）
 */
export const pluginViewSource: ViewSource = {
  async prepare(components) {
    const wanted = components.filter(component => component.startsWith(COMPONENT_PREFIX))
    if (wanted.every(component => findPluginPage(component) || findPluginForm(component)))
      return
    await refresh()
  },
  resolve(component) {
    if (findPluginForm(component)) {
      return async () => {
        const { default: View } = await import('./components/PluginFormView.vue')
        return {
          default: defineComponent({
            name: 'PluginFormLoader',
            inheritAttrs: false,
            setup: (_, { attrs }) => () => h(View, { ...attrs, component }),
          }),
        }
      }
    }
    const found = findPluginPage(component)
    if (!found)
      return undefined
    const view = found.page.viewKind === SCRIPT_VIEW
      ? () => import('./components/PluginScriptView.vue')
      : () => import('./components/PluginSchemaView.vue')
    return async () => {
      const { default: View } = await view()
      return {
        default: defineComponent({
          name: 'PluginPageView',
          setup: () => () => h(View, { component }),
        }),
      }
    }
  },
}
