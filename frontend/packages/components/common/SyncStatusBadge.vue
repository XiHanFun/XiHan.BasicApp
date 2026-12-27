<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhTooltipArrow, XhTooltipContent, XhTooltipPositioner, XhTooltipRoot, XhTooltipTrigger } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'
import { useSiteStore } from '~/stores'

/**
 * 同步标记：偏好设置分类标题后面，标出这一类设置是同步到服务端还是只存本机
 *
 * 只读演示环境不同步用户设置，开关开着也标本机
 */
defineOptions({ name: 'SyncStatusBadge' })

const props = defineProps<{
  /** 是否已开启该类的后端同步；为 false 时在标题后展示「本地」标记 */
  synced: boolean
}>()

const { t } = useI18n()
const site = useSiteStore()
// 只读演示环境不同步用户设置：开关开着也只存本机
const shown = computed(() => props.synced && !site.demoReadOnly)
const tip = computed(() => {
  if (site.demoReadOnly)
    return t('preference.sync_status.demo_tip')
  return shown.value
    ? t('preference.sync_status.synced_tip')
    : t('preference.sync_status.local_tip')
})
</script>

<template>
  <XhTooltipRoot>
    <!--
      触发器借这个 span：它只是个状态标记，不该是按钮
      默认渲染出的 button 会被浮层打开时的初始焦点探测选中，一开面板提示就自动弹出来盖住内容
    -->
    <XhTooltipTrigger as-child>
      <span
        class="sync-badge"
        :class="shown
          ? 'bg-[hsl(var(--primary)/0.1)] text-[hsl(var(--primary))]'
          : 'bg-foreground/5 text-foreground/50'"
      >
        <Icon :icon="shown ? 'lucide:cloud' : 'lucide:hard-drive'" width="11" height="11" />
        {{ shown ? t('preference.sync_status.synced') : t('preference.sync_status.local') }}
      </span>
    </XhTooltipTrigger>
    <!-- 说明只有文字，让指针穿过去：面板滑到指针底下时说明会自己弹出来，不能挡住它盖着的页签与按钮 -->
    <XhTooltipPositioner class="pointer-events-none">
      <XhTooltipContent class="pointer-events-none">
        {{ tip }}
        <XhTooltipArrow />
      </XhTooltipContent>
    </XhTooltipPositioner>
  </XhTooltipRoot>
</template>

<style scoped>
.sync-badge {
  display: inline-flex;
  gap: var(--xh-space-0_5);
  align-items: center;
  block-size: 18px;
  padding-inline: var(--xh-space-1_5);
  border-radius: var(--xh-radius-full);
  font-size: var(--xh-font-size-xs);
  line-height: 1;
  white-space: nowrap;
  vertical-align: middle;
  cursor: default;
}
</style>
