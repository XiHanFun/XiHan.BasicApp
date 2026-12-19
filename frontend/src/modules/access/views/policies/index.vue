<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { ConditionAttribute } from '../roles/permission-condition'
import type { AccessPolicyAction, AccessPolicyConditionInput, AccessPolicyRateLimitPartition, AccessPolicyRow, AccessPolicyTemplate, ConditionGroupModel } from './access-policy'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhButton, XhButtonLabel, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, Icon, renderTag, SchemaPage, statusConfirmText, XDatePicker, XEditModal, XFieldLabel, XInput, XNumberInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { policies as policiesApi } from '~/contracts'
import { usePermission } from '~/hooks'
import { useAuthStore } from '~/stores'
import { formatDate } from '~/utils'
import { describeCondition } from '../roles/condition-labels'
import {
  ACCESS_POLICY_ACTIONS,
  ACCESS_POLICY_PHASES,
  ACCESS_POLICY_RATE_LIMIT_PARTITIONS,
  ACCESS_POLICY_STATUSES,
  accessPolicyProblems,
  accessPolicyResource,
  actionLabel,
  actionTone,
  codeFromTemplate,
  conditionsProblem,
  MAX_RATE_LIMIT_PERIOD_SECONDS,
  MAX_RATE_LIMIT_PERMITS,
  partitionLabel,
  phaseLabel,
  rateLimitProblems,
  rateLimitText,
  statusLabel,
  templateText,
  toConditions,
  toGroups,
  usesPlaceholderNetwork,
} from './access-policy'
import AccessPolicyConditionEditor from './components/AccessPolicyConditionEditor.vue'
import AccessPolicyTrialDrawer from './components/AccessPolicyTrialDrawer.vue'
import LoginBanDrawer from './components/LoginBanDrawer.vue'

defineOptions({ name: 'AccessPoliciesView' })

const { t } = useI18n()
const auth = useAuthStore()
const { hasPermission } = usePermission()
const resource = accessPolicyResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
const isPlatform = computed(() => auth.tenantId === null)
const catalog = ref<ConditionAttribute[]>([])
/** 自动封禁抽屉（只在平台） */
const bansVisible = ref(false)

/** 重新取列表 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 取条件属性目录，取过就不再取；取不到返回 false */
async function ensureCatalog(): Promise<boolean> {
  if (catalog.value.length > 0)
    return true
  try {
    catalog.value = [
      ...(await policiesApi.attributes({})).items,
    ]
    return true
  }
  catch (error) {
    toast.danger((error as Error).message || t('access.policies.msg_load_attributes_failed'))
    return false
  }
}

/** SchemaPage 的行类型是宽的，回调里按本页的行类型取用 */
const asRow = (row: object) => row as AccessPolicyRow

const actionOptions = computed<SelectOption[]>(() => ACCESS_POLICY_ACTIONS.map(action => ({
  label: actionLabel(t, action),
  value: action,
})))
const statusOptions = computed<SelectOption[]>(() => ACCESS_POLICY_STATUSES.map(status => ({
  label: statusLabel(t, status),
  value: status,
})))
const phaseOptions = computed<SelectOption[]>(() => ACCESS_POLICY_PHASES.map(phase => ({
  label: phaseLabel(t, phase),
  value: phase,
})))

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('access.policies.fields.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('access.policies.keyword_placeholder'),
    width: 240,
    order: 0,
  },
  {
    key: 'code',
    title: t('access.policies.fields.code'),
    dataType: 'string',
    sortable: true,
    minWidth: 190,
    order: 1,
  },
  {
    key: 'name',
    title: t('access.policies.fields.name'),
    dataType: 'string',
    sortable: true,
    minWidth: 180,
    order: 2,
  },
  {
    key: 'action',
    title: t('access.policies.fields.action'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    sortable: true,
    options: actionOptions.value,
    searchPlaceholder: t('access.policies.action_placeholder'),
    width: 100,
    order: 3,
    render: row => renderTag(actionLabel(t, asRow(row).action), actionTone(asRow(row).action)),
  },
  {
    key: 'phase',
    title: t('access.policies.fields.phase'),
    dataType: 'enum',
    options: phaseOptions.value,
    width: 110,
    order: 4,
    render: row => phaseLabel(t, asRow(row).phase),
  },
  {
    key: 'priority',
    title: t('access.policies.fields.priority'),
    dataType: 'number',
    sortable: true,
    width: 88,
    order: 5,
  },
  {
    key: 'status',
    title: t('access.policies.fields.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    sortable: true,
    options: statusOptions.value,
    searchPlaceholder: t('access.policies.status_placeholder'),
    width: 88,
    order: 6,
    render: row => renderTag(statusLabel(t, asRow(row).status), asRow(row).status === 'Active'
      ? 'success'
      : 'neutral'),
  },
  {
    key: 'isEffective',
    title: t('access.policies.fields.is_effective'),
    dataType: 'boolean',
    width: 92,
    order: 7,
    render: row => renderTag(asRow(row).isEffective
      ? t('access.policies.effective_yes')
      : t('access.policies.effective_no'), asRow(row).isEffective
      ? 'success'
      : 'neutral'),
  },
  {
    key: 'conditionCount',
    title: t('access.policies.fields.condition_count'),
    dataType: 'number',
    width: 88,
    order: 8,
    render: row => String(asRow(row).conditions.length),
  },
  {
    key: 'effectiveAt',
    title: t('access.policies.fields.effective_at'),
    dataType: 'datetime',
    minWidth: 170,
    order: 9,
  },
  {
    key: 'expiresAt',
    title: t('access.policies.fields.expires_at'),
    dataType: 'datetime',
    minWidth: 170,
    order: 10,
  },
  {
    key: 'description',
    title: t('access.policies.fields.description'),
    dataType: 'string',
    minWidth: 220,
    order: 11,
  },
  {
    key: 'modifiedAt',
    title: t('access.policies.fields.modified_at'),
    dataType: 'datetime',
    sortable: true,
    minWidth: 170,
    order: 12,
  },
])

