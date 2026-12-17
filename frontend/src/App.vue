<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import { provideXhConfig } from '@xihan-ui/vue'
import { onMounted } from 'vue'
import { RouterView } from 'vue-router'
import AppStepUpDialog from '~/components/common/AppStepUpDialog.vue'
import AppWatermark from '~/components/common/AppWatermark.vue'
import DynamicIsland from '~/components/common/DynamicIsland.vue'
import LockScreen from '~/components/common/LockScreen.vue'
import { useGlobalShortcuts, useHtmlStyle } from '~/composables'
import { useXhUiConfig } from '~/hooks'

/**
 * 应用根组件：路由出口之外常驻锁屏、二次验证框、水印与灵动岛
 *
 * 这几样全应用各一个、与路由无关，所以挂在根上；挂载后撤下 index.html 里的首屏加载层
 */
defineOptions({ name: 'App' })

// 组件库的语言标记与内建文案（日期选择器的星期、分页/下拉的读屏名等）随应用 locale 切换
// 传的是 computed，切语言时组件跟着重渲
provideXhConfig(useXhUiConfig())

useHtmlStyle()
useGlobalShortcuts()

onMounted(() => {
  document.getElementById('app-loading')?.classList.add('hidden')
})
</script>

<template>
  <div class="h-full">
    <RouterView />
    <LockScreen />
    <AppStepUpDialog />
    <AppWatermark />
    <DynamicIsland />
  </div>
</template>
