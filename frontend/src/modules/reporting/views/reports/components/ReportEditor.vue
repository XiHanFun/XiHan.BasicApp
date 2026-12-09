<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<!--
  报表全屏编辑器
  职责：设计已有报表的草稿、阻止未保存离开；编辑器的操作（数据集、发布、版本记录）挂进设计器的菜单栏，保存走设计器的 save 命令，
  回列表用设计器自带的关闭钮；报表名称与编码放在菜单栏正中，发布状态与保存状态放在状态栏右端。名称、编码、分类等在列表页的编辑弹窗里改
-->
<script setup lang="ts">
import type { ReportDetail } from './models'
import { XhDialogContent, XhDialogRoot, XhDialogTitle } from '@xihan-ui/vue'
import { computed, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { DesignerMenubarTitle, DesignerStatusText } from '~/designers'
import { useAccessStore } from '~/stores'
import { createReportHostExtension } from './report-host-extension'
import DatasetsModal from './ReportDatasetsModal.vue'
import DesignerCanvas from './ReportDesignerCanvas.vue'
import PublishModal from './ReportPublishModal.vue'
import VersionsDrawer from './ReportVersionsDrawer.vue'
import { useReportEditor } from './use-report-editor'

defineOptions({ name: 'ReportEditor' })

const props = defineProps<{
  detail: ReportDetail | null
  globalMode: boolean
  /** 只读查看：租户看开放的全局报表 */
  readonly: boolean
  show: boolean
}>()

const emit = defineEmits<{
  'saved': [detail: ReportDetail]
  'update:show': [value: boolean]
}>()

const { t, locale } = useI18n()
const accessStore = useAccessStore()
const {
  applyDatasets,
  busy,
  canvasRef,
  confirmDiscard,
  currentDetail,
  datasetCodes,
  datasetsVisible,
  designerKey,
  designerReady,
  dirty,
  draftKey,
  draftReport,
  onDesignerChanged,
  onDesignerDirtyChange,
  onDesignerReady,
  publish,
  publishLoading,
  publishVisible,
  requestVisible,
  restore,
  save,
  saveLoading,
  setCanvasRef,
  title,
  versionsVisible,
} = useReportEditor(props, emit)

/** 有可发布的内容：没发布过、草稿比最新版本有改动，或设计器里有没保存的修改（发布前先存）；草稿与最新版本相同时发布只会被拒 */
const hasUnpublished = computed(() => {
  const detail = currentDetail.value
  return dirty.value || !detail || detail.publishedVersion === 0 || detail.draftDirty
})
const canPublish = computed(() => accessStore.hasCode('reporting.reports.publish') && hasUnpublished.value)
const canRestore = computed(() => !props.readonly && accessStore.hasCode('reporting.reports.update'))
/** 发布状态：没发布过、有未发布的改动、已是最新版本 */
const publishState = computed(() => {
  const detail = currentDetail.value
  if (!detail || detail.publishedVersion === 0)
    return t('reporting.reports.never_published')
  return detail.draftDirty
    ? t('reporting.reports.draft_changed', { version: detail.publishedVersion })
    : t('reporting.reports.published_as', { version: detail.publishedVersion })
})

/** 编辑器的操作写成设计器的命令，挂进菜单栏与工具栏；建一次，命令执行时现读编辑会话的状态 */
const hostExtension = createReportHostExtension({
  t: key => t(key),
  ready: () => designerReady.value,
  editable: () => !props.readonly,
  canPublish: () => canPublish.value,
  busy: () => busy.value,
  openDatasets: () => datasetsVisible.value = true,
  publish: () => publishVisible.value = true,
  openVersions: () => versionsVisible.value = true,
})

/** 设计器自带的关闭钮，与 Esc 关弹窗同一条路；保存、发布进行中不理，有未保存的修改先确认 */
function handleClose(): void {
  if (busy.value)
    return
  void requestVisible(false)
}

// 编辑会话的状态变了设计器不知道：让它重算宿主命令的可用与随语言变的文字
watch([
  designerReady,
  busy,
  canPublish,
  currentDetail,
  locale,
], () => canvasRef.value?.refreshCommands())

defineExpose({ confirmDiscard })
</script>

<template>
  <!-- 关闭走 requestVisible：有未保存改动时先确认，避免误关丢设计稿 -->
  <XhDialogRoot
    :open="show"
    :close-on-interact-outside="false"
    :close-on-escape="!busy"
    @update:open="requestVisible"
  >
    <XhDialogContent class="report-editor-modal">
      <!-- 标题只给读屏作弹窗的名字；看得见的标题在设计器菜单栏正中、保存状态在状态栏右端 -->
      <XhDialogTitle class="sr-only">
        {{ title }}
      </XhDialogTitle>

      <div class="editor-layout">
        <DesignerCanvas
          :key="designerKey"
          :ref="setCanvasRef"
          class="min-h-0 flex-1"
          :draft-key="draftKey"
          :host-extension="hostExtension"
          :readonly="readonly"
          :report="draftReport"
          @changed="onDesignerChanged"
          @dirty-change="onDesignerDirtyChange"
          @ready="onDesignerReady"
          @save="save"
          @close="handleClose"
        >
          <DesignerMenubarTitle
            :name="currentDetail?.reportName || title"
            :code="currentDetail?.reportCode"
          />
          <DesignerStatusText :text="publishState" :title="t('reporting.reports.publish_state')" />
          <DesignerStatusText
            v-if="!readonly"
            :text="saveLoading ? t('reporting.reports.saving') : dirty ? t('reporting.reports.unsaved') : t('reporting.reports.saved')"
            :tone="dirty ? 'warning' : undefined"
          />
        </DesignerCanvas>
      </div>

      <DatasetsModal
        v-model:show="datasetsVisible"
        :codes="datasetCodes"
        @apply="applyDatasets"
      />
      <PublishModal
        v-model:show="publishVisible"
        :next-version="(currentDetail?.publishedVersion ?? 0) + 1"
        :submitting="publishLoading || saveLoading"
        @publish="publish"
      />
      <VersionsDrawer
        v-model:open="versionsVisible"
        :report-id="currentDetail?.id ?? null"
        :can-restore="canRestore"
        :busy="busy"
        @restore="restore"
      />
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style>
.report-editor-modal {
  /* 皮肤的宽度上限读这个公开槽，缺省 32rem 会把满屏弹窗夹成 512px */
  --xh-dialog-max-w: 100vw;

  display: flex;
  width: 100vw;
  height: 100vh;
  max-height: 100vh;
  flex-direction: column;
  margin: 0;
  overflow: hidden;
  border-radius: 0;
}

/* 满屏编辑器贴满视口：定位层缺省留一圈 --xh-space-4 的视口间距，它不收作者属性，只能从面板反查 */
[data-scope='dialog'][data-part='positioner']:has(> .report-editor-modal) {
  --xh-dialog-positioner-p: var(--xh-space-0);
}

.report-editor-modal > .editor-layout {
  height: 0;
  min-height: 0;
  flex: 1 1 0;
  padding: 0;
  overflow: hidden;
}

.report-editor-modal .editor-layout {
  display: flex;
  height: 100%;
  min-height: 0;
  flex-direction: column;
  overflow: hidden;
}
</style>
