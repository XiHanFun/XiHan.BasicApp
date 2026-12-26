<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { Tone } from '@xihan-ui/core'
import type { WorkflowBusinessType, WorkflowDefinitionDetail, WorkflowDefinitionRow } from './definition-metadata'
import type { ServerDiagnostic } from './designer/server-diagnostics'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, SchemaResource } from '~/components'
import type { WorkflowDefinitionStatus } from '~/contracts'
import { XhButton, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDialogContent, XhDialogRoot, XhDialogTitle, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormFieldGroup, XhFormRoot, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, onMounted, ref, useId, useTemplateRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { actionConfirmText, deleteConfirmText, renderTag, SchemaPage, statusConfirmText, XEditModal, XInput, XJsonBlock, XJsonInput, XNumberInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { toPageRequest, toSchemaPageResult, workflowDefinitions, workflowInstances } from '~/contracts'
import { ApiError, throwOnFailed } from '~/request'
import { downloadBlob, formatDate, jsonTextProblem } from '~/utils'
import { IMPORT_ACCEPT, importSummary } from './definition-transfer'
import DefinitionCopyModal from './DefinitionCopyModal.vue'
import DefinitionSimulateDrawer from './DefinitionSimulateDrawer.vue'
import { readFormSettings } from './designer/form-settings'
import { serverDiagnostics } from './designer/server-diagnostics'
import WorkflowDesigner from './designer/WorkflowDesigner.vue'
import WorkflowGraphView from './designer/WorkflowGraphView.vue'
import WorkflowDefinitionMetadataModal from './WorkflowDefinitionMetadataModal.vue'

defineOptions({ name: 'WorkflowDefinitionsView' })

const { t } = useI18n()
const router = useRouter()

const schemaPageRef = ref<SchemaPageInstance | null>(null)
/** 让列表重新取数 */
function reload() {
  void schemaPageRef.value?.reload()
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对
const statusOptions = computed<{ label: string, value: WorkflowDefinitionStatus }[]>(() => [
  {
    label: t('workflow.definitions.status_draft'),
    value: 'Draft',
  },
  {
    label: t('workflow.definitions.status_published'),
    value: 'Published',
  },
  {
    label: t('workflow.definitions.status_disabled'),
    value: 'Disabled',
  },
  {
    label: t('workflow.definitions.status_archived'),
    value: 'Archived',
  },
])

/** 状态标签的色调：已发布绿、草稿蓝、已停用黄、已归档中性 */
function statusTag(status: WorkflowDefinitionStatus): Tone {
  switch (status) {
    case 'Published':
      return 'success'
    case 'Draft':
      return 'info'
    case 'Disabled':
      return 'warning'
    default:
      return 'neutral'
  }
}

/** 状态的显示名，选项里没有的状态原样显示 */
function statusLabel(status: WorkflowDefinitionStatus) {
  return statusOptions.value.find(option => option.value === status)?.label ?? status
}

/** 已登记的审批业务：业务编码即流程编码，新建弹窗据此绑定业务（列表行自带关联业务的文案键） */
const businessTypes = ref<WorkflowBusinessType[]>([])

// 进页面取一次审批业务；取不到只提示，列表照常能用，新建时没有业务可选
onMounted(async () => {
  try {
    businessTypes.value = (await workflowDefinitions.businessTypes({})).items
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.definitions.err_business_types'))
  }
})

// ── 字段单一事实源：列 + 搜索 ───────────────────────────────────
// SchemaPage 的行类型在框架边界放宽（Record）：回调里按本页的行类型取用
// 「流程编码」是定义名（name），「流程名称」是显示名（displayName）；六列可排序、可 Shift 追加次级排序，不排序时名字升序、版本降序
const asRow = (row: object) => row as WorkflowDefinitionRow

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('workflow.definitions.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('workflow.definitions.keyword_placeholder'),
    width: 240,
    order: 0,
  },
  {
    key: 'status',
    title: t('workflow.definitions.status'),
    dataType: 'enum',
    searchable: true,
    sortable: true,
    options: statusOptions.value,
    searchPlaceholder: t('workflow.definitions.status_placeholder'),
    width: 110,
    order: 1,
    render: row => renderTag(statusLabel(asRow(row).status), statusTag(asRow(row).status)),
  },
  {
    key: 'name',
    title: t('workflow.definitions.code'),
    dataType: 'string',
    sortable: true,
    minWidth: 160,
    order: 10,
  },
  {
    key: 'displayName',
    title: t('workflow.definitions.name'),
    dataType: 'string',
    sortable: true,
    minWidth: 180,
    order: 11,
  },
  {
    key: 'business',
    title: t('workflow.definitions.business'),
    dataType: 'string',
    minWidth: 120,
    order: 11.5,
    render: (row) => {
      const key = asRow(row).businessNameKey
      return key
        ? renderTag(t(key), 'brand')
        : '-'
    },
  },
  {
    key: 'version',
    title: t('workflow.definitions.version'),
    dataType: 'number',
    sortable: true,
    width: 90,
    order: 12,
    render: row => renderTag(`v${asRow(row).version}`, 'neutral'),
  },
  {
    key: 'category',
    title: t('workflow.definitions.category'),
    dataType: 'string',
    searchable: true,
    minWidth: 120,
    order: 13,
  },
  {
    key: 'description',
    title: t('workflow.definitions.description'),
    dataType: 'string',
    minWidth: 200,
    ellipsis: true,
    order: 14,
  },
  {
    key: 'publishedAt',
    title: t('workflow.definitions.publish_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 15,
    render: (row) => {
      const publishedAt = asRow(row).publishedAt
      return publishedAt
        ? formatDate(publishedAt)
        : '-'
    },
  },
  {
    key: 'createdAt',
    title: t('workflow.definitions.created_time'),
    dataType: 'datetime',
    sortable: true,
    searchable: true,
    searchRange: true,
    advancedSearch: true,
    minWidth: 170,
    order: 16,
  },
])

/** 分页：关键字匹配名字、显示名与说明；状态与分类精确匹配、创建时间按区间（后端白名单） */
const resource: SchemaResource<WorkflowDefinitionRow> = {
  page: async params => toSchemaPageResult(
    await workflowDefinitions.list(toPageRequest(params, {
      filters: { status: 'eq', category: 'eq' },
      ranges: ['createdAt'],
    })),
    params,
  ),
}

/** 确认框里的流程名：名称 + 版本，发布、停用、归档都按版本走 */
function definitionName(row: object) {
  const definition = asRow(row)
  return `${definition.displayName || definition.name} v${definition.version}`
}

const schema = computed<PageSchema>(() => ({
  pageCode: 'workflow.definitions',
  pageName: t('workflow.definitions.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('workflow.definitions.action_create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'workflow.workflow-definitions.create',
    },
    {
      key: 'import',
      title: t('workflow.definitions.action_import'),
      scope: 'page',
      icon: 'lucide:upload',
      permission: 'workflow.workflow-definitions.create',
    },
    {
      key: 'exportSelected',
      title: t('workflow.definitions.action_export'),
      scope: 'batch',
      icon: 'lucide:download',
      permission: 'workflow.workflow-definitions.read',
    },
    {
      key: 'view',
      title: t('workflow.definitions.action_view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'simulate',
      title: t('workflow.definitions.action_simulate'),
      scope: 'row',
      icon: 'lucide:route',
      permission: 'workflow.workflow-definitions.read',
    },
    {
      key: 'edit',
      title: t('workflow.definitions.action_edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'workflow.workflow-definitions.update',
      visible: row => asRow(row).status === 'Draft',
    },
    {
      key: 'design',
      title: t('workflow.definitions.action_design'),
      scope: 'row',
      icon: 'lucide:pen-tool',
      permission: 'workflow.workflow-definitions.update',
      visible: row => asRow(row).status === 'Draft',
    },
    {
      key: 'publish',
      title: t('workflow.definitions.action_publish'),
      scope: 'row',
      icon: 'lucide:send',
      tone: 'success',
      confirm: true,
      confirmText: row => actionConfirmText(t, t('workflow.definitions.action_publish'), definitionName(row)),
      permission: 'workflow.workflow-definitions.update',
      visible: row => asRow(row).status === 'Draft',
    },
    {
      key: 'start',
      title: t('workflow.definitions.action_start'),
      scope: 'row',
      icon: 'lucide:play',
      tone: 'brand',
      permission: 'workflow.workflow-instances.execute',
      visible: row => asRow(row).status === 'Published',
    },
    {
      key: 'newVersion',
      title: t('workflow.definitions.action_new_version'),
      scope: 'row',
      icon: 'lucide:git-branch-plus',
      permission: 'workflow.workflow-definitions.create',
      visible: row => asRow(row).status !== 'Draft',
    },
    {
      key: 'copy',
      title: t('workflow.definitions.action_copy'),
      scope: 'row',
      icon: 'lucide:copy',
      permission: 'workflow.workflow-definitions.create',
    },
    {
      key: 'export',
      title: t('workflow.definitions.action_export'),
      scope: 'row',
      icon: 'lucide:download',
      permission: 'workflow.workflow-definitions.read',
    },
    {
      key: 'disable',
      title: t('workflow.definitions.action_disable'),
      scope: 'row',
      icon: 'lucide:pause',
      tone: 'warning',
      confirm: true,
      confirmText: row => statusConfirmText(t, true, definitionName(row)),
      permission: 'workflow.workflow-definitions.update',
      visible: row => asRow(row).status === 'Published',
    },
    {
      key: 'archive',
      title: t('workflow.definitions.action_archive'),
      scope: 'row',
      icon: 'lucide:archive',
      tone: 'warning',
      confirm: true,
      confirmText: row => actionConfirmText(t, t('workflow.definitions.action_archive'), definitionName(row)),
      permission: 'workflow.workflow-definitions.update',
      visible: row => asRow(row).status === 'Disabled',
    },
    {
      key: 'delete',
      title: t('workflow.definitions.action_delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, definitionName(row)),
      permission: 'workflow.workflow-definitions.delete',
      visible: row => asRow(row).status === 'Draft',
    },
  ],
}))

// ── 详情抽屉 ───────────────────────────────────────────────────
const detailVisible = ref(false)
const detailLoading = ref(false)
const detailData = ref<WorkflowDefinitionDetail | null>(null)
const showDetailJson = ref(false)
// 连点两行时只认最后一次：慢响应回来不覆盖后打开的流程
let detailSeq = 0

/** 先开抽屉再取详情，取回来之前抽屉里显示加载中 */
async function handleDetail(row: WorkflowDefinitionRow) {
  const opened = ++detailSeq
  detailVisible.value = true
  detailLoading.value = true
  // 清掉上一条：这次取失败时抽屉里不留着别的流程
  detailData.value = null
  try {
    const detail = await workflowDefinitions.get({ id: row.id })
    // 期间又打开了别的流程，这次的结果作废
    if (opened === detailSeq)
      detailData.value = detail
  }
  catch (error) {
    // 作废的那次出错也不提示
    if (opened === detailSeq)
      toast.danger((error as Error)?.message || t('workflow.definitions.err_load_detail'))
  }
  finally {
    if (opened === detailSeq)
      detailLoading.value = false
  }
}

// ── 新建/编辑元数据（编码、名称、分类、描述） ──────────────────
const metadataVisible = ref(false)
/** 编辑弹窗里的草稿详情；null 是新建 */
const metadataDetail = ref<WorkflowDefinitionDetail | null>(null)

/** 新建流程：元数据弹窗没拿到详情就是新建 */
function openCreate() {
  metadataDetail.value = null
  metadataVisible.value = true
}

// 编辑、设计与发起都要先取定义再打开，连着点几行时只认最后一次，免得先点的后回来、换成别的流程
let openSeq = 0

/** 取一行的定义，准备打开弹窗或设计器；取不到即提示，取不到或期间又点了别的返回 null，不打开 */
async function fetchToOpen(row: WorkflowDefinitionRow): Promise<WorkflowDefinitionDetail | null> {
  const opened = ++openSeq
  try {
    const detail = await workflowDefinitions.get({ id: row.id })
    return opened === openSeq
      ? detail
      : null
  }
  catch (error) {
    // 作废的那次出错也不提示
    if (opened === openSeq)
      toast.danger((error as Error)?.message || t('workflow.definitions.err_load_detail'))
    return null
  }
}

/** 读出最新的草稿详情再开编辑弹窗：改的是整份定义文档里的几项 */
async function openMetadata(row: WorkflowDefinitionRow) {
  const detail = await fetchToOpen(row)
  if (!detail)
    return
  metadataDetail.value = detail
  metadataVisible.value = true
}

/** 元数据存好后刷新列表；新建的流程还是空白的，接着打开设计器 */
function onMetadataSaved(detail: WorkflowDefinitionDetail, created: boolean) {
  reload()
  if (created)
    openDesigner(detail)
}

// ── 设计（可视化设计器，只改已有草稿的节点、连线与执行设置） ────────
const editVisible = ref(false)
const editLoading = ref(false)
const editTargetId = ref<string | null>(null)
const editJson = ref('')
const designerKey = ref(0)
const workflowDesignerRef = ref<InstanceType<typeof WorkflowDesigner> | null>(null)
/** 发布被拒时后端给的逐条问题，打开设计器时标在节点与连线上；正常打开时为空 */
const editDiagnostics = ref<readonly ServerDiagnostic[]>([])

/** 打开设计器；发布被拒时带上后端给的逐条问题，正常打开时没有 */
function openDesigner(detail: WorkflowDefinitionDetail, diagnostics: readonly ServerDiagnostic[] = []) {
  editTargetId.value = detail.id
  editJson.value = detail.document
  editDiagnostics.value = diagnostics
  // 换 key 让设计器整个重建，按这次的定义与问题重新装载，不留着上次打开的状态
  designerKey.value++
  editVisible.value = true
}

/** 列表行不带定义文档，先取回草稿再打开设计器 */
async function openDesign(row: WorkflowDefinitionRow) {
  const detail = await fetchToOpen(row)
  if (detail)
    openDesigner(detail)
}

/** 设计器按了保存：整份定义写回草稿，存好后关掉设计器；存不进去或请求途中又改过的留在设计器里接着改 */
async function handleDesignerSave(json: string) {
  if (!editTargetId.value)
    return
  editLoading.value = true
  try {
    await workflowDefinitions.update({ id: editTargetId.value, document: json })
    toast.success(t('workflow.definitions.msg_updated'))
    // 记为已保存才关：设计器删掉本机草稿，下次打开这个流程不再提示恢复；又改过的没存进去，关掉就丢了
    if (workflowDesignerRef.value?.markSaved(json))
      editVisible.value = false
    reload()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.definitions.err_save'))
  }
  finally {
    editLoading.value = false
  }
}

// ── 发起实例 ───────────────────────────────────────────────────
/** 弹窗底部的发起钮靠这个 id 关联到表单，点它走表单提交 */
const startFormId = useId()
const startVisible = ref(false)
const startLoading = ref(false)
const startForm = ref({
  name: '',
  version: null as number | null,
  displayName: '',
  correlationId: '',
  variables: '{}',
})
/** 变量要是 JSON 对象，报在字段下方；后端返回的错误用 toast */
const startFieldErrors = useFieldErrors({
  validate: () => ({
    variables: jsonTextProblem(t, startForm.value.variables, 'object'),
  }),
  root: startFormId,
})

/** 绑定了表单的流程只能填表发起：转到发起中心打开那张表；别的照旧手填变量 */
async function openStart(row: WorkflowDefinitionRow) {
  // 取不到定义就不知道要不要填表，停在这里
  const detail = await fetchToOpen(row)
  if (!detail)
    return
  // 绑定了表单：带着流程编码去发起中心，那边直接打开这张表
  if (readFormSettings(JSON.parse(detail.document) as Record<string, unknown>).binding) {
    void router.push({
      path: '/workflow/launch',
      query: { name: row.name },
    })
    return
  }
  // 没绑定表单：弹窗预填这一版的编码与版本，其余留给人填
  startForm.value = {
    name: row.name,
    version: row.version,
    displayName: '',
    correlationId: '',
    variables: '{}',
  }
  startFieldErrors.clear()
  startVisible.value = true
}

/** 按手填的编码、版本与变量发起实例，失败时弹窗留着 */
async function handleStart() {
  if (!startFieldErrors.check())
    return
  startLoading.value = true
  try {
    // 留空的项传 null：版本空着时由后端取已发布的定义
    const instance = await workflowInstances.start({
      name: startForm.value.name,
      version: startForm.value.version ?? null,
      displayName: startForm.value.displayName.trim() || null,
      correlationId: startForm.value.correlationId.trim() || null,
      variables: startForm.value.variables.trim() || null,
    })
    // 实例已经建好，是往下走时出了故障：说出原因，弹窗照样收起，留着再点会多出一个实例
    if (instance.faultMessage) {
      toast.warning(t('workflow.definitions.warn_start_faulted', { message: instance.faultMessage }))
    }
    else {
      toast.success(t('workflow.definitions.msg_started'))
    }
    startVisible.value = false
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.definitions.err_start'))
  }
  finally {
    startLoading.value = false
  }
}

// ── 生命周期操作 ───────────────────────────────────────────────
/**
 * 发布被定义校验拒绝时打开草稿的设计器，把问题标在节点与连线上
 * errors 的键是节点与连线的路径；返回是否已这样处理
 */
async function openPublishProblems(row: WorkflowDefinitionRow, error: unknown): Promise<boolean> {
  // 没有逐条问题的失败（没权限、状态不对等）不归这里，交回调用方提示
  if (!(error instanceof ApiError) || !error.errors || Object.keys(error.errors).length === 0)
    return false
  // 问题按定义文档里的下标给，取回文档才能对到节点与连线上
  const detail = await workflowDefinitions.get({ id: row.id })
  toast.danger(error.message)
  openDesigner(detail, serverDiagnostics(detail.document, error.errors))
  return true
}

/**
 * 行上的生命周期操作，成功后刷新列表
 * 状态流转：草稿 → 已发布 → 已停用 → 已归档；发布过的不能直接改，开新版本以最新版本为底复制出新草稿；只有草稿能删
 */
async function runLifecycle(action: 'publish' | 'newVersion' | 'disable' | 'archive' | 'delete', row: WorkflowDefinitionRow) {
  try {
    switch (action) {
      case 'publish':
        await workflowDefinitions.publish({ id: row.id })
        toast.success(t('workflow.definitions.msg_published'))
        break
      case 'newVersion':
        await workflowDefinitions.newVersion({ name: row.name })
        toast.success(t('workflow.definitions.msg_new_version'))
        break
      // 停用、归档与删除是批量接口，逐项的失败在返回结果里，要取出来当错误抛
      case 'disable':
        throwOnFailed(await workflowDefinitions.disable({
          ids: [row.id],
        }))
        toast.success(t('workflow.definitions.msg_disabled'))
        break
      case 'archive':
        throwOnFailed(await workflowDefinitions.archive({
          ids: [row.id],
        }))
        toast.success(t('workflow.definitions.msg_archived'))
        break
      case 'delete':
        throwOnFailed(await workflowDefinitions.delete({
          ids: [row.id],
        }))
        toast.success(t('workflow.definitions.msg_deleted'))
        break
    }
    reload()
  }
  catch (error) {
    // 发布没过定义校验：打开设计器标出问题，不再走下面的通用提示；连草稿也取不到就退回通用提示
    if (action === 'publish' && await openPublishProblems(row, error).catch(() => false))
      return
    toast.danger((error as Error)?.message || t('workflow.definitions.err_operation'))
  }
}

// ── 推演 ───────────────────────────────────────────────────────
const simulateVisible = ref(false)
const simulateSource = ref<WorkflowDefinitionRow | null>(null)

/** 打开这一版的推演抽屉 */
function openSimulate(row: WorkflowDefinitionRow) {
  simulateSource.value = row
  simulateVisible.value = true
}

// ── 复制、导出与导入 ───────────────────────────────────────────
const copyVisible = ref(false)
const copySource = ref<WorkflowDefinitionRow | null>(null)

/** 打开复制弹窗，以这一版为底另建一个流程 */
function openCopy(row: WorkflowDefinitionRow) {
  copySource.value = row
  copyVisible.value = true
}

/** 导出成后端给的文件名与内容，原样能导入别的环境 */
async function exportDefinitions(ids: string[]) {
  if (ids.length === 0)
    return
  try {
    const file = await workflowDefinitions.export({ ids })
    downloadBlob(new Blob([file.content], { type: 'application/json' }), file.fileName)
    toast.success(t('workflow.definitions.msg_exported', { count: file.count }))
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.definitions.err_operation'))
  }
}

const importInput = useTemplateRef<HTMLInputElement>('importInput')
const importing = ref(false)

/** 选了文件就读出文本交给后端，文件格式只由后端认 */
async function onImportFile(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  // 取出文件就清空输入框，下次选同一个文件也会触发 change
  input.value = ''
  // 没有选中文件，或上一份还在导入
  if (!file || importing.value)
    return
  importing.value = true
  try {
    // 一份文件里可以有多个定义，全成、部分成与全败各有提示，不管哪种都刷新列表
    const summary = importSummary(t, await workflowDefinitions.import({ content: await file.text() }))
    toast[summary.tone](summary.text)
    reload()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.definitions.err_import'))
  }
  finally {
    importing.value = false
  }
}

/** 列表的页面操作、批量操作与行操作都从这里分派；行操作没带行就不处理 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      openCreate()
      break
    case 'import':
      // 代点藏着的文件框，选好文件后走 onImportFile
      importInput.value?.click()
      break
    case 'exportSelected':
      void exportDefinitions((payload.rows ?? []).map(selected => asRow(selected).id))
      break
    case 'copy':
      if (row)
        openCopy(row)
      break
    case 'simulate':
      if (row)
        openSimulate(row)
      break
    case 'export':
      if (row)
        void exportDefinitions([row.id])
      break
    case 'view':
      if (row)
        void handleDetail(row)
      break
    case 'edit':
      if (row)
        void openMetadata(row)
      break
    case 'design':
      if (row)
        void openDesign(row)
      break
    case 'start':
      if (row)
        void openStart(row)
      break
    case 'publish':
    case 'newVersion':
    case 'disable':
    case 'archive':
    case 'delete':
      if (row)
        void runLifecycle(payload.key, row)
      break
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <input
      ref="importInput"
      class="hidden"
      type="file"
      :accept="IMPORT_ACCEPT"
      :aria-label="t('workflow.definitions.action_import')"
      data-testid="definition-import-input"
      @change="onImportFile"
    >
    <DefinitionCopyModal v-model:show="copyVisible" :source="copySource" @copied="reload" />
    <DefinitionSimulateDrawer v-model:open="simulateVisible" :source="simulateSource" />
    <!-- 详情抽屉 -->
    <XhDrawerRoot v-model:open="detailVisible" placement="right">
      <XhDrawerContent class="w-3xl">
        <XhDrawerTitle>{{ t('workflow.definitions.detail_title') }}</XhDrawerTitle>
        <XhDrawerCloseTrigger />
        <div v-if="detailLoading" class="py-8 text-center text-gray-400">
          {{ t('workflow.definitions.loading') }}
        </div>
        <template v-else-if="detailData">
          <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.definitions.code') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.name }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.definitions.name') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.displayName || '-' }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.definitions.version') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                v{{ detailData.version }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.definitions.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <XhTagRoot variant="subtle" :tone="statusTag(detailData.status)" size="sm">
                  <XhTagLabel>
                    {{ statusLabel(detailData.status) }}
                  </XhTagLabel>
                </XhTagRoot>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.definitions.category') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.category || '-' }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.definitions.publish_time') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.publishedAt ? formatDate(detailData.publishedAt) : '-' }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem style="grid-column: span 2">
              <XhDescriptionsLabel>{{ t('workflow.definitions.description') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.description || '-' }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <div class="mb-2 mt-4 flex items-center justify-between">
            <span class="text-sm font-medium">{{ t('workflow.definitions.graph_label') }}</span>
            <XhButton variant="subtle" size="sm" @click="showDetailJson = !showDetailJson">
              {{ showDetailJson ? t('workflow.definitions.hide_json') : t('workflow.definitions.show_json') }}
            </XhButton>
          </div>
          <div class="h-126 overflow-hidden rounded border border-gray-200 dark:border-gray-700">
            <WorkflowGraphView :definition-json="detailData.document" />
          </div>
          <template v-if="showDetailJson">
            <XJsonBlock class="mt-2" :raw="detailData.document" :default-expanded-depth="2" max-height="24rem" />
          </template>
        </template>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 新建、编辑元数据：编码、名称、分类、描述 -->
    <WorkflowDefinitionMetadataModal
      v-model:show="metadataVisible"
      :detail="metadataDetail"
      :business-types="businessTypes"
      @saved="onMetadataSaved"
    />

    <!-- 设计（可视化设计器）：与打印模板设计一样满屏打开；标题只给读屏作弹窗的名字，返回列表在设计器的「文件」菜单与工具栏上 -->
    <XhDialogRoot v-model:open="editVisible">
      <XhDialogContent class="workflow-designer-modal">
        <XhDialogTitle class="sr-only">
          {{ t('workflow.definitions.design_title') }}
        </XhDialogTitle>
        <WorkflowDesigner
          :key="designerKey"
          ref="workflowDesignerRef"
          class="workflow-designer-modal__body"
          :draft-key="editTargetId ?? undefined"
          :initial-json="editJson"
          :diagnostics="editDiagnostics"
          :saving="editLoading"
          @save="handleDesignerSave"
          @close="editVisible = false"
        />
      </XhDialogContent>
    </XhDialogRoot>

    <!-- 发起实例 -->
    <XEditModal
      v-model:show="startVisible"
      :title="t('workflow.definitions.start_title')"
      :loading="startLoading"
      :save-text="t('workflow.definitions.btn_start')"
      :form-id="startFormId"
    >
      <!-- 没有必填项，这里不配 rules；错误文本槽位留着备用 -->
      <XhFormRoot
        :id="startFormId"
        class="xh-edit-form-grid"
        @submit="handleStart"
      >
        <XhFormFieldGroup name="name">
          <XhFieldRoot>
            <XhFieldLabel>{{ t('workflow.definitions.code') }}</XhFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="startForm.name" disabled />
            </XhFieldControl>
            <XhFieldErrorText />
          </XhFieldRoot>
        </XhFormFieldGroup>
        <XhFormFieldGroup name="version">
          <XhFieldRoot>
            <XhFieldLabel>{{ t('workflow.definitions.version') }}</XhFieldLabel>
            <XhFieldControl>
              <XNumberInput v-model:value="startForm.version" :min="1" class="w-full" />
            </XhFieldControl>
            <XhFieldErrorText />
          </XhFieldRoot>
        </XhFormFieldGroup>
        <XhFormFieldGroup name="displayName">
          <XhFieldRoot>
            <XhFieldLabel>{{ t('workflow.definitions.instance_name') }}</XhFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="startForm.displayName" :max-length="256" :placeholder="t('workflow.definitions.instance_name_placeholder')" />
            </XhFieldControl>
            <XhFieldErrorText />
          </XhFieldRoot>
        </XhFormFieldGroup>
        <XhFormFieldGroup name="correlationId">
          <XhFieldRoot>
            <XhFieldLabel>{{ t('workflow.definitions.correlation_id') }}</XhFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="startForm.correlationId" :max-length="256" :placeholder="t('workflow.definitions.correlation_placeholder')" />
            </XhFieldControl>
            <XhFieldErrorText />
          </XhFieldRoot>
        </XhFormFieldGroup>
        <XhFormFieldGroup name="variables" class="xh-span-2">
          <XhFieldRoot :invalid="startFieldErrors.invalid('variables')" @focusout="startFieldErrors.reveal('variables')">
            <XhFieldLabel>{{ t('workflow.definitions.variables') }}</XhFieldLabel>
            <XhFieldControl>
              <XJsonInput v-model:value="startForm.variables" />
            </XhFieldControl>
            <XhFieldErrorText>{{ startFieldErrors.error('variables') }}</XhFieldErrorText>
          </XhFieldRoot>
        </XhFormFieldGroup>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>

<style>
.workflow-designer-modal {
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

/* 满屏编辑器贴满视口：定位层缺省留一圈视口间距，它不收作者属性，只能从面板反查 */
[data-scope='dialog'][data-part='positioner']:has(> .workflow-designer-modal) {
  --xh-dialog-positioner-p: var(--xh-space-0);
}

/* 高度全给设计器 */
.workflow-designer-modal > .workflow-designer-modal__body {
  flex: 1 1 0;
  min-height: 0;
}
</style>
