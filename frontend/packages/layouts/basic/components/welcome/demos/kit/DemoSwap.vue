<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
/**
 * 章节演示按条换场：每条一个具名插槽（p0、p1、p2…），换条时旧的往左淡出、新的从右淡入
 */
defineOptions({ name: 'WelcomeDemoSwap' })

defineProps<{
  /** 正在演示第几条，从 0 起 */
  phase: number
}>()
</script>

<template>
  <div class="demo-swap">
    <Transition name="demo-swap">
      <div :key="phase" class="demo-swap__page">
        <slot :name="`p${phase}`" />
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.demo-swap {
  position: relative;
  block-size: 100%;
}

.demo-swap__page {
  position: absolute;
  inset: 0;
  display: flex;
  flex-direction: column;
  justify-content: center;
}

.demo-swap-enter-active,
.demo-swap-leave-active {
  transition:
    opacity var(--xh-motion-duration-slide) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter-strong);
}

.demo-swap-enter-from {
  opacity: 0;
  transform: translateX(var(--xh-space-6));
}

.demo-swap-leave-to {
  opacity: 0;
  transform: translateX(calc(var(--xh-space-6) * -1));
}
</style>
