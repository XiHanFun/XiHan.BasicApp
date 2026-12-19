<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { ConditionGroupModel } from '../policies/access-policy'
import type { ConditionAttribute } from '../roles/permission-condition'
import type { ConstraintItemModel, ConstraintRuleRow, ConstraintTargetType, ConstraintType, ConstraintViolationAction } from './constraint-rule'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import type { SelectOption } from '~/types'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot } from '@xihan-ui/vue'
import { computed, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, Icon, renderTag, SchemaPage, statusConfirmText, XCombobox, XDatePicker, XEditModal, XFieldLabel, XInput, XNumberInput, XSelect } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { NOT_SUPPORT_MEMBER_FILTER, sideUserFilters } from '~/constants'
import { constraintRules as constraintRulesApi, permissions as permissionsApi, policies as policiesApi, roles as rolesApi, users as usersApi } from '~/contracts'
import { useAuthStore } from '~/stores'
import { formatDate } from '~/utils'
import { toConditions, toGroups } from '../policies/access-policy'
import AccessPolicyConditionEditor from '../policies/components/AccessPolicyConditionEditor.vue'
import { describeCondition } from '../roles/condition-labels'
import {
  actionLabel,
  actionsOf,
  actionTone,
  CONSTRAINT_ACTIONS,
  CONSTRAINT_STATUSES,
  CONSTRAINT_TARGET_TYPES,
  CONSTRAINT_TYPES,
  constraintRuleProblems,
  constraintRuleResource,
  emptyItem,
  invalidItemKeys,
  statusLabel,
  targetTypeLabel,
  targetTypesOf,
  toItemInputs,
  toItemModels,
  typeHint,
  typeLabel,
  usesMaxAllowed,
} from './constraint-rule'

defineOptions({ name: 'AccessConstraintRulesView' })

const { t } = useI18n()
const auth = useAuthStore()
const resource = constraintRuleResource()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
const catalog = ref<ConditionAttribute[]>([])

/** 重新取列表 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** SchemaPage 的行类型是宽的，回调里按本页的行类型取用 */
const asRow = (row: object) => row as ConstraintRuleRow
const typeOptions = computed<SelectOption[]>(() => CONSTRAINT_TYPES.map(type => ({
  label: typeLabel(t, type),
  value: type,
})))
const targetTypeOptions = computed<SelectOption[]>(() => CONSTRAINT_TARGET_TYPES.map(type => ({
  label: targetTypeLabel(t, type),
  value: type,
})))
const actionOptions = computed<SelectOption[]>(() => CONSTRAINT_ACTIONS.map(action => ({
  label: actionLabel(t, action),
  value: action,
})))
const statusOptions = computed<SelectOption[]>(() => CONSTRAINT_STATUSES.map(status => ({
  label: statusLabel(t, status),
  value: status,
})))

