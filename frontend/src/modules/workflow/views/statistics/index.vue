<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ApproverStatistics, DayRange, NodeStatistics, WorkflowStatistics } from './statistics'
import type { XDataTableColumn } from '~/components'
import { dateRangePickerPresetMonth, dateRangePickerPresetRange } from '@xihan-ui/headless'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhButtonPrefix, XhCardContent, XhCardHeader, XhCardRoot, XhCardTitle, XhStatisticLabel, XhStatisticRoot, XhStatisticValue } from '@xihan-ui/vue'
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, XDataTable, XDateRangePicker, XSelect } from '~/components'
import { toast } from '~/composables'
import { workflowDefinitions, workflowInstances } from '~/contracts'
import { useAuthStore } from '~/stores'
import { defaultRange, definitionOptions, formatDuration, toStatisticsRequest } from './statistics'

/**
 * 审批效率统计：一段时间里发起的流程、各节点与各审批人的办理次数与用时
 */
defineOptions({ name: 'WorkflowStatisticsView' })

const { t } = useI18n()
const auth = useAuthStore()

const range = ref<DayRange>(defaultRange(Date.now()))
const definitionName = ref<string | null>(null)
const stats = ref<WorkflowStatistics | null>(null)
const loading = ref(false)
// 连着换范围或流程时只认最后一次取的：先发的慢响应回来不盖掉眼前这份
let seq = 0

/** 流程选项的来源：有定义读权限时取定义列表，另把统计里出现过的流程编码攒进来 */
const known = ref<{ name: string, displayName?: string | null }[]>([])
const options = computed(() => definitionOptions(t, known.value))
const labels = computed(() => new Map(options.value.map(option => [option.value, option.label])))

/** 日子在 computed 里算一次，渲染期不跨零点 */
const presets = computed(() => [
  {
    label: t('component.search_date_range.last7'),
    value: dateRangePickerPresetRange(-6, 0),
  },
  {
    label: t('component.search_date_range.last30'),
    value: dateRangePickerPresetRange(-29, 0),
  },
  {
    label: t('component.search_date_range.this_month'),
    value: dateRangePickerPresetMonth(0),
  },
  {
    label: t('component.search_date_range.last_month'),
    value: dateRangePickerPresetMonth(-1),
  },
])

/** 取流程定义给筛选框当选项 */
async function loadDefinitions() {
  // 没有读定义的权限就不取，选项只靠统计结果里出现过的流程编码
  if (!auth.can('workflow.workflow-definitions.read'))
    return
  try {
    // 一页的上限是 500 条，只取第一页
    const page = await workflowDefinitions.list({
      page: { index: 1, size: 500 },
    })
    known.value = [
      ...known.value,
      ...page.items,
    ]
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.statistics.err_load'))
  }
}

/** 按选中的范围与流程取统计，进页面、换筛选与点刷新都走这里 */
async function load() {
  const loaded = ++seq
  loading.value = true
  try {
    const result = await workflowInstances.statistics(toStatisticsRequest(range.value, definitionName.value))
    // 期间又换了筛选，这次的结果作废
    if (loaded !== seq)
      return
    stats.value = result
    // 结果里出现的流程编码攒进筛选框的选项，只加不减，换了筛选之后别的流程还能选
    known.value = [
      ...known.value,
      ...result.nodes.map(node => ({ name: node.definitionName })),
    ]
  }
  catch (error) {
    // 作废的那次出错也不提示
    if (loaded === seq)
      toast.danger((error as Error)?.message || t('workflow.statistics.err_load'))
  }
  finally {
    if (loaded === seq)
      loading.value = false
  }
}

/** 清空范围即回到缺省的近 30 天 */
function onRange(value: [number, number] | null) {
  range.value = value ?? defaultRange(Date.now())
}

const cards = computed(() => {
  const summary = stats.value?.summary
  // 统计还没取到时显示「-」，与真的是 0 分开
  const count = (value: number | undefined) => value ?? '-'
  return [
    {
      key: 'started',
      label: t('workflow.statistics.card_started'),
      value: count(summary?.started),
    },
    {
      key: 'completed',
      label: t('workflow.statistics.card_completed'),
      value: count(summary?.completed),
    },
    {
      key: 'running',
      label: t('workflow.statistics.card_running'),
      value: count(summary?.running),
    },
    {
      key: 'canceled',
      label: t('workflow.statistics.card_canceled'),
      value: count(summary?.canceled),
    },
    {
      key: 'faulted',
      label: t('workflow.statistics.card_faulted'),
      value: count(summary?.faulted),
    },
    {
      key: 'handled',
      label: t('workflow.statistics.card_handled'),
      value: count(summary?.handled),
    },
    {
      key: 'average',
      label: t('workflow.statistics.card_average'),
      value: summary
        ? formatDuration(t, summary.averageSeconds)
        : '-',
    },
    {
      key: 'inProgress',
      label: t('workflow.statistics.card_in_progress'),
      value: count(summary?.inProgress),
    },
  ]
})

