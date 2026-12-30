<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { FileUploadFileRejectDetails } from '@xihan-ui/headless'
import type { XDataTableColumn } from '../common/XDataTable.vue'
import type { ListFieldSchema, SchemaImportCenter } from './types'
import type { ImportSummary } from './useSchemaImport'
import {
  XhAlertContent,
  XhAlertDescription,
  XhAlertIndicator,
  XhAlertRoot,
  XhButton,
  XhButtonIndicator,
  XhButtonLabel,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
  XhFileUploadDropzone,
  XhFileUploadHiddenInput,
  XhFileUploadRoot,
  XhProgress,
  XhTagLabel,
  XhTagRoot,
} from '@xihan-ui/vue'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'
import { useAppContext } from '~/stores'
import { formatDate } from '~/utils'
import { dialogWidthStyle } from '../common/dialog-width'
import XDataTable from '../common/XDataTable.vue'
import { useImportCenter } from './useImportCenter'
import { useSchemaImport } from './useSchemaImport'

/**
 * 列表页的导入弹窗：下载模板、上传文件、看结果与失败行
 *
 * 给 importCenter 时交给后端解析与写入（CSV 与 XLSX）；只给 create 时在浏览器里解析 CSV、逐行创建
 */
defineOptions({ name: 'SchemaImportDialog' })

const props = defineProps<{
  /** 导入字段（已按权限过滤、字典选项已注入） */
  fields: ListFieldSchema[]
  /** 页面码（模板/失败行文件名前缀 + 留痕维度） */
  pageCode: string
  /** 后端资源码（留痕用，可空） */
  resourceCode?: string
  /** 创建单条（来自 resource.create）：浏览器里解析 CSV、逐行创建；与 importCenter 二选一 */
  create?: (record: Record<string, unknown>) => Promise<unknown>
  /** 服务端导入（来自 resource.importCenter）：CSV 与 XLSX 都交给后端解析与写入 */
  importCenter?: SchemaImportCenter
  /** 页面自己的导入条件是否满足（options 插槽里的必填项）；缺省即满足 */
  ready?: () => boolean
}>()

const emit = defineEmits<{
  /** 导入执行完毕（无论成败），页面可据此刷新/留痕 */
  finished: [summary: ImportSummary]
}>()

defineSlots<{
  /** 导入选项：放在说明与选择文件之间，导入中与完成后不显示 */
  options?: () => unknown
}>()

const show = defineModel<boolean>('show', { default: false })

const { t } = useI18n()
const importHistoryApi = useAppContext().apis.importHistoryApi

const importer = useSchemaImport({
  fields: () => props.fields,
  fileName: () => props.pageCode,
  create: record => props.create!(record),
})
const { rows, fileErrors, validRows, errorRows, progress, summary } = importer

/** 服务端导入：文件交给后端解析，进度与行错误来自导入任务 */
const center = useImportCenter({
  center: () => props.importCenter!,
  fields: () => props.fields,
  pageCode: () => props.pageCode,
})
const onServer = computed(() => !!props.importCenter)
const task = center.task
const selectedFile = center.file
const phase = computed(() => onServer.value
  ? center.phase.value
  : importer.phase.value)

/** 服务端导入的汇总（结束且成功时有值） */
const serverSummary = computed<ImportSummary | null>(() => task.value?.status === 'Success'
  ? { total: task.value.totalCount, success: task.value.successCount, failed: task.value.failCount }
  : null)
const doneSummary = computed(() => onServer.value
  ? serverSummary.value
  : summary.value)

/** 选择时被组件拒收的文件（类型不对、一次拖了多份）：与文件级错误并排列出 */
const rejectErrors = ref<string[]>([])

/** 最近导入记录（当前用户 × 当前页面，端点未就绪时静默为空） */
type RecentImport = Awaited<ReturnType<typeof importHistoryApi.recent>>[number]
const recentImports = ref<RecentImport[]>([])

/** 取最近 5 条导入记录；取不到就当没有，不打扰导入本身 */
async function loadRecent(): Promise<void> {
  try {
    recentImports.value = await importHistoryApi.recent(props.pageCode, 5)
  }
  catch {
    recentImports.value = []
  }
}

// 每次打开重置到初始态并拉取最近导入
watch(show, (value) => {
  if (value) {
    importer.reset()
    center.reset()
    rejectErrors.value = []
    void loadRecent()
  }
})