/** 改动作的行操作：已经是这个动作的行不显示，点了先确认 */
function switchAction(key: string, title: string, icon: string, action: AccessPolicyAction, confirmKey: (name: string) => string) {
  return {
    key,
    title,
    scope: 'row' as const,
    icon,
    tone: action === 'Deny'
      ? 'warning' as const
      : undefined,
    confirm: true,
    confirmText: (row: object) => confirmKey(asRow(row).name),
    permission: 'access.policies.update',
    visible: (row: object) => asRow(row).action !== action,
  }
}

const schema = computed<PageSchema>(() => ({
  pageCode: 'access.policies',
  pageName: t('access.policies.title'),
  batchRemovable: true,
  removePermission: 'access.policies.delete',
  statusPermission: 'access.policies.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('access.policies.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'access.policies.create',
    },
    {
      key: 'from-template',
      title: t('access.policies.actions.from_template'),
      scope: 'page',
      icon: 'lucide:layout-template',
      permission: 'access.policies.create',
    },
    // 登录失败自动封禁只在平台
    ...(isPlatform.value
      ? [
          {
            key: 'bans',
            title: t('access.policies.actions.bans'),
            scope: 'page' as const,
            icon: 'lucide:ban',
            permission: 'access.login-bans.read',
          },
        ]
      : []),
    {
      key: 'view',
      title: t('access.policies.actions.view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'access.policies.update',
    },
    {
      key: 'trial',
      title: t('access.policies.actions.trial'),
      scope: 'row',
      icon: 'lucide:flask-conical',
      permission: 'access.policies.trial',
    },
    switchAction('enable-blocking', t('access.policies.actions.enable_blocking'), 'lucide:shield-x', 'Deny', name => t('access.policies.confirm_enable_blocking', { name })),
    switchAction('set-allow', t('access.policies.actions.set_allow'), 'lucide:shield-check', 'Allow', name => t('access.policies.confirm_set_allow', { name })),
    switchAction('set-log-only', t('access.policies.actions.set_log_only'), 'lucide:notebook-pen', 'LogOnly', name => t('access.policies.confirm_set_log_only', { name })),
    {
      key: 'set-rate-limit',
      title: t('access.policies.actions.set_rate_limit'),
      scope: 'row',
      icon: 'lucide:gauge',
      permission: 'access.policies.update',
    },
    {
      key: 'toggle',
      title: t('access.policies.actions.toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Active', asRow(row).name),
      permission: 'access.policies.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      permission: 'access.policies.delete',
    },
  ],
}))

