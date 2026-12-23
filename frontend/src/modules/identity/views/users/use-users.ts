/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import type { SelectOption } from '~/types'
import { computed, reactive, ref } from 'vue'
import { departments as departmentsApi, exportCenter, roles as rolesApi, sessions as sessionsApi, toPageRequest, toSchemaPageResult, users as usersApi } from '~/contracts'
import { throwOnFailed } from '~/request'
import { blankToNull, IP_ALLOW_LIST_MAX, ipAllowListFromText, ipAllowListProblem } from '~/utils'
import { flattenDepartments } from './use-user-departments'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type UserRow = ResponseOf<'users.list'>['items'][number]
export type UserStatus = UserRow['status']
export type UserGender = UserRow['gender']

export const USER_STATUSES: readonly UserStatus[] = ['Active', 'Locked', 'Disabled']
export const USER_GENDERS: readonly UserGender[] = ['Unknown', 'Male', 'Female']

/** 弹窗表单：新建与编辑共用一份（用户名只在新建时可填，初始密码只在新建时出现） */
export interface UserForm {
  userName: string
  displayName: string
  email: string
  phoneNumber: string
  password: string
  realName: string
  gender: UserGender
  /** 日期选择器的值（毫秒时间戳），没填为空 */
  birthday: null | number
  country: string
  remark: string
}

export type UserEditorMode = 'create' | 'edit'

/** 新建时的空表单 */
function emptyForm(): UserForm {
  return {
    userName: '',
    displayName: '',
    email: '',
    phoneNumber: '',
    password: '',
    realName: '',
    gender: 'Unknown',
    birthday: null,
    country: '',
    remark: '',
  }
}

/** 登录策略：只在编辑时读写，要有设置权限 */
export interface LoginPolicyForm {
  allowMultiLogin: boolean
  maxLoginDevices: number
  /** 登录 IP 白名单，文本框里一行一条 */
  loginIpAllowList: string
}

/** 展示名：显示名为空时退回用户名 */
export function displayNameOf(row: Pick<UserRow, 'displayName' | 'userName'>): string {
  return row.displayName || row.userName
}

/**
 * 搜索字段按后端白名单下发：关键字匹配用户名与显示名，邮箱与手机号模糊匹配，角色与部门精确匹配（部门含下级），
 * 性别与状态多选，创建时间按区间
 */
export const USER_QUERY: PageQueryMapping = {
  filters: {
    email: 'contains',
    phoneNumber: 'contains',
    roleId: 'eq',
    departmentId: 'eq',
  },
  ranges: ['createdAt'],
  multiples: ['gender', 'status'],
}

/**
 * SchemaPage 的资源：分页、删除、启停、批量导入与提交到导出中心
 * 导出时后台以发起人身份逐页调 users.list，查询快照与列表共用分页请求
 * 不提供逐条的 create：导入走服务端导入（users.import），这批用户共用导入弹窗里填的初始密码，一格多个角色码按列表换算
 */
export function usersResource(importPassword: () => string): SchemaResource<UserRow> {
  const toRequest = (params: SchemaQueryParams) => toPageRequest(params, USER_QUERY)
  return {
    importCenter: {
      businessType: 'users.import',
      parameters: () => ({
        password: importPassword(),
      }),
      valueTypes: { roleCodes: 'List' },
    },
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await usersApi.list(toRequest(params)), params),
    remove: async id => throwOnFailed(await usersApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => throwOnFailed(enabled
      ? await usersApi.enable({
          ids: [
            String(id),
          ],
        })
      : await usersApi.disable({
          ids: [
            String(id),
          ],
        })),
    export: exportCenter('users.list', USER_QUERY),
  }
}

/** 锁定（会话下线）或解锁一个用户，被拒时带着原因抛出 */
export async function setUserLocked(id: string, locked: boolean): Promise<void> {
  throwOnFailed(locked
    ? await usersApi.lock({
        ids: [id],
      })
    : await usersApi.unlock({
        ids: [id],
      }))
}

/** 一次取、一次下线的会话数：sessions.revoke 一次最多收 100 个 */
const SESSION_BATCH = 100

