<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { Component } from 'vue'
import { computed, onMounted, provide, shallowRef, useAttrs } from 'vue'
import { useI18n } from 'vue-i18n'
import { XJsonBlock } from '~/components'
import { PLUGIN_API, PLUGIN_CONTEXT, supportsPluginApi } from '~/plugin-runtime/context'
import { endpointUrl } from '~/request'
import { findPluginForm, loadScriptPage, pluginContext } from '../runtime'

/**
 * 插件单据视图：审批详情里插件业务单据组件的外壳，按组件路径加载插件的单据脚本
 *
 * 审批详情给的单据 ID、单据数据、查看方式与当前节点原样交给插件的组件
 * 不可用（接口版本不兼容、脚本加载失败、找不到单据组件）时说明原因并按原样显示单据数据
 */
defineOptions({ name: 'PluginFormView', inheritAttrs: false })

const props = defineProps<{
  /** 审批业务的单据组件路径：`plugins/<短名>/approvals/<名>/index` */
  component: string
}>()

const attrs = useAttrs()
const { t } = useI18n()

type State = 'loading' | 'ready' | 'unsupported' | 'failed' | 'unavailable'

const found = findPluginForm(props.component)
/** 进来先判一次：找不到单据组件、插件要的接口版本本站不支持，都不去加载脚本 */
const state = shallowRef<State>(!found
  ? 'unavailable'
  : supportsPluginApi(found.plugin.pluginApi)
    ? 'loading'
    : 'unsupported')
const form = shallowRef<Component | null>(null)
/** 不可用时按原样显示的单据数据 */
const raw = computed(() => JSON.stringify(attrs.data ?? null))

// 单据组件是这一层的子组件：插件上下文在这里放好，组件里 usePlugin() 取得到
if (found)
  provide(PLUGIN_CONTEXT, pluginContext(found.plugin))

// 能加载的才去取脚本；失败记日志，改为按原样显示单据数据
onMounted(async () => {
  if (state.value !== 'loading' || !found)
    return
  try {
    form.value = await loadScriptPage(endpointUrl(found.form.script))
    state.value = 'ready'
  }
  catch (error) {
    console.error(`[plugins] 插件单据组件 ${props.component} 的脚本加载失败`, error)
    state.value = 'failed'
  }
})
</script>

<template>
  <component :is="form" v-if="state === 'ready' && form" v-bind="attrs" />
  <div v-else-if="state !== 'loading'" class="flex flex-col gap-2">
    <p class="m-0 text-sm text-muted-foreground" role="status">
      {{ state === 'unsupported'
        ? t('plugins.form.unsupported', { required: found?.plugin.pluginApi, provided: PLUGIN_API })
        : state === 'failed'
          ? t('plugins.form.failed')
          : t('plugins.form.unavailable') }}
    </p>
    <XJsonBlock :raw="raw" :default-expanded-depth="2" max-height="16rem" />
  </div>
</template>
