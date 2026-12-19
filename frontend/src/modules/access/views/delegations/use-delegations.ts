/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { PermissionNameOf } from '../permissions/permission-names'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { NOT_SUPPORT_MEMBER_FILTER, sideUserFilters } from '~/constants'
import { delegations as delegationsApi, exportCenter, permissions as permissionsApi, roles as rolesApi, toPageRequest, toSchemaPageResult, users as usersApi } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type DelegationRow = ResponseOf<'delegations.list'>['items'][number]
export type DelegationStatus = DelegationRow['status']
export type DelegationTargetKind = 'role' | 'permission'

export const DELEGATION_STATUSES: readonly DelegationStatus[] = [
  'Pending',
  'Active',
  'Expired',
  'Revoked',
]

/** 组合框候选：value 一律是字符串 */
export interface DelegationOption {
  value: string
  label: string
  description?: string
}

/** 新建委托的表单：时间是日期选择器的毫秒时间戳 */
export interface DelegationForm {
  delegatorId: string
  delegateeId: string
  targetKind: DelegationTargetKind
  roleId: string
  permission: string
  effectiveAt: null | number
  expiresAt: null | number
  reason: string
}

/** 新建时的缺省值：委托一个角色，生效与到期时间都没填 */
function emptyForm(): DelegationForm {
  return {
    delegatorId: '',
    delegateeId: '',
    targetKind: 'role',
    roleId: '',
    permission: '',
    effectiveAt: null,
    expiresAt: null,
    reason: '',
  }
}

/** 权限码候选：记下是否对外开放 */
export interface DelegationPermissionOption extends DelegationOption {
  external: boolean
}

/** 候选一次取的上限（后端页大小上限） */
const CANDIDATE_LIMIT = 500

/** 可委托的权限码：接收人是外部账号时只列对外开放的（后端写入时同样拒绝其余的） */
export function delegablePermissions(catalog: readonly DelegationPermissionOption[], delegateeExternal: boolean): DelegationOption[] {
  return catalog
    .filter(item => !delegateeExternal || item.external)
    .map(({ value, label, description }) => ({ value, label, description }))
}

/** 委托对象的显示名：角色名，或权限在当前界面语言的显示名 */
export function delegationTarget(row: Pick<DelegationRow, 'permission' | 'roleId' | 'roleName'>, nameOf: PermissionNameOf): string {
  if (row.permission)
    return nameOf(row.permission)
  return row.roleName ?? row.roleId ?? '-'
}

/** 确认框里的委托名：委托人 → 接收人 · 委托对象 */
export function delegationName(row: DelegationRow, nameOf: PermissionNameOf): string {
  const parties = [row.delegatorName ?? row.delegatorId, row.delegateeName ?? row.delegateeId].join(' → ')
  return `${parties} · ${delegationTarget(row, nameOf)}`
}

/** 只有待生效与生效中的能撤销 */
export function canRevoke(row: Pick<DelegationRow, 'status'>): boolean {
  return row.status === 'Pending' || row.status === 'Active'
}

/** 提交前要校验的字段 */
export type DelegationField = 'delegateeId' | 'delegatorId' | 'expiresAt' | 'permission' | 'roleId'

/** 新建委托表单的全部问题，字段名 → 文案；委托对象只看选中的那一种 */
export function delegationProblems(t: Translate, form: DelegationForm): FieldProblems<DelegationField> {
  return {
    delegatorId: !form.delegatorId && t('access.delegations.msg_delegator_required'),
    delegateeId: !form.delegateeId && t('access.delegations.msg_delegatee_required'),
    roleId: form.targetKind === 'role' && !form.roleId && t('access.delegations.msg_role_required'),
    permission: form.targetKind === 'permission' && !form.permission && t('access.delegations.msg_permission_required'),
    expiresAt: form.expiresAt === null && t('access.delegations.msg_expiration_required'),
  }
}

/** 表单 → 新建请求；到期时间由提交前校验保证有值 */
export function toCreateRequest(form: DelegationForm): RequestOf<'delegations.create'> {
  return {
    delegatorId: form.delegatorId,
    delegateeId: form.delegateeId,
    // 只带选中的那一种委托对象，另一种就算填过也不传
    roleId: form.targetKind === 'role'
      ? form.roleId
      : null,
    permission: form.targetKind === 'permission'
      ? form.permission
      : null,
    effectiveAt: form.effectiveAt === null
      ? null
      : new Date(form.effectiveAt).toISOString(),
    expiresAt: new Date(form.expiresAt ?? 0).toISOString(),
    reason: form.reason.trim() || null,
  }
}

/** 委托列表的筛选登记 */
const DELEGATION_QUERY: PageQueryMapping = {
  multiples: ['status'],
}

/**
 * 委托的 SchemaPage 资源
 * 作用侧为当前租户或平台；关键字匹配权限码与原因，排序只放生效、到期与创建时间
 * 权限目录随列表一起取，委托对象里的权限按当前界面语言显示
 */
