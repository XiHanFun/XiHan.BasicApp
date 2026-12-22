<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ApprovalIntent } from './approval-intent'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, SchemaResource } from '~/components'
import type { ResponseOf, WorkflowInstanceStatus } from '~/contracts'
import { XhTabsContent, XhTabsIndicator, XhTabsList, XhTabsRoot, XhTabsTrigger } from '@xihan-ui/vue'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute } from 'vue-router'
import { actionConfirmText, renderTag, SchemaPage } from '~/components'
import { toast } from '~/composables'
import { approvals, WorkflowInstanceStatus as INSTANCE_STATUSES, tasks, toPageRequest, toSchemaPageResult } from '~/contracts'
import { useTabs } from '~/hooks'
import { formatDate } from '~/utils'
import { instanceStatusTone, outcomeTone } from '../instances/instance-labels'
import { stashApprovalIntent, takeApprovalIntent } from './approval-intent'
import { instanceStatusLabel, outcomeLabel, recordActionLabel } from './approval-labels'
import ApprovalBatchApproveModal from './ApprovalBatchApproveModal.vue'
import ApprovalDelegationsDrawer from './ApprovalDelegationsDrawer.vue'
import ApprovalDetailDrawer from './ApprovalDetailDrawer.vue'

/**
 * 审批中心：待我审批 / 我已审批 / 我发起的 / 抄送我的
 * 主体由服务端锁定为当前用户；办理、退回、转办、加签、减签、重新提交、撤销与撤回都在详情抽屉里完成，催办在抽屉里与「我发起的」行上
 * 「待我审批」的工具条上打开本人的审批代理设置
 * 路由参数 tab 选中页签，instanceId 直接打开该流程的详情（业务页「查看审批」、通知与工作台待办跳转过来），taskId 指明办哪一条待办
 */
defineOptions({ name: 'WorkflowApprovalsView' })

type ApprovalTab = 'todo' | 'done' | 'started' | 'cc'
const TABS: ApprovalTab[] = ['todo', 'done', 'started', 'cc']

type TodoRow = ResponseOf<'tasks.list'>['items'][number]
type RecordRow = ResponseOf<'approvals.list-done'>['items'][number]
type StartedRow = ResponseOf<'approvals.list-started'>['items'][number]

const { t } = useI18n()
const route = useRoute()

const { consumeQuery } = useTabs()
/** 本页的路径：页面被缓存时路由在别的页面上变化，不归本页处理 */
const ownPath = route.path

const activeTab = ref<ApprovalTab>('todo')
/** 四个页签里的列表实例，办完一件后一起刷新 */
const pageRefs: Partial<Record<ApprovalTab, SchemaPageInstance | null>> = {}

const drawerOpen = ref(false)
const drawerInstanceId = ref<string | null>(null)
const drawerTaskId = ref<string | null>(null)
/** 本人的审批代理设置 */
const delegationsOpen = ref(false)
const batchOpen = ref(false)
const batchTaskIds = ref<string[]>([])

/** 把地址里的 tab 认成页签，认不出的落到「待我审批」 */
function readTab(value: unknown): ApprovalTab {
  return TABS.includes(value as ApprovalTab)
    ? value as ApprovalTab
    : 'todo'
}

/** 取地址参数里的文字，没有、空白或重复出现的都当没给 */
function toStr(value: unknown) {
  return typeof value === 'string'
    ? value.trim() || undefined
    : undefined
}

/** 给页签里的列表做 ref 函数，挂上与卸下都跟着记 */
function bindPage(tab: ApprovalTab) {
  return (instance: unknown) => {
    pageRefs[tab] = instance as SchemaPageInstance | null
  }
}

/** 四个页签一起刷新：办一条待办会同时动到待办、已办与发起的列表 */
function reloadAll() {
  for (const tab of TABS)
    void pageRefs[tab]?.reload()
}

/** 打开流程详情，taskId 指明办哪条待办，不给即我在这条流程里的第一条 */
function openDetail(instanceId: string, taskId: string | null = null) {
  drawerInstanceId.value = instanceId
  drawerTaskId.value = taskId
  drawerOpen.value = true
}