/** 操作钮的分发；行操作要带着行才做 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      void openCreate(null)
      break
    case 'from-template':
      void openTemplates()
      break
    case 'bans':
      bansVisible.value = true
      break
    case 'view':
      if (row)
        void openDetail(row)
      break
    case 'edit':
      if (row)
        void openEdit(row)
      break
    case 'trial':
      if (row) {
        openTrial({
          title: row.name,
          policyId: row.id,
          conditions: null,
          action: row.action,
        })
      }
      break
    case 'enable-blocking':
      if (row)
        void changeAction(row, 'Deny')
      break
    case 'set-allow':
      if (row)
        void changeAction(row, 'Allow')
      break
    case 'set-log-only':
      if (row)
        void changeAction(row, 'LogOnly')
      break
    case 'set-rate-limit':
      if (row)
        openRateLimit(row)
      break
    case 'toggle':
      if (row)
        void toggleStatus(row)
      break
    case 'delete':
      if (row)
        void removeRow(row)
      break
  }
}

// ── 详情 ────────────────────────────────────────────────────────
const detailVisible = ref(false)
const detail = ref<AccessPolicyRow | null>(null)

/** 取这条策略的完整内容，取到了才打开详情 */
async function openDetail(row: AccessPolicyRow) {
  try {
    detail.value = await policiesApi.get({ id: row.id })
    detailVisible.value = true
  }
  catch (error) {
    toast.danger((error as Error).message || t('access.policies.msg_load_detail_failed'))
  }
}

// ── 模板 ────────────────────────────────────────────────────────
const templatesVisible = ref(false)
const templates = ref<AccessPolicyTemplate[]>([])

/** 打开模板列表，模板取过就不再取 */
async function openTemplates() {
  try {
    if (templates.value.length === 0) {
      templates.value = [
        ...(await policiesApi.templates({})).items,
      ]
    }
    templatesVisible.value = true
  }
  catch (error) {
    toast.danger((error as Error).message || t('access.policies.msg_load_templates_failed'))
  }
}

/** 用模板新建：关掉模板列表，内容带进新建弹窗 */
function useTemplate(template: AccessPolicyTemplate) {
  templatesVisible.value = false
  void openCreate(template)
}

// ── 新建 / 编辑 ─────────────────────────────────────────────────
interface PolicyFormModel {
  id: null | string
  code: string
  name: string
  description: string
  priority: null | number
  effectiveAt: null | number
  expiresAt: null | number
  templateCode: null | string
  remark: string
}

/** 新建时的缺省值 */
function emptyForm(): PolicyFormModel {
  return {
    id: null,
    code: '',
    name: '',
    description: '',
    priority: 100,
    effectiveAt: null,
    expiresAt: null,
    templateCode: null,
    remark: '',
  }
}

const modalVisible = ref(false)
const submitting = ref(false)
const form = reactive<PolicyFormModel>(emptyForm())
const groups = ref<ConditionGroupModel[]>([])
const modalTitle = computed(() => (form.id
  ? t('access.policies.edit_title')
  : t('access.policies.create_title')))
const draftConditions = computed(() => toConditions(groups.value, catalog.value))
const placeholderNetwork = computed(() => usesPlaceholderNetwork(draftConditions.value))
/** 条件编辑在表单外、同在对话框正文里：从正文里找第一个出错的控件 */
const editRoot = () => document.getElementById(editFormId)?.parentElement
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => accessPolicyProblems(t, form, groups.value, catalog.value),
  root: editRoot,
})
/** 试运行草稿只要条件填完 */
const draftErrors = useFieldErrors({
  validate: () => ({
    conditions: conditionsProblem(t, groups.value, catalog.value),
  }),
  root: editRoot,
})
const conditionsError = computed(() => fieldErrors.error('conditions') ?? draftErrors.error('conditions'))

/** 保存与试运行草稿的校验错误一起清掉 */
function clearFieldErrors() {
  fieldErrors.clear()
  draftErrors.clear()
}

/** 打开新建弹窗；从模板来的带出编码、名称、说明、优先级与条件 */
async function openCreate(template: AccessPolicyTemplate | null) {
  // 编辑条件要靠属性目录，取不到就不开弹窗
  if (!await ensureCatalog())
    return
  const text = template
    ? templateText(t, template)
    : null
  Object.assign(form, emptyForm(), template && text
    ? {
        code: codeFromTemplate(template.code),
        name: text.name,
        description: text.description,
        priority: template.priority,
        templateCode: template.code,
      }
    : {})
  groups.value = toGroups(template?.conditions ?? [], catalog.value)
  clearFieldErrors()
  modalVisible.value = true
}

