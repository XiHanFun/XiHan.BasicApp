<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { DemoTone } from './types'
import { Icon } from '~/iconify'

/**
 * 演示里的一块面板：可带图标与标题；点亮时描出语气色的边，变暗时退到背景里
 */
defineOptions({ name: 'WelcomeDemoCard' })

withDefaults(defineProps<{
  title?: string
  icon?: string
  /** 点亮 */
  active?: boolean
  /** 退到背景里 */
  muted?: boolean
  tone?: DemoTone
}>(), {
  title: undefined,
  icon: undefined,
  active: false,
  muted: false,
  tone: 'brand',
})
</script>

<template>
  <div class="demo-card" :class="[`is-${tone}`, { 'is-active': active, 'is-muted': muted }]">
    <div v-if="title || icon || $slots.extra" class="demo-card__head">
      <Icon v-if="icon" :icon="icon" class="demo-card__icon" />
      <span v-if="title" class="demo-card__title">{{ title }}</span>
      <slot name="extra" />
    </div>
    <slot />
  </div>
</template>

<style scoped>
.demo-card {
  --demo-tone: var(--xh-fg-brand);

  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
  min-inline-size: 0;
  padding: var(--xh-space-2_5) var(--xh-space-3);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
  box-shadow: var(--xh-shadow-sm);
  font-size: var(--xh-font-size-sm);
  transition:
    border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    box-shadow var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    transform var(--xh-motion-duration-move) var(--xh-motion-ease-enter-strong);
}

.demo-card.is-success {
  --demo-tone: var(--xh-fg-success);
}

.demo-card.is-warning {
  --demo-tone: var(--xh-fg-warning);
}

.demo-card.is-danger {
  --demo-tone: var(--xh-fg-danger);
}

.demo-card.is-info {
  --demo-tone: var(--xh-fg-info);
}

.demo-card.is-active {
  border-color: var(--demo-tone);
  box-shadow:
    0 0 0 2px color-mix(in oklab, var(--demo-tone) 22%, transparent),
    var(--xh-shadow-md);
}

.demo-card.is-muted {
  opacity: 0.45;
}

.demo-card__head {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  min-inline-size: 0;
  font-weight: var(--xh-font-weight-semibold);
}

.demo-card__icon {
  flex: none;
  color: var(--demo-tone);
}

.demo-card__title {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
</style>
