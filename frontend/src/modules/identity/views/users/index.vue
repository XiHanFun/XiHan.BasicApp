<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { Tone } from '@xihan-ui/core'
import type { MembershipRow } from './use-user-detail'
import type { RoleGrantItem } from './use-user-roles'
import type { LoginPolicyField, UserGender, UserRow, UserStatus } from './use-users'
import type { GrantTransferGroup, ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance, XDataTableColumn } from '~/components'
import type { TwoFactorMethod } from '~/contracts'
import type { SelectOption } from '~/types'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhButton, XhButtonIndicator, XhButtonLabel, XhDescriptionsItem, XhDescriptionsLabel, XhDescriptionsRoot, XhDescriptionsValue, XhDialogBody, XhDialogCloseTrigger, XhDialogContent, XhDialogFooter, XhDialogHeader, XhDialogRoot, XhDialogTitle, XhDrawerBody, XhDrawerCloseTrigger, XhDrawerContent, XhDrawerFooter, XhDrawerHeader, XhDrawerRoot, XhDrawerTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormRoot, XhSwitch, XhTabsContent, XhTabsIndicator, XhTabsList, XhTabsRoot, XhTabsTrigger, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, h, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import AccessRoleDataScopeEditor from '@/modules/access/views/roles/components/AccessRoleDataScopeEditor.vue'
import DataScopeDimensionFields from '@/modules/access/views/roles/components/DataScopeDimensionFields.vue'
import GrantConditionsDrawer from '@/modules/access/views/roles/components/GrantConditionsDrawer.vue'
import { deleteConfirmText, Icon, renderCopyField, renderRowActionMenu, renderTag, schemaGuideTarget, SchemaPage, XDataTable, XDatePicker, XEditModal, XFieldLabel, XGrantTransfer, XInput, XNumberInput, XPermissionTransfer, XSelect, XUserAvatar } from '~/components'
import { dialog, runWithToast, toast, toastLoadFailed, useFieldErrors } from '~/composables'
import { LOCALE_OPTIONS, PLATFORM_TENANT_ID } from '~/constants'
import { useAuthStore, useUserStore } from '~/stores'
import { formatDate, generateTempPassword, IP_ALLOW_LIST_MAX, localeLabel, orDash } from '~/utils'
import { deviceLabel, formatDuration } from '../online-users/use-online-users'
import { useUserDataScope } from './use-user-data-scope'
import { useUserDepartments } from './use-user-departments'
import { useUserDetail } from './use-user-detail'
import { useUserGrants } from './use-user-grants'
import { useUserRoles } from './use-user-roles'
import { displayNameOf, forceSignOut, loadDepartmentOptions, loadRoleOptions, loginPolicyProblems, passwordResetProblems, resetUserTwoFactor, revokeUserTrustedDevices, setUserDisabled, setUserLocked, usePasswordReset, USER_GENDERS, USER_STATUSES, userFormProblems, usersResource, useUserEditor } from './use-users'

defineOptions({ name: 'IdentityUsersView' })

const { t } = useI18n()
const auth = useAuthStore()
const userStore = useUserStore()
/** 导入的这批用户共用的初始密码：先给一个随机的，导入弹窗里可改；要明文显示，导入后由管理员转交 */
const importPassword = ref(generateTempPassword())
const resource = usersResource(() => importPassword.value)
const editor = useUserEditor(() => auth.can('identity.users.login-policy'))
const passwordReset = usePasswordReset()
const detail = useUserDetail()
const roleAssign = useUserRoles()
const departments = useUserDepartments()
// 直接授权与成员数据范围（后端在 Access）
const grants = useUserGrants(() => t('identity.users.grants.group_outside'))
const dataScope = useUserDataScope()
/** 授权条件抽屉 */
const conditionsVisible = ref(false)
const conditionsUser = ref<UserRow | null>(null)

/** 弹窗的保存钮靠这些 id 关联到各自的表单，点它才会走整表提交 */
const editFormId = useId()
const resetFormId = useId()
const memberFormId = useId()
const schemaPageRef = ref<SchemaPageInstance | null>(null)
/** 前端自己查出的问题显示在字段下方；后端返回的错误用 toast */
const userErrors = useFieldErrors({
  validate: () => userFormProblems(t, editor.form, editor.isEdit.value),
  root: editFormId,
})
const policyErrors = useFieldErrors<LoginPolicyField>({
  // 没有这一栏（新建、没有设置权限、外部成员）时不校验
  validate: () => editor.isEdit.value && editor.loadedPolicy.value
    ? loginPolicyProblems(t, editor.loginPolicy)
    : {},
  root: editFormId,
})
const resetErrors = useFieldErrors({
  validate: () => passwordResetProblems(t, passwordReset.form),
  root: resetFormId,
})

/** 按当前查询条件重新取列表 */
function reload() {
  void schemaPageRef.value?.reload()
}

/** 调用方在平台侧（没有进入任何租户） */
const isPlatformCaller = () => auth.tenantId === null
/**
 * 用户是否属于调用方这一侧：注册在这一侧，或本租户的外部成员
 * 角色只能指派给同一侧的用户
 */
const isOwnSide = (row: UserRow) => row.isExternalMember || row.homeTenantId === (auth.tenantId ?? PLATFORM_TENANT_ID)
/**
 * 账号级操作（锁定、启停、重置、下线、删除）只对注册在这一侧的账号
 * 外部成员由其注册地维护
 */
const isHomeAccount = (row: UserRow) => !row.isExternalMember
/** 运维支持成员只能配角色：部门、数据范围、直授与模仿，后端都不算他们 */
const isTenantUser = (row: UserRow) => !row.isSupportMember
/** 后端拒绝对自己锁定、删除与模仿，入口随之收起 */
const isSelf = (row: UserRow) => row.id === auth.user?.id

/** 账号状态的文案；状态值是契约字面量，文案键静态写出以便 i18n 门禁核对 */
function statusLabel(status: UserStatus): string {
  switch (status) {
    case 'Locked': return t('identity.users.status.locked')
    case 'Disabled': return t('identity.users.status.disabled')
    default: return t('identity.users.status.active')
  }
}

/** 账号状态的语气：正常绿、锁定黄、停用红 */
function statusTone(status: UserStatus): Tone {
  switch (status) {
    case 'Locked': return 'warning'
    case 'Disabled': return 'danger'
    default: return 'success'
  }
}

/** 注册地：平台账号写「平台」，其余显示租户 ID */
function homeTenantLabel(homeTenantId: string): string {
  return homeTenantId === PLATFORM_TENANT_ID
    ? t('identity.users.home.platform')
    : homeTenantId
}

/** 性别的文案，没设置的写未知 */
function genderLabel(gender: UserGender): string {
  switch (gender) {
    case 'Male': return t('common.gender.male')
    case 'Female': return t('common.gender.female')
    default: return t('identity.users.gender_unknown')
  }
}

/** 性别标签的颜色：男蓝、女黄、未知灰 */
function genderTone(gender: UserGender): Tone {
  switch (gender) {
    case 'Male': return 'info'
    case 'Female': return 'warning'
    default: return 'neutral'
  }
}

const statusOptions = computed<SelectOption[]>(() => USER_STATUSES.map(status => ({
  label: statusLabel(status),
  value: status,
})))
const genderOptions = computed<SelectOption[]>(() => USER_GENDERS.map(gender => ({
  label: genderLabel(gender),
  value: gender,
})))

// SchemaPage 的行类型在框架边界放宽（Record）：回调里按本页的行类型取用
const asRow = (row: object) => row as UserRow

/** 用户信息列：显示名加粗在上，@用户名在下 */
function renderUserInfo(row: UserRow) {
  return h('div', { class: 'min-w-0 leading-snug' }, [
    h('div', { class: 'flex items-center gap-1' }, [
      h('span', { class: 'truncate text-body font-semibold text-fg' }, displayNameOf(row)),
      row.isSystemAccount
        ? renderTag(t('identity.users.system_account_tag'), 'warning')
        : null,
      // 运维支持成员同时也算外部成员，只标更具体的那一枚
      row.isSupportMember
        ? renderTag(t('identity.users.support_member_tag'), 'info')
        : row.isExternalMember
          ? renderTag(t('identity.users.external_member_tag'), 'info')
          : null,
    ]),
    h('div', { class: 'truncate text-caption text-fg-muted' }, `@${row.userName}`),
  ])
}

/** 没有值的单元格：淡色的横线 */
function renderEmptyCell() {
  return h('span', { class: 'text-fg-muted' }, '-')
}

