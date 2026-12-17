<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhTooltipArrow, XhTooltipContent, XhTooltipPositioner, XhTooltipRoot, XhTooltipTrigger } from '@xihan-ui/vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'
import { useSiteStore } from '~/stores'

/**
 * 只读演示环境的标识
 *
 * 站点解析下发 demoReadOnly 时常驻顶栏：写入一律被后端拒绝，访客一眼知道改动不会生效
 */
defineOptions({ name: 'DemoReadOnlyBadge' })

const { t } = useI18n()
const site = useSiteStore()
</script>

<template>
  <XhTooltipRoot v-if="site.demoReadOnly">
    <XhTooltipTrigger as-child>
      <span class="demo-badge" role="status" data-testid="demo-read-only-badge">
        <Icon icon="lucide:eye" width="14" height="14" class="shrink-0" />
        <span class="demo-badge-text">{{ t('header.demo.badge') }}</span>
      </span>
    </XhTooltipTrigger>
    <XhTooltipPositioner>
      <XhTooltipContent>
        {{ t('header.demo.tip') }}
        <XhTooltipArrow />
      </XhTooltipContent>
    </XhTooltipPositioner>
  </XhTooltipRoot>
</template>

<style scoped>
.demo-badge {
  display: inline-flex;
  flex-shrink: 0;
  gap: var(--xh-space-1);
  align-items: center;
  block-size: var(--xh-control-h-sm);
  margin-inline-end: var(--xh-space-2);
  padding-inline: var(--xh-space-2);
  border: var(--xh-stroke-thin) solid color-mix(in oklab, var(--xh-color-warning-600) 40%, var(--xh-bg-surface));
  border-radius: var(--xh-shape-control);
  font-size: var(--xh-font-size-xs);
  /* 与模仿登录横幅同一套兑法：淡底 12%、描边 40%、文字往前景色兑到 60% */
  color: color-mix(in oklab, var(--xh-color-warning-600) 60%, var(--xh-fg-default));
  white-space: nowrap;
  cursor: default;
  background: color-mix(in oklab, var(--xh-color-warning-600) 12%, var(--xh-bg-surface));
}

/* 窄视口只留图标，文字留给提示 */
@media (max-width: 48rem) {
  .demo-badge-text {
    display: none;
  }
}
</style>