/** 按深链意图选页签、开详情，没给的部分不动 */
function applyIntent(intent: ApprovalIntent) {
  if (intent.tab !== undefined)
    activeTab.value = readTab(intent.tab)
  if (intent.instanceId)
    openDetail(intent.instanceId, intent.taskId ?? null)
}

// 去掉参数后页面按新地址重建：重建出来的实例先取走上一个实例记下的意图
const carried = takeApprovalIntent()
if (carried)
  applyIntent(carried)

// 深链参数只用一次：tab 选中页签（通知里的「去审批」），instanceId 打开该流程的详情（业务页的「查看审批」、工作台待办），
// taskId 指明办哪一条待办。用完就从地址里去掉，标签停在 /workflow/approvals 上，切回来或刷新不会再弹出详情
watch(() => [
  route.path,
  route.query.tab,
  route.query.instanceId,
  route.query.taskId,
] as const, ([path, tab, instanceId, taskId]) => {
  // 别的页面的地址变化，或没带深链参数，都不处理
  if (path !== ownPath || (tab === undefined && instanceId === undefined && taskId === undefined))
    return
  const intent: ApprovalIntent = {
    tab: tab === undefined
      ? undefined
      : readTab(tab),
    instanceId: toStr(instanceId),
    taskId: toStr(taskId) ?? null,
  }
  applyIntent(intent)
  stashApprovalIntent(intent)
  void consumeQuery(['tab', 'instanceId', 'taskId'])
}, { immediate: true })

/** 办理结果的标签，还没有结果显示「-」 */
function outcomeTag(outcome?: string | null) {
  return outcome
    ? renderTag(outcomeLabel(t, outcome), outcomeTone(outcome))
    : '-'
}

/** 流程状态的标签 */
function statusTag(status?: WorkflowInstanceStatus | null) {
  return status
    ? renderTag(instanceStatusLabel(t, status), instanceStatusTone(status))
    : '-'
}

/** 审批业务显示名：后端给的是文案键（不是审批业务的流程为空） */
function businessName(nameKey?: string | null) {
  return nameKey
    ? t(nameKey)
    : '-'
}

// SchemaPage 的行类型在框架边界放宽（Record）：回调里按各页签的行类型取用
const asTodo = (row: object) => row as TodoRow
const asRecord = (row: object) => row as RecordRow
const asStarted = (row: object) => row as StartedRow

const keywordField = computed<ListFieldSchema>(() => ({
  key: 'keyword',
  title: t('workflow.approvals.keyword'),
  dataType: 'string',
  visible: false,
  searchable: true,
  searchPlaceholder: t('workflow.approvals.keyword_placeholder'),
  width: 240,
  order: 0,
}))

/** 行上的「查看」，打开流程详情 */
const viewAction = computed(() => ({
  key: 'view',
  title: t('workflow.approvals.action_view'),
  scope: 'row' as const,
  icon: 'lucide:eye',
}))

// ── 待我审批 ───────────────────────────────────────────────────
// 排序由后端固定（到达时间降序），列不可排序；关键字之外没有筛选
const todoResource: SchemaResource<TodoRow> = {
  page: async params => toSchemaPageResult(await tasks.list(toPageRequest(params)), params),
}

