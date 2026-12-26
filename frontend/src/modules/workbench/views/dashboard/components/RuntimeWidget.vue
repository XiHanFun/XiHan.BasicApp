<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { CartesianSeries } from '@xihan-ui/headless'
import type { WidgetEntry } from './widget-data'
import { XhCartesianChartRoot, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhPieChartRoot, XhTagRoot } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { Icon } from '~/iconify'
import { formatDate } from '~/utils'
import { COUNT_COMPACT } from './charts/chart-helpers'
import ChartWidget from './charts/ChartWidget.vue'
import { runtimeIcon, useWidgetData } from './widget-data'
import WidgetCard from './WidgetCard.vue'

/**
 * 运行期小组件（插件贡献的）：前端不认得它的键，标题、说明与图标由后端按调用方区域给出，按形态通用渲染
 *
 * 列表：标题栏是总数，正文是条目，点一条跳到它的站内链接；
 * 图表：给了序列画折线，每条线一个系列、横轴取分类；只给了构成画环形图，每份标出占比
 */
defineOptions({ name: 'RuntimeWidget' })

const props = defineProps<{ widget: WidgetEntry }>()

const { t, locale } = useI18n()
const router = useRouter()
const { data, loading, error } = useWidgetData(props.widget.key)

const title = computed(() => props.widget.title ?? props.widget.key)
const icon = computed(() => runtimeIcon(props.widget))
const items = computed(() => data.value?.items ?? [])
const total = computed(() => data.value?.value ?? null)

const rows = computed(() => {
  const series = data.value?.series
  if (!series)
    return []
  return series.categories.map((category, index) => Object.fromEntries([
    ['category', category],
    ...series.lines.map(line => [line.key, line.values[index] ?? 0]),
  ]))
})
const chartSeries = computed<CartesianSeries[]>(() => (data.value?.series?.lines ?? []).map(line => ({
  id: line.key,
  mark: 'line',
  x: 'category',
  y: line.key,
  name: line.key,
})))
const yAxis = { format: COUNT_COMPACT }

/** 构成的每一份；没给展示名就用键 */
const shares = computed(() => (data.value?.slices ?? []).map(slice => ({
  name: slice.label ?? slice.key,
  value: slice.value,
})))

/** 只跳站内路由：插件给的链接按应用内地址处理，其余不跳 */
function open(link?: string | null) {
  if (link?.startsWith('/'))
    void router.push(link)
}
</script>

<template>
  <ChartWidget
    v-if="widget.kind === 'Chart'"
    :icon="icon"
    :title="title"
    :loading="loading"
    :error="error"
    :empty="!rows.length && !shares.length"
  >
    <XhPieChartRoot
      v-if="!rows.length"
      :data="shares"
      name-field="name"
      value-field="value"
      variant="donut"
      labels="outside"
      label-content="share"
      :format="COUNT_COMPACT"
      :locale="locale"
      :aria-label="widget.description ?? title"
    />
    <XhCartesianChartRoot v-else :data="rows" :series="chartSeries" :y-axis="yAxis" :locale="locale" :aria-label="widget.description ?? title" />
  </ChartWidget>
  <WidgetCard v-else :icon="icon" :title="title">
    <template #badge>
      <XhTagRoot v-if="total !== null" variant="subtle" size="sm" tone="brand">
        {{ total }}
      </XhTagRoot>
    </template>
    <div v-if="loading" class="runtime-placeholder" role="status">
      {{ t('common.loading') }}
    </div>
    <XhEmptyStateRoot v-else-if="error || !items.length" size="sm" class="runtime-placeholder">
      <XhEmptyStateIndicator>
        <Icon :icon="error ? 'lucide:circle-alert' : 'lucide:inbox'" width="24" height="24" />
      </XhEmptyStateIndicator>
      <XhEmptyStateTitle>{{ error ? t('common.messages.load_failed') : t('common.no_data') }}</XhEmptyStateTitle>
      <XhEmptyStateDescription v-if="error">
        {{ error }}
      </XhEmptyStateDescription>
    </XhEmptyStateRoot>
    <ul v-else class="app-fade m-0 flex list-none flex-col gap-0.5 p-0">
      <li v-for="item in items" :key="item.id">
        <!-- 有站内链接的条目是按钮，点了跳过去；没有的只是一行文字 -->
        <component
          :is="item.link?.startsWith('/') ? 'button' : 'div'"
          :type="item.link?.startsWith('/') ? 'button' : undefined"
          class="runtime-row flex w-full items-center gap-3 rounded px-2 py-1.5 text-left transition-colors"
          :class="{ 'hover:bg-muted': item.link?.startsWith('/') }"
          @click="open(item.link)"
        >
          <span class="min-w-0 flex-1 truncate text-sm text-foreground">{{ item.title }}</span>
          <span v-if="item.kind" class="min-w-0 shrink truncate text-xs text-muted-foreground">{{ item.kind }}</span>
          <span v-if="item.time" class="shrink-0 text-xs text-muted-foreground">{{ formatDate(item.time, 'MM-DD HH:mm') }}</span>
        </component>
      </li>
    </ul>
  </WidgetCard>
</template>

<style scoped>
/* 占位与内容大致同高，取数前后看板不跳 */
.runtime-placeholder {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  min-block-size: var(--xh-viewport-h-sm);
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
}

/* 自写的可聚焦行用组件库同一道聚焦环（画在盒内） */
.runtime-row:focus-visible {
  outline: var(--xh-ring-width) solid var(--xh-ring-focus);
  outline-offset: var(--xh-ring-offset);
}
</style>
