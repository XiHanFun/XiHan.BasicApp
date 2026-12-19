<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  报表中心
  职责：列出调用方能看的已发布报表（按分类分组，取不了数的已由后端去掉），选中一张解析出最新版本交给查看器；
  工具栏可刷新、把屏幕上这一份结果下载成工作簿，明细类报表的全部数据交给导出中心。地址带 `?report=<编码>` 时打开即选中这张报表
-->
<script setup lang="ts">
import type { ResponseOf } from '~/contracts'
import type { ReportDocument } from '~/reporting'
import { XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhSpinner, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, onMounted, ref, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute } from 'vue-router'
import { Icon, XIconButton, XInput } from '~/components'
import { toast, useDictOptions } from '~/composables'
import { islandStart } from '~/composables/useDynamicIsland'
import { reports } from '~/contracts'
import { bodyDatasetRequest, loadReportDatasets, parseReportJson, submitReportDatasetExport } from '~/reporting'
import ReportViewerHost from '../../components/ReportViewerHost.vue'
import { REPORT_CATEGORY_DICT } from '../reports/components/models'

defineOptions({ name: 'ReportingReportCenterView' })

type CatalogItem = ResponseOf<'reports.browse'>['items'][number]
type ResolvedReport = ResponseOf<'reports.resolve'>

const { t } = useI18n()
const routeReport = useRoute().query.report
/** 打开时地址里的 `?report=`：外部链接与大屏机器据此直接打开一张报表；页内切换不改地址（标签页按完整地址区分） */
const initialCode = typeof routeReport === 'string' && routeReport
  ? routeReport
  : null
const categories = useDictOptions(REPORT_CATEGORY_DICT)
const viewerRef = ref<InstanceType<typeof ReportViewerHost> | null>(null)
const catalog = shallowRef<CatalogItem[]>([])
const catalogLoading = ref(false)
const keyword = ref('')
const selectedCode = ref<null | string>(null)
const resolved = shallowRef<null | ResolvedReport>(null)
const document = shallowRef<null | ReportDocument>(null)
const resolving = ref(false)
const viewerLoading = ref(false)
const exporting = ref(false)
/** 一轮取数只提示一次失败：看板上每张卡片各报一次 */
let errorShown = false

/** 按分类分组：分类按字典的先后，没归类的排最后；组内按后端给的先后（排序号再名称） */
const groups = computed(() => {
  const text = keyword.value.trim().toLowerCase()
  const items = text
    ? catalog.value.filter(item => item.reportName.toLowerCase().includes(text) || item.reportCode.toLowerCase().includes(text))
    : catalog.value
  const order = new Map(categories.value.map((option, index) => [option.value, index]))
  const buckets = new Map<string, CatalogItem[]>()
  for (const item of items) {
    const key = item.categoryCode ?? ''
    buckets.set(key, [
      ...(buckets.get(key) ?? []),
      item,
    ])
  }
  return [
    ...buckets.entries(),
  ]
    .sort(([a], [b]) => (order.get(a) ?? Number.MAX_SAFE_INTEGER) - (order.get(b) ?? Number.MAX_SAFE_INTEGER))
    .map(([code, entries]) => ({
      code,
      label: code
        ? categories.value.find(option => option.value === code)?.label ?? code
        : t('reporting.report_center.uncategorized'),
      items: entries,
    }))
})
const selected = computed(() => catalog.value.find(item => item.reportCode === selectedCode.value) ?? null)
const busy = computed(() => resolving.value || viewerLoading.value)
/** 明细表、分组报表与交叉表的主体取一个数据集，可以把它的全部数据交给导出中心；看板没有单一的主体数据集 */
const exportable = computed(() => document.value?.body.type !== 'dashboard')

onMounted(() => void loadCatalog())

/** 取能看的报表目录；地址里带了报表编码就直接打开那一张 */
async function loadCatalog(): Promise<void> {
  catalogLoading.value = true
  try {
    catalog.value = [
      ...(await reports.browse({})).items,
    ]
    // 目录先到才能选：靠它分清这张是全局报表还是租户自己的
    if (initialCode && !selectedCode.value)
      await select(initialCode)
  }
  catch (error) {
    toast.danger((error as Error).message || t('reporting.report_center.catalog_failed'))
  }
  finally {
    catalogLoading.value = false
  }
}