const todoSchema = computed<PageSchema>(() => ({
  pageCode: 'workflow.approvals.todo',
  pageName: t('workflow.approvals.tab_todo'),
  rowKey: 'id',
  fields: [
    keywordField.value,
    {
      key: 'instanceTitle',
      title: t('workflow.approvals.col_title'),
      dataType: 'string',
      minWidth: 220,
      order: 10,
    },
    {
      key: 'businessNameKey',
      title: t('workflow.approvals.col_business'),
      dataType: 'string',
      minWidth: 120,
      order: 11,
      render: row => businessName(asTodo(row).businessNameKey),
    },
    {
      key: 'nodeName',
      title: t('workflow.approvals.col_node'),
      dataType: 'string',
      minWidth: 130,
      order: 12,
      // 退回给发起人的待办在开始节点上：标出等重新提交
      render: row => asTodo(row).resubmit
        ? renderTag(t('workflow.approvals.tag_resubmit'), 'warning')
        : asTodo(row).nodeName,
    },
    {
      key: 'starterName',
      title: t('workflow.approvals.col_starter'),
      dataType: 'string',
      minWidth: 120,
      order: 13,
      render: row => asTodo(row).starterName || asTodo(row).starterId || '-',
    },
    {
      key: 'createdAt',
      title: t('workflow.approvals.col_arrived_time'),
      dataType: 'datetime',
      minWidth: 170,
      order: 14,
    },
  ],
  resource: todoResource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'delegations',
      title: t('workflow.approvals.btn_delegations'),
      scope: 'page',
      icon: 'lucide:user-round-cog',
    },
    {
      key: 'approve',
      title: t('workflow.approvals.btn_batch_approve'),
      scope: 'batch',
      icon: 'lucide:check-check',
      tone: 'success',
    },
    {
      key: 'handle',
      title: t('workflow.approvals.action_handle'),
      scope: 'row',
      icon: 'lucide:stamp',
      tone: 'brand',
    },
  ],
}))

// ── 我已审批 / 抄送我的（同一记录列表形状） ─────────────────────
// 两个记录列表共用的列与筛选项，按 kind 换时间列等差异
function recordFields(kind: 'done' | 'cc'): ListFieldSchema[] {
  const fields: ListFieldSchema[] = [
    keywordField.value,
    {
      key: 'instanceTitle',
      title: t('workflow.approvals.col_title'),
      dataType: 'string',
      minWidth: 220,
      order: 10,
    },
    {
      key: 'businessNameKey',
      title: t('workflow.approvals.col_business'),
      dataType: 'string',
      minWidth: 120,
      order: 11,
      render: row => businessName(asRecord(row).businessNameKey),
    },
    {
      key: 'nodeName',
      title: t('workflow.approvals.col_node'),
      dataType: 'string',
      minWidth: 130,
      order: 12,
    },
    {
      key: 'starterName',
      title: t('workflow.approvals.col_starter'),
      dataType: 'string',
      minWidth: 120,
      order: 13,
      render: row => asRecord(row).starterName || asRecord(row).starterId || '-',
    },
  ]
  // 抄送我的没有办理，不出动作、结论与意见三列
  if (kind === 'done') {
    fields.push(
      {
        key: 'action',
        title: t('workflow.approvals.col_action'),
        dataType: 'string',
        width: 100,
        order: 14,
        render: row => recordActionLabel(t, asRecord(row).action),
      },
      {
        key: 'outcome',
        title: t('workflow.approvals.col_my_outcome'),
        dataType: 'string',
        width: 120,
        order: 15,
        render: row => outcomeTag(asRecord(row).outcome),
      },
      {
        key: 'comment',
        title: t('workflow.approvals.col_comment'),
        dataType: 'string',
        minWidth: 180,
        ellipsis: true,
        order: 16,
      },
    )
  }
  fields.push(
    {
      key: 'instanceStatus',
      title: t('workflow.approvals.col_status'),
      dataType: 'string',
      width: 120,
      order: 20,
      render: row => statusTag(asRecord(row).instanceStatus),
    },
    {
      key: 'instanceOutcome',
      title: t('workflow.approvals.col_outcome'),
      dataType: 'string',
      width: 120,
      order: 21,
      render: row => outcomeTag(asRecord(row).instanceOutcome),
    },
    {
      key: 'createdAt',
      title: kind === 'done'
        ? t('workflow.approvals.col_handled_time')
        : t('workflow.approvals.col_cc_time'),
      dataType: 'datetime',
      minWidth: 170,
      order: 22,
    },
  )
  return fields
}

const doneResource: SchemaResource<RecordRow> = {
  page: async params => toSchemaPageResult(await approvals.listDone(toPageRequest(params)), params),
}

const ccResource: SchemaResource<RecordRow> = {
  page: async params => toSchemaPageResult(await approvals.listCc(toPageRequest(params)), params),
}

