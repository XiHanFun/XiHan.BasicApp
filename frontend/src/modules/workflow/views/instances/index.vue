<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, SchemaResource } from '~/components'
import type { ResponseOf, WorkflowInstanceStatus } from '~/contracts'
import type { FlowNodeStatus } from '~/designers/flow'
import { XhButton, XhButtonLabel, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFlex, XhFormFieldGroup, XhFormRoot, XhSeparator, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { actionConfirmText, renderTag, SchemaPage, XEditModal, XInput, XJsonBlock, XJsonInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { toPageRequest, toSchemaPageResult, workflowInstances } from '~/contracts'
import { throwOnFailed } from '~/request'
import { useAuthStore } from '~/stores'
import { formatDate, jsonTextProblem } from '~/utils'
import WorkflowGraphView from '../definitions/designer/WorkflowGraphView.vue'
import { graphStatuses, instanceStatusTone, nodeStatusTone, nodeTitles, outcomeTone, standardOutcome } from './instance-labels'
import InstanceJumpModal from './InstanceJumpModal.vue'
import InstanceReassignModal from './InstanceReassignModal.vue'

defineOptions({ name: 'WorkflowInstancesView' })

type WorkflowInstanceRow = ResponseOf<'workflow-instances.list'>['items'][number]
type WorkflowInstanceDetail = ResponseOf<'workflow-instances.get'>

const { t } = useI18n()
const auth = useAuthStore()

const schemaPageRef = ref<SchemaPageInstance | null>(null)
/** 让列表重新取数 */
function reload() {
  void schemaPageRef.value?.reload()
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对
const statusOptions = computed<{ label: string, value: WorkflowInstanceStatus }[]>(() => [
  {
    label: t('workflow.instances.status_running'),
    value: 'Running',
  },
  {
    label: t('workflow.instances.status_suspended'),
    value: 'Suspended',
  },
  {
    label: t('workflow.instances.status_completed'),
    value: 'Completed',
  },
  {
    label: t('workflow.instances.status_canceled'),
    value: 'Canceled',
  },
  {
    label: t('workflow.instances.status_faulted'),
    value: 'Faulted',
  },
  {
    label: t('workflow.instances.status_terminated'),
    value: 'Terminated',
  },
])

/** 状态的显示名，选项里没有的状态原样显示 */
function statusLabel(status: WorkflowInstanceStatus) {
  return statusOptions.value.find(option => option.value === status)?.label ?? status
}

/** 标准结果有文案，业务自定义的结果原样显示 */
function outcomeLabel(outcome: string) {
  switch (standardOutcome(outcome)) {
    case 'approved':
      return t('workflow.instances.outcome_approved')
    case 'rejected':
      return t('workflow.instances.outcome_rejected')
    case 'timeout':
      return t('workflow.instances.outcome_timeout')
    default:
      return outcome
  }
}

/** 是不是运行中的实例，行操作据此显隐 */
function isRunning(row: WorkflowInstanceRow) {
  return row.status === 'Running'
}

/** 还没了结的实例（运行中、挂起与故障）：后端许可取消、终止与跳转，行操作据此显隐 */
function isOpen(row: WorkflowInstanceRow) {
  return [
    'Running',
    'Suspended',
    'Faulted',
  ].includes(row.status)
}

// ── 字段单一事实源：列 + 搜索 ───────────────────────────────────
// SchemaPage 的行类型在框架边界放宽（Record）：回调里按本页的行类型取用
// 五列可排序、可 Shift 追加次级排序，不排序时创建时间降序；关键字匹配实例名称（标题）与关联 ID
const asRow = (row: object) => row as WorkflowInstanceRow

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('workflow.instances.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('workflow.instances.keyword_placeholder'),
    width: 240,
    order: 0,
  },
  {
    key: 'status',
    title: t('workflow.instances.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    sortable: true,
    options: statusOptions.value,
    searchPlaceholder: t('workflow.instances.status_placeholder'),
    width: 110,
    order: 1,
    render: row => renderTag(statusLabel(asRow(row).status), instanceStatusTone(asRow(row).status)),
  },
  {
    key: 'outcome',
    title: t('workflow.instances.outcome'),
    dataType: 'string',
    width: 100,
    order: 2,
    render: (row) => {
      const outcome = asRow(row).outcome
      return outcome
        ? renderTag(outcomeLabel(outcome), outcomeTone(outcome))
        : '-'
    },
  },
  {
    key: 'definitionName',
    title: t('workflow.instances.definition_code'),
    dataType: 'string',
    searchable: true,
    sortable: true,
    minWidth: 150,
    order: 3,
  },
  {
    key: 'title',
    title: t('workflow.instances.name'),
    dataType: 'string',
    sortable: true,
    minWidth: 180,
    order: 10,
  },
  {
    key: 'definitionVersion',
    title: t('workflow.instances.version'),
    dataType: 'number',
    width: 80,
    order: 11,
    render: row => renderTag(`v${asRow(row).definitionVersion}`, 'neutral'),
  },
  {
    key: 'correlationId',
    title: t('workflow.instances.correlation_id'),
    dataType: 'string',
    searchable: true,
    minWidth: 140,
    order: 12,
  },
  {
    key: 'starterName',
    title: t('workflow.instances.starter'),
    dataType: 'string',
    minWidth: 110,
    order: 13,
    render: row => asRow(row).starterName || asRow(row).starterId || '-',
  },
  {
    key: 'faultMessage',
    title: t('workflow.instances.fault_message'),
    dataType: 'string',
    minWidth: 200,
    ellipsis: true,
    order: 14,
  },
  {
    key: 'createdAt',
    title: t('workflow.instances.creation_time'),
    dataType: 'datetime',
    sortable: true,
    searchable: true,
    searchRange: true,
    advancedSearch: true,
    minWidth: 170,
    order: 15,
  },
  {
    key: 'endedAt',
    title: t('workflow.instances.end_time'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 16,
    render: (row) => {
      const endedAt = asRow(row).endedAt
      return endedAt
        ? formatDate(endedAt)
        : '-'
    },
  },
])

/** 分页：定义名与业务单号精确匹配，状态多选，创建时间按区间（后端白名单） */
const resource: SchemaResource<WorkflowInstanceRow> = {
  page: async params => toSchemaPageResult(
    await workflowInstances.list(toPageRequest(params, {
      filters: { definitionName: 'eq', correlationId: 'eq' },
      multiples: ['status'],
      ranges: ['createdAt'],
    })),
    params,
  ),
}

const schema = computed<PageSchema>(() => ({
  pageCode: 'workflow.instances',
  pageName: t('workflow.instances.title'),
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'signal',
      title: t('workflow.instances.action_signal'),
      scope: 'page',
      icon: 'lucide:radio',
      permission: 'workflow.workflow-instances.execute',
    },
    {
      key: 'view',
      title: t('workflow.instances.action_view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'suspend',
      title: t('workflow.instances.action_suspend'),
      scope: 'row',
      icon: 'lucide:pause',
      tone: 'warning',
      permission: 'workflow.workflow-instances.update',
      visible: row => isRunning(asRow(row)),
    },
    {
      key: 'resume',
      title: t('workflow.instances.action_resume'),
      scope: 'row',
      icon: 'lucide:play',
      tone: 'success',
      confirm: true,
      confirmText: row => actionConfirmText(t, t('workflow.instances.action_resume'), asRow(row).title),
      permission: 'workflow.workflow-instances.update',
      visible: row => asRow(row).status === 'Suspended',
    },
    {
      key: 'retry',
      title: t('workflow.instances.action_retry'),
      scope: 'row',
      icon: 'lucide:rotate-cw',
      tone: 'brand',
      confirm: true,
      confirmText: row => actionConfirmText(t, t('workflow.instances.action_retry'), asRow(row).title),
      permission: 'workflow.workflow-instances.execute',
      visible: row => asRow(row).status === 'Faulted',
    },
    {
      key: 'jump',
      title: t('workflow.instances.action_jump'),
      scope: 'row',
      icon: 'lucide:route',
      tone: 'warning',
      permission: 'workflow.workflow-instances.execute',
      visible: row => isOpen(asRow(row)),
    },
    {
      key: 'cancel',
      title: t('workflow.instances.action_cancel'),
      scope: 'row',
      icon: 'lucide:circle-x',
      tone: 'warning',
      permission: 'workflow.workflow-instances.execute',
      visible: row => isOpen(asRow(row)),
    },
    {
      key: 'terminate',
      title: t('workflow.instances.action_terminate'),
      scope: 'row',
      icon: 'lucide:octagon-x',
      tone: 'danger',
      permission: 'workflow.workflow-instances.execute',
      visible: row => isOpen(asRow(row)),
    },
  ],
}))

// ── 详情抽屉 ───────────────────────────────────────────────────
const detailVisible = ref(false)
const detailLoading = ref(false)
const detailData = ref<WorkflowInstanceDetail | null>(null)
// 连点两行时只认最后一次：慢响应回来不覆盖后打开的实例
let detailSeq = 0

/** 定义节点 id → 运行态（取该节点最近一次执行的状态；等待中的补 waiting） */
const nodeStatuses = computed<Record<string, FlowNodeStatus | null>>(() => {
  const detail = detailData.value
  return detail
    ? graphStatuses(detail.nodes, detail.waits)
    : {}
})

/** 执行历史只带节点 id，节点名从实例所用的定义里取 */
const titles = computed(() => nodeTitles(detailData.value?.document))

/** 等待里的用户任务能改派（要实例的执行权限，后端再判一次） */
const canExecute = computed(() => auth.can('workflow.workflow-instances.execute'))

/** 打开抽屉并装载这个实例的详情 */
async function handleDetail(row: WorkflowInstanceRow) {
  detailVisible.value = true
  await loadDetail(row.id)
}

/** 取实例详情，打开抽屉与改派之后都走这里；取回来之前抽屉里显示加载中 */
async function loadDetail(id: string) {
  const opened = ++detailSeq
  detailLoading.value = true
  // 清掉上一份：这次取失败时抽屉里不留着别的实例
  detailData.value = null
  try {
    const detail = await workflowInstances.get({ id })
    // 期间又打开了别的实例，这次的结果作废
    if (opened === detailSeq)
      detailData.value = detail
  }
  catch (error) {
    // 作废的那次出错也不提示
    if (opened === detailSeq)
      toast.danger((error as Error)?.message || t('workflow.instances.err_load_detail'))
  }
  finally {
    if (opened === detailSeq)
      detailLoading.value = false
  }
}

// ── 带原因的操作（取消/终止/挂起） ──────────────────────────────
/** 弹窗底部的确认钮靠这个 id 关联到表单，点它走表单提交 */
const reasonFormId = useId()
const reasonVisible = ref(false)
const reasonLoading = ref(false)
const reasonAction = ref<'cancel' | 'terminate' | 'suspend'>('cancel')
const reasonText = ref('')
const reasonTarget = ref<WorkflowInstanceRow | null>(null)

/** 打开填原因的弹窗，取消、终止与挂起共用，原因每次从空的开始 */
function openReason(action: 'cancel' | 'terminate' | 'suspend', row: WorkflowInstanceRow) {
  reasonAction.value = action
  reasonText.value = ''
  reasonTarget.value = row
  reasonVisible.value = true
}

const reasonTitle = computed(() => {
  switch (reasonAction.value) {
    case 'cancel':
      return t('workflow.instances.cancel_title')
    case 'terminate':
      return t('workflow.instances.terminate_title')
    default:
      return t('workflow.instances.suspend_title')
  }
})

/** 确认取消、终止或挂起，原因可以不填；失败时弹窗留着 */
async function handleReasonConfirm() {
  if (!reasonTarget.value)
    return
  reasonLoading.value = true
  const input = {
    ids: [reasonTarget.value.id],
    reason: reasonText.value.trim() || null,
  }
  try {
    // 取消与终止都结束实例，取消按定义做补偿、终止不做；挂起的之后还能恢复
    if (reasonAction.value === 'cancel')
      throwOnFailed(await workflowInstances.cancel(input))
    else if (reasonAction.value === 'terminate')
      throwOnFailed(await workflowInstances.terminate(input))
    else
      throwOnFailed(await workflowInstances.suspend(input))
    toast.success(t('workflow.instances.msg_operated'))
    reasonVisible.value = false
    reload()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.instances.err_operation'))
  }
  finally {
    reasonLoading.value = false
  }
}

/** 不用填原因的操作：重试让故障的实例从故障节点重跑，恢复让挂起的实例接着跑 */
async function handleSimple(action: 'retry' | 'resume', row: WorkflowInstanceRow) {
  try {
    if (action === 'retry') {
      throwOnFailed(await workflowInstances.retry({
        ids: [row.id],
      }))
    }
    else {
      throwOnFailed(await workflowInstances.resume({
        ids: [row.id],
      }))
    }
    toast.success(t('workflow.instances.msg_operated'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.instances.err_operation'))
  }
}

// ── 管理员干预：跳转与改派 ─────────────────────────────────────
const jumpVisible = ref(false)
const jumpInstanceId = ref<string | null>(null)
const reassignVisible = ref(false)
const reassignInstanceId = ref<string | null>(null)
const reassignTaskId = ref<string | null>(null)
const reassignNodeTitle = ref<string | undefined>(undefined)

/** 在详情抽屉的等待里点了改派：记下是哪条待办再开弹窗 */
function openReassign(taskId: string, nodeId: string) {
  if (!detailData.value)
    return
  reassignInstanceId.value = detailData.value.instance.id
  reassignTaskId.value = taskId
  // 定义里没给节点取名字就显示节点 id
  reassignNodeTitle.value = titles.value[nodeId] ?? nodeId
  reassignVisible.value = true
}

/** 改派之后刷新列表，并重新取抽屉里的详情 */
function onReassigned() {
  reload()
  if (reassignInstanceId.value)
    void loadDetail(reassignInstanceId.value)
}

// ── 发布信号 ───────────────────────────────────────────────────
/** 弹窗底部的发布钮靠这个 id 关联到表单，点它走表单提交 */
const signalFormId = useId()
const signalVisible = ref(false)
const signalLoading = ref(false)
const signalForm = ref({ name: '', correlationId: '', payload: '{}' })
/** 信号名称必填、载荷要是 JSON 对象，报在字段下方；后端返回的错误用 toast */
const signalFieldErrors = useFieldErrors({
  validate: () => ({
    name: !signalForm.value.name.trim() && t('workflow.instances.signal_name_required'),
    payload: jsonTextProblem(t, signalForm.value.payload, 'object'),
  }),
  root: signalFormId,
})

/** 发布信号，等着它的实例接着跑；关联 ID 空着就不限是哪个实例，提示里带恢复了几处等待 */
async function handleSignal() {
  if (!signalFieldErrors.check())
    return
  signalLoading.value = true
  try {
    const result = await workflowInstances.signal({
      name: signalForm.value.name.trim(),
      correlationId: signalForm.value.correlationId.trim() || null,
      payload: signalForm.value.payload.trim() || null,
    })
    toast.success(t('workflow.instances.msg_signal', { count: result.resumed }))
    signalVisible.value = false
    reload()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.instances.err_operation'))
  }
  finally {
    signalLoading.value = false
  }
}

/** 列表的页面操作与行操作都从这里分派；行操作没带行就不处理 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'signal':
      // 每次都从空表单开始，上次的报错一并清掉
      signalForm.value = { name: '', correlationId: '', payload: '{}' }
      signalFieldErrors.clear()
      signalVisible.value = true
      break
    case 'view':
      if (row)
        void handleDetail(row)
      break
    case 'cancel':
    case 'terminate':
    case 'suspend':
      if (row)
        openReason(payload.key, row)
      break
    case 'retry':
    case 'resume':
      if (row)
        void handleSimple(payload.key, row)
      break
    case 'jump':
      if (row) {
        jumpInstanceId.value = row.id
        jumpVisible.value = true
      }
      break
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 详情抽屉：实例信息 + 变量 + 执行历史 + 等待点 -->
    <XhDrawerRoot v-model:open="detailVisible" placement="right">
      <XhDrawerContent class="w-4xl">
        <XhDrawerTitle>{{ t('workflow.instances.detail_title') }}</XhDrawerTitle>
        <XhDrawerCloseTrigger />
        <div v-if="detailLoading" class="py-8 text-center text-gray-400">
          {{ t('workflow.instances.loading') }}
        </div>
        <template v-else-if="detailData">
          <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.instances.name') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.instance.title }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.instances.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <span class="inline-flex items-center gap-1">
                  <XhTagRoot variant="subtle" :tone="instanceStatusTone(detailData.instance.status)" size="sm">
                    <XhTagLabel>
                      {{ statusLabel(detailData.instance.status) }}
                    </XhTagLabel>
                  </XhTagRoot>
                  <XhTagRoot v-if="detailData.instance.outcome" variant="subtle" :tone="outcomeTone(detailData.instance.outcome)" size="sm">
                    <XhTagLabel>
                      {{ outcomeLabel(detailData.instance.outcome) }}
                    </XhTagLabel>
                  </XhTagRoot>
                </span>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.instances.definition_code') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.instance.definitionName }} (v{{ detailData.instance.definitionVersion }})
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.instances.correlation_id') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.instance.correlationId || '-' }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.instances.starter') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.instance.starterName || detailData.instance.starterId || '-' }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('workflow.instances.creation_time') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ formatDate(detailData.instance.createdAt) }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <XhDescriptionsRoot
            v-if="detailData.instance.faultMessage || detailData.lastError || detailData.cancellationReason"
            :columns="1"
            variant="outline"
            size="sm"
          >
            <XhDescriptionsItem v-if="detailData.instance.faultMessage">
              <XhDescriptionsLabel>{{ t('workflow.instances.fault_message') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <span class="text-red-500">{{ detailData.instance.faultMessage }}</span>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <!-- 流程捕获的最近一次错误（变量 lastError）：后端按界面语言给出，不显示变量里进程缺省区域的 message -->
            <XhDescriptionsItem v-if="detailData.lastError">
              <XhDescriptionsLabel>{{ t('workflow.instances.last_error') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.lastError }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="detailData.cancellationReason">
              <XhDescriptionsLabel>{{ t('workflow.instances.cancellation_reason') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                {{ detailData.cancellationReason }}
              </XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>

          <!-- 运行轨迹（只读图 + 节点状态着色）：实例详情带着所用的定义，不再回查
               分节文字放进分隔线的默认插槽；separator 的子节点对读屏是展示性的，名字另由 aria-label 给 -->
          <template v-if="detailData.document">
            <XhSeparator class="my-3" :aria-label="t('workflow.instances.graph_label')">
              {{ t('workflow.instances.graph_label') }}
            </XhSeparator>
            <div class="h-109 overflow-hidden rounded border border-gray-200 dark:border-gray-700">
              <WorkflowGraphView :definition-json="detailData.document" :statuses="nodeStatuses" />
            </div>
            <div class="mt-2 flex flex-wrap gap-3 text-xs text-gray-500">
              <span class="flex items-center gap-1"><span class="h-2.5 w-2.5 rounded-full bg-green-500" />{{ t('workflow.instances.legend_completed') }}</span>
              <span class="flex items-center gap-1"><span class="h-2.5 w-2.5 rounded-full bg-blue-500" />{{ t('workflow.instances.legend_running') }}</span>
              <span class="flex items-center gap-1"><span class="h-2.5 w-2.5 rounded-full bg-amber-500" />{{ t('workflow.instances.legend_waiting') }}</span>
              <span class="flex items-center gap-1"><span class="h-2.5 w-2.5 rounded-full bg-red-500" />{{ t('workflow.instances.legend_faulted') }}</span>
            </div>
          </template>

          <XhSeparator class="my-3" :aria-label="t('workflow.instances.variables_label')">
            {{ t('workflow.instances.variables_label') }}
          </XhSeparator>
          <XJsonBlock :raw="detailData.variables" :default-expanded-depth="2" max-height="12rem" />

          <XhSeparator class="my-3" :aria-label="t('workflow.instances.history_label')">
            {{ t('workflow.instances.history_label') }}
          </XhSeparator>
          <table class="xh-plain-table">
            <thead>
              <tr>
                <th>{{ t('workflow.instances.node') }}</th>
                <th>{{ t('workflow.instances.activity_type') }}</th>
                <th>{{ t('workflow.instances.node_status') }}</th>
                <th>{{ t('workflow.instances.try_count') }}</th>
                <th>{{ t('workflow.instances.start_time') }}</th>
                <th>{{ t('workflow.instances.end_time') }}</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="node in detailData.nodes" :key="node.id">
                <td>{{ titles[node.nodeId] ?? node.nodeId }} ({{ node.nodeId }})</td>
                <td>{{ node.activityType }}</td>
                <td>
                  <XhTagRoot variant="subtle" :tone="nodeStatusTone(node.status)">
                    <XhTagLabel>
                      {{ node.statusName }}
                    </XhTagLabel>
                  </XhTagRoot>
                </td>
                <td>{{ node.attempt }}</td>
                <td>{{ formatDate(node.startedAt) }}</td>
                <td>{{ node.endedAt ? formatDate(node.endedAt) : '-' }}</td>
              </tr>
            </tbody>
          </table>

          <template v-if="detailData.waits.length > 0">
            <XhSeparator class="my-3" :aria-label="t('workflow.instances.bookmarks_label')">
              {{ t('workflow.instances.bookmarks_label') }}
            </XhSeparator>
            <XhFlex orientation="vertical" gap="xs">
              <div v-for="wait in detailData.waits" :key="wait.id" class="text-xs text-gray-500">
                <XhTagRoot variant="subtle" size="sm">
                  <XhTagLabel>
                    {{ wait.kind }}
                  </XhTagLabel>
                </XhTagRoot>
                {{ t('workflow.instances.bookmark_node') }}: {{ titles[wait.nodeId] ?? wait.nodeId }}
                <template v-if="wait.key">
                  / {{ t('workflow.instances.bookmark_key') }}: {{ wait.key }}
                </template>
                <template v-if="wait.dueAt">
                  / {{ t('workflow.instances.bookmark_due') }}: {{ formatDate(wait.dueAt) }}
                </template>
                <XhButton
                  v-if="canExecute && wait.kind === 'UserTask'"
                  variant="ghost"
                  size="sm"
                  class="ms-2"
                  :data-testid="`reassign-${wait.id}`"
                  @click="openReassign(wait.id, wait.nodeId)"
                >
                  <XhButtonLabel>{{ t('workflow.instances.btn_reassign') }}</XhButtonLabel>
                </XhButton>
              </div>
            </XhFlex>
          </template>
        </template>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 带原因操作 -->
    <XEditModal
      v-model:show="reasonVisible"
      :title="reasonTitle"
      :width="480"
      :loading="reasonLoading"
      :save-text="t('workflow.instances.btn_confirm')"
      :save-tone="reasonAction === 'terminate' ? 'danger' : 'warning'"
      :form-id="reasonFormId"
    >
      <!-- 原因可以不填，这里不配 rules；错误文本槽位留着备用 -->
      <XhFormRoot
        :id="reasonFormId"
        class="xh-edit-form-grid"
        @submit="handleReasonConfirm"
      >
        <XhFormFieldGroup name="reason" class="xh-span-2">
          <XhFieldRoot>
            <XhFieldLabel>{{ t('workflow.instances.reason') }}</XhFieldLabel>
            <XhFieldControl>
              <XInput
                v-model:value="reasonText"
                type="textarea"
                :max-length="500"
                :autosize="{ minRows: 2, maxRows: 5 }"
                :placeholder="t('workflow.instances.reason_placeholder')"
              />
            </XhFieldControl>
            <XhFieldErrorText />
          </XhFieldRoot>
        </XhFormFieldGroup>
      </XhFormRoot>
    </XEditModal>

    <InstanceJumpModal v-model:show="jumpVisible" :instance-id="jumpInstanceId" @done="reload" />
    <InstanceReassignModal
      v-model:show="reassignVisible"
      :instance-id="reassignInstanceId"
      :task-id="reassignTaskId"
      :node-title="reassignNodeTitle"
      @done="onReassigned"
    />

    <!-- 发布信号 -->
    <XEditModal
      v-model:show="signalVisible"
      :title="t('workflow.instances.signal_title')"
      :loading="signalLoading"
      :save-text="t('workflow.instances.btn_signal')"
      :form-id="signalFormId"
    >
      <!-- 信号名称必填由提交处理器判定、报在字段下方；这里不配 rules，其余错误文本槽位留着备用 -->
      <XhFormRoot
        :id="signalFormId"
        class="xh-edit-form-grid"
        @submit="handleSignal"
      >
        <XhFormFieldGroup name="name">
          <XhFieldRoot :invalid="signalFieldErrors.invalid('name')" required>
            <XhFieldLabel>{{ t('workflow.instances.signal_name') }}</XhFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="signalForm.name" :max-length="256" :placeholder="t('workflow.instances.signal_name_placeholder')" />
            </XhFieldControl>
            <XhFieldErrorText>{{ signalFieldErrors.error('name') }}</XhFieldErrorText>
          </XhFieldRoot>
        </XhFormFieldGroup>
        <XhFormFieldGroup name="correlationId">
          <XhFieldRoot>
            <XhFieldLabel>{{ t('workflow.instances.correlation_id') }}</XhFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="signalForm.correlationId" :max-length="256" :placeholder="t('workflow.instances.signal_correlation_placeholder')" />
            </XhFieldControl>
            <XhFieldErrorText />
          </XhFieldRoot>
        </XhFormFieldGroup>
        <XhFormFieldGroup name="payload" class="xh-span-2">
          <XhFieldRoot :invalid="signalFieldErrors.invalid('payload')" @focusout="signalFieldErrors.reveal('payload')">
            <XhFieldLabel>{{ t('workflow.instances.signal_payload') }}</XhFieldLabel>
            <XhFieldControl>
              <XJsonInput v-model:value="signalForm.payload" />
            </XhFieldControl>
            <XhFieldErrorText>{{ signalFieldErrors.error('payload') }}</XhFieldErrorText>
          </XhFieldRoot>
        </XhFormFieldGroup>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>