/**
 * 按人强制下线，返回下线的会话数
 * 取此人在当前一侧的有效会话交给 sessions.revoke，与在线用户页同一套语义与审计；会话多的分批，直到下完
 * 全部被拒时带着原因抛出
 */
export async function forceSignOut(userId: string, reason: string): Promise<number> {
  // 先翻页取全再下线：边取边下线，后面的会话会往前挪，翻页就跳过它们
  const ids = new Set<string>()
  for (let index = 1; ; index++) {
    const page = await sessionsApi.list({
      page: { index, size: SESSION_BATCH },
      filters: [
        { field: 'userId', operator: 'eq', value: userId },
      ],
      sorts: [],
    })
    page.items.forEach(session => ids.add(session.id))
    // 没取满一页就是最后一页
    if (page.items.length < SESSION_BATCH)
      break
  }

  const all = [...ids]
  const failed: { message: string }[] = []
  let count = 0
  for (let start = 0; start < all.length; start += SESSION_BATCH) {
    const result = await sessionsApi.revoke({
      ids: all.slice(start, start + SESSION_BATCH),
      reason,
    })
    count += result.succeeded.length
    failed.push(...result.failed)
  }
  // 下线了一部分的按成功算，一个都没下线才报原因
  if (count === 0)
    throwOnFailed({ failed })
  return count
}

/** 角色筛选的选项：当前一侧的全部角色 */
export async function loadRoleOptions(): Promise<{ label: string, value: string }[]> {
  const page = await rolesApi.list({
    page: { index: 1, size: 500 },
    filters: [],
    sorts: [],
  })
  return page.items.map(role => ({ label: role.name, value: role.id }))
}

/** 部门筛选的选项：部门树按层级缩进展平（选上级即含下级） */
export async function loadDepartmentOptions(): Promise<SelectOption[]> {
  return flattenDepartments((await departmentsApi.tree({})).items)
}

/** 停用（会话下线、不能登录）或启用一个用户，被拒时带着原因抛出 */
export async function setUserDisabled(id: string, disabled: boolean): Promise<void> {
  throwOnFailed(disabled
    ? await usersApi.disable({
        ids: [id],
      })
    : await usersApi.enable({
        ids: [id],
      }))
}

/**
 * 重置双因素，被拒时带着原因抛出
 * 清掉全部方式与认证器密钥，下次只凭密码登录
 */
export async function resetUserTwoFactor(id: string): Promise<void> {
  throwOnFailed(await usersApi.resetTwoFactor({
    ids: [id],
  }))
}

/**
 * 取消用户的全部可信设备，被拒时带着原因抛出
 * 之后在那些设备上登录也要完成两步验证
 */
export async function revokeUserTrustedDevices(id: string): Promise<void> {
  throwOnFailed(await usersApi.revokeTrustedDevices({
    ids: [id],
  }))
}

/**
 * 生成临时密码：大小写、数字、符号各至少一个，不含易混淆字符（0O1lI）
 * 须满足后端「至少 8 位、含字母与数字」的策略
 */
export function generateTempPassword(length = 12): string {
  const upper = 'ABCDEFGHJKMNPQRSTUVWXYZ'
  const lower = 'abcdefghjkmnpqrstuvwxyz'
  const digits = '23456789'
  const symbols = '!@#$%&*'
  const all = upper + lower + digits + symbols
  const buf = new Uint32Array(length)
  crypto.getRandomValues(buf)
  const pick = (set: string, seed: number) => set[seed % set.length]!
  const chars = [
    pick(upper, buf[0]!),
    pick(lower, buf[1]!),
    pick(digits, buf[2]!),
    pick(symbols, buf[3]!),
  ]
  for (let i = chars.length; i < length; i++)
    chars.push(pick(all, buf[i]!))
  // Fisher-Yates 打乱（复用随机源）
  for (let i = chars.length - 1; i > 0; i--) {
    const j = buf[i]! % (i + 1)
    ;[chars[i], chars[j]] = [chars[j]!, chars[i]!]
  }
  return chars.join('')
}