/** 角色列：逐个标签（后端只给启用的角色、生效中的指派） */
function renderRoles(row: UserRow) {
  return row.roleNames.length === 0
    ? renderEmptyCell()
    : h('div', { class: 'flex flex-wrap gap-1' }, row.roleNames.map(name => renderTag(name, 'info')))
}

/** 安全列：锁定与双因素，都没有即正常 */
function renderSecurity(row: UserRow) {
  const tags = [
    row.isLocked
      ? renderTag(t('identity.users.security_locked'), 'danger')
      : null,
    row.twoFactorEnabled
      ? renderTag(t('identity.users.security_two_factor'), 'success')
      : null,
  ].filter(tag => tag !== null)
  return tags.length === 0
    ? h('span', { class: 'text-fg-muted' }, t('identity.users.security_normal'))
    : h('div', { class: 'flex flex-wrap gap-1' }, tags)
}

// ── 字段单一事实源（列 + 搜索；仅搜索 / 仅导出字段 visible:false；order 控顺序；可排序与可筛选的只放后端白名单里的） ──
const fields = computed<ListFieldSchema[]>(() => [
  {
    key: 'keyword',
    title: t('identity.users.search'),
    dataType: 'string',
    visible: false,
    searchable: true,
    searchPlaceholder: t('identity.users.keyword_placeholder'),
    order: 0,
  },
  {
    key: 'avatarFileId',
    title: t('identity.users.fields.avatar'),
    dataType: 'string',
    render: row => h(XUserAvatar, {
      avatar: asRow(row).avatarFileId ?? null,
      name: displayNameOf(asRow(row)),
      size: 40,
    }),
    width: 80,
    order: 0.5,
  },
  {
    key: 'userName',
    title: t('identity.users.fields.user_info'),
    dataType: 'string',
    sortable: true,
    exportable: true,
    render: row => renderUserInfo(asRow(row)),
    minWidth: 180,
    order: 1,
  },
  {
    key: 'displayName',
    title: t('identity.users.fields.display_name'),
    dataType: 'string',
    visible: false,
    exportable: true,
    order: 1.5,
  },
  {
    key: 'email',
    title: t('identity.users.fields.email'),
    dataType: 'email',
    advancedSearch: true,
    exportable: true,
    minWidth: 180,
    order: 2,
  },
  {
    key: 'phoneNumber',
    title: t('identity.users.fields.phone'),
    dataType: 'phone',
    advancedSearch: true,
    searchPlaceholder: t('identity.users.phone_placeholder'),
    exportable: true,
    width: 140,
    order: 3,
  },
  {
    key: 'gender',
    title: t('identity.users.fields.gender'),
    dataType: 'enum',
    advancedSearch: true,
    searchMultiple: true,
    options: genderOptions.value,
    searchPlaceholder: t('identity.users.gender_placeholder'),
    exportable: true,
    render: row => renderTag(genderLabel(asRow(row).gender), genderTone(asRow(row).gender)),
    width: 80,
    order: 3.1,
  },
  // 仅搜索：角色（启用的角色、生效中的指派）、部门（含下级，部门是租户侧数据）
  {
    key: 'roleId',
    title: t('identity.users.fields.roles'),
    dataType: 'enum',
    visible: false,
    advancedSearch: true,
    searchFilterable: true,
    optionsLoader: loadRoleOptions,
    permission: 'access.roles.read',
    searchPlaceholder: t('identity.users.role_placeholder'),
    order: 3.2,
  },
  ...(isPlatformCaller()
    ? []
    : [
        {
          key: 'departmentId',
          title: t('identity.users.fields.departments'),
          dataType: 'enum' as const,
          visible: false,
          advancedSearch: true,
          searchFilterable: true,
          optionsLoader: loadDepartmentOptions,
          permission: 'organization.departments.read',
          searchPlaceholder: t('identity.users.department_placeholder'),
          order: 3.3,
        },
      ]),
  {
    key: 'country',
    title: t('identity.users.fields.country'),
    dataType: 'string',
    exportable: true,
    ellipsis: true,
    width: 120,
    order: 3.5,
  },
  {
    key: 'language',
    title: t('identity.users.fields.language'),
    dataType: 'enum',
    options: LOCALE_OPTIONS,
    exportable: true,
    render: row => localeLabel(asRow(row).language),
    width: 110,
    order: 3.6,
  },
  // 平台看得见全部用户，注册地一列才有区分意义；租户里的外部成员在用户信息列带标记
  ...(isPlatformCaller()
    ? [
        {
          key: 'homeTenantId',
          title: t('identity.users.fields.home_tenant'),
          dataType: 'string' as const,
          exportable: true,
          render: (row: object) => homeTenantLabel(asRow(row).homeTenantId),
          ellipsis: true,
          width: 120,
          order: 4,
        },
      ]
    : []),
  {
    key: 'status',
    title: t('identity.users.fields.status'),
    dataType: 'enum',
    searchable: true,
    searchMultiple: true,
    searchPlaceholder: t('identity.users.status_placeholder'),
    options: statusOptions.value,
    exportable: true,
    render: row => renderTag(statusLabel(asRow(row).status), statusTone(asRow(row).status)),
    width: 100,
    order: 5,
  },
  {
    key: 'roleNames',
    title: t('identity.users.fields.roles'),
    dataType: 'string',
    exportable: true,
    render: row => renderRoles(asRow(row)),
    minWidth: 160,
    order: 5.1,
  },
  // 部门是租户侧数据：平台一侧没有这一列
  ...(isPlatformCaller()
    ? []
    : [
        {
          key: 'departmentName',
          title: t('identity.users.fields.department'),
          dataType: 'string' as const,
          exportable: true,
          render: (row: object) => asRow(row).departmentName
            ? renderTag(asRow(row).departmentName!, 'neutral')
            : renderEmptyCell(),
          minWidth: 120,
          order: 5.2,
        },
      ]),
  {
    key: 'security',
    title: t('identity.users.fields.security'),
    dataType: 'string',
    render: row => renderSecurity(asRow(row)),
    width: 120,
    order: 5.3,
  },
  {
    key: 'lastLoginAt',
    title: t('identity.users.fields.last_login_at'),
    dataType: 'datetime',
    exportable: true,
    minWidth: 170,
    order: 6,
  },
  {
    key: 'lastLoginIp',
    title: t('identity.users.fields.last_login_ip'),
    dataType: 'string',
    exportable: true,
    minWidth: 130,
    order: 6.1,
  },
  {
    key: 'createdAt',
    title: t('identity.users.fields.created_at'),
    dataType: 'datetime',
    sortable: true,
    advancedSearch: true,
    searchRange: true,
    exportable: true,
    minWidth: 170,
    order: 7,
  },
])

/**
 * 导入列：key 与 users.import 的行字段同名
 * 列表的「用户信息」一列合并了头像、显示名与用户名，部门与角色列显示名称而导入要编码，所以单独列出
 */
