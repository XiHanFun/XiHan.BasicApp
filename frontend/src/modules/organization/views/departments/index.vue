<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { DepartmentKind, DepartmentRow, DepartmentStatus, MembershipOptionScope, MembershipRow } from './use-departments'
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, XDataTableColumn } from '~/components'
import type { SelectOption } from '~/types'
import { XhButton, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDialogBody, XhDialogCloseTrigger, XhDialogContent, XhDialogFooter, XhDialogHeader, XhDialogRoot, XhDialogTitle, XhEmptyStateDescription, XhEmptyStateIndicator, XhEmptyStateRoot, XhEmptyStateTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch, XhTabsContent, XhTabsIndicator, XhTabsList, XhTabsRoot, XhTabsTrigger, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, h, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { deleteConfirmText, Icon, renderTag, SchemaPage, statusConfirmText, XCombobox, XDataTable, XDatePicker, XEditModal, XInput, XNumberInput, XSelect, XTreeSelect } from '~/components'
import { confirmDanger, toast, useFieldErrors } from '~/composables'
import { usePermission } from '~/hooks'
import { formatDate } from '~/utils'
import { departmentFormProblems, departmentsResource, findDepartmentRow, removeMembership, setPrimaryMembership, useDepartmentDetail, useDepartmentEditor, useMembershipEditor } from './use-departments'

defineOptions({ name: 'OrganizationDepartmentsView' })

const { t } = useI18n()
const { hasPermission } = usePermission()

// 资源取回的整棵树另存一份（搜索时表格里的行不全）：上级部门的候选树与详情的子部门由它派生，随列表刷新同步
const treeRows = ref<DepartmentRow[]>([])
const resource = departmentsResource((rows) => {
  treeRows.value = rows
})
const editor = useDepartmentEditor(treeRows)
/** 负责人要检索用户：看不了用户时不显示这一栏，编辑时原样带回 */
const canPickLeader = computed(() => hasPermission('identity.users.read'))

/** 按关键字检索负责人候选，失败只提示 */
function onSearchLeaders(keyword: string) {
  editor.searchLeaders(keyword).catch((error: unknown) => toast.danger((error as Error).message || t('organization.departments.msg_load_users_failed')))
}

/** 能不能读归属：不能就不取成员，详情里也不出成员页签 */
const canReadMembers = () => hasPermission('organization.memberships.read')
const detail = useDepartmentDetail(canReadMembers)
const memberEditor = useMembershipEditor()

/** 编辑弹窗的保存钮靠这个 id 关联到表单，点它才会走整表提交 */
const editFormId = useId()
/** 任职弹窗的保存钮同样靠 id 关联到它的表单 */
const memberFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const departmentErrors = useFieldErrors({
  validate: () => departmentFormProblems(t, editor.form, editor.isEdit.value),
  root: editFormId,
})

/** 重新取整棵树，保存、启停、删除与成员变动后调用 */
function reload() {
  void schemaPageRef.value?.reload()
}

// 状态值是契约字面量，文案键静态写出以便 i18n 门禁核对
function statusLabel(status: DepartmentStatus): string {
  return status === 'Disabled'
    ? t('organization.departments.status.disabled')
    : t('organization.departments.status.active')
}

/** 状态标签的颜色：启用绿、停用红 */
function statusTone(status: DepartmentStatus) {
  return status === 'Active'
    ? 'success'
    : 'danger'
}

const statusOptions = computed<SelectOption[]>(() => (['Active', 'Disabled'] as const).map(status => ({
  label: statusLabel(status),
  value: status,
})))

// 部门类型的文案键静态写出以便 i18n 门禁核对；部门是缺省值但排在中间
const departmentTypeLabels = computed<Record<DepartmentKind, string>>(() => ({
  Corporation: t('organization.departments.types.corporation'),
  Headquarters: t('organization.departments.types.headquarters'),
  Company: t('organization.departments.types.company'),
  Branch: t('organization.departments.types.branch'),
  Division: t('organization.departments.types.division'),
  Center: t('organization.departments.types.center'),
  Department: t('organization.departments.types.department'),
  Section: t('organization.departments.types.section'),
  Team: t('organization.departments.types.team'),
  Group: t('organization.departments.types.group'),
  Project: t('organization.departments.types.project'),
  Workgroup: t('organization.departments.types.workgroup'),
  Virtual: t('organization.departments.types.virtual'),
  Office: t('organization.departments.types.office'),
  Subsidiary: t('organization.departments.types.subsidiary'),
  Other: t('organization.departments.types.other'),
}))
const departmentTypeOptions = computed<SelectOption[]>(() => Object.entries(departmentTypeLabels.value).map(([value, label]) => ({ label, value })))

// ── 字段单一事实源（树表列；departments.tree 只接受关键字，故不声明别的搜索字段与可排序列） ──
// SchemaPage 的行类型在框架边界放宽（Record）：回调里按本页的行类型取用
const asRow = (row: object) => row as DepartmentRow

const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('organization.departments.keyword'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('organization.departments.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'name',
    title: t('organization.departments.fields.name'),
    dataType: 'string',
    treeColumn: true,
    exportable: true,
    minWidth: 220,
    order: 1,
  },
  {
    key: 'code',
    title: t('organization.departments.fields.code'),
    dataType: 'string',
    exportable: true,
    minWidth: 140,
    order: 2,
  },
  {
    key: 'departmentType',
    title: t('organization.departments.fields.type'),
    dataType: 'enum',
    options: departmentTypeOptions.value,
    exportable: true,
    render: row => departmentTypeLabels.value[asRow(row).departmentType],
    minWidth: 100,
    order: 2.5,
  },
  {
    key: 'status',
    title: t('organization.departments.fields.status'),
    dataType: 'enum',
    options: statusOptions.value,
    exportable: true,
    render: row => renderTag(statusLabel(asRow(row).status), statusTone(asRow(row).status)),
    width: 90,
    order: 3,
  },
  {
    key: 'memberCount',
    title: t('organization.departments.fields.member_count'),
    dataType: 'number',
    exportable: true,
    width: 90,
    order: 4,
  },
  {
    key: 'phone',
    title: t('organization.departments.fields.phone'),
    dataType: 'phone',
    exportable: true,
    minWidth: 130,
    order: 4.2,
  },
  {
    key: 'email',
    title: t('organization.departments.fields.email'),
    dataType: 'email',
    exportable: true,
    minWidth: 180,
    order: 4.4,
  },
  {
    key: 'order',
    title: t('organization.departments.fields.order'),
    dataType: 'number',
    exportable: true,
    width: 80,
    order: 5,
  },
  {
    key: 'address',
    title: t('organization.departments.fields.address'),
    dataType: 'text',
    visible: false,
    exportable: true,
    order: 5.2,
  },
  {
    key: 'description',
    title: t('organization.departments.fields.description'),
    dataType: 'text',
    visible: false,
    exportable: true,
    order: 5.5,
  },
  {
    key: 'createdAt',
    title: t('organization.departments.fields.created_at'),
    dataType: 'datetime',
    exportable: true,
    minWidth: 170,
    order: 6,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'organization.departments',
  pageName: t('organization.departments.title'),
  exportPermission: 'organization.departments.read',
  batchRemovable: true,
  removePermission: 'organization.departments.delete',
  statusPermission: 'organization.departments.update',
  rowKey: 'id',
  tree: { childrenKey: 'children', defaultExpandAll: false },
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    {
      key: 'create',
      title: t('organization.departments.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'organization.departments.create',
    },
    {
      key: 'addChild',
      title: t('organization.departments.actions.add_child'),
      scope: 'row',
      icon: 'lucide:plus',
      permission: 'organization.departments.create',
    },
    {
      key: 'view',
      title: t('common.actions.view'),
      scope: 'row',
      icon: 'lucide:eye',
    },
    {
      key: 'edit',
      title: t('common.actions.edit'),
      scope: 'row',
      icon: 'lucide:pencil',
      permission: 'organization.departments.update',
    },
    {
      key: 'toggle',
      title: t('organization.departments.actions.toggle'),
      scope: 'row',
      icon: 'lucide:power',
      confirm: true,
      confirmText: row => statusConfirmText(t, asRow(row).status === 'Active', asRow(row).name),
      permission: 'organization.departments.update',
    },
    // 还有子部门或成员的由后端逐项拒绝（ORGANIZATION_CONFLICT_002）
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      icon: 'lucide:trash-2',
      tone: 'danger',
      confirm: true,
      confirmText: row => deleteConfirmText(t, asRow(row).name),
      permission: 'organization.departments.delete',
    },
  ],
}))