/** 选中一张报表：解析出最新发布的定义 */
async function select(code: null | string): Promise<void> {
  selectedCode.value = code
  resolved.value = null
  document.value = null
  if (!code)
    return
  // 目录里有的按它所在的一侧解析；没有的（地址里给的）交后端自己找
  const item = catalog.value.find(entry => entry.reportCode === code)
  resolving.value = true
  try {
    const result = await reports.resolve({
      reportCode: code,
      scope: item
        ? (item.isGlobal ? 'Global' : 'Tenant')
        : 'Auto',
    })
    // 等结果时又选了别的报表：这份已经过期，丢掉
    if (selectedCode.value !== code)
      return
    resolved.value = result
    document.value = parseReportJson(result.reportJson, result.reportCode)
  }
  catch (error) {
    if (selectedCode.value === code)
      toast.danger((error as Error).message || t('reporting.report_center.resolve_failed'))
  }
  finally {
    if (selectedCode.value === code)
      resolving.value = false
  }
}

/** 跟着查看器的取数状态走；新的一轮开始，失败提示重新算起 */
function onLoadingChange(loading: boolean): void {
  viewerLoading.value = loading
  if (loading)
    errorShown = false
}

/** 取数失败，一轮里只提示第一次 */
function onLoadError(error: unknown): void {
  if (errorShown)
    return
  errorShown = true
  toast.danger((error as Error)?.message || t('reporting.report_center.load_failed'))
}

/** 丢掉已取的数据，重新取数 */
async function refresh(): Promise<void> {
  await viewerRef.value?.refresh()
}

/** 屏幕上这一份结果直接写成工作簿；看板上只有图表与指标时没有可导出的表格 */
async function download(): Promise<void> {
  const report = resolved.value
  if (!report)
    return
  try {
    await viewerRef.value?.exportWorkbook(report.reportName)
  }
  catch (error) {
    // RangeError 是屏幕上没有可导出的表格，其余是真的出错
    toast.warning(error instanceof RangeError
      ? t('reporting.report_center.nothing_to_export')
      : (error as Error).message)
  }
}

/** 主体数据集的全部数据交给导出中心：参数取查看器此刻用的那组，列取数据集的全部字段 */
async function submitExport(): Promise<void> {
  const report = resolved.value
  const doc = document.value
  if (!report || !doc || exporting.value)
    return
  const request = bodyDatasetRequest(doc, viewerRef.value?.results()?.parameters ?? {})
  // 主体是看板或扩展视图，没有对应的数据集可导
  if (!request) {
    toast.warning(t('reporting.report_center.nothing_to_export'))
    return
  }
  exporting.value = true
  const task = islandStart('export:submit', t('island.export.submitting'), { icon: 'lucide:download', progress: 0 })
  try {
    // 列要照目录里登记的字段写；目录里没有，说明模块关了或没有权限
    const dataset = (await loadReportDatasets()).find(info => info.code === request.dataset)
    if (!dataset)
      throw new Error(t('reporting.report_center.dataset_unavailable', { code: request.dataset }))
    await submitReportDatasetExport({ dataset, parameters: request.parameters, taskName: report.reportName })
    task.success(t('island.export.submitted'), {
      detail: t('island.export.submitted_detail'),
    })
  }
  catch (error) {
    task.error(t('island.export.submit_failed'), { detail: (error as Error).message })
  }
  finally {
    exporting.value = false
  }
}
</script>

<template>
  <div class="report-center">
    <aside class="report-center__catalog" :aria-label="t('reporting.report_center.catalog_label')">
      <XInput v-model:value="keyword" clearable :placeholder="t('reporting.report_center.search_placeholder')" />
      <div v-if="catalogLoading && catalog.length === 0" class="report-center__loading">
        <XhSpinner />
      </div>
      <nav v-else-if="groups.length > 0" class="report-center__groups">
        <section v-for="group in groups" :key="group.code" class="report-center__group">
          <h3 class="report-center__group-title">
            {{ group.label }}
          </h3>
          <ul class="report-center__items">
            <li v-for="item in group.items" :key="item.id">
              <button
                type="button"
                class="report-center__item"
                :aria-current="item.reportCode === selectedCode ? 'true' : undefined"
                @click="select(item.reportCode)"
              >
                <Icon :icon="item.bodyType === 'Dashboard' ? 'lucide:layout-dashboard' : 'lucide:table-2'" width="16" class="report-center__item-icon" />
                <span class="report-center__item-name">{{ item.reportName }}</span>
                <span v-if="item.isGlobal" class="report-center__item-badge">{{ t('reporting.report_center.global') }}</span>
              </button>
            </li>
          </ul>
        </section>
      </nav>
      <p v-else class="report-center__hint">
        {{ keyword ? t('reporting.report_center.no_match') : t('reporting.report_center.empty') }}
      </p>
    </aside>

    <section class="report-center__stage">
      <template v-if="selected || resolving">
        <header class="report-center__toolbar">
          <div class="report-center__title">
            <h2 class="report-center__name">
              {{ resolved?.reportName ?? selected?.reportName }}
            </h2>
            <XhTagRoot v-if="resolved" variant="subtle" size="sm" tone="neutral">
              <XhTagLabel>{{ t('reporting.report_center.version', { version: resolved.version }) }}</XhTagLabel>
            </XhTagRoot>
          </div>
          <div class="report-center__actions">
            <XIconButton icon="lucide:refresh-cw" :label="t('reporting.report_center.refresh')" :loading="busy" :disabled="!document" @click="refresh" />
            <XIconButton icon="lucide:file-spreadsheet" :label="t('reporting.report_center.download')" :disabled="!document || busy" @click="download" />
            <XIconButton
              v-if="exportable"
              icon="lucide:cloud-download"
              :label="t('reporting.report_center.export_all')"
              :loading="exporting"
              :disabled="!document"
              @click="submitExport"
            />
          </div>
        </header>
        <div class="report-center__viewer">
          <div v-if="resolving" class="report-center__loading">
            <XhSpinner />
          </div>
          <ReportViewerHost
            v-else-if="document"
            ref="viewerRef"
            :report="document"
            @loading-change="onLoadingChange"
            @load-error="onLoadError"
          />
        </div>
      </template>
      <XhEmptyStateRoot v-else class="report-center__empty">
        <XhEmptyStateIndicator>
          <Icon icon="lucide:chart-column" width="28" />
        </XhEmptyStateIndicator>
        <XhEmptyStateTitle>{{ t('reporting.report_center.pick_title') }}</XhEmptyStateTitle>
        <XhEmptyStateDescription>{{ t('reporting.report_center.pick_description') }}</XhEmptyStateDescription>
      </XhEmptyStateRoot>
    </section>
  </div>
