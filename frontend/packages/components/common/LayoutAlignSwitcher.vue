<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { Placement } from '@xihan-ui/core'
import type { MenuNode } from '@xihan-ui/headless'
import { XhMenuRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'

export type LayoutAlign = 'left' | 'center' | 'right'

/**
 * 布局位置切换：登录页等处选居左、居中、居右
 *
 * 触发器经默认插槽传入，值走 v-model:value；下拉项带图标与文案，当前项高亮
 */
defineOptions({ name: 'LayoutAlignSwitcher' })

const props = withDefaults(defineProps<{
  /** 当前位置（v-model） */
  value?: LayoutAlign
  /** 浮层弹出位置 */
  placement?: Placement
}>(), {
  value: 'right',
  placement: 'bottom-end',
})

const emit = defineEmits<{
  'update:value': [LayoutAlign]
  'change': [LayoutAlign]
}>()

const { t } = useI18n()

const ALIGNS = [
  { value: 'left', labelKey: 'component.layout_align.left', icon: 'lucide:panel-left' },
  { value: 'center', labelKey: 'component.layout_align.center', icon: 'lucide:layout-panel-top' },
  { value: 'right', labelKey: 'component.layout_align.right', icon: 'lucide:panel-right' },
] as const

const options = computed<MenuNode[]>(() =>
  ALIGNS.map(a => ({
    value: a.value,
    label: t(a.labelKey),
  })),
)

/** 条目里的图标与选中态：collection 只带文本，图标与高亮走 item 插槽 */
const iconOf = computed<Record<string, string>>(() =>
  Object.fromEntries(ALIGNS.map(a => [a.value, a.icon])),
)

/** 选中一个位置：回写绑定值，并另发 change */
function choose(key: string) {
  emit('update:value', key as LayoutAlign)
  emit('change', key as LayoutAlign)
}
</script>

<template>
  <XhMenuRoot
    trigger-as-child
    :collection="options"
    :placement="placement"
    @item-select="(details: { value: string }) => choose(details.value)"
  >
    <template #trigger>
      <slot />
    </template>
    <template #item="node">
      <span class="align-item" :class="{ 'align-item--active': node.value === props.value }">
        <Icon :icon="iconOf[node.value] ?? ''" width="14" height="14" />
        {{ node.label }}
      </span>
    </template>
  </XhMenuRoot>
</template>

<style scoped>
.align-item {
  display: inline-flex;
  gap: var(--xh-space-1_5);
  align-items: center;
}

/* 当前项高亮：主色 + 加粗 */
.align-item--active {
  color: var(--xh-fg-brand);
  font-weight: var(--xh-font-weight-semibold);
}
</style>