const nodeColumns = computed<XDataTableColumn<NodeStatistics>[]>(() => [
  {
    key: 'definitionName',
    title: t('workflow.statistics.col_definition'),
    minWidth: 180,
    ellipsis: true,
    render: row => labels.value.get(row.definitionName) ?? row.definitionName,
  },
  {
    key: 'nodeName',
    title: t('workflow.statistics.col_node'),
    minWidth: 140,
    ellipsis: true,
    render: row => row.nodeName || row.nodeId,
  },
  {
    key: 'handled',
    title: t('workflow.statistics.col_handled'),
    width: 100,
  },
  {
    key: 'returned',
    title: t('workflow.statistics.col_returned'),
    width: 90,
  },
  {
    key: 'transferred',
    title: t('workflow.statistics.col_transferred'),
    width: 90,
  },
  {
    key: 'averageSeconds',
    title: t('workflow.statistics.col_average'),
    width: 140,
    render: row => formatDuration(t, row.averageSeconds),
  },
  {
    key: 'maxSeconds',
    title: t('workflow.statistics.col_max'),
    width: 140,
    render: row => formatDuration(t, row.maxSeconds),
  },
])

const approverColumns = computed<XDataTableColumn<ApproverStatistics>[]>(() => [
  {
    key: 'displayName',
    title: t('workflow.statistics.col_approver'),
    minWidth: 180,
    ellipsis: true,
    render: row => row.displayName
      ? `${row.displayName} (${row.userName})`
      : t('workflow.statistics.user_gone'),
  },
  {
    key: 'handled',
    title: t('workflow.statistics.col_handled'),
    width: 100,
  },
  {
    key: 'returned',
    title: t('workflow.statistics.col_returned'),
    width: 90,
  },
  {
    key: 'transferred',
    title: t('workflow.statistics.col_transferred'),
    width: 90,
  },
  {
    key: 'averageSeconds',
    title: t('workflow.statistics.col_average'),
    width: 140,
    render: row => formatDuration(t, row.averageSeconds),
  },
])

// 换了范围或流程就重新取统计
watch([range, definitionName], () => void load())

// 选项与统计各取各的，一边失败不影响另一边
onMounted(() => {
  void loadDefinitions()
  void load()
})
</script>

<template>
  <div class="workflow-statistics" data-testid="workflow-statistics">
    <div class="workflow-statistics__bar">
      <XDateRangePicker
        class="workflow-statistics__range"
        :value="range"
        :clearable="false"
        :presets="presets"
        :aria-label="t('workflow.statistics.range')"
        @update:value="onRange"
      />
      <XSelect
        v-model:value="definitionName"
        class="workflow-statistics__definition"
        :options="options"
        clearable
        :aria-label="t('workflow.statistics.definition')"
        :placeholder="t('workflow.statistics.definition_all')"
      />
      <XhButton variant="ghost" size="sm" :loading="loading" @click="load">
        <XhButtonIndicator />
        <XhButtonPrefix><Icon icon="lucide:refresh-cw" /></XhButtonPrefix>
        <XhButtonLabel>{{ t('workflow.statistics.refresh') }}</XhButtonLabel>
      </XhButton>
    </div>
    <p class="workflow-statistics__tip">
      {{ t('workflow.statistics.tip') }}
    </p>

    <XhCardRoot>
      <XhCardContent>
        <div class="workflow-statistics__cards">
          <XhStatisticRoot v-for="card in cards" :key="card.key" :data-testid="`workflow-statistics-${card.key}`">
            <XhStatisticLabel>{{ card.label }}</XhStatisticLabel>
            <XhStatisticValue>{{ card.value }}</XhStatisticValue>
          </XhStatisticRoot>
        </div>
      </XhCardContent>
    </XhCardRoot>

    <XhCardRoot>
      <XhCardHeader>
        <XhCardTitle>{{ t('workflow.statistics.nodes_title') }}</XhCardTitle>
      </XhCardHeader>
      <XhCardContent>
        <XDataTable
          :columns="nodeColumns"
          :data="stats?.nodes ?? []"
          :row-key="row => `${row.definitionName}/${row.nodeId}`"
          :loading="loading"
          :empty-text="t('workflow.statistics.empty')"
        />
      </XhCardContent>
    </XhCardRoot>

    <XhCardRoot>
      <XhCardHeader>
        <XhCardTitle>{{ t('workflow.statistics.approvers_title') }}</XhCardTitle>
      </XhCardHeader>
      <XhCardContent>
        <XDataTable
          :columns="approverColumns"
          :data="stats?.approvers ?? []"
          row-key="userId"
          :loading="loading"
          :empty-text="t('workflow.statistics.empty')"
        />
      </XhCardContent>
    </XhCardRoot>
  </div>
</template>

<style scoped>
.workflow-statistics {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
  padding: var(--xh-space-3);
}

.workflow-statistics__bar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-2);
}

.workflow-statistics__range {
  inline-size: 18rem;
}

.workflow-statistics__definition {
  inline-size: 16rem;
}

.workflow-statistics__tip {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.workflow-statistics__cards {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(9rem, 1fr));
  gap: var(--xh-space-3);
}
</style>