</template>

<style scoped>
.report-center {
  display: flex;
  min-block-size: 100%;
  flex-direction: column;
  gap: var(--xh-space-3);
  padding: var(--xh-space-3);
}

.report-center__catalog,
.report-center__stage {
  border: var(--xh-stroke-thin) solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background: var(--xh-bg-surface);
}

.report-center__catalog {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
  padding: var(--xh-space-3);
}

.report-center__groups {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.report-center__group-title {
  margin: 0 0 var(--xh-space-1);
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
  font-weight: var(--xh-font-weight-medium);
}

.report-center__items {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
  margin: 0;
  padding: 0;
  list-style: none;
}

.report-center__item {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  inline-size: 100%;
  padding: var(--xh-space-2);
  border: none;
  border-radius: var(--xh-shape-inset);
  background: transparent;
  color: inherit;
  text-align: start;
  cursor: pointer;
  transition: background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.report-center__item:hover {
  background: var(--xh-bg-subtle-hover);
}

.report-center__item:focus-visible {
  outline: var(--xh-ring-width) solid var(--xh-ring-focus);
  outline-offset: var(--xh-ring-offset);
}

.report-center__item[aria-current='true'] {
  background: var(--xh-bg-brand-subtle);
  color: var(--xh-fg-brand);
}

.report-center__item-icon {
  flex: none;
  color: var(--xh-fg-muted);
}

.report-center__item[aria-current='true'] .report-center__item-icon {
  color: inherit;
}

.report-center__item-name {
  min-inline-size: 0;
  flex: 1 1 auto;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.report-center__item-badge {
  flex: none;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.report-center__hint {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.report-center__stage {
  display: flex;
  min-block-size: 0;
  min-inline-size: 0;
  flex: 1 1 auto;
  flex-direction: column;
}

.report-center__toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-2);
  padding: var(--xh-space-2) var(--xh-space-3);
  border-block-end: var(--xh-stroke-thin) solid var(--xh-border-default);
}

.report-center__title {
  display: flex;
  min-inline-size: 0;
  align-items: center;
  gap: var(--xh-space-2);
}

.report-center__name {
  margin: 0;
  overflow: hidden;
  font-size: var(--xh-text-body-size);
  font-weight: var(--xh-font-weight-semibold);
  text-overflow: ellipsis;
  white-space: nowrap;
}

.report-center__actions {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1);
}

.report-center__viewer {
  min-block-size: 0;
  flex: 1 1 auto;
  overflow: auto;
  padding: var(--xh-space-3);
}

.report-center__loading {
  display: flex;
  justify-content: center;
  padding: var(--xh-space-6);
}

.report-center__empty {
  margin: auto;
  padding: var(--xh-space-8) var(--xh-space-4);
}

/* 宽屏左右两栏、各自滚动；窄屏上下堆叠、整页滚动 */
@media (width >= 64rem) {
  .report-center {
    block-size: 100%;
    flex-direction: row;
    overflow: hidden;
  }

  .report-center__catalog {
    inline-size: 18rem;
    flex: none;
    overflow: auto;
  }
}
</style>