const doneSchema = computed<PageSchema>(() => ({
  pageCode: 'workflow.approvals.done',
  pageName: t('workflow.approvals.tab_done'),
  rowKey: 'id',
  fields: recordFields('done'),
  resource: doneResource as unknown as PageSchema['resource'],
  actions: [viewAction.value],
}))

const ccSchema = computed<PageSchema>(() => ({
  pageCode: 'workflow.approvals.cc',
  pageName: t('workflow.approvals.tab_cc'),
  rowKey: 'id',
  fields: recordFields('cc'),
  resource: ccResource as unknown as PageSchema['resource'],
  actions: [viewAction.value],
}))

// ── 我发起的 ───────────────────────────────────────────────────
const statusOptions = computed(() => INSTANCE_STATUSES.map(status => ({
  label: instanceStatusLabel(t, status),
  value: status,
})))

/** 分页：关键字之外只有状态（多选，后端白名单） */
const startedResource: SchemaResource<StartedRow> = {
  page: async params => toSchemaPageResult(await approvals.listStarted(toPageRequest(params, {
    multiples: ['status'],
  })), params),
}

const startedSchema = computed<PageSchema>(() => ({
  pageCode: 'workflow.approvals.started',
  pageName: t('workflow.approvals.tab_started'),
  rowKey: 'id',
  fields: [
    keywordField.value,
    {
      key: 'status',
      title: t('workflow.approvals.col_status'),
      dataType: 'enum',
      searchable: true,
      searchMultiple: true,
      options: statusOptions.value,
      searchPlaceholder: t('workflow.approvals.status_placeholder'),
      width: 120,
      order: 1,
      render: row => statusTag(asStarted(row).status),
    },
    {
      key: 'title',
      title: t('workflow.approvals.col_title'),
      dataType: 'string',
      minWidth: 220,
      order: 10,
    },
    {
      key: 'businessNameKey',
      title: t('workflow.approvals.col_business'),
      dataType: 'string',
      minWidth: 120,
      order: 11,
      render: row => businessName(asStarted(row).businessNameKey),
    },
    {
      key: 'outcome',
      title: t('workflow.approvals.col_outcome'),
      dataType: 'string',
      width: 120,
      order: 12,
      render: row => outcomeTag(asStarted(row).outcome),
    },
    {
      key: 'pendingNodeNames',
      title: t('workflow.approvals.col_current_node'),
      dataType: 'string',
      minWidth: 140,
      order: 13,
      render: row => asStarted(row).pendingNodeNames.join('、') || '-',
    },
    {
      key: 'pendingAssigneeNames',
      title: t('workflow.approvals.col_current_assignees'),
      dataType: 'string',
      minWidth: 160,
      ellipsis: true,
      order: 14,
      render: row => asStarted(row).pendingAssigneeNames.join('、') || '-',
    },
    {
      key: 'faultMessage',
      title: t('workflow.approvals.col_fault'),
      dataType: 'string',
      minWidth: 180,
      ellipsis: true,
      order: 15,
    },
    {
      key: 'createdAt',
      title: t('workflow.approvals.col_started_time'),
      dataType: 'datetime',
      minWidth: 170,
      order: 16,
    },
    {
      key: 'endedAt',
      title: t('workflow.approvals.col_end_time'),
      dataType: 'datetime',
      minWidth: 170,
      order: 17,
      render: (row) => {
        const endedAt = asStarted(row).endedAt
        return endedAt
          ? formatDate(endedAt)
          : '-'
      },
    },
  ],
  resource: startedResource as unknown as PageSchema['resource'],
  actions: [
    viewAction.value,
    {
      key: 'urge',
      title: t('workflow.approvals.btn_urge'),
      scope: 'row',
      icon: 'lucide:bell-ring',
      confirm: true,
      confirmText: row => actionConfirmText(t, t('workflow.approvals.btn_urge'), asStarted(row).title),
      // 后端按实例状态与待办再判一次（发起人、运行中、有待办），冷却中的拒绝并说明还要等多久
      visible: row => asStarted(row).status === 'Running' && asStarted(row).pendingAssigneeNames.length > 0,
    },
  ],
}))

