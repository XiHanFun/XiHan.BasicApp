<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { CodeLine } from './types'

/**
 * 演示里的一段代码：逐行出现，可以标出正在讲的那一行
 */
defineOptions({ name: 'WelcomeDemoCode' })

withDefaults(defineProps<{
  lines: readonly CodeLine[]
  /** 已经出现的行数；不给即全部出现 */
  shown?: number
  /** 标出的那一行，从 0 起 */
  mark?: number
}>(), {
  shown: Number.POSITIVE_INFINITY,
  mark: -1,
})
</script>

<template>
  <pre class="demo-code"><code><span
    v-for="(line, n) in lines"
    :key="n"
    class="demo-code__line"
    :class="{ 'is-hidden': n >= shown, 'is-mark': n === mark }"
  ><span v-for="([kind, text], m) in line" :key="m" :class="kind ? `is-${kind}` : undefined">{{ text }}</span>{{ '\n' }}</span></code></pre>
</template>

<style scoped>
.demo-code {
  margin: 0;
  padding: var(--xh-space-2) 0;
  overflow: hidden;
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-subtle-opaque);
  color: var(--xh-fg-default);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  line-height: var(--xh-leading-normal);
}

/* code 元素的浏览器缺省是 monospace（中文环境落到宋体），跟着外层取令牌里的等宽字体 */
.demo-code code {
  font-family: inherit;
}

.demo-code__line {
  display: block;
  padding-inline: var(--xh-space-3);
  white-space: pre;
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.demo-code__line.is-hidden {
  opacity: 0;
  transform: translateX(calc(var(--xh-space-2) * -1));
}

.demo-code__line.is-mark {
  background-color: color-mix(in oklab, var(--xh-fg-brand) 14%, transparent);
}

.is-kw {
  color: var(--xh-fg-brand);
}

.is-type {
  color: var(--xh-fg-info);
}

.is-str {
  color: var(--xh-fg-success);
}

.is-fn {
  color: var(--xh-fg-warning);
}

.is-num {
  color: var(--xh-fg-danger);
}

.is-com {
  color: var(--xh-fg-subtle);
}
</style>
