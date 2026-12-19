<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ReportDocument, ReportOperation } from '~/reporting'
import type { ReportDesignerEventMap, ReportDesignerExtension, XhReportDesigner } from '~/reporting/designer'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot } from '@xihan-ui/vue'
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useDesignerSettings } from '~/designers/settings'
import { Icon } from '~/iconify'
import { createReportDataSource, reportExpressionEngine } from '~/reporting'
import { ensureReportDesigner } from '~/reporting/designer'
import { REPORT_PAGE_CODE } from './models'

/**
 * 报表设计器工作区：承载 XiHan 报表设计器（<xh-report-designer>），交给它取数回调与表达式引擎
 *
 * 画布与预览按调用方的权限取真实数据；宿主的扩展把数据集、发布与版本记录挂进菜单栏
 * 数据集只能取自后端目录，设计器里只改字段的标题与计算字段、增删报表参数
 * 宿主的标题（菜单栏正中）与保存状态（状态栏右端）经默认插槽放进设计器；画布、物料、属性、问题列表、JSON 编辑与菜单栏都由设计器提供
 */
defineOptions({ name: 'ReportDesignerCanvas' })

const props = defineProps<{
  report: ReportDocument
  /** 只读：看开放给租户的全局报表时 */
  readonly?: boolean
  /**
   * 本机草稿的键：报表 id
   * 草稿只在设置里开了自动保存时才写；宿主存好后调 markSaved()，设计器随之删掉草稿
   */
  draftKey?: string
  /** 宿主的扩展：编辑器的操作写成命令挂进菜单栏与工具栏；引用要稳定，换引用设计器当作卸下再装上 */
  hostExtension?: ReportDesignerExtension
}>()

const emit = defineEmits<{
  /** 按了设计器菜单栏右端自带的关闭钮 */
  close: []
  changed: [report: ReportDocument]
  dirtyChange: [dirty: boolean]
  ready: []
  save: []
}>()

const { t } = useI18n()

ensureReportDesigner()

const designerRef = ref<XhReportDesigner | null>(null)
const loadError = ref('')
/** 画布与预览的取数：同一数据集、同一组参数只取一次，刷新时丢掉 */
const dataSource = createReportDataSource()

/** 设计器设置（含面板布局、工具栏与新手引导走过与否）随用户存进用户设置，与报表设计页的列设置同一条记录 */
const designerSettings = useDesignerSettings(REPORT_PAGE_CODE)
const { ready: settingsReady } = designerSettings

/** 设计器等用户设置取回后才挂上，第一次铺好时就有用户的设置；挂上时赋设置、扩展与取数，再装载报表 */
watch(designerRef, (designer) => {
  if (!designer)
    return
  designerSettings.attach(designer)
  designer.extensions = props.hostExtension
    ? [props.hostExtension]
    : undefined
  designer.expressionEngine = reportExpressionEngine()
  designer.dataProvider = dataSource.provider
  initialize()
}, { flush: 'post' })

/** 装载报表定义，装上了才报就绪；装不上把原因显示在画布上方 */
function initialize(): void {
  loadError.value = ''
  const designer = designerRef.value
  if (!designer)
    return
  try {
    designer.schema = props.report
    emit('ready')
  }
  catch (error) {
    loadError.value = (error as Error).message || t('reporting.reports.designer_init_failed')
  }
}

/** 编辑与撤销重做都上报最新报表；装载新报表不算修改 */
function onSchemaChange(event: Event): void {
  const { schema, kind } = (event as ReportDesignerEventMap['schema-change']).detail
  if (kind !== 'load')
    emit('changed', schema)
}

/** 有没有未保存的修改以设计器的判定为准：改了又撤销回原样时它报干净 */
function onDirtyChange(event: Event): void {
  emit('dirtyChange', (event as ReportDesignerEventMap['dirty-change']).detail.dirty)
}

/**
 * 读取当前设计
 * @throws 设计器尚未就绪
 */
function getJson(): ReportDocument {
  if (!designerRef.value)
    throw new Error(t('reporting.reports.designer_not_ready'))
  return designerRef.value.schema as ReportDocument
}

/** 按当前扩展与表达式引擎立即校验一次，保存前据此拦下错误级问题 */
function validate() {
  return designerRef.value?.validate() ?? []
}

/** 保存成功后把当前状态记为已保存 */
function markSaved(): void {
  designerRef.value?.markSaved()
}

/**
 * 执行一组编辑操作并记为一步撤销（加减数据集）
 * @throws 设计器尚未就绪
 */
function execute(operations: readonly ReportOperation[]): void {
  if (!designerRef.value)
    throw new Error(t('reporting.reports.designer_not_ready'))
  // 勾选没变就没有操作，不留一步空的撤销
  if (operations.length > 0)
    designerRef.value.execute(operations)
}

/** 丢掉已取的数据，画布重新取数 */
async function refresh(): Promise<void> {
  dataSource.clear()
  await designerRef.value?.refresh()
}

/** 宿主状态变了（如保存中）时让设计器重算宿主命令的可用 */
function refreshCommands(): void {
  designerRef.value?.requestUpdate()
}

defineExpose({
  execute,
  getJson,
  markSaved,
  refresh,
  refreshCommands,
  validate,
})
</script>

<template>
  <div class="designer-shell">
    <XhAlertRoot v-if="loadError" tone="danger" class="designer-error">
      <XhAlertIndicator>
        <Icon icon="lucide:alert-circle" width="16" />
      </XhAlertIndicator>
      <XhAlertContent>
        <XhAlertDescription>
          {{ loadError }}
        </XhAlertDescription>
      </XhAlertContent>
    </XhAlertRoot>

    <xh-report-designer
      v-if="settingsReady"
      ref="designerRef"
      :closable="true"
      class="designer-host"
      data-testid="report-designer-canvas-stage"
      dataset-editing="fields"
      :readonly="Boolean(readonly)"
      :draft-key="draftKey"
      @schema-change="onSchemaChange"
      @dirty-change="onDirtyChange"
      @settings-change="designerSettings.onSettingsChange"
      @save="emit('save')"
      @close="emit('close')"
    >
      <!-- 宿主放进外框的几样（各自写 slot="menubar-center" / "status-end"），作为设计器的直接子元素由它转交；元素常驻，只换文字 -->
      <slot />
    </xh-report-designer>
  </div>
</template>

<style scoped>
.designer-shell {
  display: flex;
  min-block-size: 0;
  flex-direction: column;
  gap: var(--xh-space-2);
}

/* 设计器铺满自身：宿主给它定高，这里是编辑器列里的 flex-1；display 用设计器样式自带的纵向 flex */
.designer-host {
  flex: 1 1 0;
  min-block-size: 0;
}
</style>
