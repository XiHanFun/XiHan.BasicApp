<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { computed, ref, shallowRef, watch } from 'vue'
import { scrollRootRef } from '~/composables/useScrollRoot'
import { Icon } from '~/iconify'

/**
 * 回到顶部钮：布局里常驻一个，盯着正文的滚动容器，滚远了才出现；进出分屏换了容器也跟着换
 */
defineOptions({ name: 'AppBackTop' })

const props = defineProps<{
  /** 页脚占掉的高度（像素），没有页脚或页脚收起时为 0 */
  footerHeight: number
}>()

/** 离视口底边的距离：先让出页脚，再留组件库缺省的那段空，不压在页脚上 */
const insetStyle = computed(() => ({
  '--xh-back-top-inset-block': `calc(${props.footerHeight}px + var(--xh-space-6))`,
}))

// 真正在滚的那个容器由布局登记，交给组件库当滚动源
const target = shallowRef<HTMLElement | null>(scrollRootRef.value)
// 组件库的滚动观察在挂载那一刻认定容器，容器换人就换 key 让它重挂
const trackKey = ref(0)

// 布局换了滚动容器：换上新的并让组件重挂；容器没变（含首次）不动
watch(scrollRootRef, (next) => {
  if (next === target.value)
    return
  target.value = next
  trackKey.value += 1
}, { immediate: true })

/** 字形接组件库按圆钮档位下发的字形尺，与悬浮工具组同一把尺，圆钮换档时跟着变 */
const glyphStyle = { inlineSize: 'var(--xh-icon-size)', blockSize: 'var(--xh-icon-size)' }
</script>

<template>
  <XhBackTopRoot :key="trackKey" :target="target" :style="insetStyle">
    <XhBackTopTrigger>
      <Icon icon="lucide:chevron-up" :style="glyphStyle" />
    </XhBackTopTrigger>
  </XhBackTopRoot>
</template>