/** 用户名的格式，与后端同一口径：小写字母开头，3–64 位小写字母、数字与 . _ - */
const USER_NAME_PATTERN = /^[a-z][a-z0-9._-]{2,63}$/

/** 用户弹窗提交前要校验的字段 */
export type UserField = 'displayName' | 'userName'

/**
 * 用户弹窗的全部问题，字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param isEdit 是否编辑（用户名只在新建时填）
 */
export function userFormProblems(t: Translate, form: UserForm, isEdit: boolean): FieldProblems<UserField> {
  const userName = form.userName.trim()
  return {
    userName: !isEdit && (!userName
      ? t('common.messages.field_required', {
          field: t('identity.users.fields.user_name'),
        })
      : !USER_NAME_PATTERN.test(userName) && t('page.auth.username_rule')),
    displayName: !form.displayName.trim() && t('common.messages.field_required', {
      field: t('identity.users.fields.display_name'),
    }),
  }
}

/** 登录策略里提交前要校验的字段 */
export type LoginPolicyField = 'loginIpAllowList'

/** 登录策略的问题：白名单每条都要是 IP 或 CIDR，条数不超过上限 */
export function loginPolicyProblems(t: Translate, form: LoginPolicyForm): FieldProblems<LoginPolicyField> {
  return {
    loginIpAllowList: ipAllowListProblem(t, ipAllowListFromText(form.loginIpAllowList), IP_ALLOW_LIST_MAX),
  }
}

/** 重置密码弹窗提交前要校验的字段 */
export type PasswordResetField = 'newPassword'

/** 重置密码弹窗的问题：新密码必填，强度由后端按密码策略判 */
export function passwordResetProblems(t: Translate, form: { newPassword: string }): FieldProblems<PasswordResetField> {
  return {
    newPassword: !form.newPassword && t('common.messages.field_required', {
      field: t('identity.users.fields.new_password'),
    }),
  }
}

/**
 * 用户的新建与编辑弹窗，新建可带初始密码
 * 建在调用方当前所在的一侧（平台主体建平台账号，租户主体建本租户用户）
 * 外部成员由其注册地维护：打开即全部只读，提交不发请求，也不读登录策略
 */