/** 导入留痕上报（尽力而为，失败静默不影响导入结果） */
function reportHistory(result: ImportSummary): void {
  const errors = errorRows.value
    .flatMap(row => row.errors)
    .slice(0, 50)
    .map(error => ({ row: error.row, field: error.field ?? null, message: error.message }))
  void importHistoryApi
    .create({
      pageCode: props.pageCode,
      resourceCode: props.resourceCode ?? null,
      fileName: importer.sourceFileName.value || `${props.pageCode}.csv`,
      totalCount: result.total,
      successCount: result.success,
      failCount: result.failed,
      errorSummary: errors.length > 0
        ? JSON.stringify(errors)
        : null,
    })
    .then(() => loadRecent())
    .catch(() => undefined)
}

/**
 * 已选文件受控为空：组件只当选择器用，每次选中的文件交给导入器解析后不留在组件里
 * 否则选过一份之后 maxFiles=1 已满，重选的文件会被当成「数量超限」拒收
 */
const NO_FILES: File[] = []

/** 选择文件：浏览器里导入的即解析校验，服务端导入的只记下文件、开始导入时才上传；不给 upload 回调即组件自己不上传 */
function onFileAccept(details: { files: File[] }): void {
  const file = details.files[0]
  if (file) {
    rejectErrors.value = []
    if (onServer.value)
      center.select(file)
    else
      void importer.loadFile(file)
  }
}

/** 选择时被拒收的文件逐个列出原因：一次给了多份，或类型不对 */
function onFileReject(details: FileUploadFileRejectDetails): void {
  rejectErrors.value = details.files.map(({ file, reasons }) =>
    reasons.includes('too-many-files')
      ? t('component.schema_import.err_reject_count', { name: file.name })
      : t(onServer.value
          ? 'component.schema_import.err_reject_type_center'
          : 'component.schema_import.err_reject_type', { name: file.name }),
  )
}

/** 服务端导入整个失败的原因（重启打断的换成说明） */
const taskFailure = computed(() => {
  if (task.value?.status !== 'Failed')
    return ''
  return task.value.errorMessage === 'interrupted'
    ? t('component.schema_import.interrupted')
    : (task.value.errorMessage ?? '')
})

/** 选择被拒的理由在前，已载入文件的问题在后 */
const fileProblems = computed(() => [
  ...rejectErrors.value,
  ...(onServer.value
    ? [center.error.value, taskFailure.value].filter(problem => problem !== '')
    : fileErrors.value),
])

interface ErrorItem {
  key: string
  row: number
  field: string
  message: string
}

/** 校验/创建错误平铺为表格行；服务端导入的取任务里的前若干条（全部在结果文件里） */
const errorItems = computed<ErrorItem[]>(() => onServer.value
  ? (task.value?.rowErrors ?? []).map((error, index) => ({
      key: `${error.row}-${index}`,
      row: error.row,
      field: error.field ?? '-',
      message: error.message,
    }))
  : errorRows.value.flatMap(row =>
      row.errors.map((error, index) => ({
        key: `${row.row}-${index}`,
        row: row.row,
        field: error.field ?? '-',
        message: error.message,
      })),
    ))

/** 每列都给确定宽度：表头与各行各自排版，缺了宽度的列按各行内容分宽，列边界就对不齐 */
const errorColumns = computed<XDataTableColumn<ErrorItem>[]>(() => [
  {
    key: 'row',
    title: t('component.schema_import.col_row'),
    width: 70,
  },
  {
    key: 'field',
    title: t('component.schema_import.col_field'),
    width: 120,
  },
  {
    key: 'message',
    title: t('component.schema_import.col_problem'),
    minWidth: 240,
  },
])

const importPercent = computed(() => {
  if (onServer.value)
    return task.value?.progress ?? 0
  return validRows.value.length === 0
    ? 0
    : Math.round((progress.value / validRows.value.length) * 100)
})

const canRun = computed(() => phase.value === 'ready'
  && (onServer.value
    ? !!selectedFile.value
    : fileErrors.value.length === 0 && validRows.value.length > 0)
  && (props.ready?.() ?? true))

/** 有可下载的失败行：浏览器里导入的就地生成，服务端导入的是任务的结果文件 */
const hasErrorFile = computed(() => onServer.value
  ? !!task.value?.resultFileId
  : errorRows.value.length > 0)

/** 下载失败行：服务端导入取任务的结果文件，浏览器里导入的就地生成 */
function downloadErrors(): void {
  if (onServer.value)
    void center.downloadResult()
  else
    importer.downloadErrors()
}

/** 开始导入：服务端导入等任务跑完，浏览器里导入的逐行创建后再上报留痕 */
async function handleRun(): Promise<void> {
  if (!canRun.value) {
    return
  }
  if (onServer.value) {
    // 导入历史由后端记
    await center.run()
    // 整个任务失败时没有汇总，原因已列在弹窗里，不算导入完毕
    if (serverSummary.value) {
      void loadRecent()
      emit('finished', serverSummary.value)
    }
    return
  }
  // 浏览器里导入：后端没有这次的任务，历史由这里补报
  const result = await importer.run()
  reportHistory(result)
  emit('finished', result)
}