// ── 字段单一事实源（列 + 搜索；仅搜索字段 visible:false；可排序的只放后端白名单里的） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('access.constraint_rules.fields.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('access.constraint_rules.keyword_placeholder'),
    width: 240,
    order: 0,
  },
  {
    key: 'code',
    title: t('access.constraint_rules.fields.code'),
    dataType: 'string',
    sortable: true,
    exportable: true,
    minWidth: 170,
    order: 1,
  },
  {
    key: 'name',
    title: t('access.constraint_rules.fields.name'),
    dataType: 'string',
    sortable: true,
    exportable: true,
    minWidth: 170,
    order: 2,
  },
  {
    key: 'type',
    title: t('access.constraint_rules.fields.type'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    sortable: true,
    exportable: true,
    options: typeOptions.value,
    searchPlaceholder: t('access.constraint_rules.type_placeholder'),
    width: 130,
    order: 3,
    render: row => typeLabel(t, asRow(row).type),
  },
  {
    key: 'targetType',
    title: t('access.constraint_rules.fields.target_type'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    exportable: true,
    options: targetTypeOptions.value,
    searchPlaceholder: t('access.constraint_rules.target_type_placeholder'),
    width: 100,
    order: 4,
    render: row => targetTypeLabel(t, asRow(row).targetType),
  },
  {
    key: 'violationAction',
    title: t('access.constraint_rules.fields.violation_action'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    exportable: true,
    options: actionOptions.value,
    searchPlaceholder: t('access.constraint_rules.action_placeholder'),
    width: 100,
    order: 5,
    render: row => renderTag(actionLabel(t, asRow(row).violationAction), actionTone(asRow(row).violationAction)),
  },
  {
    key: 'itemCount',
    title: t('access.constraint_rules.fields.item_count'),
    dataType: 'number',
    exportable: true,
    width: 92,
    order: 6,
  },
  {
    key: 'priority',
    title: t('access.constraint_rules.fields.priority'),
    dataType: 'number',
    sortable: true,
    exportable: true,
    width: 88,
    order: 7,
  },
  {
    key: 'status',
    title: t('access.constraint_rules.fields.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    sortable: true,
    exportable: true,
    options: statusOptions.value,
    searchPlaceholder: t('access.constraint_rules.status_placeholder'),
    width: 88,
    order: 8,
    render: row => renderTag(statusLabel(t, asRow(row).status), asRow(row).status === 'Active'
      ? 'success'
      : 'neutral'),
  },
  {
    key: 'isEffective',
    title: t('access.constraint_rules.fields.is_effective'),
    dataType: 'boolean',
    exportable: true,
    width: 92,
    order: 9,
    render: row => renderTag(asRow(row).isEffective
      ? t('access.constraint_rules.effective_yes')
      : t('access.constraint_rules.effective_no'), asRow(row).isEffective
      ? 'success'
      : 'neutral'),
  },
  {
    key: 'description',
    title: t('access.constraint_rules.fields.description'),
    dataType: 'string',
    exportable: true,
    minWidth: 200,
    order: 10,
  },
  {
    key: 'createdAt',
    title: t('access.constraint_rules.fields.created_at'),
    dataType: 'datetime',
    sortable: true,
    exportable: true,
    minWidth: 170,
    order: 11,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'access.constraint-rules',
  pageName: t('access.constraint_rules.title'),
  exportPermission: 'access.constraint-rules.read',
  batchRemovable: true,
  removePermission: 'access.constraint-rules.delete',
  statusPermission: 'access.constraint-rules.update',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('access.constraint_rules.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'access.constraint-rules.create',
    },
    {
      key: 'view',
      title: t('access.constraint_rules.actions.view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'access.constraint-rules.update',
    },
    {
      key: 'toggle',
      title: t('access.constraint_rules.actions.toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Active', asRow(row).name),
      permission: 'access.constraint-rules.update',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      permission: 'access.constraint-rules.delete',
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
      void openCreate()
      break
    case 'view':
      if (row)
        void openDetail(row)
      break
    case 'edit':
      if (row)
        void openEdit(row)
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
const detail = ref<ConstraintRuleRow | null>(null)

/** 取这条规则的完整内容，取到了才打开详情 */
async function openDetail(row: ConstraintRuleRow) {
  try {
    detail.value = await constraintRulesApi.get({ id: row.id })
    detailVisible.value = true
  }
  catch (error) {
    toast.danger((error as Error).message || t('access.constraint_rules.msg_load_detail_failed'))
  }
}

// ── 目标候选（按目标类型远程检索；角色只列启用的） ────────────────
interface TargetOption { value: string, label: string, description?: string }
const targetOptions = ref<TargetOption[]>([])
const targetLoading = ref(false)
let targetSeq = 0

/** 编辑回填的目标先放进候选：远程候选还没回来时也念得出名字 */
const seededOptions = ref<TargetOption[]>([])
/** 检索结果在前，结果里没有的回填目标补在后面 */
function mergeOptions(seed: TargetOption[], next: TargetOption[]) {
  const seen = new Set(next.map(option => option.value))
  return [
    ...next,
    ...seed.filter(option => !seen.has(option.value)),
  ]
}

// ── 新建 / 编辑 ─────────────────────────────────────────────────
interface RuleFormModel {
  id: null | string
  code: string
  name: string
  type: ConstraintType
  targetType: ConstraintTargetType
  maxAllowed: null | number
  violationAction: ConstraintViolationAction
  priority: null | number
  status: 'Active' | 'Disabled'
  effectiveAt: null | number
  expiresAt: null | number
  description: string
  remark: string
}

/** 新建时的缺省值 */
function emptyForm(): RuleFormModel {
  return {
    id: null,
    code: '',
    name: '',
    type: 'Ssd',
    targetType: 'Role',
    maxAllowed: 1,
    violationAction: 'Deny',
    priority: 0,
    status: 'Active',
    effectiveAt: null,
    expiresAt: null,
    description: '',
    remark: '',
  }
}

const modalVisible = ref(false)
const submitting = ref(false)
const form = reactive<RuleFormModel>(emptyForm())
const items = ref<ConstraintItemModel[]>([])
const groups = ref<ConditionGroupModel[]>([])
const modalTitle = computed(() => (form.id
  ? t('access.constraint_rules.edit_title')
  : t('access.constraint_rules.create_title')))
const formTargetTypeOptions = computed(() => targetTypeOptions.value.filter(option => targetTypesOf(form.type).includes(option.value as ConstraintTargetType)))
const formActionOptions = computed(() => actionOptions.value.filter(option => actionsOf(form.type).includes(option.value as ConstraintViolationAction)))
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const fieldErrors = useFieldErrors({
  validate: () => constraintRuleProblems(t, form, items.value, groups.value, catalog.value),
  // 规则项与条件编辑在表单外、同在对话框正文里：从正文里找第一个出错的控件
  root: () => document.getElementById(editFormId)?.parentElement,
})
/** 报出规则项的问题后，没选目标或目标重复的行标红 */
const invalidItems = computed(() => fieldErrors.invalid('items')
  ? invalidItemKeys(items.value)
  : new Set<number>())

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
    toast.danger((error as Error).message || t('access.constraint_rules.msg_load_attributes_failed'))
    return false
  }
}

/** 打开新建弹窗，先给两条空白规则项（缺省的类型至少要两个） */
function openCreate() {
  Object.assign(form, emptyForm())
  items.value = [
    emptyItem(),
    emptyItem(),
  ]
  groups.value = []
  seededOptions.value = []
  fieldErrors.clear()
  modalVisible.value = true
  void searchTargets()
}

/** 打开编辑弹窗，按 ID 取最新内容回填 */
async function openEdit(row: ConstraintRuleRow) {
  try {
    const current = await constraintRulesApi.get({ id: row.id })
    // 条件要靠属性目录才能编辑，取不到就不开弹窗
    if (current.type === 'Condition' && !await ensureCatalog())
      return
    Object.assign(form, {
      id: current.id,
      code: current.code,
      name: current.name,
      type: current.type,
      targetType: current.targetType,
      maxAllowed: current.maxAllowed,
      violationAction: current.violationAction,
      priority: current.priority,
      status: current.status,
      effectiveAt: current.effectiveAt
        ? new Date(current.effectiveAt).getTime()
        : null,
      expiresAt: current.expiresAt
        ? new Date(current.expiresAt).getTime()
        : null,
      description: current.description ?? '',
      remark: current.remark ?? '',
    })
    items.value = toItemModels(current.items)
    groups.value = toGroups(current.conditions, catalog.value)
    seededOptions.value = current.items.map(item => ({ value: item.targetId, label: item.targetName ?? item.targetId, description: item.targetCode ?? undefined }))
    targetOptions.value = [...seededOptions.value]
    fieldErrors.clear()
    modalVisible.value = true
    void searchTargets()
  }
  catch (error) {
    toast.danger((error as Error).message || t('access.constraint_rules.msg_load_detail_failed'))
  }
}

/** 换约束类型：目标类型、处理方式不再适用即换成第一个可用的；换成条件类先取属性目录 */
async function changeType(value: unknown) {
  form.type = value as ConstraintType
  if (!targetTypesOf(form.type).includes(form.targetType))
    changeTargetType(targetTypesOf(form.type)[0]!)
  if (!actionsOf(form.type).includes(form.violationAction))
    form.violationAction = actionsOf(form.type)[0]!
  if (form.type === 'Condition')
    await ensureCatalog()
}

/** 换目标类型：已选的目标不再适用，清掉重选 */
function changeTargetType(value: unknown) {
  const next = value as ConstraintTargetType
  // 重选同一项，已选的目标不清
  if (next === form.targetType)
    return
  form.targetType = next
  items.value = items.value.map(item => ({ ...item, targetId: '' }))
  seededOptions.value = []
  targetOptions.value = []
  void searchTargets()
}

/** 加一条空白规则项，组号沿用最后一条的 */
function addItem() {
  items.value = [
    ...items.value,
    emptyItem(items.value.at(-1)?.groupNo ?? 0),
  ]
}

/** 去掉一条规则项 */
function removeItem(index: number) {
  items.value = items.value.filter((_, position) => position !== index)
}

/** 保存规则；校验不过不提交，失败时弹窗留着让用户改 */
async function onSubmit() {
  if (!fieldErrors.check())
    return
  // 当前类型用不上的项不照表单填：没有数量上限的固定写 1，非条件类不带条件
  const body = {
    code: form.code.trim(),
    name: form.name.trim(),
    type: form.type,
    targetType: form.targetType,
    items: toItemInputs(items.value),
    maxAllowed: usesMaxAllowed(form.type)
      ? (form.maxAllowed ?? 1)
      : 1,
    conditions: form.type === 'Condition'
      ? toConditions(groups.value, catalog.value)
      : null,
    violationAction: form.violationAction,
    priority: form.priority ?? 0,
    status: form.status,
    effectiveAt: form.effectiveAt != null
      ? new Date(form.effectiveAt).toISOString()
      : null,
    expiresAt: form.expiresAt != null
      ? new Date(form.expiresAt).toISOString()
      : null,
    description: form.description.trim() || null,
    remark: form.remark.trim() || null,
  }
  submitting.value = true
  try {
    if (form.id)
      await constraintRulesApi.update({ id: form.id, ...body })
    else
      await constraintRulesApi.create(body)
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

/** 按表单当前的目标类型检索候选 */
async function searchTargets(keyword = '') {
  const seq = ++targetSeq
  targetLoading.value = true
  try {
    const kw = keyword.trim() || null
    let next: TargetOption[]
    switch (form.targetType) {
      // 权限目录一次取全，在本地按名称与权限码筛；用户与角色交给后端检索
      case 'Permission': {
        const all = (await permissionsApi.list({})).items.map(item => ({ value: item.code, label: item.displayName, description: item.code }))
        next = kw
          ? all.filter(option => option.label.toLowerCase().includes(kw.toLowerCase()) || option.value.includes(kw))
          : all
        break
      }
      case 'User': {
        const page = await usersApi.list({
          page: { index: 1, size: 50 },
          filters: [
            ...sideUserFilters(auth.tenantId === null),
            NOT_SUPPORT_MEMBER_FILTER,
          ],
          sorts: [],
          keyword: kw,
        })
        next = page.items.map(user => ({ value: user.id, label: user.displayName, description: `@${user.userName}` }))
        break
      }
      default: {
        const page = await rolesApi.list({
          page: { index: 1, size: 50 },
          filters: [
            { field: 'status', operator: 'eq', value: 'Active' },
          ],
          sorts: [],
          keyword: kw,
        })
        next = page.items.map(role => ({ value: role.id, label: role.name, description: role.code }))
        break
      }
    }
    // 期间又检索过或换了目标类型，迟到的结果丢掉
    if (seq === targetSeq)
      targetOptions.value = mergeOptions(seededOptions.value, next)
  }
  catch (error) {
    toast.danger((error as Error).message || t('access.constraint_rules.msg_load_targets_failed'))
  }
  finally {
    if (seq === targetSeq)
      targetLoading.value = false
  }
}

// ── 启停 / 删除 ─────────────────────────────────────────────────
/** 启用或停用规则；确认框由行操作弹出 */
async function toggleStatus(row: ConstraintRuleRow) {
  try {
    await resource.updateStatus?.(row.id, row.status !== 'Active')
    toast.success(t('common.messages.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.status_failed'))
  }
}

/** 删除规则；确认框由行操作弹出 */
async function removeRow(row: ConstraintRuleRow) {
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
        <XhDrawerBody v-if="detail" class="xh-overlay-body rule-detail">
          <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.code') }}</XhDescriptionsLabel>
              <XhDescriptionsValue><code>{{ detail.code }}</code></XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.type') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ typeLabel(t, detail.type) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.target_type') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ targetTypeLabel(t, detail.targetType) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.violation_action') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ actionLabel(t, detail.violationAction) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="usesMaxAllowed(detail.type)">
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.max_allowed') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.maxAllowed }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.priority') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.priority }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ statusLabel(t, detail.status) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.effective_range') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.effectiveAt ? formatDate(detail.effectiveAt) : '-' }} ~ {{ detail.expiresAt ? formatDate(detail.expiresAt) : '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.description') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.description || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('access.constraint_rules.fields.remark') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.remark || '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <table class="xh-detail-table">
            <caption class="rule-detail__caption">
              {{ t('access.constraint_rules.items_title', { count: detail.items.length }) }}
            </caption>
            <thead>
              <tr>
                <th>{{ t('access.constraint_rules.fields.group') }}</th>
                <th>{{ t('access.constraint_rules.fields.target') }}</th>
                <th>{{ t('access.constraint_rules.fields.remark') }}</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="item in detail.items" :key="item.targetId">
                <td>{{ item.groupNo }}</td>
                <td>{{ item.targetName ?? t('access.constraint_rules.target_missing') }} <code class="rule-detail__muted">{{ item.targetCode ?? item.targetId }}</code></td>
                <td>{{ item.remark || '-' }}</td>
              </tr>
            </tbody>
          </table>
          <table v-if="detail.conditions.length > 0" class="xh-detail-table">
            <caption class="rule-detail__caption">
              {{ t('access.policies.editor.title') }}
            </caption>
            <tbody>
              <tr v-for="(condition, index) in detail.conditions" :key="index">
                <td>{{ condition.groupNo + 1 }}</td>
                <td>{{ describeCondition(t, condition) }}</td>
              </tr>
            </tbody>
          </table>
        </XhDrawerBody>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 新建 / 编辑 -->
    <XEditModal v-model:show="modalVisible" :title="modalTitle" :loading="submitting" :form-id="editFormId" :width="1080">
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="constraint-rule-form" @submit="onSubmit">
        <XhFieldRoot :invalid="fieldErrors.invalid('code')" required>
          <XhFieldLabel>{{ t('access.constraint_rules.fields.code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.code" name="code" clearable :max-length="100" :placeholder="t('access.constraint_rules.ph_code')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('access.constraint_rules.fields.name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.name" name="name" clearable :max-length="200" :placeholder="t('access.constraint_rules.ph_name')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot required>
          <XFieldLabel :help="typeHint(t, form.type)">
            {{ t('access.constraint_rules.fields.type') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect :value="form.type" name="type" :options="typeOptions" @update:value="changeType" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot required>
          <XhFieldLabel>{{ t('access.constraint_rules.fields.target_type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect :value="form.targetType" name="targetType" :options="formTargetTypeOptions" @update:value="changeTargetType" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('access.constraint_rules.hint_violation_action')">
            {{ t('access.constraint_rules.fields.violation_action') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.violationAction" name="violationAction" :options="formActionOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="usesMaxAllowed(form.type)">
          <XFieldLabel :help="form.type === 'Cardinality' ? t('access.constraint_rules.hint_max_cardinality') : t('access.constraint_rules.hint_max_group')">
            {{ t('access.constraint_rules.fields.max_allowed') }}
          </XFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.maxAllowed" name="maxAllowed" :min="1" :max="10000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('access.constraint_rules.fields.priority') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="form.priority" name="priority" :min="0" :max="100000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('access.constraint_rules.fields.status') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="form.status" name="status" :options="statusOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('access.constraint_rules.fields.effective_at') }}</XhFieldLabel>
          <XhFieldControl>
            <XDatePicker v-model:value="form.effectiveAt" clearable show-time />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot :invalid="fieldErrors.invalid('expiresAt')">
          <XhFieldLabel>{{ t('access.constraint_rules.fields.expires_at') }}</XhFieldLabel>
          <XhFieldControl>
            <XDatePicker v-model:value="form.expiresAt" clearable show-time />
          </XhFieldControl>
          <XhFieldErrorText>{{ fieldErrors.error('expiresAt') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('access.constraint_rules.fields.description') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.description" name="description" clearable type="textarea" :rows="2" :max-length="1000" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('access.constraint_rules.fields.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="form.remark" name="remark" clearable :max-length="500" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>

      <section class="rule-items" data-testid="constraint-rule-items" :aria-label="t('access.constraint_rules.items_title', { count: items.length })">
        <div class="rule-items__head">
          <span class="rule-items__title">{{ t('access.constraint_rules.items_title', { count: items.length }) }}</span>
          <span class="rule-items__hint">{{ typeHint(t, form.type) }}</span>
        </div>
        <div class="rule-items__scroll">
          <div class="rule-items__grid">
            <span class="rule-items__col">{{ t('access.constraint_rules.fields.group') }}</span>
            <span class="rule-items__col">{{ t('access.constraint_rules.fields.target') }}</span>
            <span class="rule-items__col">{{ t('access.constraint_rules.fields.remark') }}</span>
            <span aria-hidden="true" />
            <div v-for="(item, index) in items" :key="item.key" class="rule-item">
              <XNumberInput v-model:value="item.groupNo" :min="0" :max="99" :aria-label="t('access.constraint_rules.fields.group')" />
              <XCombobox
                class="rule-items__combobox"
                remote
                :options="targetOptions"
                :value="item.targetId || null"
                :loading="targetLoading"
                :invalid="invalidItems.has(item.key)"
                :placeholder="t('access.constraint_rules.ph_target')"
                @search="searchTargets"
                @update:value="value => (item.targetId = typeof value === 'string' ? value : '')"
              />
              <XInput v-model:value="item.remark" clearable :max-length="500" :aria-label="t('access.constraint_rules.fields.remark')" />
              <XhButton variant="ghost" size="sm" tone="danger" :aria-label="t('access.constraint_rules.remove_item')" @click="removeItem(index)">
                <XhButtonIndicator>
                  <Icon icon="lucide:x" width="16" />
                </XhButtonIndicator>
              </XhButton>
            </div>
          </div>
        </div>
        <XhButton variant="dashed" size="sm" @click="addItem">
          <XhButtonIndicator>
            <Icon icon="lucide:plus" width="16" />
          </XhButtonIndicator>
          <XhButtonLabel>{{ t('access.constraint_rules.add_item') }}</XhButtonLabel>
        </XhButton>
        <XhFieldRoot v-if="fieldErrors.invalid('items')" invalid>
          <XhFieldErrorText>{{ fieldErrors.error('items') }}</XhFieldErrorText>
        </XhFieldRoot>
      </section>

      <AccessPolicyConditionEditor
        v-if="form.type === 'Condition'"
        v-model:groups="groups"
        :catalog="catalog"
        :platform="false"
        :show-phase="false"
        :error="fieldErrors.error('conditions')"
      />
    </XEditModal>
  </SchemaPage>
</template>

<style scoped>
.rule-detail {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.rule-detail__caption {
  padding-block-end: var(--xh-space-1);
  font-weight: var(--xh-font-weight-medium);
  text-align: start;
}

.rule-detail__muted,
.rule-items__hint,
.rule-items__col {
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.rule-items {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: var(--xh-space-2);
  margin-block: var(--xh-space-2);
  padding: var(--xh-space-3);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-inset);
}

.rule-items__head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--xh-space-2);
  inline-size: 100%;
}

.rule-items__title {
  font-weight: var(--xh-font-weight-medium);
}

/* 窄屏放不下各列的下限时，表格在自己的框里横向滚 */
.rule-items__scroll {
  inline-size: 100%;
  overflow-x: auto;
}

.rule-items__grid {
  display: grid;
  grid-template-columns: minmax(6em, 1fr) minmax(16em, 3fr) minmax(10em, 2fr) auto;
  gap: var(--xh-space-2);
  align-items: center;
}

.rule-item {
  display: contents;
}

.rule-items__combobox {
  inline-size: 100%;
}
</style>
