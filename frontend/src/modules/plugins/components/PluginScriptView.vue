<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { Component } from 'vue'
import { XhEmptyStateDescription, XhEmptyStateRoot, XhEmptyStateTitle } from '@xihan-ui/vue'
import { onMounted, provide, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { PLUGIN_API, PLUGIN_CONTEXT, supportsPluginApi } from '~/plugin-runtime/context'
import { findPluginPage, loadScriptPage, pluginContext, scriptUrl } from '../runtime'

defineOptions({ name: 'PluginScriptView' })

const props = defineProps<{
  /** 菜单节点的组件路径：`plugins/<短名>/<页>/index` */
  component: string
}>()

const { t } = useI18n()

type State = 'loading' | 'ready' | 'unsupported' | 'failed' | 'unavailable'

const found = findPluginPage(props.component)
const url = found
  ? scriptUrl(found.page)
  : undefined
const state = shallowRef<State>(!found || !url
  ? 'unavailable'
  : supportsPluginApi(found.plugin.pluginApi)
    ? 'loading'
    : 'unsupported')
const page = shallowRef<Component | null>(null)

// 页面组件是这一层的子组件：插件上下文在这里放好，页面里 usePlugin() 取得到
if (found)
  provide(PLUGIN_CONTEXT, pluginContext(found.plugin))

onMounted(async () => {
  if (state.value !== 'loading' || !url)
    return
  try {
    page.value = await loadScriptPage(url)
    state.value = 'ready'
  }
  catch (error) {
    console.error(`[plugins] 插件页面 ${props.component} 的脚本加载失败`, error)
    state.value = 'failed'
  }
})
</script>

<template>
  <component :is="page" v-if="state === 'ready' && page" />
  <XhEmptyStateRoot v-else-if="state === 'unsupported'">
    <XhEmptyStateTitle>{{ t('plugins.page.script_unsupported', { required: found?.plugin.pluginApi, provided: PLUGIN_API }) }}</XhEmptyStateTitle>
    <XhEmptyStateDescription>{{ t('plugins.page.script_unsupported_hint') }}</XhEmptyStateDescription>
  </XhEmptyStateRoot>
  <XhEmptyStateRoot v-else-if="state === 'failed'">
    <XhEmptyStateTitle>{{ t('plugins.page.script_failed') }}</XhEmptyStateTitle>
    <XhEmptyStateDescription>{{ t('plugins.page.script_failed_hint') }}</XhEmptyStateDescription>
  </XhEmptyStateRoot>
  <XhEmptyStateRoot v-else-if="state === 'unavailable'">
    <XhEmptyStateTitle>{{ t('plugins.page.unavailable') }}</XhEmptyStateTitle>
    <XhEmptyStateDescription>{{ t('plugins.page.unavailable_hint') }}</XhEmptyStateDescription>
  </XhEmptyStateRoot>
</template>
