<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { Icon } from '~/iconify'

/**
 * 侧栏固定钮：贴在侧栏右下角的图钉，切换偏好里的 sidebarExpandOnHover
 *
 * 钉住时侧栏与双列副栏常驻占位；取消后指针移开即收起，悬停时再浮出
 */
defineOptions({ name: 'SidebarFixedButton' })

const expandOnHover = defineModel<boolean>('expandOnHover', { default: true })

/** 在钉住与不钉之间切换 */
function toggle() {
  expandOnHover.value = !expandOnHover.value
}
</script>

<template>
  <div
    class="absolute bottom-2 right-3 z-10 flex cursor-pointer items-center justify-center rounded-sm bg-accent p-1.5 text-foreground/60 transition-all duration-300 hover:bg-accent-hover hover:text-foreground"
    @click.stop="toggle"
  >
    <Icon
      :icon="expandOnHover ? 'lucide:pin' : 'lucide:pin-off'"
      class="size-3.5"
    />
  </div>
</template>
