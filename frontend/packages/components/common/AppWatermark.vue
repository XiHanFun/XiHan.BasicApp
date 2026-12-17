<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import { XhWatermarkRoot } from '@xihan-ui/vue'
import { useAppStore, useSiteStore } from '~/stores'

/**
 * 全屏水印：偏好设置里开了才出现，文字取偏好里填的，没填用站点名
 */
defineOptions({ name: 'AppWatermark' })

const appStore = useAppStore()
const site = useSiteStore()
</script>

<template>
  <!--
    组件库的水印是「盖住一段内容」的容器；全屏水印在这里靠定位实现：
    铺满视口、不吃指针、压在业务内容之上但在浮层之下
  -->
  <XhWatermarkRoot
    v-if="appStore.watermarkEnabled"
    class="app-watermark"
    :text="appStore.watermarkText || site.name"
    :rotate="-25"
    :font-size="16"
    :gap="160"
    :opacity="0.18"
  />
</template>

<style scoped>
.app-watermark {
  position: fixed;
  inset: 0;
  z-index: 1500;
  pointer-events: none;
}
</style>