const importFields = computed<ListFieldSchema[]>(() => [
  {
    key: 'userName',
    title: t('identity.users.fields.user_name'),
    dataType: 'string',
    required: true,
    importHint: t('identity.users.import.user_name_hint'),
    order: 1,
  },
  {
    key: 'displayName',
    title: t('identity.users.fields.display_name'),
    dataType: 'string',
    required: true,
    order: 2,
  },
  {
    key: 'email',
    title: t('identity.users.fields.email'),
    dataType: 'email',
    order: 3,
  },
  {
    key: 'phoneNumber',
    title: t('identity.users.fields.phone'),
    dataType: 'phone',
    order: 4,
  },
  {
    key: 'realName',
    title: t('identity.users.fields.real_name'),
    dataType: 'string',
    order: 5,
  },
  {
    key: 'gender',
    title: t('identity.users.fields.gender'),
    dataType: 'enum',
    options: genderOptions.value,
    order: 6,
  },
  {
    key: 'birthday',
    title: t('identity.users.fields.birthday'),
    dataType: 'date',
    order: 7,
  },
  {
    key: 'country',
    title: t('identity.users.fields.country'),
    dataType: 'string',
    order: 8,
  },
  {
    key: 'language',
    title: t('identity.users.fields.language'),
    dataType: 'enum',
    options: LOCALE_OPTIONS,
    importHint: t('identity.users.language_placeholder'),
    order: 8.5,
  },
  // 部门只在租户侧
  ...(isPlatformCaller()
    ? []
    : [
        {
          key: 'departmentCode',
          title: t('identity.users.import.department_code'),
          dataType: 'string' as const,
          permission: 'organization.memberships.create',
          importHint: t('identity.users.import.department_code_hint'),
          order: 9,
        },
      ]),
  {
    key: 'roleCodes',
    title: t('identity.users.import.role_codes'),
    dataType: 'string',
    permission: 'access.roles.assign',
    importHint: t('identity.users.import.role_codes_hint'),
    order: 10,
  },
  {
    key: 'remark',
    title: t('identity.users.fields.remark'),
    dataType: 'string',
    order: 11,
  },
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'identity.users',
  pageName: t('identity.users.title'),
  exportPermission: 'identity.users.read',
  importPermission: 'identity.users.create',
  importFields: importFields.value,
  importReady: () => importPassword.value !== '',
  batchRemovable: true,
  removePermission: 'identity.users.delete',
  statusPermission: 'identity.users.disable',
  rowKey: 'id',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  // 页面引导：接在列表页通用的一章之后，讲本页的业务列与操作；目标不在（没有权限、列被隐藏、没有数据）的步骤自动去掉
  guide: {
    version: 1,
    steps: [
      {
        id: 'create',
        target: schemaGuideTarget.action('create'),
        titleKey: 'identity.users.guide.create.title',
        descriptionKey: 'identity.users.guide.create.description',
        placement: 'bottom-start',
      },
      {
        id: 'user_info',
        target: schemaGuideTarget.cell('userName'),
        titleKey: 'identity.users.guide.user_info.title',
        descriptionKey: 'identity.users.guide.user_info.description',
        placement: 'right',
      },
      {
        id: 'status',
        target: schemaGuideTarget.column('status'),
        titleKey: 'identity.users.guide.status.title',
        descriptionKey: 'identity.users.guide.status.description',
        placement: 'bottom',
      },
      {
        id: 'security',
        target: schemaGuideTarget.column('security'),
        titleKey: 'identity.users.guide.security.title',
        descriptionKey: 'identity.users.guide.security.description',
        placement: 'bottom',
      },
      {
        id: 'roles',
        target: schemaGuideTarget.column('roleNames'),
        titleKey: 'identity.users.guide.roles.title',
        descriptionKey: 'identity.users.guide.roles.description',
        placement: 'bottom',
      },
      {
        id: 'row_actions',
        target: schemaGuideTarget.rowActions(),
        titleKey: 'identity.users.guide.row_actions.title',
        descriptionKey: 'identity.users.guide.row_actions.description',
        placement: 'left',
      },
    ],
  },
  actions: [
    {
      key: 'create',
      title: t('identity.users.actions.create'),
      scope: 'page',
      tone: 'brand',
      icon: 'lucide:plus',
      permission: 'identity.users.create',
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
      permission: 'identity.users.update',
    },
    // 回显要读角色；指派只对同一侧的用户成立（平台角色给平台账号、租户角色给本租户用户）
    {
      key: 'assignRoles',
      title: t('identity.users.actions.assign_roles'),
      scope: 'row',
      icon: 'lucide:users-round',
      visible: row => isOwnSide(asRow(row)) && auth.can('access.roles.read'),
      permission: 'access.roles.assign',
    },
    // 直接授权只对同一侧的用户成立；数据范围覆盖只在租户侧
    {
      key: 'grantPermissions',
      title: t('identity.users.actions.grant_permissions'),
      scope: 'row',
      icon: 'lucide:key-round',
      visible: row => isOwnSide(asRow(row)) && isTenantUser(asRow(row)),
      permission: 'access.user-grants.read',
    },
    {
      key: 'conditions',
      title: t('access.conditions.open'),
      scope: 'row',
      icon: 'lucide:filter',
      visible: row => isOwnSide(asRow(row)) && isTenantUser(asRow(row)),
      permission: 'access.permission-conditions.read',
    },
    {
      key: 'dataScope',
      title: t('identity.users.actions.data_scope'),
      scope: 'row',
      icon: 'lucide:scan-eye',
      visible: row => !isPlatformCaller() && isOwnSide(asRow(row)) && isTenantUser(asRow(row)),
      permission: 'access.user-data-scopes.read',
    },
    // 部门与岗位是租户侧数据：平台态不出这个入口
    {
      key: 'departments',
      title: t('identity.users.actions.departments'),
      scope: 'row',
      icon: 'lucide:building-2',
      visible: row => !isPlatformCaller() && isTenantUser(asRow(row)),
      permission: 'organization.memberships.read',
    },
    {
      key: 'lock',
      title: t('identity.users.actions.lock'),
      scope: 'row',
      tone: 'warning',
      icon: 'lucide:lock',
      confirm: true,
      confirmText: row => t('identity.users.confirm_lock', {
        name: displayNameOf(asRow(row)),
      }),
      visible: row => isHomeAccount(asRow(row)) && asRow(row).status !== 'Locked' && !isSelf(asRow(row)) && !asRow(row).isSystemAccount,
      permission: 'identity.users.lock',
    },
    {
      key: 'unlock',
      title: t('identity.users.actions.unlock'),
      scope: 'row',
      icon: 'lucide:lock-open',
      confirm: true,
      confirmText: row => t('identity.users.confirm_unlock', {
        name: displayNameOf(asRow(row)),
      }),
      visible: row => isHomeAccount(asRow(row)) && asRow(row).status === 'Locked',
      permission: 'identity.users.lock',
    },
    {
      key: 'disable',
      title: t('identity.users.actions.disable'),
      scope: 'row',
      tone: 'warning',
      icon: 'lucide:ban',
      confirm: true,
      confirmText: row => t('identity.users.confirm_disable', {
        name: displayNameOf(asRow(row)),
      }),
      visible: row => isHomeAccount(asRow(row)) && asRow(row).status !== 'Disabled' && !isSelf(asRow(row)) && !asRow(row).isSystemAccount,
      permission: 'identity.users.disable',
    },
    {
      key: 'enable',
      title: t('identity.users.actions.enable'),
      scope: 'row',
      icon: 'lucide:circle-check',
      confirm: true,
      confirmText: row => t('identity.users.confirm_enable', {
        name: displayNameOf(asRow(row)),
      }),
      visible: row => isHomeAccount(asRow(row)) && asRow(row).status === 'Disabled',
      permission: 'identity.users.disable',
    },
    // 按人强制下线：列出此人在当前一侧的会话再走 sessions.revoke，要能看会话
    {
      key: 'forceSignOut',
      title: t('identity.users.actions.force_sign_out'),
      scope: 'row',
      tone: 'warning',
      icon: 'lucide:log-out',
      confirm: true,
      confirmText: row => t('identity.users.confirm_force_sign_out', {
        name: displayNameOf(asRow(row)),
      }),
      visible: row => isHomeAccount(asRow(row)) && !isSelf(asRow(row)) && auth.can('identity.sessions.read'),
      permission: 'identity.sessions.revoke',
    },
    {
      key: 'resetPassword',
      title: t('identity.users.actions.reset_password'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:key-square',
      visible: row => isHomeAccount(asRow(row)) && !asRow(row).isSystemAccount,
      permission: 'identity.users.reset-password',
    },
    // 列表带了双因素标记：没开的人不出这个入口
    {
      key: 'resetTwoFactor',
      title: t('identity.users.actions.reset_two_factor'),
      scope: 'row',
      tone: 'warning',
      icon: 'lucide:shield-off',
      confirm: true,
      confirmText: row => t('identity.users.confirm_reset_two_factor', {
        name: displayNameOf(asRow(row)),
      }),
      visible: row => isHomeAccount(asRow(row)) && asRow(row).twoFactorEnabled && !isSelf(asRow(row)),
      permission: 'identity.users.reset-two-factor',
    },
    // 可信设备免的是第二步：没开双因素的人没有可取消的
    {
      key: 'revokeTrustedDevices',
      title: t('identity.users.actions.revoke_trusted_devices'),
      scope: 'row',
      tone: 'warning',
      icon: 'lucide:shield-x',
      confirm: true,
      confirmText: row => t('identity.users.confirm_revoke_trusted_devices', {
        name: displayNameOf(asRow(row)),
      }),
      visible: row => isHomeAccount(asRow(row)) && asRow(row).twoFactorEnabled && !isSelf(asRow(row)),
      permission: 'identity.users.reset-two-factor',
    },
    // 模仿态里不能再模仿；目标须是正常状态的他人
    {
      key: 'impersonate',
      title: t('identity.users.actions.impersonate'),
      scope: 'row',
      icon: 'lucide:user-round-cog',
      confirm: true,
      confirmText: row => t('identity.users.impersonate_content', {
        name: displayNameOf(asRow(row)),
      }),
      visible: row => userStore.userInfo?.canImpersonate === true && asRow(row).status === 'Active' && !isSelf(asRow(row)) && isTenantUser(asRow(row)),
      permission: 'identity.impersonation.start',
    },
    {
      key: 'delete',
      title: t('common.actions.delete'),
      scope: 'row',
      tone: 'danger',
      icon: 'lucide:trash-2',
      confirm: true,
      confirmText: row => deleteConfirmText(t, displayNameOf(asRow(row))),
      visible: row => isHomeAccount(asRow(row)) && !isSelf(asRow(row)) && !asRow(row).isSystemAccount,
      permission: 'identity.users.delete',
    },
  ],
}))

