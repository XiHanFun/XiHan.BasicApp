<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { DemoTone } from './types'
import { Icon } from '~/iconify'

/**
 * 演示里的一枚标签：待命、点亮、完成、熄灭四种状态
 */
defineOptions({ name: 'WelcomeDemoChip' })

withDefaults(defineProps<{
  label: string
  icon?: string
  state?: 'done' | 'idle' | 'off' | 'on'
  /** 等宽字（代码里的名字） */
  mono?: boolean
  tone?: DemoTone
}>(), {
  icon: undefined,
  state: 'idle',
  mono: false,
  tone: 'brand',
})
</script>

<template>
  <span class="demo-chip" :class="[`is-${state}`, `is-${tone}`, { 'is-mono': mono }]">
    <Icon v-if="icon" :icon="icon" class="demo-chip__icon" />
    <span>{{ label }}</span>
  </span>
</template>

<style scoped>
.demo-chip {
  --demo-tone: var(--xh-fg-brand);

  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1);
  padding: var(--xh-space-1) var(--xh-space-2_5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-surface);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
  white-space: nowrap;
  transition:
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong);
}

.demo-chip.is-success {
  --demo-tone: var(--xh-fg-success);
}

.demo-chip.is-warning {
  --demo-tone: var(--xh-fg-warning);
}

.demo-chip.is-danger {
  --demo-tone: var(--xh-fg-danger);
}

.demo-chip.is-info {
  --demo-tone: var(--xh-fg-info);
}

.demo-chip.is-mono {
  font-family: var(--xh-font-family-mono);
}

.demo-chip.is-on {
  border-color: var(--demo-tone);
  background-color: color-mix(in oklab, var(--demo-tone) 14%, var(--xh-bg-surface));
  color: color-mix(in oklab, var(--demo-tone) 70%, var(--xh-fg-default));
  transform: translateY(calc(var(--xh-space-0_5) * -1));
}

.demo-chip.is-done {
  border-color: color-mix(in oklab, var(--demo-tone) 40%, var(--xh-border-default));
  color: color-mix(in oklab, var(--demo-tone) 60%, var(--xh-fg-muted));
}

.demo-chip.is-off {
  opacity: 0.4;
}

.demo-chip__icon {
  flex: none;
}
</style>
