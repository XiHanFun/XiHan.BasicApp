<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { Tone } from '@xihan-ui/core'
import type { Component } from 'vue'
import type { ResponseOf } from '~/contracts'
import { XhButton, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhSeparator, XhStepsDescription, XhStepsIndicator, XhStepsItem, XhStepsList, XhStepsRoot, XhStepsSeparator, XhStepsTitle, XhStepsTrigger, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, defineAsyncComponent, ref, shallowRef, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, XInput, XJsonBlock, XPopconfirm, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { approvals, tasks } from '~/contracts'
import { prepareViewSources, resolveView } from '~/router/views'
import { formatDate } from '~/utils'
import WorkflowUserPicker from '../../components/WorkflowUserPicker.vue'
import { instanceStatusTone, outcomeTone } from '../instances/instance-labels'
import { handleOutcomes, instanceStatusLabel, outcomeLabel } from './approval-labels'
import { canReturn } from './approval-return'
import { buildApprovalSteps } from './approval-steps'
import ApprovalFormPanel from './ApprovalFormPanel.vue'
import ApprovalOpinionPicker from './ApprovalOpinionPicker.vue'
import ApprovalReturnForm from './ApprovalReturnForm.vue'

/**
 * 审批详情抽屉：业务单据 + 办理区 + 审批轨迹
 *
 * 单据由审批业务登记的视图组件渲染（组件路径与菜单的组件路径同口径，按页面登记表解析；props：businessId / data / mode / nodeId）；
 * 组件若暴露 getVariables()，办理与重新提交时把返回值作为附加变量一并提交（审批人补填、发起人改过的业务字段）；
 * 不是审批业务的流程绑了表单时，单据区按我的字段权限渲染表单（ApprovalFormPanel），办理与重新提交时只提交本节点可写的字段；
 * 退回给发起人的待办只能重新提交；办过的人在下一步还没人办理时可以撤销自己的意见
 */
defineOptions({ name: 'ApprovalDetailDrawer' })

const props = defineProps<{
  instanceId: string | null
  taskId?: string | null
}>()

const emit = defineEmits<{
  /** 办理、退回、转办、加签、减签、重新提交、撤销、催办或撤回之后（列表据此刷新） */
  changed: []
}>()

const open = defineModel<boolean>('open', { required: true })

type ApprovalDetail = ResponseOf<'approvals.get'>

const { t } = useI18n()

const loading = ref(false)
const detail = ref<ApprovalDetail | null>(null)
/** 审批业务登记的单据组件；没装对应模块为 null */
const formComponent = shallowRef<Component | null>(null)
/** 单据组件的实例，暴露了 getVariables 的随办理提交附加变量 */
const formRef = ref<{ getVariables?: () => Record<string, unknown> } | null>(null)
/** 没有审批业务时，流程绑定表单的实例 */
const approvalFormRef = ref<InstanceType<typeof ApprovalFormPanel> | null>(null)
/** 业务单据的数据；后端没给为 null */
const formData = ref<unknown>(null)

const comment = ref('')
const submitting = ref(false)
/** 办理区正展开哪一种：none 是办理按钮，其余是转办、加签、减签、退回的小表单 */
const mode = ref<'none' | 'transfer' | 'addSign' | 'removeSign' | 'return'>('none')
const transferTarget = ref<string | null>(null)
const addSignUsers = ref<string[]>([])
const removeSignUsers = ref<string[]>([])
const withdrawReason = ref('')
/** 转办对象、加签与减签用户的必填报在字段下方；后端返回的错误用 toast */
const handleSection = useTemplateRef<HTMLElement>('handleSection')
const handleFieldErrors = useFieldErrors({
  validate: () => ({
    transferTarget: mode.value === 'transfer' && !transferTarget.value && t('workflow.approvals.transfer_required'),
    addSignUsers: mode.value === 'addSign' && addSignUsers.value.length === 0 && t('workflow.approvals.add_sign_required'),
    removeSignUsers: mode.value === 'removeSign' && removeSignUsers.value.length === 0 && t('workflow.approvals.remove_sign_required'),
  }),
  root: handleSection,
})

// 切换办理方式时收起上一种报出的错误
watch(mode, () => handleFieldErrors.clear())

const outcomes = computed(() => handleOutcomes(detail.value?.task?.allowedOutcomes ?? []))
/** 可减掉的受理人（同一节点还没办理的别人） */
const removableOptions = computed(() => (detail.value?.task?.removableAssignees ?? []).map(user => ({ label: user.userName, value: user.userId })))
/** 非审批业务流程：节点表单数据原文（空对象不展示） */
const taskFormJson = computed(() => {
  const json = detail.value?.task?.formData?.trim()
  return json && json !== '{}'
    ? json
    : null
})

/** 审批轨迹归并成步骤条：走过的步打勾，当前步是正在等的待办，没结束时末尾留「结束」 */
const approvalSteps = computed(() => buildApprovalSteps(t, detail.value?.timeline ?? []))
const stepTones = computed(() => {
  const tones: Record<number, Tone> = {}
  approvalSteps.value.steps.forEach((step, index) => {
    if (step.tone)
      tones[index] = step.tone
  })
  return tones
})

/** 按页面登记表解析单据组件，没装对应模块时为 null，以原始数据展示 */
function resolveForm(path: string): Component | null {
  try {
    return defineAsyncComponent(resolveView(path))
  }
  catch {
    return null
  }
}

// 连着打开两条时只认最后一次：慢响应回来不覆盖，免得照着一条办了另一条
let loadSeq = 0

/** 取这条流程的详情，连同业务单据的组件 */
async function load() {
  if (!props.instanceId)
    return
  const current = ++loadSeq
  // 先清掉上一条的内容与填到一半的办理输入
  loading.value = true
  detail.value = null
  formComponent.value = null
  formData.value = null
  mode.value = 'none'
  comment.value = ''
  withdrawReason.value = ''
  transferTarget.value = null
  addSignUsers.value = []
  removeSignUsers.value = []
  try {
    const result = await approvals.get({ id: props.instanceId, taskId: props.taskId ?? null })
    // 期间又打开了别的流程，这次的结果作废
    if (current !== loadSeq)
      return
    detail.value = result
    // 审批业务的单据用业务自己的组件渲染；别的流程交给 ApprovalFormPanel
    if (result.business) {
      formData.value = result.business.data
        ? JSON.parse(result.business.data) as unknown
        : null
      // 单据组件可能来自视图来源（插件审批业务的单据组件不在菜单里），先让来源准备好
      await prepareViewSources([result.business.formComponent])
      if (current === loadSeq)
        formComponent.value = resolveForm(result.business.formComponent)
    }
  }
  catch (error) {
    // 作废的那次出错也不提示
    if (current !== loadSeq)
      return
    toast.danger((error as Error)?.message || t('workflow.approvals.err_load'))
    // 取不到详情就没有可看的，提示后收起抽屉
    open.value = false
  }
  finally {
    if (current === loadSeq)
      loading.value = false
  }
}

// 打开抽屉，或开着时换了流程、换了待办，都重新取
watch(() => [open.value, props.instanceId, props.taskId] as const, ([isOpen]) => {
  if (isOpen)
    void load()
}, { immediate: true })

/** 办完一件：通知列表刷新并收起抽屉 */
function finish() {
  emit('changed')
  open.value = false
}

/** 按选定的结果办理待办，连同意见与单据里填的内容一起提交 */
async function complete(outcome: string) {
  const task = detail.value?.task
  if (!task)
    return
  // 业务单据自己决定交什么，流程表单只交本节点可写的字段
  const variables = detail.value?.business
    ? formRef.value?.getVariables?.()
    : approvalFormRef.value?.getVariables(outcome)
  // 表单没通过校验：问题已标在字段上
  if (variables === null)
    return
  submitting.value = true
  try {
    const result = await tasks.complete({
      id: task.taskId,
      outcome,
      comment: comment.value.trim() || null,
      variables: variables && Object.keys(variables).length > 0
        ? JSON.stringify(variables)
        : null,
    })
    // 办理已经生效，是流程往下走时出了故障：提醒一句，照样收起
    if (result.faultMessage) {
      toast.warning(t('workflow.approvals.warn_faulted', { message: result.faultMessage }))
    }
    else {
      toast.success(t('workflow.approvals.msg_handled', {
        outcome: outcomeLabel(t, outcome),
      }))
    }
    finish()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}

/** 把待办转给别人办 */
async function transfer() {
  const task = detail.value?.task
  if (!task)
    return
  const targetUserId = transferTarget.value
  // 没选转办对象，错误已显示在字段下方
  if (!handleFieldErrors.check() || !targetUserId)
    return
  submitting.value = true
  try {
    await tasks.transfer({ id: task.taskId, targetUserId, comment: comment.value.trim() || null })
    toast.success(t('workflow.approvals.msg_transferred'))
    finish()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}

/** 加签：给这个节点再加几位受理人 */
async function addSign() {
  const task = detail.value?.task
  if (!task)
    return
  // 没选加签的人，错误已显示在字段下方
  if (!handleFieldErrors.check())
    return
  submitting.value = true
  try {
    await tasks.addAssignees({ id: task.taskId, userIds: addSignUsers.value, comment: comment.value.trim() || null })
    toast.success(t('workflow.approvals.msg_add_signed'))
    finish()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}

/** 减签：去掉这个节点上还没办理的受理人 */
async function removeSign() {
  const task = detail.value?.task
  if (!task)
    return
  // 没选要减的人，错误已显示在字段下方
  if (!handleFieldErrors.check())
    return
  submitting.value = true
  try {
    await tasks.removeAssignees({ id: task.taskId, userIds: removeSignUsers.value, comment: comment.value.trim() || null })
    toast.success(t('workflow.approvals.msg_remove_signed'))
    finish()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}

/** 发起人改过被退回的单据后重新提交 */
async function resubmit() {
  const task = detail.value?.task
  if (!task)
    return
  const variables = detail.value?.business
    ? formRef.value?.getVariables?.()
    : approvalFormRef.value?.getVariables('resubmitted')
  // 表单没通过校验：问题已标在字段上
  if (variables === null)
    return
  submitting.value = true
  try {
    const result = await tasks.resubmit({
      id: task.taskId,
      comment: comment.value.trim() || null,
      variables: variables && Object.keys(variables).length > 0
        ? JSON.stringify(variables)
        : null,
    })
    // 提交已经生效，是流程往下走时出了故障
    if (result.faultMessage)
      toast.warning(t('workflow.approvals.warn_faulted', { message: result.faultMessage }))
    else
      toast.success(t('workflow.approvals.msg_resubmitted'))
    finish()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}

/** 撤销自己最近的审批意见，那个节点还在等、或下一步还没人办理时才行 */
async function revoke() {
  if (!detail.value)
    return
  submitting.value = true
  try {
    const result = await approvals.revoke({ id: detail.value.instanceId, comment: null })
    // 撤销已经生效，是流程往下走时出了故障
    if (result.faultMessage)
      toast.warning(t('workflow.approvals.warn_faulted', { message: result.faultMessage }))
    else
      toast.success(t('workflow.approvals.msg_revoked'))
    finish()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}

/** 催办当前的待办人，抽屉留着 */
async function urge() {
  if (!detail.value)
    return
  const instanceId = detail.value.instanceId
  submitting.value = true
  try {
    const result = await approvals.urge({ id: instanceId, comment: null })
    toast.success(t('workflow.approvals.msg_urged', { count: result.urged }))
    emit('changed')
    // 只刷新轨迹，单据与办理区不动
    const fresh = await approvals.get({ id: instanceId, taskId: props.taskId ?? null })
    // 取回期间换看了别的流程，就不写进去
    if (detail.value?.instanceId === instanceId)
      detail.value = { ...detail.value, timeline: fresh.timeline, canUrge: fresh.canUrge }
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}

/** 发起人撤回整条流程，可附理由 */
async function withdraw() {
  if (!detail.value)
    return
  submitting.value = true
  try {
    await approvals.withdraw({ id: detail.value.instanceId, reason: withdrawReason.value.trim() || null })
    toast.success(t('workflow.approvals.msg_withdrawn'))
    finish()
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('workflow.approvals.err_handle'))
  }
  finally {
    submitting.value = false
  }
}
</script>

<template>
  <XhDrawerRoot v-model:open="open" placement="right">
    <XhDrawerContent class="approval-drawer w-4xl">
      <XhDrawerTitle>{{ detail?.title || t('workflow.approvals.detail_title') }}</XhDrawerTitle>
      <XhDrawerCloseTrigger />

      <div v-if="loading" class="py-8 text-center text-muted-foreground">
        {{ t('workflow.approvals.loading') }}
      </div>

      <div v-else-if="detail" class="flex flex-col gap-4">
        <!-- 概要：描边、标签在上，与各详情页同一种描述列表 -->
        <XhDescriptionsRoot :columns="4" variant="outline" size="sm">
          <XhDescriptionsItem>
            <XhDescriptionsLabel>{{ t('workflow.approvals.col_status') }}</XhDescriptionsLabel>
            <XhDescriptionsValue>
              <span class="inline-flex items-center gap-1">
                <XhTagRoot variant="subtle" :tone="instanceStatusTone(detail.status)" size="sm">
                  <XhTagLabel>{{ instanceStatusLabel(t, detail.status) }}</XhTagLabel>
                </XhTagRoot>
                <XhTagRoot v-if="detail.outcome" variant="subtle" :tone="outcomeTone(detail.outcome)" size="sm">
                  <XhTagLabel>{{ outcomeLabel(t, detail.outcome) }}</XhTagLabel>
                </XhTagRoot>
              </span>
            </XhDescriptionsValue>
          </XhDescriptionsItem>
          <XhDescriptionsItem>
            <XhDescriptionsLabel>{{ t('workflow.approvals.col_business') }}</XhDescriptionsLabel>
            <XhDescriptionsValue>{{ detail.business ? t(detail.business.nameKey) : detail.definitionDisplayName }}</XhDescriptionsValue>
          </XhDescriptionsItem>
          <XhDescriptionsItem>
            <XhDescriptionsLabel>{{ t('workflow.approvals.col_starter') }}</XhDescriptionsLabel>
            <XhDescriptionsValue>{{ detail.starterName || detail.starterId || '-' }}</XhDescriptionsValue>
          </XhDescriptionsItem>
          <XhDescriptionsItem>
            <XhDescriptionsLabel>{{ t('workflow.approvals.col_started_time') }}</XhDescriptionsLabel>
            <XhDescriptionsValue>{{ formatDate(detail.startedAt ?? detail.createdAt) }}</XhDescriptionsValue>
          </XhDescriptionsItem>
          <XhDescriptionsItem v-if="detail.faultMessage" :span="4">
            <XhDescriptionsLabel>{{ t('workflow.approvals.col_fault') }}</XhDescriptionsLabel>
            <XhDescriptionsValue>
              <span class="text-destructive">{{ detail.faultMessage }}</span>
            </XhDescriptionsValue>
          </XhDescriptionsItem>
        </XhDescriptionsRoot>

        <!-- 业务单据 -->
        <section class="flex flex-col gap-2" :aria-label="t('workflow.approvals.section_form')">
          <XhSeparator>{{ t('workflow.approvals.section_form') }}</XhSeparator>
          <template v-if="detail.business">
            <component
              :is="formComponent"
              v-if="formComponent && formData !== null"
              ref="formRef"
              :business-id="detail.business.businessId"
              :data="formData"
              :mode="detail.task ? 'approve' : 'view'"
              :node-id="detail.task?.nodeId ?? null"
            />
            <p v-else-if="formData === null" class="m-0 text-sm text-muted-foreground">
              {{ t('workflow.approvals.form_missing') }}
            </p>
            <template v-else>
              <p class="m-0 text-sm text-muted-foreground">
                {{ t('workflow.approvals.form_component_missing', { path: detail.business.formComponent }) }}
              </p>
              <XJsonBlock :raw="detail.business.data" :default-expanded-depth="2" max-height="16rem" />
            </template>
          </template>
          <ApprovalFormPanel
            v-else
            ref="approvalFormRef"
            :instance-id="detail.instanceId"
            :task-id="detail.task?.taskId ?? null"
          >
            <template #fallback>
              <p class="m-0 text-sm text-muted-foreground">
                {{ t('workflow.approvals.no_business', { code: detail.definitionName }) }}
              </p>
              <XJsonBlock v-if="taskFormJson" :raw="taskFormJson" :default-expanded-depth="2" max-height="16rem" />
            </template>
          </ApprovalFormPanel>
        </section>

        <!-- 办理 -->
        <section v-if="detail.task" ref="handleSection" class="flex flex-col gap-2" :aria-label="t('workflow.approvals.section_handle')">
          <XhSeparator>{{ t('workflow.approvals.section_handle') }} · {{ detail.task.nodeName }}</XhSeparator>
          <XhFieldRoot>
            <div class="flex items-center justify-between gap-2">
              <XhFieldLabel>{{ t('workflow.approvals.comment') }}</XhFieldLabel>
              <ApprovalOpinionPicker v-model:comment="comment" />
            </div>
            <XhFieldControl>
              <XInput
                v-model:value="comment"
                type="textarea"
                :autosize="{ minRows: 2, maxRows: 5 }"
                :placeholder="t('workflow.approvals.comment_placeholder')"
              />
            </XhFieldControl>
          </XhFieldRoot>

          <div v-if="mode === 'transfer'" class="flex flex-col gap-2">
            <XhFieldRoot :invalid="handleFieldErrors.invalid('transferTarget')" required>
              <XhFieldLabel>{{ t('workflow.approvals.transfer_target') }}</XhFieldLabel>
              <XhFieldControl>
                <WorkflowUserPicker
                  :value="transferTarget"
                  :placeholder="t('workflow.approvals.user_placeholder')"
                  @update:value="(value: string | string[] | null) => transferTarget = Array.isArray(value) ? (value[0] ?? null) : value"
                />
              </XhFieldControl>
              <XhFieldErrorText>{{ handleFieldErrors.error('transferTarget') }}</XhFieldErrorText>
            </XhFieldRoot>
            <div class="flex justify-end gap-2">
              <XhButton variant="subtle" size="sm" :disabled="submitting" @click="mode = 'none'">
                {{ t('workflow.approvals.btn_back') }}
              </XhButton>
              <XhButton size="sm" :loading="submitting" @click="transfer">
                {{ t('workflow.approvals.btn_confirm_transfer') }}
              </XhButton>
            </div>
          </div>

          <div v-else-if="mode === 'addSign'" class="flex flex-col gap-2">
            <XhFieldRoot :invalid="handleFieldErrors.invalid('addSignUsers')" required>
              <XhFieldLabel>{{ t('workflow.approvals.add_sign_users') }}</XhFieldLabel>
              <XhFieldControl>
                <WorkflowUserPicker
                  multiple
                  :value="addSignUsers"
                  :placeholder="t('workflow.approvals.user_placeholder')"
                  @update:value="(value: string | string[] | null) => addSignUsers = Array.isArray(value) ? value : (value ? [value] : [])"
                />
              </XhFieldControl>
              <XhFieldErrorText>{{ handleFieldErrors.error('addSignUsers') }}</XhFieldErrorText>
            </XhFieldRoot>
            <div class="flex justify-end gap-2">
              <XhButton variant="subtle" size="sm" :disabled="submitting" @click="mode = 'none'">
                {{ t('workflow.approvals.btn_back') }}
              </XhButton>
              <XhButton size="sm" :loading="submitting" @click="addSign">
                {{ t('workflow.approvals.btn_confirm_add_sign') }}
              </XhButton>
            </div>
          </div>

          <div v-else-if="mode === 'removeSign'" class="flex flex-col gap-2">
            <XhFieldRoot :invalid="handleFieldErrors.invalid('removeSignUsers')" required>
              <XhFieldLabel>{{ t('workflow.approvals.remove_sign_users') }}</XhFieldLabel>
              <XhFieldControl>
                <XSelect
                  multiple
                  :value="removeSignUsers"
                  :options="removableOptions"
                  :placeholder="t('workflow.approvals.user_placeholder')"
                  @update:value="(value: string | number | Array<string | number> | null) => removeSignUsers = Array.isArray(value) ? value.map(String) : (value ? [String(value)] : [])"
                />
              </XhFieldControl>
              <XhFieldErrorText>{{ handleFieldErrors.error('removeSignUsers') }}</XhFieldErrorText>
            </XhFieldRoot>
            <div class="flex justify-end gap-2">
              <XhButton variant="subtle" size="sm" :disabled="submitting" @click="mode = 'none'">
                {{ t('workflow.approvals.btn_back') }}
              </XhButton>
              <XhButton tone="warning" size="sm" :loading="submitting" @click="removeSign">
                {{ t('workflow.approvals.btn_confirm_remove_sign') }}
              </XhButton>
            </div>
          </div>

          <ApprovalReturnForm
            v-else-if="mode === 'return'"
            :task="detail.task"
            :comment="comment"
            @back="mode = 'none'"
            @done="finish"
          />

          <!-- 退回给发起人的待办：改过单据后重新提交，没有别的办理方式 -->
          <div v-else-if="detail.task.resubmit" class="flex flex-wrap items-center gap-2">
            <p class="m-0 flex-1 text-sm text-muted-foreground">
              {{ t('workflow.approvals.resubmit_hint') }}
            </p>
            <XhButton size="sm" :loading="submitting" @click="resubmit">
              {{ t('workflow.approvals.btn_resubmit') }}
            </XhButton>
          </div>

          <div v-else class="flex flex-wrap items-center gap-2">
            <XhButton
              v-for="outcome in outcomes"
              :key="outcome"
              size="sm"
              :tone="outcome === 'approved' ? 'success' : outcome === 'rejected' ? 'danger' : 'brand'"
              :variant="outcome === 'approved' || outcome === 'rejected' ? 'solid' : 'outline'"
              :loading="submitting"
              @click="complete(outcome)"
            >
              {{ outcome === 'approved' ? t('workflow.approvals.btn_approve') : outcome === 'rejected' ? t('workflow.approvals.btn_reject') : outcome }}
            </XhButton>
            <span class="flex-1" />
            <XhButton v-if="canReturn(detail.task)" variant="subtle" size="sm" :disabled="submitting" @click="mode = 'return'">
              {{ t('workflow.approvals.btn_return') }}
            </XhButton>
            <XhButton variant="subtle" size="sm" :disabled="submitting" @click="mode = 'transfer'">
              {{ t('workflow.approvals.btn_transfer') }}
            </XhButton>
            <XhButton variant="subtle" size="sm" :disabled="submitting" @click="mode = 'addSign'">
              {{ t('workflow.approvals.btn_add_sign') }}
            </XhButton>
            <XhButton v-if="removableOptions.length > 0" variant="subtle" size="sm" :disabled="submitting" @click="mode = 'removeSign'">
              {{ t('workflow.approvals.btn_remove_sign') }}
            </XhButton>
          </div>
        </section>

        <!-- 催办与撤回（发起人、流程进行中），撤销自己的审批意见（办过的人、下一步还没人办理） -->
        <section v-if="detail.canWithdraw || detail.canUrge || detail.canRevoke" class="flex items-center justify-end gap-2">
          <XInput
            v-if="detail.canWithdraw"
            v-model:value="withdrawReason"
            class="flex-1"
            size="sm"
            :aria-label="t('workflow.approvals.withdraw_reason')"
            :placeholder="t('workflow.approvals.withdraw_reason')"
          />
          <XPopconfirm v-if="detail.canRevoke" :title="t('workflow.approvals.revoke_confirm')" @confirm="revoke">
            <template #trigger>
              <XhButton tone="warning" variant="outline" size="sm" :loading="submitting">
                {{ t('workflow.approvals.btn_revoke') }}
              </XhButton>
            </template>
          </XPopconfirm>
          <XPopconfirm v-if="detail.canUrge" :title="t('workflow.approvals.urge_confirm')" @confirm="urge">
            <template #trigger>
              <XhButton variant="outline" size="sm" :loading="submitting">
                {{ t('workflow.approvals.btn_urge') }}
              </XhButton>
            </template>
          </XPopconfirm>
          <XPopconfirm v-if="detail.canWithdraw" :title="t('workflow.approvals.withdraw_confirm')" @confirm="withdraw">
            <template #trigger>
              <XhButton tone="danger" variant="outline" size="sm" :loading="submitting">
                {{ t('workflow.approvals.btn_withdraw') }}
              </XhButton>
            </template>
          </XPopconfirm>
        </section>

        <!-- 审批流程：只读竖向步骤条；被驳回、出错的步用叉号，不只靠颜色 -->
        <section class="flex flex-col gap-2" :aria-label="t('workflow.approvals.section_timeline')">
          <XhSeparator>{{ t('workflow.approvals.section_timeline') }}</XhSeparator>
          <XhStepsRoot
            :count="approvalSteps.steps.length"
            :value="approvalSteps.value"
            :tones="stepTones"
            orientation="vertical"
            size="sm"
            read-only
            :translations="{ list: t('workflow.approvals.section_timeline') }"
          >
            <XhStepsList>
              <XhStepsItem v-for="(step, index) in approvalSteps.steps" :key="step.key" :value="index">
                <XhStepsTrigger>
                  <XhStepsIndicator>
                    <Icon v-if="step.tone === 'danger'" icon="lucide:x" />
                    <template v-else-if="index >= approvalSteps.value">
                      {{ index + 1 }}
                    </template>
                  </XhStepsIndicator>
                  <XhStepsTitle>{{ step.title }}</XhStepsTitle>
                  <XhStepsDescription v-if="step.lines.length || step.time">
                    <span v-for="(line, lineIndex) in step.lines" :key="lineIndex" class="block whitespace-pre-wrap">{{ line }}</span>
                    <time v-if="step.time" class="block" :datetime="step.time">{{ formatDate(step.time) }}</time>
                  </XhStepsDescription>
                </XhStepsTrigger>
                <XhStepsSeparator />
              </XhStepsItem>
            </XhStepsList>
          </XhStepsRoot>
        </section>
      </div>
    </XhDrawerContent>
  </XhDrawerRoot>
</template>