/** 待我审批的动作：设置代理、批量同意、办理某一条 */
function onTodoAction(payload: SchemaActionPayload) {
  if (payload.key === 'delegations') {
    delegationsOpen.value = true
    return
  }
  if (payload.key === 'approve') {
    // 批量同意先记下选中的待办，再由弹窗填意见并提交
    batchTaskIds.value = (payload.rows ?? []).map(row => asTodo(row).id)
    if (batchTaskIds.value.length > 0)
      batchOpen.value = true
    return
  }
  if (payload.row && payload.key === 'handle') {
    const row = asTodo(payload.row)
    openDetail(row.instanceId, row.id)
  }
}

/** 我已审批与抄送我的只能查看 */
function onRecordAction(payload: SchemaActionPayload) {
  if (payload.row && payload.key === 'view')
    openDetail(asRecord(payload.row).instanceId)
}

/** 在行上催办当前的待办人，冷却中被后端拒绝时提示原因 */
async function urge(row: StartedRow) {
  try {
    const result = await approvals.urge({ id: row.id, comment: null })
    toast.success(t('workflow.approvals.msg_urged', { count: result.urged }))
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
}

/** 我发起的动作：查看详情或催办 */
function onStartedAction(payload: SchemaActionPayload) {
  if (!payload.row)
    return
  if (payload.key === 'view')
    openDetail(asStarted(payload.row).id)
  else if (payload.key === 'urge')
    void urge(asStarted(payload.row))
}
</script>

<template>
  <div class="approval-page">
    <XhTabsRoot v-model:value="activeTab" variant="line">
      <XhTabsList>
        <XhTabsTrigger value="todo">
          {{ t('workflow.approvals.tab_todo') }}
        </XhTabsTrigger>
        <XhTabsTrigger value="done">
          {{ t('workflow.approvals.tab_done') }}
        </XhTabsTrigger>
        <XhTabsTrigger value="started">
          {{ t('workflow.approvals.tab_started') }}
        </XhTabsTrigger>
        <XhTabsTrigger value="cc">
          {{ t('workflow.approvals.tab_cc') }}
        </XhTabsTrigger>
        <XhTabsIndicator />
      </XhTabsList>
      <XhTabsContent value="todo">
        <SchemaPage :ref="bindPage('todo')" :schema="todoSchema" @action="onTodoAction" />
      </XhTabsContent>
      <XhTabsContent value="done">
        <SchemaPage :ref="bindPage('done')" :schema="doneSchema" @action="onRecordAction" />
      </XhTabsContent>
      <XhTabsContent value="started">
        <SchemaPage :ref="bindPage('started')" :schema="startedSchema" @action="onStartedAction" />
      </XhTabsContent>
      <XhTabsContent value="cc">
        <SchemaPage :ref="bindPage('cc')" :schema="ccSchema" @action="onRecordAction" />
      </XhTabsContent>
    </XhTabsRoot>

    <ApprovalDelegationsDrawer v-model:open="delegationsOpen" />
    <ApprovalBatchApproveModal v-model:show="batchOpen" :task-ids="batchTaskIds" @done="reloadAll" />

    <ApprovalDetailDrawer
      v-model:open="drawerOpen"
      :instance-id="drawerInstanceId"
      :task-id="drawerTaskId"
      @changed="reloadAll"
    />
  </div>
</template>

<style scoped>
.approval-page {
  height: 100%;
}

/* SchemaPage 依赖父级定高（内部 flex-1 + height:0 定高表格卡片，分页贴底），
   被标签页包裹时补全高度传递链，与根级 SchemaPage 页面布局一致 */
.approval-page :deep([data-scope='tabs'][data-part='root']) {
  display: flex;
  flex-direction: column;
  height: 100%;
}

/* 标签条与下方 SchemaPage 内容左对齐，并留出上方呼吸空间 */
.approval-page :deep([data-scope='tabs'][data-part='list']) {
  padding: var(--xh-space-2) var(--xh-space-3) 0;
}

.approval-page :deep([data-scope='tabs'][data-part='content']) {
  flex: 1;
  height: 0;
  padding: 0;
}
</style>
