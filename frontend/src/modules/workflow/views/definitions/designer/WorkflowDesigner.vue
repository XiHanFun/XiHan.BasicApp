<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { WorkflowBusinessType } from '../definition-metadata'
import type { FormSettings } from './form-settings'
import type { ServerDiagnostic } from './server-diagnostics'
import type { FlowDesignerEventMap, FlowDocument, WorkflowJsonDefinition, XhFlowDesigner } from '~/designers/flow'
import { computed, getCurrentInstance, onMounted, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XInput } from '~/components'
import { toast } from '~/composables'
import { workflowDefinitions } from '~/contracts'
import { DesignerMenubarTitle, DesignerStatusText } from '~/designers'
import { createXihanWorkflow, xihanWorkflowTexts } from '~/designers/flow'
import { ensureFlowDesigner } from '~/designers/flow-designer'
import { useDesignerSettings } from '~/designers/settings'
import { downloadBlob } from '~/utils'
import { loadOrganizationDirectory } from '../../../components/workflow-directory'
import { openDefinition, serializeDefinition } from './definition-codec'
import { FLOW_DESIGNER_DEFAULT_SETTINGS } from './designer-settings'
import { writeFormSettings } from './form-settings'
import FormSettingsModal from './FormSettingsModal.vue'
import { createWorkflowExtension } from './workflow-extension'
import { createWorkflowHostExtension } from './workflow-host-extension'
import { paletteCategoryNames, restrictActivityTypes } from './workflow-palette'
import { blockingIssues } from './workflow-rules'

/**
 * 流程定义设计器：XiHan 流程设计器（<xh-flow-designer>）装上工作流引擎预设与 BasicApp 的扩展，在流程定义页满屏打开
 *
 * 画布与各面板由设计器提供；这里只管装载与保存，表单设置与引擎定义 JSON 两个弹窗经宿主扩展挂进菜单栏（见 workflow-host-extension.ts）
 * 应用语义经 workflow-extension.ts 接入，物料只放后端能跑的活动；定义文档是框架的 WorkflowJson，经 definition-codec.ts 互转
 * 保存走设计器内置的 save 命令（「文件」菜单与 Ctrl / ⌘ + S），当场判出错误级问题即拦下；关闭钮在保存中按了不理
 */
defineOptions({ name: 'WorkflowDesigner' })

const props = defineProps<{
  initialJson: string
  saving?: boolean
  /**
   * 本机草稿的键：定义 id，不同流程的草稿不串
   * 草稿只在设置里开了自动保存时才写；宿主存好后调 markSaved，设计器随之删掉草稿
   */
  draftKey?: string
  /** 最近一次发布失败时后端给的问题（见 server-diagnostics.ts），标在对应的节点与连线上 */
  diagnostics?: readonly ServerDiagnostic[]
}>()

const emit = defineEmits<{
  save: [json: string]
  /** 返回列表 */
  close: []
}>()

const { t, locale } = useI18n()

ensureFlowDesigner()

const designerRef = ref<XhFlowDesigner | null>(null)
/** 设计器里此刻的流程定义：随 schema-change 更新，供标题与编辑器提示 */
const schema = shallowRef<FlowDocument>()

/** 设计器里有没有未保存的修改：随 dirty-change 更新 */
const dirty = ref(false)
const jsonVisible = ref(false)
const jsonText = ref('')
const formSettingsVisible = ref(false)
/** 打开表单设置时设计器里的定义文档：弹窗读它，应用时在它上面写回 */
const formSettingsSource = shallowRef<WorkflowJsonDefinition | null>(null)

// ── 审批业务与审批人数据源 ─────────────────────────────────────
/** 已登记的审批业务：流程编码等于业务编码即为该业务的审批流程 */
const businessTypes = ref<WorkflowBusinessType[]>([])
void workflowDefinitions.businessTypes({})
  .then(({ items }) => { businessTypes.value = items })
  .catch(() => { businessTypes.value = [] })

/** 后端能跑的活动类型（workflow-definitions.activity-types）：取回之后才挂设计器，物料第一次铺好就是收窄过的 */
const activityTypes = shallowRef<ReadonlySet<string>>()
/** 物料分组的展示名取后端目录里的分类展示名（已按界面语言翻译）；目录里没有的分组沿用预设的文案 */
const categoryNames = shallowRef<Record<string, string>>({})
const activityTypesReady = ref(false)
void workflowDefinitions.activityTypes({})
  .then(({ items }) => {
    activityTypes.value = new Set(items.map(item => item.type))
    categoryNames.value = paletteCategoryNames(items)
  })
  .catch((error: unknown) => { toast.danger((error as Error)?.message || t('workflow.designer.err_activity_types')) })
  .finally(() => { activityTypesReady.value = true })