// ── 行 / 页面操作分发 ──
/** 分发页面与行操作；启停与删除 SchemaPage 已先确认过 */
function onAction(payload: SchemaActionPayload) {
  // 新建是页面操作，不带行；其余都是行操作，没有行就不动
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      departmentErrors.clear()
      editor.startCreate()
      break
    case 'addChild':
      if (row) {
        // 新增子部门与新建是同一个弹窗，只是预先填好上级
        departmentErrors.clear()
        editor.startCreate(row.id)
      }
      break
    case 'view':
      if (row)
        void detail.show(row)
      break
    case 'edit':
      if (row)
        openEdit(row)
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

const modalTitle = computed(() => editor.isEdit.value
  ? t('organization.departments.edit_title')
  : t('organization.departments.create_title'))

/** 打开编辑；现任负责人取不到时只提示，弹窗照常 */
function openEdit(row: DepartmentRow) {
  departmentErrors.clear()
  editor.startEdit(row, canPickLeader.value).catch((error: unknown) => toast.danger((error as Error).message || t('organization.departments.msg_load_users_failed')))
}

/** 保存部门，成功后提示并刷新 */
async function onSubmit() {
  // 前端查出问题就停在这里，错误显示在字段下方
  if (!departmentErrors.check())
    return
  try {
    if (await editor.submit()) {
      toast.success(t('common.messages.save_success'))
      reload()
    }
  }
  catch (error) {
    // 后端拒绝（如移动成环）时弹窗不关，改完可以再提交
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
}

/** 删除一个部门 */
async function removeRow(row: DepartmentRow) {
  // 还有子部门或成员的会被后端拒绝，原因走下面的提示
  try {
    await resource.remove?.(row.id)
    toast.success(t('common.messages.delete_success'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.delete_failed'))
  }
}

/** 切换部门的启停 */
async function toggleStatus(row: DepartmentRow) {
  try {
    // 没有单独的启停接口，资源里取最新一份、只改状态再整体保存
    await resource.updateStatus?.(row.id, row.status !== 'Active')
    toast.success(t('common.messages.status_updated'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.status_failed'))
  }
}

// ── 查看详情（概览 / 子部门 / 部门成员） ──
const detailRow = computed(() => detail.row.value)
/** 子部门取自整棵树：搜索时表格里的行不全；树里已经没有这个部门时用行上原有的 */
const childRows = computed(() => {
  const row = detail.row.value
  return row
    ? findDepartmentRow(treeRows.value, row.id)?.children ?? row.children
    : []
})

/** 从详情转去编辑 */
function editFromDetail() {
  const row = detail.row.value
  if (!row)
    return
  // 先关详情再开编辑，两个弹窗不叠着
  detail.open.value = false
  openEdit(row)
}

/** 空值显示成短横 */
function formatNullable(value: unknown): string {
  return value === null || value === undefined || value === ''
    ? '-'
    : String(value)
}

const childColumns = computed<XDataTableColumn<DepartmentRow>[]>(() => [
  {
    title: t('organization.departments.fields.name'),
    key: 'name',
    minWidth: 120,
    ellipsis: true,
  },
  {
    title: t('organization.departments.fields.code'),
    key: 'code',
    width: 120,
    ellipsis: true,
  },
  {
    title: t('organization.departments.fields.type'),
    key: 'departmentType',
    width: 90,
    render: row => departmentTypeLabels.value[row.departmentType],
  },
  {
    title: t('organization.departments.fields.status'),
    key: 'status',
    width: 80,
    render: row => renderTag(statusLabel(row.status), statusTone(row.status)),
  },
  {
    title: t('organization.departments.fields.member_count'),
    key: 'memberCount',
    width: 80,
  },
])

// ── 部门成员：编辑任职、设为主部门、移出各按归属的权限码放出；添加成员还要能读用户（候选来自 users.list） ──
const canAddMember = computed(() => hasPermission('organization.memberships.create') && hasPermission('identity.users.read'))
const canUpdateMember = computed(() => hasPermission('organization.memberships.update'))
const canRemoveMember = computed(() => hasPermission('organization.memberships.delete'))
const canPickPosition = computed(() => hasPermission('organization.positions.read'))

/** 任职弹窗该取哪些候选，按当前用户的读权限 */
function optionScope(): MembershipOptionScope {
  return {
    users: hasPermission('identity.users.read'),
    positions: canPickPosition.value,
  }
}

/** 成员行的操作钮，按权限逐个放出 */
function memberActions(member: MembershipRow) {
  const buttons = []
  if (canUpdateMember.value) {
    buttons.push(h(XhButton, {
      size: 'sm',
      variant: 'ghost',
      tone: 'brand',
      onClick: () => openEditMember(member),
    }, () => t('organization.departments.member_actions.edit')))
    // 已经是主部门的不用再设
    if (!member.isPrimary) {
      buttons.push(h(XhButton, {
        size: 'sm',
        variant: 'ghost',
        tone: 'brand',
        onClick: () => void setPrimary(member),
      }, () => t('organization.departments.member_actions.set_primary')))
    }
  }
  if (canRemoveMember.value) {
    buttons.push(h(XhButton, {
      size: 'sm',
      variant: 'ghost',
      tone: 'danger',
      onClick: () => confirmRemoveMember(member),
    }, () => t('organization.departments.member_actions.remove')))
  }
  return h('span', { class: 'inline-flex gap-1' }, buttons)
}

const memberColumns = computed<XDataTableColumn<MembershipRow>[]>(() => [
  {
    title: t('organization.departments.members.user'),
    key: 'displayName',
    minWidth: 120,
    ellipsis: true,
  },
  {
    title: t('organization.departments.members.user_name'),
    key: 'userName',
    width: 110,
    ellipsis: true,
  },
  {
    title: t('organization.departments.members.position'),
    key: 'positionName',
    width: 110,
    ellipsis: true,
    render: row => row.positionName ?? '—',
  },
  {
    title: t('organization.departments.members.employee_number'),
    key: 'employeeNumber',
    width: 100,
    ellipsis: true,
    render: row => row.employeeNumber ?? '—',
  },
  {
    title: t('organization.departments.members.job_grade'),
    key: 'jobGrade',
    width: 90,
    ellipsis: true,
    render: row => row.jobGrade ?? '—',
  },
  {
    title: t('organization.departments.members.hired_at'),
    key: 'hiredAt',
    width: 110,
    render: row => row.hiredAt
      ? formatDate(row.hiredAt, 'YYYY-MM-DD')
      : '—',
  },
  {
    title: t('organization.departments.members.primary'),
    key: 'isPrimary',
    width: 80,
    render: row => row.isPrimary
      ? renderTag(t('common.statuses.yes'), 'info')
      : h('span', { class: 'text-fg-muted' }, '—'),
  },
  ...(canUpdateMember.value || canRemoveMember.value
    ? [
        {
          title: t('organization.departments.members.actions'),
          key: 'actions',
          width: 220,
          render: (row: MembershipRow) => memberActions(row),
        },
      ]
    : []),
])

/** 候选取不到时只提示，弹窗照常 */
function onOptionsFailed(error: unknown) {
  toast.danger((error as Error).message || t('common.messages.load_failed'))
}

/** 给详情里的部门添加成员 */
function openAddMember() {
  const row = detail.row.value
  if (row)
    memberEditor.startCreate(row.id, optionScope()).catch(onOptionsFailed)
}

/** 编辑一条任职 */
function openEditMember(member: MembershipRow) {
  memberEditor.startEdit(member, optionScope()).catch(onOptionsFailed)
}

const memberModalTitle = computed(() => {
  const editing = memberEditor.editing.value
  return memberEditor.isEdit.value && editing
    ? t('organization.departments.edit_member_title', { name: editing.displayName })
    : t('organization.departments.add_member_title')
})

/** 成员变动后：成员数列随列表刷新，详情与成员页签重取 */
async function afterMemberChange() {
  // 两边各自重取：列表失败由 SchemaPage 提示，详情失败在这里提示
  reload()
  try {
    await detail.refresh()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.load_failed'))
  }
}

/** 保存任职，成功后连同列表与详情一起刷新 */
async function onMemberSubmit() {
  // 只有保存本身失败才留在弹窗里；保存成功而刷新失败另由 afterMemberChange 提示
  try {
    if (!await memberEditor.submit())
      return
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
    return
  }
  toast.success(t('common.messages.save_success'))
  await afterMemberChange()
}

/** 把这条任职的部门设为该成员的主部门 */
async function setPrimary(member: MembershipRow) {
  try {
    await setPrimaryMembership(member)
    toast.success(t('organization.departments.primary_set'))
    await afterMemberChange()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

/** 确认后把成员移出部门 */
function confirmRemoveMember(member: MembershipRow) {
  void confirmDanger({
    title: t('organization.departments.member_actions.remove'),
    content: t('organization.departments.confirm_remove_member', { name: member.displayName }),
    okText: t('common.actions.confirm'),
    cancelText: t('common.actions.cancel'),
    // 只解除归属，账号还在
    onOk: async () => {
      try {
        await removeMembership(member.id)
        toast.success(t('organization.departments.member_removed'))
        await afterMemberChange()
      }
      catch (error) {
        toast.danger((error as Error).message || t('common.messages.operation_failed'))
      }
    },
  })
}
</script>

<template>
  <SchemaPage
    ref="schemaPageRef"
    :schema="schema"
    @action="onAction"
  >
    <XhDialogRoot v-model:open="detail.open.value">
      <XhDialogContent class="xh-mgmt-detail-modal max-w-3xl">
        <XhDialogHeader>
          <!-- 标题取树里的这一行，弹窗打开期间一直在 -->
          <XhDialogTitle>
            <div v-if="detailRow" class="det-hd-entity">
              <div class="det-hd-ico">
                <Icon icon="tabler:building" width="22" height="22" />
              </div>
              <div class="min-w-0">
                <div class="det-hd-name">
                  {{ detailRow.name }}
                </div>
                <div class="det-hd-sub">
                  {{ detailRow.code }}
                </div>
              </div>
            </div>
          </XhDialogTitle>
        </XhDialogHeader>
        <XhDialogCloseTrigger />
        <XhDialogBody class="xh-overlay-body">
          <div v-if="detail.loading.value" class="modal-loading">
            {{ t('common.statuses.loading') }}
          </div>
          <!-- 面板内容各不相同，标签与面板手摆而不喂 collection -->
          <XhTabsRoot v-else-if="detail.detail.value" default-value="overview" variant="line">
            <XhTabsList>
              <XhTabsTrigger value="overview">
                {{ t('organization.departments.tabs.overview') }}
              </XhTabsTrigger>
              <XhTabsTrigger value="children">
                {{ t('organization.departments.tabs.children', { count: childRows.length }) }}
              </XhTabsTrigger>
              <XhTabsTrigger v-if="canReadMembers()" value="members">
                {{ t('organization.departments.tabs.members', { count: detail.detail.value.memberCount }) }}
              </XhTabsTrigger>
              <XhTabsIndicator />
            </XhTabsList>
            <XhTabsContent value="overview">
              <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.code') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ detail.detail.value.department.code }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.type') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ departmentTypeLabels[detail.detail.value.department.departmentType] }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.parent') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ detail.detail.value.ancestors[0]?.name ?? '-' }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.leader') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ formatNullable(detail.detail.value.leaderUserName) }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.status') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>
                    <XhTagRoot variant="subtle" size="sm" :tone="statusTone(detail.detail.value.department.status)">
                      <XhTagLabel>{{ statusLabel(detail.detail.value.department.status) }}</XhTagLabel>
                    </XhTagRoot>
                  </XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.order') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ detail.detail.value.department.order }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.created_at') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ formatDate(detail.detail.value.department.createdAt) }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.member_count') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ detail.detail.value.memberCount }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.child_count') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ detail.detail.value.childCount }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.phone') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ formatNullable(detail.detail.value.department.phone) }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.email') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ formatNullable(detail.detail.value.department.email) }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem>
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.address') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ formatNullable(detail.detail.value.department.address) }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <!-- 跨列项排在末尾：边框按子节点奇偶画竖线，跨列项之后的项奇偶会与实际列位错开 -->
                <XhDescriptionsItem style="grid-column: span 2">
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.path') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ detail.path.value }}</XhDescriptionsValue>
                </XhDescriptionsItem>
                <XhDescriptionsItem style="grid-column: span 2">
                  <XhDescriptionsLabel>{{ t('organization.departments.fields.description') }}</XhDescriptionsLabel>
                  <XhDescriptionsValue>{{ formatNullable(detail.detail.value.department.description) }}</XhDescriptionsValue>
                </XhDescriptionsItem>
              </XhDescriptionsRoot>
            </XhTabsContent>
            <XhTabsContent value="children">
              <div class="xh-detail-table-wrap">
                <XDataTable
                  v-if="childRows.length"
                  :columns="childColumns"
                  :data="childRows"
                  row-key="id"
                />
                <XhEmptyStateRoot v-else size="sm" class="py-8">
                  <XhEmptyStateIndicator>
                    <Icon icon="lucide:inbox" width="24" />
                  </XhEmptyStateIndicator>
                  <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
                  <XhEmptyStateDescription>{{ t('organization.departments.empty_children') }}</XhEmptyStateDescription>
                </XhEmptyStateRoot>
              </div>
            </XhTabsContent>
            <XhTabsContent v-if="canReadMembers()" value="members">
              <div v-if="canAddMember" class="member-toolbar">
                <XhButton size="sm" variant="subtle" tone="brand" @click="openAddMember">
                  {{ t('organization.departments.member_actions.add') }}
                </XhButton>
              </div>
              <div class="xh-detail-table-wrap">
                <XDataTable
                  v-if="detail.members.value.length"
                  :columns="memberColumns"
                  :data="detail.members.value"
                  row-key="id"
                />
                <XhEmptyStateRoot v-else size="sm" class="py-8">
                  <XhEmptyStateIndicator>
                    <Icon icon="lucide:inbox" width="24" />
                  </XhEmptyStateIndicator>
                  <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
                  <XhEmptyStateDescription>{{ t('organization.departments.empty_members') }}</XhEmptyStateDescription>
                </XhEmptyStateRoot>
              </div>
            </XhTabsContent>
          </XhTabsRoot>
          <XhEmptyStateRoot v-else class="py-12">
            <XhEmptyStateIndicator>
              <Icon icon="lucide:inbox" width="28" />
            </XhEmptyStateIndicator>
            <XhEmptyStateTitle>{{ t('common.no_data') }}</XhEmptyStateTitle>
            <XhEmptyStateDescription>{{ detail.error.value || t('organization.departments.detail_not_found') }}</XhEmptyStateDescription>
          </XhEmptyStateRoot>
        </XhDialogBody>
        <XhDialogFooter>
          <XhButton variant="subtle" size="sm" @click="detail.open.value = false">
            {{ t('common.actions.close') }}
          </XhButton>
          <XhButton
            v-if="detailRow && hasPermission('organization.departments.update')"
            variant="subtle"
            size="sm"
            tone="brand"
            @click="editFromDetail"
          >
            {{ t('common.actions.edit') }}
          </XhButton>
        </XhDialogFooter>
      </XhDialogContent>
    </XhDialogRoot>

    <XEditModal
      v-model:show="editor.open.value"
      :title="modalTitle"
      :loading="editor.submitting.value"
      :form-id="editFormId"
    >
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="department-form" @submit="onSubmit">
        <XhFieldRoot :invalid="departmentErrors.invalid('name')" required>
          <XhFieldLabel>{{ t('organization.departments.fields.name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.name" name="name" clearable />
          </XhFieldControl>
          <XhFieldErrorText>{{ departmentErrors.error('name') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="departmentErrors.invalid('code')" :required="!editor.isEdit.value">
          <XhFieldLabel>{{ t('organization.departments.fields.code') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.code" name="code" clearable autocomplete="off" :disabled="editor.isEdit.value" :placeholder="t('organization.departments.code_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ departmentErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.fields.type') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.departmentType" name="departmentType" :options="departmentTypeOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.fields.parent') }}</XhFieldLabel>
          <XhFieldControl>
            <XTreeSelect v-model:value="editor.form.parentId" name="parentId" :options="editor.parentOptions.value" clearable :placeholder="t('organization.departments.parent_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="canPickLeader">
          <XhFieldLabel>{{ t('organization.departments.fields.leader') }}</XhFieldLabel>
          <XhFieldControl>
            <XCombobox
              v-model:value="editor.form.leaderUserId"
              name="leaderUserId"
              remote
              :options="editor.leaderOptions.value"
              :loading="editor.leaderLoading.value"
              clearable
              :placeholder="t('organization.departments.leader_placeholder')"
              @search="onSearchLeaders"
            />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.fields.order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="editor.form.order" name="order" :min="0" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="editor.isEdit.value">
          <XhFieldLabel>{{ t('organization.departments.fields.status') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.status" name="status" :options="statusOptions" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.fields.phone') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.phone" name="phone" clearable autocomplete="off" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.fields.email') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.email" name="email" clearable autocomplete="off" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('organization.departments.fields.address') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.address" name="address" clearable autocomplete="off" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('organization.departments.fields.description') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.description" name="description" type="textarea" :rows="3" clearable />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <XEditModal
      v-model:show="memberEditor.open.value"
      :title="memberModalTitle"
      :loading="memberEditor.submitting.value"
      :save-disabled="!memberEditor.isEdit.value && !memberEditor.form.userId"
      :form-id="memberFormId"
    >
      <XhFormRoot :id="memberFormId" class="xh-edit-form-grid" data-testid="membership-form" @submit="onMemberSubmit">
        <XhFieldRoot v-if="!memberEditor.isEdit.value" class="xh-span-2" required>
          <XhFieldLabel>{{ t('organization.departments.members.user') }}</XhFieldLabel>
          <XhFieldControl>
            <XCombobox
              v-model:value="memberEditor.form.userId"
              name="userId"
              :options="memberEditor.userOptions.value"
              :loading="memberEditor.optionsLoading.value"
              clearable
              :placeholder="t('organization.departments.user_placeholder')"
            />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="canPickPosition">
          <XhFieldLabel>{{ t('organization.departments.members.position') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect
              v-model:value="memberEditor.form.positionId"
              name="positionId"
              :options="memberEditor.positionOptions.value"
              :loading="memberEditor.optionsLoading.value"
              clearable
              :placeholder="t('organization.departments.position_placeholder')"
            />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.members.employee_number') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="memberEditor.form.employeeNumber" name="employeeNumber" clearable autocomplete="off" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.members.job_grade') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="memberEditor.form.jobGrade" name="jobGrade" clearable autocomplete="off" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.members.hired_at') }}</XhFieldLabel>
          <XhFieldControl>
            <XDatePicker v-model:value="memberEditor.form.hiredAt" name="hiredAt" clearable />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.departments.members.order') }}</XhFieldLabel>
          <XhFieldControl>
            <XNumberInput v-model:value="memberEditor.form.order" name="order" :min="0" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!memberEditor.isEdit.value">
          <XhFieldLabel>{{ t('organization.departments.members.primary') }}</XhFieldLabel>
          <XhFieldControl>
            <XhSwitch v-model:checked="memberEditor.form.isPrimary" name="isPrimary" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('organization.departments.members.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="memberEditor.form.remark" name="remark" type="textarea" :rows="2" clearable />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </SchemaPage>
</template>

<style scoped>
.xh-detail-table-wrap {
  width: 100%;
}

.member-toolbar {
  display: flex;
  justify-content: flex-end;
  margin-bottom: var(--xh-space-2);
}
</style>