export function delegationsResource(loadNames: () => Promise<void>): SchemaResource<DelegationRow> {
  return {
    page: async (params: SchemaQueryParams) => {
      const [list] = await Promise.all([
        delegationsApi.list(toPageRequest(params, DELEGATION_QUERY)),
        loadNames(),
      ])
      return toSchemaPageResult(list, params)
    },
    // 委托对象在页面上按界面语言显示角色名或权限名；导出中心取角色名，没有即权限码
    export: exportCenter('delegations.list', DELEGATION_QUERY, {
      columnPaths: { target: 'roleName|permission' },
    }),
    remove: async id => throwOnFailed(await delegationsApi.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/** 撤销一条委托 */
export function revokeDelegation(id: string): Promise<DelegationRow> {
  return delegationsApi.revoke({ id })
}

/**
 * 新建委托的弹窗
 * 委托人与接收人检索本侧用户（平台侧只列平台账号）；委托对象二选一：启用的非内置角色，或本侧权限目录
 * 接收人是外部账号时权限码只列对外开放的，换成外部账号时已选的不对外开放的码清掉重选
 */
export function useDelegationEditor(isPlatformCaller: () => boolean) {
  const open = ref(false)
  const form = reactive<DelegationForm>(emptyForm())
  const submitting = ref(false)
  const userOptions = ref<DelegationOption[]>([])
  const userLoading = ref(false)
  const roleOptions = ref<DelegationOption[]>([])
  const permissionCatalog = ref<DelegationPermissionOption[]>([])
  const targetLoading = ref(false)
  /** 检索过的用户是不是外部账号：选中之后候选会换批，按 ID 记下 */
  const externalAccounts = reactive(new Map<string, boolean>())
  const delegateeExternal = computed(() => externalAccounts.get(form.delegateeId) === true)
  const permissionOptions = computed(() => delegablePermissions(permissionCatalog.value, delegateeExternal.value))
  let userSeq = 0

  /**
   * 检索用户候选：只认最后一次，免得慢请求盖掉新结果
   * 已选中的名字由组合框记住，不必留在候选里
   */
  async function searchUsers(keyword: string) {
    const seq = ++userSeq
    userLoading.value = true
    try {
      const result = await usersApi.list({
        page: { index: 1, size: 50 },
        filters: [
          ...sideUserFilters(isPlatformCaller()),
          NOT_SUPPORT_MEMBER_FILTER,
        ],
        sorts: [],
        keyword: keyword.trim() || null,
      })
      // 迟到的结果也记：是不是外部账号按 ID 查，与当前候选无关
      for (const user of result.items)
        externalAccounts.set(user.id, user.isExternalAccount)
      // 期间又检索过，迟到的候选丢掉
      if (seq === userSeq)
        userOptions.value = result.items.map(user => ({ value: user.id, label: user.displayName, description: `@${user.userName}` }))
    }
    finally {
      if (seq === userSeq)
        userLoading.value = false
    }
  }

  /** 角色与权限候选打开弹窗时各取一次 */
  async function loadTargets() {
    targetLoading.value = true
    try {
      const [roles, catalog] = await Promise.all([
        rolesApi.list({
          page: { index: 1, size: CANDIDATE_LIMIT },
          filters: [
            { field: 'status', operator: 'eq', value: 'Active' },
          ],
          sorts: [
            { field: 'order', descending: false },
          ],
          keyword: null,
        }),
        permissionsApi.list({}),
      ])
      // 内置角色不能委托，不列出
      roleOptions.value = roles.items.filter(role => !role.isBuiltIn).map(role => ({ value: role.id, label: role.name, description: role.code }))
      permissionCatalog.value = catalog.items.map(item => ({
        value: item.code,
        label: item.displayName,
        description: item.code,
        external: item.external === true,
      }))
    }
    finally {
      targetLoading.value = false
    }
  }

  /** 选接收人：换成外部账号时，已选的码不在可委托的里面就清掉重选 */
  function setDelegatee(id: string) {
    form.delegateeId = id
    if (form.permission && !permissionOptions.value.some(option => option.value === form.permission))
      form.permission = ''
  }

  /** 打开弹窗：清空表单并重取候选；候选取不到由调用处提示 */
  function start() {
    Object.assign(form, emptyForm())
    userOptions.value = []
    externalAccounts.clear()
    open.value = true
    return Promise.all([
      searchUsers(''),
      loadTargets(),
    ])
  }

  /** 保存成功即关闭弹窗；失败原样抛出，由调用处提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      await delegationsApi.create(toCreateRequest(form))
      open.value = false
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    form,
    submitting,
    userOptions,
    userLoading,
    roleOptions,
    permissionOptions,
    delegateeExternal,
    targetLoading,
    searchUsers,
    setDelegatee,
    start,
    submit,
  }
}