// 每次打开设计器刷新一次角色/岗位/部门清单（多个规则编辑器共用）
void loadOrganizationDirectory(true).catch(() => undefined)

// ── 扩展 ───────────────────────────────────────────────────────
const appContext = getCurrentInstance()?.appContext ?? null

/**
 * 预设的文案随语言换：换语言就换一个扩展对象，设计器按卸下再装上处理，流程定义不变
 * 受理人只用受理人规则一种写法，属性面板不显示旧的受理人三项；节点类型按后端的活动类型目录收窄（取不到时只去掉 Script）
 */
const preset = computed(() => restrictActivityTypes(createXihanWorkflow({
  texts: xihanWorkflowTexts(locale.value),
  legacyAssignees: false,
}), activityTypes.value))

/** 审批业务清单到达后重建一次：规则按关联的业务检查结束节点，新的扩展对象让设计器重新校验 */
const workflowExtension = computed(() => {
  void businessTypes.value
  const diagnostics = props.diagnostics ?? []
  return createWorkflowExtension({
    appContext,
    businessTypes: () => businessTypes.value,
    document: () => schema.value,
    t: (key, params) => params
      ? t(key, params)
      : t(key),
    serverDiagnostics: () => diagnostics,
  })
})

/** 表单设置与引擎定义 JSON 挂进菜单栏；建一次、引用不变 */
const hostExtension = createWorkflowHostExtension({
  t: key => t(key),
  openEngineJson,
  openFormSettings,
})

const extensions = computed(() => [preset.value, workflowExtension.value, hostExtension])
/** 设计器设置（含面板布局、工具栏与新手引导走过与否）随用户存进用户设置，与流程定义页的列设置、搜索设置同一条记录 */
const designerSettings = useDesignerSettings('workflow.definitions', FLOW_DESIGNER_DEFAULT_SETTINGS)
const { ready: settingsReady } = designerSettings
const groupTexts = computed(() => xihanWorkflowTexts(locale.value))

/** 给设计器装上扩展，连同物料分组与属性分组的展示名 */
function applyExtensions(designer: XhFlowDesigner) {
  designer.extensions = extensions.value
  // 后端的分类名排在后面，同名分组以它为准
  designer.paletteGroupLabels = {
    ...groupTexts.value?.categories,
    ...categoryNames.value,
  }
  designer.propertyGroupLabels = groupTexts.value?.groups
}

// 语言、审批业务或发布问题变了，扩展随之换新；设计器还没挂上时由下面挂上那一步装
watch([extensions, groupTexts, categoryNames], () => {
  if (designerRef.value)
    applyExtensions(designerRef.value)
})

// ── 装载 ───────────────────────────────────────────────────────
function load(json: string): boolean {
  try {
    const document = openDefinition(json)
    schema.value = document
    if (designerRef.value)
      designerRef.value.schema = document
    return true
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.designer.err_parse'))
    return false
  }
}

onMounted(() => load(props.initialJson))

/** 设计器等用户设置与活动类型目录取回后才挂上，第一次铺好时就有用户的设置；挂上时装扩展、设置与已读入的流程定义 */
watch(designerRef, (designer) => {
  if (!designer)
    return
  applyExtensions(designer)
  designerSettings.attach(designer)
  if (schema.value)
    designer.schema = schema.value
}, { flush: 'post' })

// 宿主给了另一份定义就重新读入
watch(() => props.initialJson, json => load(json))

/** 跟上设计器里此刻的流程定义 */
function onSchemaChange(event: Event) {
  schema.value = (event as FlowDesignerEventMap['schema-change']).detail.schema
}

/** 跟上设计器里有没有未保存的修改 */
function onDirtyChange(event: Event) {
  dirty.value = (event as FlowDesignerEventMap['dirty-change']).detail.dirty
}

/** 设计的都是库里已有的草稿，没改过就是已保存 */
const saved = computed(() => !dirty.value)

/** 标题显示的流程名称与编码 */
const identity = computed(() => {
  const data = schema.value?.data
  return {
    name: typeof data?.name === 'string'
      ? data.name
      : '',
    code: typeof data?.code === 'string'
      ? data.code
      : '',
  }
})

/** 设计器导出图片时按流程编码命名文件 */
function onExport(event: Event) {
  const { format, blob } = (event as FlowDesignerEventMap['export']).detail
  event.preventDefault()
  downloadBlob(blob, `${identity.value.code.trim() || 'workflow'}.${format}`)
}

// ── 引擎定义 JSON ──────────────────────────────────────────────
/**
 * 打开弹窗编辑存库的引擎定义
 * 设计器自带的「编辑 JSON」改的是设计器格式，两者并存
 */
