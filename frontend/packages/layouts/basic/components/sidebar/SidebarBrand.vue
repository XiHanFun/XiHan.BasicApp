<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed } from 'vue'
import { LAYOUT_HEADER_HEIGHT } from '../../composables'
import AppBrand from '../AppBrand.vue'

/**
 * 侧栏品牌区：与顶栏同高的一条，里面摆 AppBrand
 *
 * 侧栏顶部与顶栏左端（AppSidebar 的 header-logo 模式）都用它，点击由 AppSidebar 带回首页
 */
defineOptions({ name: 'SidebarBrand' })

const props = defineProps<SidebarBrandProps>()
const emit = defineEmits<{ click: [] }>()

interface SidebarBrandProps {
  collapsed: boolean
  appTitle: string
  appLogo: string
  sidebarCollapsedShowTitle: boolean
}

// Keep logo behavior consistent with xihan:
// collapsed menu still uses collapsed logo text state.
const showCollapsed = computed(() => props.collapsed)
</script>

<template>
  <div class="flex w-full min-w-0 shrink-0" :style="{ blockSize: `${LAYOUT_HEADER_HEIGHT}px` }">
    <AppBrand
      :app-title="props.appTitle"
      :app-logo="props.appLogo"
      :collapsed="showCollapsed"
      @click="emit('click')"
    />
  </div>
</template>
