/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { subAccounts, toPageRequest, toSchemaPageResult } from '~/contracts'
import { blankToNull, generateTempPassword, IP_ALLOW_LIST_MAX, ipAllowListFromText, ipAllowListProblem } from '~/utils'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type SubAccountRow = ResponseOf<'sub-accounts.list'>['items'][number]
export type SubAccountStatus = SubAccountRow['status']
export type SubAccountDetail = ResponseOf<'sub-accounts.get'>
export type GrantablePermission = ResponseOf<'sub-accounts.grantable-permissions'>['items'][number]

export const SUB_ACCOUNT_STATUSES: readonly SubAccountStatus[] = ['Active', 'Disabled', 'Locked']

/** 列表的筛选登记：状态多选；关键字匹配用户名与姓名 */
export const SUB_ACCOUNT_QUERY: PageQueryMapping = {
  multiples: ['status'],
}

/** SchemaPage 的资源，只有分页；其余动作由页面自己调 */
export function subAccountsResource(): SchemaResource<SubAccountRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await subAccounts.list(toPageRequest(params, SUB_ACCOUNT_QUERY)), params),
  }
}

/** 弹窗表单：新建与编辑共用，用户名与初始密码只在新建时填 */
export interface SubAccountForm {
  userName: string
  displayName: string
  password: string
  /** 树上勾着的权限码，角色带来的也在里面 */
  permissions: string[]
  /** 登录 IP 白名单，文本框里一行一条 */
  loginIpAllowList: string
  remark: string
}

/** 新建时的空表单，预填一个随机密码 */
function emptyForm(): SubAccountForm {
  return {
    userName: '',
    displayName: '',
    password: generateTempPassword(),
    permissions: [],
    loginIpAllowList: '',
    remark: '',
  }
}

/** 权限勾选树的节点：资源是目录，权限是叶子 */
export interface PermissionTreeNode {
  value: string
  label: string
  /** 角色带来的与管理员禁止的，这里改不了 */
  disabled?: boolean
  /** 改不了的原因 */
  mark?: 'denied' | 'inherited'
  children?: PermissionTreeNode[]
}

/** 目录节点的键，加前缀免得与权限码撞上 */
function groupKey(item: GrantablePermission): string {
  return `group:${item.package}.${item.resource}`
}

/**
 * 能勾的权限按资源分组成树
 * 角色带来的（已勾着）与管理员禁止的（勾不上）留在原位、置灰，让主账号看得到为什么改不了
 */
export function toPermissionTree(items: readonly GrantablePermission[], inherited: readonly string[], denied: readonly string[]): PermissionTreeNode[] {
  const groups = new Map<string, PermissionTreeNode & { children: PermissionTreeNode[] }>()
  for (const item of items) {
    const key = groupKey(item)
    let group = groups.get(key)
    if (!group) {
      group = { value: key, label: item.resourceName, children: [] }
      groups.set(key, group)
    }
    // 后端保证两份不重叠
    const mark = denied.includes(item.code)
      ? 'denied'
      : inherited.includes(item.code)
        ? 'inherited'
        : undefined
    group.children.push({
      value: item.code,
      label: item.displayName,
      ...(mark && { disabled: true, mark }),
    })
  }
  return [
    ...groups.values(),
  ]
}

/** 用户名的格式，与后端同一口径：小写字母开头，3–64 位小写字母、数字与 . _ - */
const USER_NAME_PATTERN = /^[a-z][a-z0-9._-]{2,63}$/

/** 子账号弹窗提交前要校验的字段 */
export type SubAccountField = 'displayName' | 'loginIpAllowList' | 'password' | 'userName'

/** 子账号弹窗的全部问题，字段名 → 文案；用户名与初始密码只在新建时查 */
export function subAccountProblems(t: Translate, form: SubAccountForm, isEdit: boolean): FieldProblems<SubAccountField> {
  const required = (field: string) => t('common.messages.field_required', { field })
  const userName = form.userName.trim()
  return {
    userName: !isEdit && (!userName
      ? required(t('access.sub_accounts.fields.user_name'))
      : !USER_NAME_PATTERN.test(userName) && t('page.auth.username_rule')),
    displayName: !form.displayName.trim() && required(t('access.sub_accounts.fields.display_name')),
    password: !isEdit && !form.password && required(t('access.sub_accounts.fields.password')),
    loginIpAllowList: ipAllowListProblem(t, ipAllowListFromText(form.loginIpAllowList), IP_ALLOW_LIST_MAX),
  }
}