function openEngineJson() {
  if (!designerRef.value)
    return
  jsonText.value = serializeDefinition(designerRef.value.schema)
  jsonVisible.value = true
}

// ── 表单设置 ───────────────────────────────────────────────────
/** 从设计器此刻的流程定义读出表单设置再打开弹窗 */
function openFormSettings() {
  if (!designerRef.value)
    return
  formSettingsSource.value = JSON.parse(serializeDefinition(designerRef.value.schema)) as WorkflowJsonDefinition
  formSettingsVisible.value = true
}

/** 写回定义文档后整份换进设计器：一步操作，能撤销，记为有修改 */
function applyFormSettings(settings: FormSettings) {
  const designer = designerRef.value
  const source = formSettingsSource.value
  if (!designer || !source)
    return
  try {
    // 走设计器的命令，才进撤销栈
    designer.execute([
      {
        type: 'replaceDocument',
        document: openDefinition(JSON.stringify(writeFormSettings(source, settings))),
      },
    ])
    schema.value = designer.schema
    formSettingsVisible.value = false
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.designer.err_parse'))
  }
}

/** 把弹窗里的引擎定义读进画布，写错了提示原因、弹窗留着可改 */
function applyJsonToCanvas() {
  if (load(jsonText.value)) {
    jsonVisible.value = false
    toast.success(t('workflow.designer.msg_json_applied'))
  }
}

// ── 保存 ───────────────────────────────────────────────────────
/**
 * 宿主存好后调用：存进去的就是眼前这份才记为已保存，设计器随之删掉本机草稿，下次打开不再提示恢复
 * 请求途中又改过的照旧算未保存、草稿也留着；返回是否记上了，宿主据此决定关不关
 */
function markSaved(json: string): boolean {
  const designer = designerRef.value
  if (!designer || serializeDefinition(designer.schema) !== json)
    return false
  designer.markSaved()
  return true
}

defineExpose({ markSaved })

/** 按了设计器菜单栏右端自带的关闭钮：保存中不理，其余回列表 */
function handleClose() {
  if (props.saving)
    return
  emit('close')
}

/** 设计器的 save 命令派发 save；正在保存时不再提交。当场判出的错误拦下保存，警告与后端上次发布给的问题不拦；问题明细在设计器的问题列表里 */
function handleSave() {
  const designer = designerRef.value
  if (props.saving || !designer)
    return
  const errors = blockingIssues(designer.validate())
  if (errors.length > 0) {
    toast.warning(t('workflow.designer.save_blocked', { count: errors.length }))
    return
  }
  emit('save', serializeDefinition(designer.schema))
}
</script>

<template>
  <!-- 根不定高，高度由宿主给；菜单栏、工具栏与画布都在设计器里 -->
  <div class="flex min-h-0 flex-col">
    <xh-flow-designer
      v-if="settingsReady && activityTypesReady"
      ref="designerRef"
      :closable="true"
      class="workflow-designer__canvas"
      :draft-key="draftKey"
      @schema-change="onSchemaChange"
      @dirty-change="onDirtyChange"
      @settings-change="designerSettings.onSettingsChange"
      @save="handleSave"
      @close="handleClose"
      @export="onExport"
    >
      <!-- 设计器把它们转进外框：名称与编码在菜单栏正中，保存状态在状态栏右端；元素常驻。与打印编辑器同一个样子 -->
      <DesignerMenubarTitle
        :name="identity.name || t('workflow.designer.untitled')"
        :code="identity.code || undefined"
      />
      <DesignerStatusText
        :text="saved ? t('workflow.designer.saved') : t('workflow.designer.unsaved')"
        :tone="saved ? undefined : 'warning'"
      />
    </xh-flow-designer>

    <FormSettingsModal
      v-model:show="formSettingsVisible"
      :definition="formSettingsSource"
      @apply="applyFormSettings"
    />

    <XEditModal
      v-model:show="jsonVisible"
      :title="t('workflow.designer.engine_json')"
      :width="960"
      :save-text="t('workflow.designer.btn_apply_json')"
      @save="applyJsonToCanvas"
    >
      <XInput
        v-model:value="jsonText"
        type="textarea"
        class="workflow-designer__json font-mono"
        :placeholder="t('workflow.designer.json_placeholder')"
      />
    </XEditModal>
  </div>
</template>

<style scoped>
/* 宿主给设计器定高：视图列里的 flex-1；display 用设计器样式里的 flex，内部外框才能撑满 */
.workflow-designer__canvas {
  flex: 1 1 0;
  min-block-size: 0;
}

/* 引擎定义 JSON 一屏放得下常见的流程，再长就在文本域里滚动 */
.workflow-designer__json :deep(textarea) {
  block-size: var(--xh-viewport-h-lg);
  resize: vertical;
}
</style>
