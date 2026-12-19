<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ParameterValues, ReportDocument } from '~/reporting'
import type { ReportResults, XhReportViewer } from '~/reporting/viewer'
import { onBeforeUnmount, ref, watch } from 'vue'
import { createReportDataSource, downloadReportWorkbook, reportExpressionEngine } from '~/reporting'
import { ensureReportViewer } from '~/reporting/viewer'

/**
 * 报表查看器宿主：承载 <xh-report-viewer>，报表中心与数据大屏共用
 *
 * 给查看器报表定义、带缓存的取数回调与表达式引擎；参数栏改了参数由查看器自己重取，刷新时丢掉缓存重新取数
 * 取数失败交给页面提示；导出用的是屏幕上这一份结果
 */
defineOptions({ name: 'ReportViewerHost' })

const props = defineProps<{
  report: ReportDocument | null
  /** 不显示参数栏（大屏全屏时） */
  hideParameters?: boolean
}>()

const emit = defineEmits<{
  loadingChange: [loading: boolean]
  loadError: [error: unknown]
}>()

ensureReportViewer()

const viewerRef = ref<XhReportViewer | null>(null)
const dataSource = createReportDataSource()

// 查看器挂上或换了报表：先给表达式引擎与取数，再给报表定义
watch([
  viewerRef,
  () => props.report,
], ([viewer, report]) => {
  if (!viewer)
    return
  viewer.expressionEngine = reportExpressionEngine()
  viewer.dataProvider = dataSource.provider
  // 换报表时丢掉上一张的数据，参数回到新报表的缺省
  dataSource.clear()
  viewer.parameters = undefined
  viewer.schema = report ?? undefined
}, { flush: 'post' })

// 离开时丢掉已取的数据
onBeforeUnmount(() => dataSource.clear())

/** 取数开始与结束都转告页面 */
function onLoadingChange(event: Event): void {
  emit('loadingChange', (event as CustomEvent<{ loading: boolean }>).detail.loading)
}

/** 取数失败转告页面，由页面决定怎么提示 */
function onLoadError(event: Event): void {
  emit('loadError', (event as CustomEvent<{ error: unknown }>).detail.error)
}

/** 参数栏改了参数：写回查看器，之后的刷新与导出都按它 */
function onParametersChange(event: Event): void {
  const viewer = viewerRef.value
  if (viewer)
    viewer.parameters = (event as CustomEvent<{ value: ParameterValues }>).detail.value
}

/** 丢掉已取的数据，重新取数计算 */
async function refresh(): Promise<void> {
  dataSource.clear()
  await viewerRef.value?.refresh()
}

/**
 * 把此刻的结果写成工作簿下载
 * @throws RangeError 还没有可导出的表格
 */
async function exportWorkbook(fileName: string): Promise<void> {
  if (viewerRef.value)
    await downloadReportWorkbook(viewerRef.value, fileName)
}

/** 此刻的计算结果（含这一轮用到的参数） */
function results(): ReportResults | undefined {
  return viewerRef.value?.getResults()
}

defineExpose({ exportWorkbook, refresh, results })
</script>

<template>
  <xh-report-viewer
    ref="viewerRef"
    class="report-viewer-host"
    :hide-parameters="Boolean(hideParameters)"
    @loading-change="onLoadingChange"
    @load-error="onLoadError"
    @parameters-change="onParametersChange"
  />
</template>

<style scoped>
.report-viewer-host {
  display: block;
  min-block-size: 0;
}
</style>