// ── 行 / 页面操作分发 ──
/** 按动作键分发；除新建外都要带着行才处理 */
function onAction(payload: SchemaActionPayload) {
  const row = payload.row
    ? asRow(payload.row)
    : undefined
  switch (payload.key) {
    case 'create':
      userErrors.clear()
      policyErrors.clear()
      editor.startCreate()
      break
    case 'view':
      if (row)
        openDetail(row)
      break
    case 'edit':
      if (row) {
        userErrors.clear()
        policyErrors.clear()
        void openEdit(row)
      }
      break
    case 'assignRoles':
      if (row)
        void openRoles(row)
      break
    case 'departments':
      if (row)
        void openDepartments(row)
      break
    case 'grantPermissions':
      if (row)
        void grants.start(row)
      break
    case 'conditions':
      if (row) {
        conditionsUser.value = row
        conditionsVisible.value = true
      }
      break
    case 'dataScope':
      if (row)
        void dataScope.start(row, auth.can('access.data-scope-dimensions.read'))
      break
    case 'lock':
    case 'unlock':
      if (row)
        void toggleLock(row, payload.key === 'lock')
      break
    case 'disable':
    case 'enable':
      if (row)
        void toggleDisabled(row, payload.key === 'disable')
      break
    case 'forceSignOut':
      if (row)
        void signOut(row)
      break
    case 'resetPassword':
      if (row) {
        resetErrors.clear()
        passwordReset.start(row)
      }
      break
    case 'resetTwoFactor':
      if (row)
        void resetTwoFactor(row)
      break
    case 'revokeTrustedDevices':
      if (row)
        void revokeTrustedDevices(row)
      break
    case 'impersonate':
      if (row)
        void impersonate(row)
      break
    case 'delete':
      if (row)
        void removeRow(row)
      break
  }
}

// ── 新建 / 编辑 ──
const modalTitle = computed(() => editor.isEdit.value
  ? t('identity.users.edit_title', { name: editor.form.userName })
  : t('identity.users.create_title'))

/** 打开编辑弹窗，登录策略取不到时提示；弹窗里没有那一栏，保存也不会改它 */
async function openEdit(row: UserRow) {
  try {
    await editor.startEdit(row)
  }
  catch (error) {
    toastLoadFailed(error)
  }
}

/** 提交用户弹窗，存好后刷新列表；弹窗由 editor 自己关 */
async function onSubmit() {
  // 没填对的报在字段下方，不发请求；两组都查一遍，问题一次报全
  const policyValid = policyErrors.check()
  if (!userErrors.check() || !policyValid)
    return
  await runWithToast('save', () => editor.submit(), reload)
}