/** 关闭弹窗 */
function handleClose(): void {
  show.value = false
}
</script>

<template>
  <XhDialogRoot
    :open="show"
    :close-on-escape="phase !== 'importing'"
    :close-on-interact-outside="phase !== 'importing'"
    @update:open="(value: boolean) => (show = value)"
  >
    <XhDialogContent class="xh-import-modal" :style="dialogWidthStyle(720)">
      <XhDialogHeader>
        <XhDialogTitle>{{ t('component.schema_import.title') }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger v-if="phase !== 'importing'" />

      <XhDialogBody>
        <div class="xh-import-body">
          <!-- 模板说明 + 下载 -->
          <XhAlertRoot tone="info">
            <XhAlertIndicator>
              <Icon icon="lucide:info" width="16" height="16" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription>
                <div class="xh-import-tip">
                  <span>{{ onServer ? t('component.schema_import.tip_center') : t('component.schema_import.tip') }}</span>
                  <XhButton size="sm" variant="ghost" @click="importer.downloadTemplate">
                    <Icon icon="lucide:file-down" />
                    {{ t('component.schema_import.download_template') }}
                  </XhButton>
                </div>
              </XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>

          <!-- 页面自己的导入选项 -->
          <slot v-if="phase === 'idle' || phase === 'ready'" name="options" />

          <!-- 选择文件（idle / ready 可重选） -->
          <XhFileUploadRoot
            v-if="phase === 'idle' || phase === 'ready'"
            :accept="onServer ? '.csv,.xlsx,text/csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' : '.csv,text/csv'"
            :max-files="1"
            :files="NO_FILES"
            @file-accept="onFileAccept"
            @file-reject="onFileReject"
          >
            <XhFileUploadDropzone>
              <div class="xh-import-dragger">
                <Icon icon="lucide:upload" class="xh-import-dragger__icon" />
                <span>{{ onServer ? t('component.schema_import.dragger_center') : t('component.schema_import.dragger') }}</span>
              </div>
            </XhFileUploadDropzone>
            <XhFileUploadHiddenInput />
          </XhFileUploadRoot>

          <!-- 文件级错误：一条警示装下全部，多条时列成清单（每条一个 role=alert 会让读屏连播好几遍） -->
          <XhAlertRoot v-if="fileProblems.length > 0" tone="danger">
            <XhAlertIndicator>
              <Icon icon="lucide:circle-alert" width="16" height="16" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription>
                <template v-if="fileProblems.length === 1">
                  {{ fileProblems[0] }}
                </template>
                <ul v-else class="xh-import-problems">
                  <li v-for="problem in fileProblems" :key="problem">
                    {{ problem }}
                  </li>
                </ul>
              </XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>

          <!-- 服务端导入：选中的文件，结束后换成汇总 -->
          <div v-if="onServer && selectedFile" class="xh-import-summary">
            <XhTagRoot variant="subtle" size="sm" tone="neutral">
              <XhTagLabel>
                {{ serverSummary ? t('component.schema_import.total_rows', { count: serverSummary.total }) : t('component.schema_import.selected_file', { name: selectedFile.name }) }}
              </XhTagLabel>
            </XhTagRoot>
            <XhTagRoot v-if="serverSummary" variant="subtle" size="sm" tone="success">
              <XhTagLabel>
                {{ t('component.schema_import.success_rows', { count: serverSummary.success }) }}
              </XhTagLabel>
            </XhTagRoot>
            <XhTagRoot v-if="serverSummary && serverSummary.failed > 0" variant="subtle" size="sm" tone="danger">
              <XhTagLabel>
                {{ t('component.schema_import.failed_rows', { count: serverSummary.failed }) }}
              </XhTagLabel>
            </XhTagRoot>
          </div>

          <!-- 解析结果汇总 -->
          <div v-if="!onServer && phase !== 'idle' && rows.length > 0" class="xh-import-summary">
            <XhTagRoot variant="subtle" size="sm" tone="neutral">
              <XhTagLabel>
                {{ t('component.schema_import.total_rows', { count: rows.length }) }}
              </XhTagLabel>
            </XhTagRoot>
            <XhTagRoot variant="subtle" size="sm" tone="success">
              <XhTagLabel>
                {{ t('component.schema_import.valid_rows', { count: validRows.length }) }}
              </XhTagLabel>
            </XhTagRoot>
            <XhTagRoot v-if="errorItems.length > 0" variant="subtle" size="sm" tone="danger">
              <XhTagLabel>
                {{ phase === 'done' ? t('component.schema_import.failed_rows', { count: errorRows.length }) : t('component.schema_import.validation_failed_rows', { count: errorRows.length }) }}
              </XhTagLabel>
            </XhTagRoot>
          </div>

          <!-- 错误明细：限高，超出在表格内滚动 -->
          <XDataTable
            v-if="errorItems.length > 0"
            :columns="errorColumns"
            :data="errorItems"
            row-key="key"
            sticky-header
            max-height="var(--xh-viewport-h-md)"
          />

          <!-- 导入进度 -->
          <XhProgress v-if="phase === 'importing'" :value="importPercent" :aria-label="t('component.schema_import.title')" />

          <!-- 完成汇总 -->
          <XhAlertRoot
            v-if="phase === 'done' && doneSummary"
            :tone="doneSummary.failed === 0 ? 'success' : 'warning'"
          >
            <XhAlertIndicator>
              <Icon :icon="doneSummary.failed === 0 ? 'lucide:circle-check' : 'lucide:triangle-alert'" width="16" height="16" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription>
                {{ t('component.schema_import.import_done', { success: doneSummary.success, failed: doneSummary.failed }) }}
                <template v-if="doneSummary.failed > 0">
                  {{ t('component.schema_import.redownload_hint') }}
                </template>
              </XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>

          <!-- 最近导入（当前用户 × 当前页面） -->
          <div v-if="phase === 'idle' && recentImports.length > 0" class="xh-import-recent">
            <div class="xh-import-recent__title">
              {{ t('component.schema_import.recent_title') }}
            </div>
            <div v-for="item in recentImports" :key="item.basicId" class="xh-import-recent__row">
              <span class="xh-import-recent__time">{{ formatDate(item.createdTime) }}</span>
              <span class="xh-import-recent__file" :title="item.fileName">{{ item.fileName }}</span>
              <XhTagRoot variant="subtle" size="sm" tone="success">
                <XhTagLabel>
                  {{ t('component.schema_import.recent_success', { count: item.successCount }) }}
                </XhTagLabel>
              </XhTagRoot>
              <XhTagRoot v-if="item.failCount > 0" variant="subtle" size="sm" tone="danger">
                <XhTagLabel>
                  {{ t('component.schema_import.recent_failed', { count: item.failCount }) }}
                </XhTagLabel>
              </XhTagRoot>
            </div>
          </div>
        </div>
      </XhDialogBody>

      <XhDialogFooter>
        <XhButton
          v-if="hasErrorFile"
          size="sm"
          variant="outline"
          @click="downloadErrors"
        >
          <Icon icon="lucide:file-x" />
          {{ t('component.schema_import.download_errors') }}
        </XhButton>
        <XhButton size="sm" variant="outline" :disabled="phase === 'importing'" @click="handleClose">
          {{ phase === 'done' ? t('component.schema_import.done_btn') : t('common.actions.cancel') }}
        </XhButton>
        <XhButton
          v-if="phase !== 'done'"
          size="sm"
          variant="solid"
          :disabled="!canRun"
          :loading="phase === 'importing'"
          @click="handleRun"
        >
          <XhButtonIndicator />
          <XhButtonLabel>{{ t('component.schema_import.start_import') }}</XhButtonLabel>
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style scoped>
/* 内容纵向堆叠 */
.xh-import-body {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.xh-import-summary {
  display: flex;
  gap: var(--xh-space-2);
  align-items: center;
  flex-wrap: wrap;
}

.xh-import-problems {
  margin: 0;
  padding-inline-start: var(--xh-space-4);
  list-style: disc;
}

.xh-import-dragger__icon {
  font-size: var(--xh-font-size-4xl);
}

/* 说明与下载模板钮一行排开，挤不下时折行 */
.xh-import-tip {
  display: flex;
  gap: var(--xh-space-2);
  align-items: center;
  justify-content: space-between;
  flex-wrap: wrap;
}

.xh-import-dragger {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
  align-items: center;
  padding: var(--xh-space-3) 0;
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-muted);
}

.xh-import-recent__title {
  margin-bottom: 4px;
  font-size: var(--xh-font-size-sm);
  font-weight: var(--xh-font-weight-semibold);
  color: var(--xh-fg-default);
}

.xh-import-recent__row {
  display: flex;
  gap: var(--xh-space-2);
  align-items: center;
  padding: var(--xh-space-0_5) 0;
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
}

.xh-import-recent__file {
  max-width: 280px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
</style>
