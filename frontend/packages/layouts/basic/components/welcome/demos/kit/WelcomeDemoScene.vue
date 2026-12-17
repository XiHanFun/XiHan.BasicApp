<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XArtboard } from '~/components'

/**
 * 章节演示的外框：上面是演示，下面一排是这一屏演示的几条，正在演示的那条点亮
 *
 * 几条的名字就是章节条目的标题，与左侧要点一一对应
 * 外面再套一层设计尺寸小一圈的画板：演示按 448 × 333 排版，铺满外层画板时整体放大 1.25 倍
 */
defineOptions({ name: 'WelcomeDemoScene' })

defineProps<{
  /** 这一屏演示的几条（章节条目的标题） */
  steps: readonly string[]
  /** 正在演示第几条，从 0 起 */
  phase: number
}>()
</script>

<template>
  <XArtboard :columns="28" :rows="20.8">
    <div class="demo-scene">
      <div class="demo-scene__stage">
        <slot />
      </div>
      <ol class="demo-scene__steps">
        <li
          v-for="(step, n) in steps"
          :key="step"
          :class="{ 'is-on': n === phase, 'is-done': n < phase }"
        >
          <b>{{ n + 1 }}</b>
          <span>{{ step }}</span>
        </li>
      </ol>
    </div>
  </XArtboard>
</template>

<style scoped>
.demo-scene {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
  block-size: 100%;
  padding: var(--xh-space-5) var(--xh-space-5) var(--xh-space-4);
}

/* 演示里的 code 元素统一取令牌里的等宽字体：浏览器缺省的 monospace 在中文环境落到宋体 */
.demo-scene :deep(code) {
  font-family: var(--xh-font-family-mono);
}

.demo-scene__stage {
  position: relative;
  flex: 1;
  min-block-size: 0;
}

.demo-scene__steps {
  display: grid;
  grid-auto-columns: minmax(0, 1fr);
  grid-auto-flow: column;
  gap: var(--xh-space-2);
  margin: 0;
  padding: 0;
  list-style: none;
}

.demo-scene__steps li {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  padding-block-start: var(--xh-space-2);
  border-block-start: 2px solid var(--xh-border-default);
  color: var(--xh-fg-subtle);
  font-size: var(--xh-font-size-sm);
  white-space: nowrap;
  transition:
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.demo-scene__steps span {
  overflow: hidden;
  text-overflow: ellipsis;
}

.demo-scene__steps b {
  display: grid;
  flex: none;
  place-items: center;
  inline-size: var(--xh-space-5);
  block-size: var(--xh-space-5);
  border-radius: var(--xh-shape-circle);
  background-color: var(--xh-bg-subtle);
  font-size: var(--xh-font-size-xs);
  font-weight: var(--xh-font-weight-semibold);
  transition:
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.demo-scene__steps li.is-done {
  border-color: color-mix(in oklab, var(--xh-fg-brand) 45%, transparent);
  color: var(--xh-fg-muted);
}

.demo-scene__steps li.is-on {
  border-color: var(--xh-fg-brand);
  color: var(--xh-fg-default);
  font-weight: var(--xh-font-weight-semibold);
}

.demo-scene__steps li.is-on b {
  background-color: var(--xh-bg-brand);
  color: var(--xh-fg-on-brand);
}
</style>