/** 重置密码弹窗的问题：新密码必填，强度由后端按密码策略判 */
export function passwordProblems(t: Translate, form: { newPassword: string }): FieldProblems<'newPassword'> {
  return {
    newPassword: !form.newPassword && t('common.messages.field_required', {
      field: t('access.sub_accounts.fields.new_password'),
    }),
  }
}

/** 建好的账号与它的密码，用来给主账号看一次 */
export interface IssuedPassword {
  displayName: string
  password: string
}

/**
 * 子账号的新建与编辑弹窗
 * 能勾的权限（编辑时还有这个账号现有的）取齐了才打开：没取到就保存，会把原来的权限当成全去掉
 */
export function useSubAccountEditor() {
  const open = ref(false)
  const loading = ref(false)
  const submitting = ref(false)
  const form = reactive<SubAccountForm>(emptyForm())
  /** 正在编辑的账号，新建为空 */
  const editing = ref<null | SubAccountDetail['account']>(null)
  const isEdit = computed(() => editing.value !== null)
  const grantable = ref<readonly GrantablePermission[]>([])
  const inherited = ref<readonly string[]>([])
  const denied = ref<readonly string[]>([])
  const tree = computed(() => toPermissionTree(grantable.value, inherited.value, denied.value))
  /** 展开着的目录，打开弹窗时全部展开 */
  const expanded = ref<string[]>([])
  let seq = 0

  /** 取齐数据后填进表单并打开；连着点了别的行，只认最后一次 */
  async function start(id: null | string): Promise<void> {
    const current = ++seq
    loading.value = true
    try {
      const [range, detail] = await Promise.all([
        subAccounts.grantablePermissions({}),
        id === null
          ? null
          : subAccounts.get({ id }),
      ])
      if (current !== seq)
        return
      grantable.value = range.items
      editing.value = detail?.account ?? null
      inherited.value = detail?.inheritedPermissions ?? []
      denied.value = detail?.deniedPermissions ?? []
      Object.assign(form, emptyForm(), detail && {
        userName: detail.account.userName,
        displayName: detail.account.displayName,
        password: '',
        permissions: [
          ...detail.permissions,
          ...detail.inheritedPermissions,
        ],
        loginIpAllowList: detail.account.loginIpAllowList.join('\n'),
        remark: detail.account.remark ?? '',
      })
      expanded.value = tree.value.map(group => group.value)
      open.value = true
    }
    finally {
      if (current === seq)
        loading.value = false
    }
  }

  /** 换一个随机的初始密码 */
  function regenerate() {
    form.password = generateTempPassword()
  }

  /** 保存并关掉弹窗；新建的交回账号与初始密码，被拒时抛出、弹窗留着 */
  async function submit(): Promise<IssuedPassword | null> {
    submitting.value = true
    try {
      const target = editing.value
      const payload = {
        displayName: form.displayName.trim(),
        // 角色带来的不是勾给它的，不提交
        permissions: form.permissions.filter(code => !inherited.value.includes(code)),
        loginIpAllowList: ipAllowListFromText(form.loginIpAllowList),
        remark: blankToNull(form.remark),
      }
      if (target) {
        await subAccounts.update({ id: target.id, ...payload })
        open.value = false
        return null
      }
      const password = form.password
      const created = await subAccounts.create({
        userName: form.userName.trim(),
        password,
        ...payload,
      })
      open.value = false
      return { displayName: created.displayName, password }
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    loading,
    submitting,
    form,
    isEdit,
    editing,
    tree,
    expanded,
    start,
    regenerate,
    submit,
  }
}

/** 重置密码弹窗：预填一个随机密码，可以自己改 */
export function useSubAccountPassword() {
  const open = ref(false)
  const submitting = ref(false)
  const target = ref<null | SubAccountRow>(null)
  const form = reactive({ newPassword: '' })

  /** 打开弹窗，预填一个随机密码 */
  function start(row: SubAccountRow) {
    target.value = row
    form.newPassword = generateTempPassword()
    open.value = true
  }

  /** 换一个随机密码 */
  function regenerate() {
    form.newPassword = generateTempPassword()
  }

  /** 成功即关掉弹窗并交回设下的密码；没有目标为空，被拒时抛出、弹窗留着 */
  async function submit(): Promise<IssuedPassword | null> {
    const row = target.value
    if (!row)
      return null
    submitting.value = true
    try {
      const password = form.newPassword
      await subAccounts.resetPassword({ id: row.id, newPassword: password })
      open.value = false
      return { displayName: row.displayName, password }
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    submitting,
    target,
    form,
    start,
    regenerate,
    submit,
  }
}