// ── 账号动作 ──
/** 停用（会话下线、不能登录）或启用一个账号 */
async function toggleDisabled(row: UserRow, disabled: boolean) {
  try {
    await setUserDisabled(row.id, disabled)
    toast.success(disabled
      ? t('identity.users.disabled_done')
      : t('identity.users.enabled_done'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

/** 强制下线一个账号在当前一侧的会话 */
async function signOut(row: UserRow) {
  try {
    const count = await forceSignOut(row.id, t('identity.online_users.revoke_reason'))
    // 本来就没有在线会话，不算失败，只说明一句
    if (count === 0)
      toast.info(t('identity.users.no_sessions'))
    else
      toast.success(t('identity.users.signed_out', { n: count }))
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

/** 锁定（会话下线）或解锁一个账号 */
async function toggleLock(row: UserRow, locked: boolean) {
  try {
    await setUserLocked(row.id, locked)
    toast.success(locked
      ? t('identity.users.locked')
      : t('identity.users.unlocked'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

/** 重置双因素：清掉全部方式，此人下次只凭密码登录 */
async function resetTwoFactor(row: UserRow) {
  try {
    await resetUserTwoFactor(row.id)
    toast.success(t('identity.users.two_factor_reset'))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

/** 取消此人的全部可信设备，之后在那些设备上登录也要两步验证 */
async function revokeTrustedDevices(row: UserRow) {
  try {
    await revokeUserTrustedDevices(row.id)
    toast.success(t('identity.users.trusted_devices_revoked'))
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
  }
}

// ── 直接授权与数据范围 ──
const canEditGrants = computed(() => auth.can('access.user-grants.grant'))
const canEditDataScope = computed(() => auth.can('access.user-data-scopes.update'))

/** 保存直接授权，并按结果提示 */
async function saveGrants() {
  try {
    const saved = await grants.save()
    if (!saved) {
      toast.info(t('identity.users.grants.no_change'))
      return
    }
    // 全部转为审批时没有可报的保存，只给转审批的提示
    if (saved.grant + saved.deny + saved.revoke > 0 || saved.submitted.length === 0)
      toast.success(t('identity.users.grants.saved', saved))
    if (saved.submitted.length > 0)
      toast.info(saved.submitted.join('; '))
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
}

/** 保存成员数据范围，存好后关抽屉 */
async function saveDataScope() {
  // 还在装载或没选够时不会提交，抽屉留着
  await runWithToast('save', () => dataScope.save(), () => {
    dataScope.open.value = false
  })
}

/** 删除一个账号 */
async function removeRow(row: UserRow) {
  await runWithToast('delete', () => resource.remove?.(row.id), reload)
}

/**
 * 模仿登录，成功后整页重建
 * 平台里模仿进目标的注册地（平台账号即平台）；租户里不传，沿用当前租户
 */
async function impersonate(row: UserRow) {
  try {
    await auth.startImpersonation({
      targetUserId: row.id,
      tenantId: isPlatformCaller()
        ? row.homeTenantId
        : null,
    })
  }
  catch (error) {
    toast.danger((error as Error).message || t('identity.users.impersonate_failed'))
  }
}

// ── 重置密码：预填随机密码，提交后出一次性的复制框 ──
const resetTitle = computed(() => t('identity.users.reset_title', {
  name: passwordReset.target.value
    ? displayNameOf(passwordReset.target.value)
    : '',
}))

/** 提交重置密码，成功后把设下的密码显示一次供复制 */
async function onResetSubmit() {
  if (!resetErrors.check())
    return
  const row = passwordReset.target.value
  let password: null | string
  try {
    password = await passwordReset.submit()
  }
  catch (error) {
    // 被拒（如不合密码策略）时弹窗留着，换一个再提交
    toast.danger((error as Error).message || t('common.messages.operation_failed'))
    return
  }
  if (!row || password === null)
    return
  void dialog.success({
    title: t('identity.users.reset_done_title'),
    okText: t('common.actions.close'),
    // 新密码只在这里显示一次，带复制钮
    content: () => renderCopyField(password, t('identity.users.reset_done_content', {
      name: displayNameOf(row),
    }), t('identity.users.reset_copy')),
  })
}

// ── 查看详情：角色要能读角色且同一侧；部门只在租户侧且能读归属 ──
function openDetail(row: UserRow) {
  void detail.show(row, {
    roles: isOwnSide(row) && auth.can('access.roles.read'),
    departments: !isPlatformCaller() && auth.can('organization.memberships.read'),
  })
}

/** 双因素方式的文案（认证器写 TOTP） */
function twoFactorMethodLabel(method: TwoFactorMethod): string {
  switch (method) {
    case 'Email': return t('identity.users.two_factor_email')
    case 'Phone': return t('identity.users.two_factor_phone')
    default: return 'TOTP'
  }
}

/** 详情的徽标：验证状态、双因素、锁定、失败次数与外部成员；外部成员没有账号安全一节，只有身份那一枚 */
const detailBadges = computed<{ label: string, tone: Tone, icon: string }[]>(() => {
  const current = detail.detail.value
  if (!current)
    return []
  const badges: { label: string, tone: Tone, icon: string }[] = []
  const security = current.security
  if (security) {
    badges.push(security.emailVerified
      ? {
          label: t('identity.users.badge.email_verified'),
          tone: 'success',
          icon: 'lucide:mail',
        }
      : {
          label: t('identity.users.badge.email_unverified'),
          tone: 'neutral',
          icon: 'lucide:mail',
        })
    badges.push(security.phoneVerified
      ? {
          label: t('identity.users.badge.phone_verified'),
          tone: 'success',
          icon: 'lucide:phone',
        }
      : {
          label: t('identity.users.badge.phone_unverified'),
          tone: 'neutral',
          icon: 'lucide:phone',
        })
    if (security.twoFactorEnabled)
      badges.push({ label: `2FA: ${security.twoFactorMethods.map(twoFactorMethodLabel).join('+')}`, tone: 'info', icon: 'lucide:shield-check' })
    if (security.isLocked) {
      badges.push({
        label: t('identity.users.badge.account_locked'),
        tone: 'danger',
        icon: 'lucide:lock',
      })
    }
    if (security.trustedDeviceCount > 0) {
      badges.push({
        label: t('identity.users.badge.trusted_devices', { count: security.trustedDeviceCount }),
        tone: 'info',
        icon: 'lucide:shield-check',
      })
    }
    if (security.failedAccessCount > 0) {
      badges.push({
        label: t('identity.users.badge.failed_login', { count: security.failedAccessCount }),
        tone: 'warning',
        icon: 'lucide:triangle-alert',
      })
    }
  }
  if (current.user.isSupportMember) {
    badges.push({
      label: t('identity.users.badge.support_member'),
      tone: 'info',
      icon: 'lucide:building-2',
    })
  }
  else if (current.user.isExternalMember) {
    badges.push({
      label: t('identity.users.badge.external_member'),
      tone: 'info',
      icon: 'lucide:building-2',
    })
  }
  return badges
})

/** 当前会话那一行的标题：设备 · 浏览器 */
function sessionTitle(device: null | string | undefined, browser: null | string | undefined): string {
  return browser
    ? `${deviceLabel(device, t)} · ${browser}`
    : deviceLabel(device, t)
}

/** 部门归属的标签文案：部门 · 岗位，主部门另加标注 */
function membershipLabel(membership: MembershipRow): string {
  const text = membership.positionName
    ? `${membership.departmentName} · ${membership.positionName}`
    : membership.departmentName
  return membership.isPrimary
    ? t('identity.users.primary_label', { name: text })
    : text
}

// ── 分配角色抽屉 ──
const roleGroups = computed<GrantTransferGroup<RoleGrantItem>[]>(() => [
  { key: 'roles', name: '', items: roleAssign.items.value },
])

/** 打开分配角色抽屉，装载失败时提示 */
async function openRoles(row: UserRow) {
  try {
    await roleAssign.start(row)
  }
  catch (error) {
    toast.danger((error as Error).message || t('identity.users.roles_load_failed'))
  }
}

/** 保存角色分配，没有改动就不发请求；成败都刷新列表上的角色 */
async function saveRoles() {
  if (!roleAssign.dirty.value) {
    toast.info(t('identity.users.roles_no_change'))
    return
  }
  try {
    const result = await roleAssign.save()
    // 全部转为审批时没有可报的保存，只给转审批的提示
    if (result.assigned + result.unassigned > 0 || result.submitted.length === 0)
      toast.success(t('identity.users.roles_saved', { assign: result.assigned, unassign: result.unassigned }))
    if (result.submitted.length > 0)
      toast.info(result.submitted.join('; '))
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
  // 逐个提交，有被拒的时候别的也可能已落地
  reload()
}

// ── 所属部门抽屉 ──
const canAddDepartment = computed(() => auth.can('organization.memberships.create') && auth.can('organization.departments.read'))
const canSetPrimaryDepartment = computed(() => auth.can('organization.memberships.update'))
const canRemoveDepartment = computed(() => auth.can('organization.memberships.delete'))
const canPickPosition = computed(() => canAddDepartment.value && auth.can('organization.positions.read'))

/** 打开所属部门抽屉；部门与岗位候选按权限装，装载失败时提示 */
async function openDepartments(row: UserRow) {
  try {
    await departments.start(row, { departments: canAddDepartment.value, positions: canPickPosition.value })
  }
  catch (error) {
    toast.danger((error as Error).message || t('identity.users.departments_load_failed'))
  }
}

/** 加入选中的部门，列表上的部门跟着刷新；没选部门时什么也不做 */
async function onAddDepartment() {
  try {
    if (await departments.add()) {
      toast.success(t('identity.users.department_added'))
      reload()
    }
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
}

/** 把一条归属设为主部门，列表上的部门跟着刷新 */
async function onSetPrimaryDepartment(membership: MembershipRow) {
  try {
    await departments.setPrimary(membership)
    toast.success(t('identity.users.primary_department_set', { name: membership.departmentName }))
    reload()
  }
  catch (error) {
    toast.danger((error as Error).message || t('common.messages.save_failed'))
  }
}

/** 移出部门前先确认 */
function confirmRemoveDepartment(membership: MembershipRow) {
  void dialog.confirm({
    title: t('identity.users.actions.remove_department'),
    content: t('identity.users.confirm_remove_department', { name: membership.departmentName }),
    badge: 'warning',
    tone: 'danger',
    /** 确认后移出并刷新列表；被拒时只提示原因 */
    onOk: async () => {
      try {
        await departments.remove(membership.id)
        toast.success(t('identity.users.department_removed'))
        reload()
      }
      catch (error) {
        toast.danger((error as Error).message || t('common.messages.delete_failed'))
      }
    },
  })
}

const membershipColumns = computed<XDataTableColumn<MembershipRow>[]>(() => [
  {
    key: 'departmentName',
    title: t('identity.users.member_form.department'),
    minWidth: 160,
    ellipsis: true,
  },
  {
    key: 'positionName',
    title: t('identity.users.member_form.position'),
    minWidth: 120,
    ellipsis: true,
    render: membership => membership.positionName ?? '-',
  },
  {
    key: 'isPrimary',
    title: t('identity.users.fields.primary'),
    width: 110,
    render: membership => membership.isPrimary
      ? renderTag(t('common.statuses.yes'), 'brand')
      : '-',
  },
  ...(canSetPrimaryDepartment.value || canRemoveDepartment.value
    ? [
        {
          key: 'actions',
          title: t('component.schema_page.actions_column'),
          width: 90,
          // 与列表页同一个「更多」菜单：主部门不必再设，要换主部门就给另一条设主
          render: (membership: MembershipRow) => renderRowActionMenu([
            ...(canSetPrimaryDepartment.value && !membership.isPrimary
              ? [
                  {
                    key: 'set-primary',
                    title: t('identity.users.actions.set_primary_department'),
                    icon: 'lucide:star',
                    disabled: departments.working.value,
                  },
                ]
              : []),
            ...(canRemoveDepartment.value
              ? [
                  {
                    key: 'remove',
                    title: t('identity.users.actions.remove_department'),
                    icon: 'lucide:user-minus',
                    tone: 'danger' as const,
                    disabled: departments.working.value,
                  },
                ]
              : []),
          ], t('component.schema_page.more'), (key) => {
            if (key === 'set-primary')
              void onSetPrimaryDepartment(membership)
            else
              confirmRemoveDepartment(membership)
          }),
        },
      ]
    : []),
])
</script>

<template>
  <SchemaPage
    ref="schemaPageRef"
    :schema="schema"
    @action="onAction"
  >
    <!-- 导入：这批用户共用的初始密码 -->
    <template #import-options>
      <XhFieldRoot required :invalid="importPassword === ''">
        <XFieldLabel :help="t('identity.users.import.password_help')">
          {{ t('identity.users.fields.password') }}
        </XFieldLabel>
        <div class="flex items-center gap-2">
          <XhFieldControl class="min-w-0 flex-1">
            <XInput v-model:value="importPassword" name="importPassword" autocomplete="off" />
          </XhFieldControl>
          <XhButton type="button" variant="subtle" size="sm" @click="importPassword = generateTempPassword()">
            <Icon icon="lucide:refresh-cw" width="14" height="14" />
            {{ t('identity.users.actions.generate_password') }}
          </XhButton>
        </div>
      </XhFieldRoot>
    </template>

    <!-- 新建 / 编辑 -->
    <XEditModal
      v-model:show="editor.open.value"
      :title="modalTitle"
      :loading="editor.submitting.value"
      :save-disabled="editor.readonly.value"
      :form-id="editFormId"
    >
      <XhAlertRoot v-if="editor.readonly.value" tone="info" class="mb-3" data-testid="external-hint">
        <XhAlertIndicator>
          <Icon icon="lucide:building-2" width="16" height="16" />
        </XhAlertIndicator>
        <XhAlertContent>
          <XhAlertDescription>{{ editor.editing.value?.isSupportMember ? t('identity.users.form_support_hint') : t('identity.users.form_external_hint') }}</XhAlertDescription>
        </XhAlertContent>
      </XhAlertRoot>
      <XhFormRoot :id="editFormId" class="xh-edit-form-grid" data-testid="user-form" @submit="onSubmit">
        <XhFieldRoot :invalid="userErrors.invalid('userName')" :required="!editor.isEdit.value">
          <XhFieldLabel>{{ t('identity.users.fields.user_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.userName" name="userName" clearable autocomplete="off" :disabled="editor.isEdit.value" />
          </XhFieldControl>
          <XhFieldErrorText>{{ userErrors.error('userName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot :invalid="userErrors.invalid('displayName')" required>
          <XhFieldLabel>{{ t('identity.users.fields.display_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.displayName" name="displayName" clearable :disabled="editor.readonly.value" />
          </XhFieldControl>
          <XhFieldErrorText>{{ userErrors.error('displayName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('identity.users.fields.real_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.realName" name="realName" clearable :max-length="50" :disabled="editor.readonly.value" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('identity.users.fields.email') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.email" name="email" type="email" clearable autocomplete="off" :disabled="editor.readonly.value" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('identity.users.fields.phone') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.phoneNumber" name="phoneNumber" type="tel" clearable autocomplete="off" :disabled="editor.readonly.value" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('identity.users.fields.gender') }}</XhFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.gender" name="gender" :options="genderOptions" :disabled="editor.readonly.value" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('identity.users.fields.birthday') }}</XhFieldLabel>
          <XhFieldControl>
            <XDatePicker v-model:value="editor.form.birthday" name="birthday" clearable :max="Date.now()" :disabled="editor.readonly.value" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XhFieldLabel>{{ t('identity.users.fields.country') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.country" name="country" clearable :max-length="50" :placeholder="t('identity.users.country_placeholder')" :disabled="editor.readonly.value" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot>
          <XFieldLabel :help="t('identity.users.language_hint')">
            {{ t('identity.users.fields.language') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect v-model:value="editor.form.language" name="language" clearable :options="LOCALE_OPTIONS" :placeholder="t('identity.users.language_placeholder')" :disabled="editor.readonly.value" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="!editor.isEdit.value">
          <XhFieldLabel>{{ t('identity.users.fields.password') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.password" name="password" type="password" autocomplete="new-password" :placeholder="t('identity.users.password_placeholder')" />
          </XhFieldControl>
        </XhFieldRoot>
        <template v-if="editor.isEdit.value && editor.loadedPolicy.value">
          <XhFieldRoot>
            <XFieldLabel :help="editor.singleDeviceEnforced.value ? t('identity.users.single_device_enforced_hint') : t('identity.users.allow_multi_login_hint')">
              {{ t('identity.users.allow_multi_login') }}
            </XFieldLabel>
            <XhFieldControl>
              <XhSwitch v-model:checked="editor.allowMultiLogin.value" name="allowMultiLogin" :disabled="editor.singleDeviceEnforced.value" />
            </XhFieldControl>
          </XhFieldRoot>
          <XhFieldRoot>
            <XFieldLabel :help="editor.singleDeviceEnforced.value ? t('identity.users.single_device_enforced_hint') : t('identity.users.max_login_devices_hint')">
              {{ t('identity.users.max_login_devices') }}
            </XFieldLabel>
            <XhFieldControl>
              <XNumberInput v-model:value="editor.loginPolicy.maxLoginDevices" name="maxLoginDevices" :min="0" :max="99" :disabled="!editor.allowMultiLogin.value" />
            </XhFieldControl>
          </XhFieldRoot>
          <XhFieldRoot class="xh-span-2" :invalid="policyErrors.invalid('loginIpAllowList')" @focusout="policyErrors.reveal('loginIpAllowList')">
            <XFieldLabel :help="t('identity.users.login_ip_allow_list_hint', { max: IP_ALLOW_LIST_MAX })">
              {{ t('identity.users.login_ip_allow_list') }}
            </XFieldLabel>
            <XhFieldControl>
              <XInput v-model:value="editor.loginPolicy.loginIpAllowList" name="loginIpAllowList" type="textarea" placeholder="192.168.1.1&#10;10.0.0.0/24" :autosize="{ minRows: 2, maxRows: 6 }" />
            </XhFieldControl>
            <XhFieldErrorText>{{ policyErrors.error('loginIpAllowList') }}</XhFieldErrorText>
          </XhFieldRoot>
        </template>
        <XhFieldRoot class="xh-span-2">
          <XhFieldLabel>{{ t('identity.users.fields.remark') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.remark" name="remark" type="textarea" :rows="2" :max-length="500" :disabled="editor.readonly.value" />
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>

    <!-- 重置密码 -->
    <XEditModal
      v-model:show="passwordReset.open.value"
      :title="resetTitle"
      :width="480"
      :loading="passwordReset.submitting.value"
      :form-id="resetFormId"
      :save-text="t('identity.users.reset_confirm')"
      save-tone="danger"
    >
      <XhFormRoot :id="resetFormId" class="xh-edit-form-grid" data-testid="reset-password-form" @submit="onResetSubmit">
        <p class="xh-span-2 m-0 mb-2 text-caption text-fg-muted">
          {{ t('identity.users.reset_hint') }}
        </p>
        <XhFieldRoot class="xh-span-2" :invalid="resetErrors.invalid('newPassword')" required>
          <XhFieldLabel>{{ t('identity.users.fields.new_password') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="passwordReset.form.newPassword" name="newPassword" type="password" autocomplete="new-password" />
          </XhFieldControl>
          <XhFieldErrorText>{{ resetErrors.error('newPassword') }}</XhFieldErrorText>
        </XhFieldRoot>
        <div class="xh-span-2">
          <XhButton type="button" variant="subtle" size="sm" @click="passwordReset.regenerate()">
            <Icon icon="lucide:refresh-cw" width="14" height="14" />
            {{ t('identity.users.actions.generate_password') }}
          </XhButton>
        </div>
      </XhFormRoot>
    </XEditModal>

    <!-- 详情 -->
    <XhDialogRoot v-model:open="detail.open.value">
      <XhDialogContent class="xh-mgmt-detail-modal max-w-3xl">
        <XhDialogHeader>
          <XhDialogTitle>
            <div v-if="detail.user.value" class="det-hd-entity">
              <XUserAvatar :avatar="detail.user.value.avatarFileId ?? null" :name="displayNameOf(detail.user.value)" :size="40" />
              <div class="min-w-0">
                <div class="det-hd-name">
                  {{ displayNameOf(detail.user.value) }}
                </div>
                <div class="det-hd-sub">
                  @{{ detail.user.value.userName }}
                </div>
              </div>
            </div>
          </XhDialogTitle>
        </XhDialogHeader>
        <XhDialogCloseTrigger />
        <XhDialogBody class="xh-overlay-body">
          <p v-if="detail.error.value" class="m-0 text-caption text-fg-danger" role="alert">
            {{ detail.error.value }}
          </p>
          <div v-if="detailBadges.length" class="det-badges" data-testid="user-detail-badges">
            <XhTagRoot v-for="badge in detailBadges" :key="badge.label" variant="subtle" size="sm" :tone="badge.tone">
              <Icon :icon="badge.icon" width="12" height="12" />
              <XhTagLabel>{{ badge.label }}</XhTagLabel>
            </XhTagRoot>
          </div>
          <XhDescriptionsRoot v-if="detail.user.value" :columns="2" variant="outline" size="sm" data-testid="user-detail">
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.real_name') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ orDash(detail.user.value.realName) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.gender') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ genderLabel(detail.user.value.gender) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.email') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ orDash(detail.user.value.email) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.phone') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ orDash(detail.user.value.phoneNumber) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.birthday') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.user.value.birthday ? formatDate(detail.user.value.birthday, 'YYYY-MM-DD') : '-' }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.country') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ orDash(detail.user.value.country) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.language') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ localeLabel(detail.user.value.language) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.home_tenant') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ homeTenantLabel(detail.user.value.homeTenantId) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.status') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <XhTagRoot variant="subtle" size="sm" :tone="statusTone(detail.user.value.status)">
                  <XhTagLabel>{{ statusLabel(detail.user.value.status) }}</XhTagLabel>
                </XhTagRoot>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.last_login_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(detail.user.value.lastLoginAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.last_login_ip') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ orDash(detail.user.value.lastLoginIp) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('identity.users.fields.created_at') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ formatDate(detail.user.value.createdAt) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <!-- 跨列项排在末尾：边框按子节点奇偶画竖线，跨列项之后的项奇偶会与实际列位错开 -->
            <XhDescriptionsItem style="grid-column: span 2">
              <XhDescriptionsLabel>{{ t('identity.users.fields.roles') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <span v-if="detail.sections.value.roles && detail.loading.value" class="text-caption text-fg-muted">{{ t('common.statuses.loading') }}</span>
                <div v-else-if="detail.sections.value.roles && detail.roles.value?.length" class="flex flex-wrap gap-1">
                  <XhTagRoot v-for="role in detail.roles.value" :key="role.id" variant="subtle" size="sm" tone="info">
                    <XhTagLabel>{{ role.name }}</XhTagLabel>
                  </XhTagRoot>
                </div>
                <!-- 读不了角色时退回列表带的角色名（只要读用户的权限） -->
                <div v-else-if="!detail.sections.value.roles && detail.user.value.roleNames.length" class="flex flex-wrap gap-1">
                  <XhTagRoot v-for="name in detail.user.value.roleNames" :key="name" variant="subtle" size="sm" tone="info">
                    <XhTagLabel>{{ name }}</XhTagLabel>
                  </XhTagRoot>
                </div>
                <span v-else>-</span>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="!isPlatformCaller()" style="grid-column: span 2">
              <XhDescriptionsLabel>{{ t('identity.users.fields.departments') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>
                <span v-if="detail.sections.value.departments && detail.loading.value" class="text-caption text-fg-muted">{{ t('common.statuses.loading') }}</span>
                <div v-else-if="detail.sections.value.departments && detail.memberships.value?.length" class="flex flex-wrap gap-1">
                  <XhTagRoot v-for="membership in detail.memberships.value" :key="membership.id" variant="subtle" size="sm" :tone="membership.isPrimary ? 'brand' : 'neutral'">
                    <XhTagLabel>{{ membershipLabel(membership) }}</XhTagLabel>
                  </XhTagRoot>
                </div>
                <!-- 读不了归属时退回列表带的主部门 -->
                <span v-else-if="!detail.sections.value.departments && detail.user.value.departmentName">{{ detail.user.value.departmentName }}</span>
                <span v-else>-</span>
              </XhDescriptionsValue>
            </XhDescriptionsItem>
            <XhDescriptionsItem v-if="detail.user.value.remark" style="grid-column: span 2">
              <XhDescriptionsLabel>{{ t('identity.users.fields.remark') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ detail.user.value.remark }}</XhDescriptionsValue>
            </XhDescriptionsItem>
          </XhDescriptionsRoot>
          <!-- 平台看租户的用户没有这两节：这个人的日志与会话都在租户那一侧 -->
          <template v-if="detail.detail.value?.today">
            <div class="det-sec-hd">
              <Icon icon="lucide:chart-column" width="14" height="14" />
              <span>{{ t('identity.users.detail.stats_today') }}</span>
            </div>
            <div class="det-stat-grid" data-testid="user-detail-today">
              <div class="det-stat-card">
                <span class="det-stat-lbl">{{ t('identity.users.detail.login_count') }}</span>
                <span class="det-stat-val">{{ detail.detail.value.today.logins }}</span>
              </div>
              <div class="det-stat-card">
                <span class="det-stat-lbl">{{ t('identity.users.detail.access_count') }}</span>
                <span class="det-stat-val">{{ detail.detail.value.today.accesses }}</span>
              </div>
              <div class="det-stat-card">
                <span class="det-stat-lbl">{{ t('identity.users.detail.online_time') }}</span>
                <span class="det-stat-val">{{ formatDuration(detail.detail.value.today.onlineSeconds, t) }}</span>
              </div>
              <div class="det-stat-card">
                <span class="det-stat-lbl">{{ t('identity.users.detail.current_status') }}</span>
                <span class="det-stat-val">{{ detail.detail.value.currentSession ? t('identity.users.detail.online') : t('identity.users.detail.offline') }}</span>
              </div>
            </div>
            <div class="det-sec-hd">
              <Icon icon="lucide:monitor" width="14" height="14" />
              <span>{{ t('identity.users.detail.login_session') }}</span>
            </div>
            <div v-if="detail.detail.value.currentSession" class="det-session" data-testid="user-detail-session">
              <div class="min-w-0 flex-1">
                <div class="det-session-title">
                  {{ sessionTitle(detail.detail.value.currentSession.device, detail.detail.value.currentSession.browser) }}
                </div>
                <div class="det-session-sub">
                  {{ orDash(detail.detail.value.currentSession.ipAddressMasked) }} · {{ formatDate(detail.detail.value.currentSession.lastActiveAt) }}
                </div>
              </div>
              <XhTagRoot variant="subtle" size="sm" tone="success">
                <XhTagLabel>{{ t('identity.users.detail.online') }}</XhTagLabel>
              </XhTagRoot>
            </div>
            <p v-else class="det-session-empty">
              {{ t('identity.users.detail.no_active_session') }}
            </p>
          </template>
        </XhDialogBody>
        <XhDialogFooter>
          <XhButton variant="subtle" size="sm" @click="detail.open.value = false">
            {{ t('common.actions.close') }}
          </XhButton>
        </XhDialogFooter>
      </XhDialogContent>
    </XhDialogRoot>

    <!-- 分配角色抽屉（穿梭框，挪好后一次提交） -->
    <XhDrawerRoot v-model:open="roleAssign.open.value" placement="right">
      <XhDrawerContent class="w-3xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('identity.users.roles_title', { name: roleAssign.user.value ? displayNameOf(roleAssign.user.value) : '' }) }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body">
          <p class="m-0 text-caption text-fg-muted">
            {{ t('identity.users.roles_tip') }}
          </p>
          <XGrantTransfer
            :items="roleAssign.items.value"
            :value="roleAssign.draft.value"
            :groups="roleGroups"
            :get-label="role => role.name"
            :get-description="role => role.code"
            :loading="roleAssign.loading.value"
            :disabled="roleAssign.loading.value"
            :source-title="t('identity.users.roles_source')"
            :target-title="t('identity.users.roles_target')"
            :search-placeholder="t('identity.users.roles_search')"
            @update:value="roleAssign.change"
          >
            <template #suffix="{ item }">
              <XhTagRoot v-if="item.disabled" variant="subtle" size="sm" tone="neutral">
                <XhTagLabel>{{ t('common.statuses.disabled') }}</XhTagLabel>
              </XhTagRoot>
            </template>
          </XGrantTransfer>
        </XhDrawerBody>
        <XhDrawerFooter>
          <XhButton variant="subtle" @click="roleAssign.open.value = false">
            {{ t('common.actions.cancel') }}
          </XhButton>
          <XhButton variant="subtle" tone="brand" :loading="roleAssign.loading.value" :disabled="!roleAssign.dirty.value" @click="saveRoles">
            <XhButtonIndicator />
            <XhButtonLabel>{{ t('common.actions.save') }}</XhButtonLabel>
          </XhButton>
        </XhDrawerFooter>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 所属部门抽屉（租户侧）：归属一览，加入与移出即时生效 -->
    <XhDrawerRoot v-model:open="departments.open.value" placement="right">
      <XhDrawerContent class="w-3xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('identity.users.departments_title', { name: departments.user.value ? displayNameOf(departments.user.value) : '' }) }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body">
          <XDataTable
            :columns="membershipColumns"
            :data="departments.memberships.value"
            row-key="id"
            :loading="departments.loading.value"
            :empty-text="t('identity.users.no_departments')"
          />
          <XhFormRoot v-if="canAddDepartment" :id="memberFormId" class="xh-edit-form-grid" data-testid="add-department" @submit="onAddDepartment">
            <XhFieldRoot required>
              <XhFieldLabel>{{ t('identity.users.member_form.department') }}</XhFieldLabel>
              <XhFieldControl>
                <XSelect v-model:value="departments.form.departmentId" name="departmentId" :options="departments.departmentChoices.value" :loading="departments.loading.value" clearable />
              </XhFieldControl>
            </XhFieldRoot>
            <XhFieldRoot v-if="canPickPosition">
              <XhFieldLabel>{{ t('identity.users.member_form.position') }}</XhFieldLabel>
              <XhFieldControl>
                <XSelect v-model:value="departments.form.positionId" name="positionId" :options="departments.positionOptions.value" :loading="departments.loading.value" clearable />
              </XhFieldControl>
            </XhFieldRoot>
            <div class="xh-span-2">
              <XhButton type="submit" variant="subtle" tone="brand" size="sm" :loading="departments.working.value" :disabled="!departments.form.departmentId || departments.working.value">
                <XhButtonIndicator />
                <XhButtonLabel>{{ t('identity.users.actions.add_department') }}</XhButtonLabel>
              </XhButton>
            </div>
          </XhFormRoot>
        </XhDrawerBody>
        <XhDrawerFooter>
          <XhButton variant="subtle" @click="departments.open.value = false">
            {{ t('common.actions.close') }}
          </XhButton>
        </XhDrawerFooter>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 直接授权抽屉：授予与拒绝两个页签，用户上的拒绝压过一切授予 -->
    <XhDrawerRoot v-model:open="grants.open.value" placement="right">
      <XhDrawerContent class="w-6xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('identity.users.grants.title', { name: grants.user.value ? displayNameOf(grants.user.value) : '' }) }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body">
          <p class="grant-tip">
            {{ t('identity.users.grants.tip') }}
          </p>
          <XhAlertRoot v-if="grants.error.value" tone="danger" class="mb-3">
            <XhAlertIndicator>
              <Icon icon="lucide:circle-alert" width="16" height="16" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription>{{ grants.error.value }}</XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>
          <XhTabsRoot v-model:value="grants.tab.value" class="grant-tabs" variant="line">
            <XhTabsList>
              <XhTabsTrigger value="grant">
                {{ t('identity.users.grants.allow') }}
              </XhTabsTrigger>
              <XhTabsTrigger value="deny">
                {{ t('identity.users.grants.deny') }}
              </XhTabsTrigger>
              <XhTabsIndicator />
            </XhTabsList>
            <XhTabsContent value="grant">
              <XPermissionTransfer
                :items="grants.items.value"
                :value="grants.grantIds.value"
                :loading="grants.loading.value"
                :disabled="grants.loading.value || !canEditGrants"
                :source-title="t('identity.users.grants.allow_source')"
                :target-title="t('identity.users.grants.allow_target')"
                :search-placeholder="t('identity.users.grants.search')"
                :other-group-label="t('identity.users.grants.group_other')"
                @update:value="next => grants.transfer('Grant', next)"
              >
                <!-- 左栏标出已在另一页签里的：挪过来会把它从拒绝改成授予 -->
                <template #suffix="{ item, side }">
                  <XhTagRoot v-if="side === 'source' && grants.actions.value.get(item.basicId) === 'Deny'" variant="subtle" size="sm" tone="danger">
                    <XhTagLabel>{{ t('identity.users.grants.deny_target') }}</XhTagLabel>
                  </XhTagRoot>
                </template>
              </XPermissionTransfer>
            </XhTabsContent>
            <XhTabsContent value="deny">
              <XPermissionTransfer
                :items="grants.items.value"
                :value="grants.denyIds.value"
                :loading="grants.loading.value"
                :disabled="grants.loading.value || !canEditGrants"
                :source-title="t('identity.users.grants.deny_source')"
                :target-title="t('identity.users.grants.deny_target')"
                :search-placeholder="t('identity.users.grants.search')"
                :other-group-label="t('identity.users.grants.group_other')"
                @update:value="next => grants.transfer('Deny', next)"
              >
                <template #suffix="{ item, side }">
                  <XhTagRoot v-if="side === 'source' && grants.actions.value.get(item.basicId) === 'Grant'" variant="subtle" size="sm" tone="success">
                    <XhTagLabel>{{ t('identity.users.grants.allow_target') }}</XhTagLabel>
                  </XhTagRoot>
                </template>
              </XPermissionTransfer>
            </XhTabsContent>
          </XhTabsRoot>
        </XhDrawerBody>
        <XhDrawerFooter>
          <XhButton variant="subtle" @click="grants.open.value = false">
            {{ t('common.actions.cancel') }}
          </XhButton>
          <XhButton v-if="canEditGrants" variant="subtle" tone="brand" :loading="grants.loading.value" :disabled="!grants.dirty.value" @click="saveGrants">
            <XhButtonIndicator />
            <XhButtonLabel>{{ t('identity.users.grants.save') }}</XhButtonLabel>
          </XhButton>
        </XhDrawerFooter>
      </XhDrawerContent>
    </XhDrawerRoot>

    <!-- 成员数据范围抽屉（租户侧）：「跟随角色」即不覆盖 -->
    <XhDrawerRoot v-model:open="dataScope.open.value" placement="right">
      <XhDrawerContent class="w-3xl">
        <XhDrawerHeader>
          <XhDrawerTitle>{{ t('identity.users.data_scope.title', { name: dataScope.user.value ? displayNameOf(dataScope.user.value) : '' }) }}</XhDrawerTitle>
        </XhDrawerHeader>
        <XhDrawerCloseTrigger />
        <XhDrawerBody class="xh-overlay-body scope-stage">
          <p class="grant-tip">
            {{ t('identity.users.data_scope.tip') }}
          </p>
          <XhAlertRoot v-if="dataScope.error.value" tone="danger" class="mb-3">
            <XhAlertIndicator>
              <Icon icon="lucide:circle-alert" width="16" height="16" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription>{{ dataScope.error.value }}</XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>
          <AccessRoleDataScopeEditor v-model="dataScope.draft.value" :department-tree="dataScope.tree.value" allow-inherit :readonly="!canEditDataScope || dataScope.loading.value" />
          <DataScopeDimensionFields
            v-if="dataScope.draft.value.dataScope !== null"
            :dimensions="dataScope.dimensions.dimensions.value"
            :values="dataScope.dimensions.values.value"
            :options="dataScope.dimensions.options.value"
            :readonly="!canEditDataScope || dataScope.loading.value"
            @update="dataScope.dimensions.set"
            @search="(dimension, keyword) => void dataScope.dimensions.search(dimension, keyword)"
          />
        </XhDrawerBody>
        <XhDrawerFooter>
          <XhButton variant="subtle" @click="dataScope.open.value = false">
            {{ t('common.actions.cancel') }}
          </XhButton>
          <XhButton v-if="canEditDataScope" variant="subtle" tone="brand" :loading="dataScope.loading.value" :disabled="!dataScope.dirty.value || !dataScope.complete.value" @click="saveDataScope">
            <XhButtonIndicator />
            <XhButtonLabel>{{ t('common.actions.save') }}</XhButtonLabel>
          </XhButton>
        </XhDrawerFooter>
      </XhDrawerContent>
    </XhDrawerRoot>

    <GrantConditionsDrawer v-model:open="conditionsVisible" :title="t('access.conditions.drawer_title', { name: conditionsUser ? displayNameOf(conditionsUser) : '' })" subject-kind="User" :subject-id="conditionsUser?.id ?? null" />
  </SchemaPage>
</template>

<style scoped>
/* 详情：徽标一行、四格今日统计、一行当前会话 */
.det-badges {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-1);
  margin-block-end: var(--xh-space-3);
}

.det-sec-hd {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  margin-block: var(--xh-space-3) var(--xh-space-2);
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
  font-weight: var(--xh-font-weight-medium);
}

.det-stat-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(calc(var(--xh-space-8) * 3), 1fr));
  gap: var(--xh-space-2);
}

.det-stat-card {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
  padding: var(--xh-space-2) var(--xh-space-2_5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
}

.det-stat-lbl {
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.det-stat-val {
  font-size: var(--xh-font-size-lg);
  font-weight: var(--xh-font-weight-semibold);
  font-variant-numeric: tabular-nums;
}

.det-session {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  padding: var(--xh-space-2) var(--xh-space-2_5);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-control);
}

.det-session-title {
  font-size: var(--xh-text-secondary-size);
  font-weight: var(--xh-font-weight-medium);
}

.det-session-sub,
.det-session-empty {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

/* 成员数据范围抽屉：编辑区撑满剩余高度，保存/取消落在底部；部门多时在这里滚动 */
.scope-stage {
  flex: 1;
  min-block-size: 0;
  overflow-y: auto;
}

.grant-tip {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-text-caption-size);
}

.grant-tabs {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-block-size: 0;
}

/* 当前页签的面板接着往下撑，穿梭框才拿得到剩余高度 */
.grant-tabs > [data-scope='tabs'][data-part='content'][data-state='active'] {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-block-size: 0;
}
</style>