/** 打开编辑弹窗，按 ID 取最新内容回填 */
async function openEdit(row: AccessPolicyRow) {
  if (!await ensureCatalog())
    return
  try {
    const current = await policiesApi.get({ id: row.id })
    Object.assign(form, {
      id: current.id,
      code: current.code,
      name: current.name,
      description: current.description ?? '',
      priority: current.priority,
      effectiveAt: current.effectiveAt
        ? new Date(current.effectiveAt).getTime()
        : null,
      expiresAt: current.expiresAt
        ? new Date(current.expiresAt).getTime()
        : null,
      templateCode: current.templateCode ?? null,
      remark: current.remark ?? '',
    })
    groups.value = toGroups(current.conditions, catalog.value)
    clearFieldErrors()
    modalVisible.value = true
  }
  catch (error) {
    toast.danger((error as Error).message || t('access.policies.msg_load_detail_failed'))
  }
}

/** 保存策略的内容；动作不在这里改，新建的先只记录，拦截要另外启用 */
async function onSubmit() {
  if (!fieldErrors.check())
    return
  const shared = {
    code: form.code.trim(),
    name: form.name.trim(),
    description: form.description.trim() || null,
    priority: form.priority ?? 100,
    effectiveAt: form.effectiveAt != null
      ? new Date(form.effectiveAt).toISOString()
      : null,
    expiresAt: form.expiresAt != null
      ? new Date(form.expiresAt).toISOString()
      : null,
    templateCode: form.templateCode,
    remark: form.remark.trim() || null,
    conditions: draftConditions.value,
  }
  submitting.value = true
  try {
    if (form.id)
      await policiesApi.update({ id: form.id, ...shared })
    else
      await policiesApi.create(shared)
    toast.success(t('common.messages.save_success'))
    modalVisible.value = false
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
  finally {
    submitting.value = false
  }
}

// ── 试运行 ──────────────────────────────────────────────────────
const trialVisible = ref(false)
const trialTarget = ref<{ title: string, policyId: null | string, conditions: AccessPolicyConditionInput[] | null, action: AccessPolicyAction }>({
  title: '',
  policyId: null,
  conditions: null,
  action: 'LogOnly',
})

/** 打开试运行抽屉，对象是已保存的策略或条件草稿 */
function openTrial(target: typeof trialTarget.value) {
  trialTarget.value = target
  trialVisible.value = true
}

/** 草稿按拒绝来试：结果说的是启用拦截后会不会拦下 */
function trialDraft() {
  if (!draftErrors.check())
    return
  openTrial({
    title: form.name.trim() || t('access.policies.draft'),
    policyId: null,
    conditions: draftConditions.value,
    action: 'Deny',
  })
}

// ── 改动作 / 启停 / 删除 ────────────────────────────────────────
/** 把策略的动作改成拦截、放行或只记录；改限流要填额度，走下面的弹窗 */
async function changeAction(row: AccessPolicyRow, action: AccessPolicyAction) {
  try {
    await policiesApi.setAction({ id: row.id, action })
    toast.success(t('access.policies.msg_action_changed'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
}

// ── 限流额度 ─────────────────────────────────────────────────────
const rateLimitFormId = useId()
const rateLimitVisible = ref(false)
const rateLimitSaving = ref(false)
const rateLimitForm = reactive<{ id: string, name: string, permits: null | number, periodSeconds: null | number, partitionBy: AccessPolicyRateLimitPartition }>({
  id: '',
  name: '',
  permits: 100,
  periodSeconds: 60,
  partitionBy: 'Address',
})
const partitionOptions = computed<SelectOption[]>(() => ACCESS_POLICY_RATE_LIMIT_PARTITIONS.map(partition => ({
  label: partitionLabel(t, partition),
  value: partition,
})))
const rateLimitErrors = useFieldErrors({
  validate: () => rateLimitProblems(t, rateLimitForm),
  root: rateLimitFormId,
})

/** 打开限流设置，带出现有额度；没设过的给缺省值 */
function openRateLimit(row: AccessPolicyRow) {
  rateLimitForm.id = row.id
  rateLimitForm.name = row.name
  rateLimitForm.permits = row.rateLimit?.permits ?? 100
  rateLimitForm.periodSeconds = row.rateLimit?.periodSeconds ?? 60
  rateLimitForm.partitionBy = row.rateLimit?.partitionBy ?? 'Address'
  rateLimitErrors.clear()
  rateLimitVisible.value = true
}

/** 保存限流额度，同时把策略的动作改成限流 */
async function onSubmitRateLimit() {
  // 两项为空已由校验报在字段下方，后两个判断只为收窄类型
  if (!rateLimitErrors.check() || rateLimitForm.permits == null || rateLimitForm.periodSeconds == null)
    return
  rateLimitSaving.value = true
  try {
    await policiesApi.setAction({
      id: rateLimitForm.id,
      action: 'RateLimit',
      rateLimit: { permits: rateLimitForm.permits, periodSeconds: rateLimitForm.periodSeconds, partitionBy: rateLimitForm.partitionBy },
    })
    toast.success(t('access.policies.msg_action_changed'))
    rateLimitVisible.value = false
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
  finally {
    rateLimitSaving.value = false
  }
}

/** 启用或停用策略 */
async function toggleStatus(row: AccessPolicyRow) {
  try {
    await resource.updateStatus?.(row.id, row.status !== 'Active')
    toast.success(t('common.messages.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.status_failed'))
  }
}

/** 删除策略；确认框由行操作弹出 */
async function removeRow(row: AccessPolicyRow) {
  try {
    await resource.remove?.(row.id)
    toast.success(t('common.messages.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.delete_failed'))
  }
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 详情 -->
    <XhDrawerRoot v-model:open="detailVisible" placement="right">
      <XhDrawerContent class="w-4xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ detail?.name }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody v-if="detail" class="xh-overlay-body policy-detail">
          <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.code') }}</XhDescriptionsLabel>
              <XhDescriptionsValue><code>{{ detail.code }}</code></XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.action') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ actionLabel(t, detail.action) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="detail.rateLimit">
              <XhDescriptionsLabel>{{ t('access.policies.fields.rate_limit') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ rateLimitText(t, detail.rateLimit) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.phase') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ phaseLabel(t, detail.phase) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.priority') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.priority }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ statusLabel(t, detail.status) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.is_effective') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.isEffective ? t('access.policies.effective_yes') : t('access.policies.effective_no') }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.effective_range') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.effectiveAt ? formatDate(detail.effectiveAt) : '-' }} ~ {{ detail.expiresAt ? formatDate(detail.expiresAt) : '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.template') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.templateCode || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.description') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.description || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.policies.fields.remark') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.remark || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <table class="xh-detail-table">
            <caption class="policy-detail__caption">
              {{ t('access.policies.editor.title') }}
            </caption>
            <thead>
              <tr>
                <th>{{ t('access.policies.fields.group') }}</th>
                <th>{{ t('access.policies.fields.condition') }}</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="(condition, index) in detail.conditions" :key="index">
                <td>{{ condition.groupNo + 1 }}</td>
                <td>{{ describeCondition(t, condition) }} <code class="policy-detail__muted">{{ condition.attributeName }}</code></td>
              </tr>
            </tbody>
          </table>
        </XhDrawerBody>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 从模板新建 -->
    <XhDrawerRoot v-model:open="templatesVisible" placement="right">
      <XhDrawerContent class="w-3xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('access.policies.template_title') }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body policy-templates">
          <p class="policy-templates__tip">
            {{ t('access.policies.template_tip') }}
          </p>
          <article v-for="template in templates" :key="template.code" class="policy-template">
            <header class="policy-template__head">
              <span class="policy-template__name">{{ templateText(t, template).name }}</span>
              <XhTagRoot variant="subtle" size="sm" :tone="actionTone(template.action)">
                <XhTagLabel>{{ t('access.policies.template_suggested', { action: actionLabel(t, template.action) }) }}</XhTagLabel>
              </XhTagRoot>
              <XhTagRoot variant="outline" size="sm">
                <XhTagLabel>{{ phaseLabel(t, template.phase) }}</XhTagLabel>
              </XhTagRoot>
            </header>
            <p class="policy-template__description">
              {{ templateText(t, template).description }}
            </p>
            <div>
              <XhButton variant="subtle" size="sm" tone="brand" @click="useTemplate(template)">
                <XhButtonLabel>{{ t('access.policies.template_use') }}</XhButtonLabel>
              </XhButton>
            </div>
          </article>
        </XhDrawerBody>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 新建 / 编辑 -->
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitting" :form-id="editFormId" :width="1080">
      <XhAlertRoot v-if="!form.id" tone="info" variant="subtle" class="policy-form__alert">
        <XhAlertIndicator>
          <Icon icon="lucide:info" width="16" />
        </XhAlertIndicator>
        <XhAlertContent>
          <XhAlertDescription>{{ t('access.policies.hint_log_only') }}</XhAlertDescription>
        </XhAlertContent>
      </XhAlertRoot>
      <XhAlertRoot v-if="placeholderNetwork" tone="warning" variant="subtle" class="policy-form__alert">
        <XhAlertIndicator>
          <Icon icon="lucide:triangle-alert" width="16" />
        </XhAlertIndicator>
        <XhAlertContent>
          <XhAlertDescription>{{ t('access.policies.hint_placeholder_network') }}</XhAlertDescription>
        </XhAlertContent>
      </XhAlertRoot>
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="access-policy-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('code')" required>
          <XhFieldLabel>{{ t('access.policies.fields.code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.code" name="code" clearable :disabled="Boolean(form.id)" :max-length="100" :placeholder="t('access.policies.ph_code')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('access.policies.fields.name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" name="name" clearable :max-length="200" :placeholder="t('access.policies.ph_name')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('access.policies.fields.priority') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.priority" name="priority" :min="0" :max="100000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('access.policies.fields.template') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput :value="form.templateCode ?? '-'" name="templateCode" disabled />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('access.policies.fields.effective_at') }}</XhFieldLabel>
          <XhFieldControl>
            <XDatePicker v-model:value="form.effectiveAt" clearable show-time />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('expiresAt')">
          <XhFieldLabel>{{ t('access.policies.fields.expires_at') }}</XhFieldLabel>
          <XhFieldControl>
            <XDatePicker v-model:value="form.expiresAt" clearable show-time />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('expiresAt') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('access.policies.fields.description') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.description" name="description" clearable type="textarea" :rows="2" :max-length="1000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('access.policies.fields.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable :max-length="500" :placeholder="t('access.policies.ph_remark')" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
      <AccessPolicyConditionEditor v-model:groups="groups" :catalog="catalog" :platform="isPlatform" :error="conditionsError" />
      <div v-if="hasPermission('access.policies.trial')" class="policy-form__trial">
        <XhButton variant="outline" size="sm" @click="trialDraft">
          <XhButtonLabel>{{ t('access.policies.trial_draft') }}</XhButtonLabel>
        </XhButton>
      </div>
    </XEditModal>

    <XEditModal
      v-model:show="rateLimitVisible"
      :title="t('access.policies.rate_limit.title', { name: rateLimitForm.name })"
      :loading="rateLimitSaving"
      :form-id="rateLimitFormId"
    >
      <XhFormRoot :id="rateLimitFormId" class="xh-edit-form-grid" data-testid="policy-rate-limit-form" @submit.prevent="onSubmitRateLimit">
        <XhFieldRoot :invalid="rateLimitErrors.invalid('permits')" required>
          <XFieldLabel :help="t('access.policies.rate_limit.help_permits')">
            {{ t('access.policies.rate_limit.permits') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="rateLimitForm.permits" name="permits" :min="1" :max="MAX_RATE_LIMIT_PERMITS" />
          </XhFieldControl>
          <XhFieldErrorText>{{ rateLimitErrors.error('permits') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="rateLimitErrors.invalid('periodSeconds')" required>
          <XFieldLabel :help="t('access.policies.rate_limit.help_period')">
            {{ t('access.policies.rate_limit.period') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="rateLimitForm.periodSeconds" name="periodSeconds" :min="1" :max="MAX_RATE_LIMIT_PERIOD_SECONDS" />
          </XhFieldControl>
          <XhFieldErrorText>{{ rateLimitErrors.error('periodSeconds') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot required>
          <XFieldLabel :help="t('access.policies.rate_limit.help_partition')">
            {{ t('access.policies.rate_limit.partition') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="rateLimitForm.partitionBy" name="partitionBy" :options="partitionOptions" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <AccessPolicyTrialDrawer
      v-model:open="trialVisible"
      :title="trialTarget.title"
      :policy-id="trialTarget.policyId"
      :conditions="trialTarget.conditions"
      :action="trialTarget.action"
    />
    <LoginBanDrawer v-if="isPlatform" v-model:open="bansVisible" :can-lift="hasPermission('access.login-bans.lift')" />
  </SchemaPage>
</template>

<style scoped>
.policy-detail,
.policy-templates {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.policy-detail__caption {
  padding-block-end: var(--xh-space-1);
  font-weight: var(--xh-font-weight-medium);
  text-align: start;
}

.policy-detail__muted,
.policy-templates__tip,
.policy-template__description {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.policy-template {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
  padding: var(--xh-space-3);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-inset);
}

.policy-template__head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-2);
}

.policy-template__name {
  font-weight: var(--xh-font-weight-medium);
}

.policy-form__alert {
  margin-block-end: var(--xh-space-2);
}

.policy-form__trial {
  display: flex;
  justify-content: flex-end;
  margin-block-start: var(--xh-space-2);
}
</style>