export function useUserEditor(canSetLoginPolicy: () => boolean = () => false) {
  const open = ref(false)
  const mode = ref<UserEditorMode>('create')
  const editing = ref<UserRow | null>(null)
  const form = reactive<UserForm>(emptyForm())
  const submitting = ref(false)

  const isEdit = computed(() => mode.value === 'edit')
  const readonly = computed(() => isEdit.value && editing.value?.isExternalMember === true)
  const loginPolicy = reactive<LoginPolicyForm>({ allowMultiLogin: true, maxLoginDevices: 0, loginIpAllowList: '' })
  const loadedPolicy = ref<LoginPolicyForm | null>(null)

  /** 表单回到空白，再填上给出的值 */
  function reset(next: Partial<UserForm> = {}) {
    Object.assign(form, emptyForm(), next)
  }

  /** 打开新建弹窗 */
  function startCreate() {
    mode.value = 'create'
    editing.value = null
    reset()
    open.value = true
  }

  /** 读此人的登录策略；没有设置权限或是外部成员时不读，弹窗里不出现这一栏 */
  async function loadLoginPolicy(row: UserRow) {
    loadedPolicy.value = null
    if (!canSetLoginPolicy() || row.isExternalMember)
      return
    const policy = await usersApi.loginPolicy({ id: row.id })
    // 期间换了编辑对象，旧结果作废
    if (editing.value?.id !== row.id)
      return
    // 一份给表单改，一份留作原值，保存时比较改没改
    const loaded = {
      allowMultiLogin: policy.allowMultiLogin,
      maxLoginDevices: policy.maxLoginDevices,
      loginIpAllowList: policy.loginIpAllowList.join('\n'),
    }
    Object.assign(loginPolicy, loaded)
    loadedPolicy.value = loaded
  }

  /** 打开编辑弹窗：先用列表行填表，登录策略另取，到了再显示；取不到时抛出（弹窗照样打开，没有这一栏），由页面提示 */
  async function startEdit(row: UserRow): Promise<void> {
    mode.value = 'edit'
    editing.value = row
    reset({
      userName: row.userName,
      displayName: row.displayName,
      email: row.email ?? '',
      phoneNumber: row.phoneNumber ?? '',
      realName: row.realName ?? '',
      gender: row.gender,
      birthday: row.birthday
        ? new Date(row.birthday).getTime()
        : null,
      country: row.country ?? '',
      remark: row.remark ?? '',
    })
    open.value = true
    try {
      await loadLoginPolicy(row)
    }
    catch (error) {
      // 期间换了编辑对象，那次出错也不提示
      if (editing.value?.id === row.id)
        throw error
    }
  }

  /** 保存成功关掉弹窗并返回 true；只读不发请求返回 false；被拒时抛出，弹窗保持打开 */
  async function submit(): Promise<boolean> {
    if (readonly.value)
      return false
    submitting.value = true
    try {
      const current = editing.value
      const birthday = form.birthday
        ? new Date(form.birthday).toISOString()
        : null
      if (mode.value === 'edit' && current) {
        await usersApi.update({
          id: current.id,
          displayName: form.displayName.trim(),
          email: blankToNull(form.email),
          phoneNumber: blankToNull(form.phoneNumber),
          realName: blankToNull(form.realName),
          gender: form.gender,
          birthday,
          country: blankToNull(form.country),
          remark: blankToNull(form.remark),
        })
        // 登录策略是单独的操作，改过才提交
        const before = loadedPolicy.value
        const entries = ipAllowListFromText(loginPolicy.loginIpAllowList)
        const allowListChanged = before !== null && before.loginIpAllowList !== entries.join('\n')
        if (before && (allowListChanged || before.allowMultiLogin !== loginPolicy.allowMultiLogin || before.maxLoginDevices !== loginPolicy.maxLoginDevices)) {
          await usersApi.setLoginPolicy({
            id: current.id,
            allowMultiLogin: loginPolicy.allowMultiLogin,
            maxLoginDevices: loginPolicy.maxLoginDevices,
            // 名单没改就不带，后端按不传即不改
            ...(allowListChanged
              ? { loginIpAllowList: entries }
              : {}),
          })
        }
      }
      else {
        await usersApi.create({
          userName: form.userName.trim(),
          displayName: form.displayName.trim(),
          email: blankToNull(form.email),
          phoneNumber: blankToNull(form.phoneNumber),
          // 不填即账号在管理员重置密码前不能登录（后端语义）
          password: form.password === ''
            ? null
            : form.password,
          realName: blankToNull(form.realName),
          // 未设置不传：字段安全把性别设成只读时，不填才能建
          gender: form.gender === 'Unknown'
            ? null
            : form.gender,
          birthday,
          country: blankToNull(form.country),
          remark: blankToNull(form.remark),
        })
      }
      open.value = false
      return true
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    mode,
    isEdit,
    readonly,
    editing,
    form,
    loginPolicy,
    loadedPolicy,
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}

/**
 * 重置密码弹窗，预填可改、可重新生成的随机临时密码
 * 提交后用户下次登录须改密、全部会话下线；成功返回设下的密码，供一次性复制
 */
export function usePasswordReset() {
  const open = ref(false)
  const target = ref<UserRow | null>(null)
  const form = reactive({ newPassword: '' })
  const submitting = ref(false)

  /** 打开弹窗，预填一个随机临时密码 */
  function start(row: UserRow) {
    target.value = row
    form.newPassword = generateTempPassword()
    open.value = true
  }

  /** 换一个随机临时密码 */
  function regenerate() {
    form.newPassword = generateTempPassword()
  }

  /** 成功关掉弹窗并交回设下的密码；没有目标返回 null；被拒（如不合密码策略）时抛出，弹窗保持打开 */
  async function submit(): Promise<null | string> {
    const current = target.value
    if (!current)
      return null
    submitting.value = true
    try {
      const password = form.newPassword
      await usersApi.resetPassword({ id: current.id, newPassword: password })
      open.value = false
      return password
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    target,
    form,
    submitting,
    start,
    regenerate,
    submit,
  }
}
