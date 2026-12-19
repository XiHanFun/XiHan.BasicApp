/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Ref } from 'vue'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import type { SelectOption, TreeSelectOption } from '~/types'
import { computed, reactive, ref } from 'vue'
import { NOT_SUPPORT_MEMBER_FILTER } from '~/constants'
import { departments as departmentsApi, memberships as membershipsApi, positions as positionsApi, users as usersApi } from '~/contracts'
import { ApiError, throwOnFailed } from '~/request'

export type DepartmentNode = ResponseOf<'departments.tree'>['items'][number]
export type DepartmentRecord = DepartmentNode['department']
export type DepartmentStatus = DepartmentRecord['status']
export type DepartmentKind = DepartmentRecord['departmentType']
export type DepartmentDetail = ResponseOf<'departments.get'>
export type MembershipRow = ResponseOf<'memberships.list'>['items'][number]

/** SchemaPage 树形模式的一行：部门字段平铺，带直接成员数与子行（`children`） */
export interface DepartmentRow extends DepartmentRecord {
  memberCount: number
  children: DepartmentRow[]
}

/** 候选用户：主文本取显示名，副文本取登录名（XCombobox 两行都参与本地筛选） */
export interface UserOption extends SelectOption {
  description: string
}

/** 部门弹窗表单：新建与编辑共用（编码只在新建时可改；上级在编辑时经 departments.move 落库） */
export interface DepartmentForm {
  code: string
  name: string
  departmentType: DepartmentKind
  parentId: null | string
  /** 负责人（本租户的用户）；为空即没有 */
  leaderUserId: null | string
  order: null | number
  phone: string
  email: string
  address: string
  description: string
  status: DepartmentStatus
}

export type DepartmentEditorMode = 'create' | 'edit'

/** 部门弹窗提交前要校验的字段 */
export type DepartmentField = 'code' | 'name'

/**
 * 部门弹窗的问题：名称必填，编码只在新建时填，字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param isEdit 是否编辑
 */
export function departmentFormProblems(t: (key: string, values?: Record<string, unknown>) => string, form: DepartmentForm, isEdit: boolean): FieldProblems<DepartmentField> {
  const required = (field: string) => t('common.messages.field_required', { field })
  return {
    name: !form.name.trim() && required(t('organization.departments.fields.name')),
    code: !isEdit && !form.code.trim() && required(t('organization.departments.fields.code')),
  }
}

/** 任职弹窗表单：添加成员与编辑任职共用（用户只在添加时选；主部门只在添加时可勾，已有归属设主走「设为主部门」） */
export interface MembershipForm {
  userId: null | string
  positionId: null | string
  employeeNumber: string
  jobGrade: string
  /** 入职日期，时间戳（毫秒），与 XDatePicker 同一口径 */
  hiredAt: null | number
  order: null | number
  isPrimary: boolean
  remark: string
}

export type MembershipEditorMode = 'create' | 'edit'

/** 候选清单与成员列表一次取多少条 */
const LIST_LIMIT = 100

/** 去掉首尾空白，空的写 null */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 报错文案：问题详情取正文（已本地化），其余转成文字 */
function describe(error: unknown): string {
  return error instanceof ApiError
    ? error.detail
    : String(error)
}

/** 筛选值是否等于没填 */
function isBlank(value: unknown): boolean {
  return value === undefined || value === null || (typeof value === 'string' && value.trim() === '')
}

/** departments.tree 的节点（部门 + 成员数 + 子节点）→ SchemaPage 树表的行 */
export function toDepartmentRows(nodes: DepartmentNode[]): DepartmentRow[] {
  return nodes.map(node => ({
    ...node.department,
    memberCount: Number(node.memberCount),
    children: toDepartmentRows(node.children),
  }))
}

/**
 * 上级部门的候选树，编辑时去掉部门自己连同整棵子树
 * 后端也拒绝循环，前端只是少给错误的选项
 */
export function toParentOptions(rows: DepartmentRow[], excludeId?: string): TreeSelectOption[] {
  // 在每一层都去掉自己：它不在了，下面的子树也就不会被遍历到
  return rows.filter(row => row.id !== excludeId).map((row) => {
    const children = toParentOptions(row.children, excludeId)
    return children.length > 0
      ? { label: row.name, value: row.id, children }
      : { label: row.name, value: row.id }
  })
}

/** 在树里按主键找一行（搜索时表格里的行不全，详情的子部门要到整棵树里取） */
export function findDepartmentRow(rows: readonly DepartmentRow[], id: string): DepartmentRow | undefined {
  for (const row of rows) {
    // 先看这一行，再往它的子树里找，找到就停
    if (row.id === id)
      return row
    const found = findDepartmentRow(row.children, id)
    if (found)
      return found
  }
  return undefined
}

/**
 * SchemaPage 的树形资源：部门树（一次取回、不分页）、删除与启停
 * 只接受关键字，别的筛选与排序一出现即报错，不静默丢掉条件
 * onTree 总拿整棵树（上级候选与子部门都要全的），带关键字时另取一次
 */
export function departmentsResource(onTree?: (rows: DepartmentRow[]) => void): SchemaResource<DepartmentRow> {
  return {
    // 取部门树：不带关键字时表格与 onTree 用同一份
    tree: async (params: SchemaQueryParams) => {
      const { keyword, ...others } = params.filters
      if ((params.sorts ?? []).length > 0 || (params.conditionFilters ?? []).length > 0 || Object.values(others).some(value => !isBlank(value)))
        throw new Error('部门树（departments.tree）只接受关键字：页面字段不要声明别的 searchable / advancedSearch / sortable')
      const term = typeof keyword === 'string'
        ? keyword.trim()
        : ''
      if (term === '') {
        const rows = toDepartmentRows((await departmentsApi.tree({})).items)
        onTree?.(rows)
        return rows
      }
      // 带关键字时两份同时取：命中的给表格，整棵的给 onTree
      const [matched, whole] = await Promise.all([
        departmentsApi.tree({ keyword: term }),
        onTree
          ? departmentsApi.tree({})
          : Promise.resolve(null),
      ])
      if (whole)
        onTree?.(toDepartmentRows(whole.items))
      return toDepartmentRows(matched.items)
    },
    remove: async id => throwOnFailed(await departmentsApi.delete({
      ids: [
        String(id),
      ],
    })),
    // 更新是整体替换：先取当前值再只改状态（类型、负责人、联系方式原样带回）
    updateStatus: async (id, enabled) => {
      const { department } = await departmentsApi.get({
        id: String(id),
      })
      return departmentsApi.update({
        id: department.id,
        name: department.name,
        departmentType: department.departmentType,
        leaderUserId: department.leaderUserId ?? null,
        order: department.order,
        phone: department.phone ?? null,
        email: department.email ?? null,
        address: department.address ?? null,
        description: department.description ?? null,
        status: enabled ? 'Active' : 'Disabled',
      })
    },
  }
}

/** 新建时的初值：类型是部门、启用 */
function emptyDepartmentForm(): DepartmentForm {
  return {
    code: '',
    name: '',
    departmentType: 'Department',
    parentId: null,
    leaderUserId: null,
    order: 0,
    phone: '',
    email: '',
    address: '',
    description: '',
    status: 'Active',
  }
}

/**
 * 部门的新建（顶层或某部门之下）与编辑弹窗
 * 上级不在 departments.update 里改：编辑时上级变了，保存后再调 departments.move
 * 负责人按关键字远程检索用户（users.list，要能查看用户）
 */
export function useDepartmentEditor(tree: Ref<DepartmentRow[]>) {
  const open = ref(false)
  const mode = ref<DepartmentEditorMode>('create')
  const editing = ref<DepartmentRow | null>(null)
  const form = reactive<DepartmentForm>(emptyDepartmentForm())
  const submitting = ref(false)
  const leaderOptions = ref<UserOption[]>([])
  const leaderLoading = ref(false)
  let leaderSeq = 0

  const isEdit = computed(() => mode.value === 'edit')
  const parentOptions = computed(() => toParentOptions(tree.value, isEdit.value ? editing.value?.id : undefined))

  /** 重置表单并清空负责人候选，给了值的字段按给的填 */
  function reset(next: Partial<DepartmentForm> = {}) {
    Object.assign(form, emptyDepartmentForm(), next)
    leaderOptions.value = []
  }

  /** 只认最后一次检索的结果，免得慢请求把新结果盖掉；当前选中的负责人始终留在候选里 */
  async function searchLeaders(keyword: string) {
    const seq = ++leaderSeq
    leaderLoading.value = true
    try {
      const result = await usersApi.list({
        page: { index: 1, size: LIST_LIMIT },
        filters: [NOT_SUPPORT_MEMBER_FILTER],
        sorts: [
          { field: 'userName' },
        ],
        keyword: keyword.trim() || null,
      })
      // 等结果时又搜了一次：这份已经过期，丢掉
      if (seq !== leaderSeq)
        return
      const options: UserOption[] = result.items.map(user => ({ label: user.displayName, value: user.id, description: user.userName }))
      // 选中的负责人不在新结果里就补到最前
      const selected = leaderOptions.value.find(option => option.value === form.leaderUserId)
      if (selected && !options.some(option => option.value === selected.value))
        options.unshift(selected)
      leaderOptions.value = options
    }
    finally {
      // 只有最后一次检索能收掉加载态，否则还在等的那次会提前停转
      if (seq === leaderSeq)
        leaderLoading.value = false
    }
  }

  /** 新建：给了上级即「新增子部门」 */
  function startCreate(parentId: null | string = null) {
    mode.value = 'create'
    editing.value = null
    reset({ parentId })
    open.value = true
  }

  /**
   * leaders：能检索用户时才取现任负责人（看不了用户时负责人一栏不显示，原样带回）
   * 返回补取负责人的过程，取不到时拒绝，由页面提示
   */
  function startEdit(row: DepartmentRow, leaders = false): Promise<void> {
    mode.value = 'edit'
    editing.value = row
    reset({
      code: row.code,
      name: row.name,
      departmentType: row.departmentType,
      parentId: row.parentId ?? null,
      leaderUserId: row.leaderUserId ?? null,
      order: row.order,
      phone: row.phone ?? '',
      email: row.email ?? '',
      address: row.address ?? '',
      description: row.description ?? '',
      status: row.status,
    })
    // 弹窗先开，不等负责人的名字取回来
    open.value = true
    return leaders && row.leaderUserId
      ? seedLeader(row.id, row.leaderUserId)
      : Promise.resolve()
  }

  /** 把现任负责人补进候选：他可能不在第一页，不补就显示不出名字 */
  async function seedLeader(departmentId: string, userId: string) {
    const user = await usersApi.get({ id: userId })
    // 等结果时可能已经换了部门、改选了负责人，或检索已带出他：都不再补
    if (editing.value?.id === departmentId && form.leaderUserId === userId && !leaderOptions.value.some(option => option.value === userId)) {
      leaderOptions.value = [
        { label: user.displayName, value: user.id, description: user.userName },
        ...leaderOptions.value,
      ]
    }
  }

  /** 保存成功关掉弹窗并返回 true；被拒（如移动成环）时抛出，弹窗保持打开 */
  async function submit(): Promise<boolean> {
    submitting.value = true
    try {
      const current = editing.value
      if (mode.value === 'edit' && current) {
        await departmentsApi.update({
          id: current.id,
          name: form.name.trim(),
          departmentType: form.departmentType,
          leaderUserId: form.leaderUserId,
          order: form.order ?? 0,
          phone: blankToNull(form.phone),
          email: blankToNull(form.email),
          address: blankToNull(form.address),
          description: blankToNull(form.description),
          status: form.status,
        })
        // 移动：空目标即移到顶层；移到自己或子孙之下由后端拒绝（ORGANIZATION_VALIDATION_002）
        if ((form.parentId ?? null) !== (current.parentId ?? null))
          await departmentsApi.move({ id: current.id, parentId: form.parentId })
      }
      else {
        await departmentsApi.create({
          code: form.code.trim(),
          name: form.name.trim(),
          departmentType: form.departmentType,
          parentId: form.parentId,
          leaderUserId: form.leaderUserId,
          order: form.order ?? 0,
          phone: blankToNull(form.phone),
          email: blankToNull(form.email),
          address: blankToNull(form.address),
          description: blankToNull(form.description),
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
    editing,
    form,
    parentOptions,
    leaderOptions,
    leaderLoading,
    searchLeaders,
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}

/** 一个部门的直接成员，按排序再按加入先后 */
function listMembers(departmentId: string) {
  return membershipsApi.list({
    page: { index: 1, size: LIST_LIMIT },
    filters: [
      { field: 'departmentId', operator: 'eq', value: departmentId },
    ],
    sorts: [
      { field: 'order' },
      { field: 'createdAt' },
    ],
  })
}

/**
 * 部门详情对话框：详情与成员列表
 * 成员列表只在能读归属时才取；子部门取自树里这一行的子行
 */
export function useDepartmentDetail(canReadMembers: () => boolean) {
  const open = ref(false)
  const loading = ref(false)
  const row = ref<DepartmentRow | null>(null)
  const detail = ref<DepartmentDetail | null>(null)
  const members = ref<MembershipRow[]>([])
  const error = ref<string | null>(null)

  /** 路径：由远到近的祖先，再到部门自己 */
  const path = computed(() => {
    const current = detail.value
    if (!current)
      return ''
    return [...current.ancestors].reverse().map(a => a.name).concat(current.department.name).join(' / ')
  })

  /** 同时取部门详情与成员；没有读归属的权限就不发成员请求 */
  async function load(id: string) {
    const [loaded, memberPage] = await Promise.all([
      departmentsApi.get({ id }),
      canReadMembers()
        ? listMembers(id)
        : Promise.resolve(null),
    ])
    detail.value = loaded
    members.value = memberPage?.items ?? []
  }

  /** 打开详情对话框 */
  async function show(target: DepartmentRow) {
    // 标题取自树里这一行，马上就有；其余清空等新的取回
    row.value = target
    detail.value = null
    members.value = []
    error.value = null
    open.value = true
    loading.value = true
    try {
      await load(target.id)
    }
    catch (failure) {
      // 失败显示在对话框里，不弹提示
      error.value = describe(failure)
    }
    finally {
      loading.value = false
    }
  }

  /** 成员增删改之后重取详情与成员（失败照常抛出，由页面提示） */
  async function refresh() {
    if (row.value)
      await load(row.value.id)
  }

  return {
    open,
    loading,
    row,
    detail,
    members,
    error,
    path,
    show,
    refresh,
  }
}

/** 添加成员时的初值：不是主部门、没有岗位 */
function emptyMembershipForm(): MembershipForm {
  return {
    userId: null,
    positionId: null,
    employeeNumber: '',
    jobGrade: '',
    hiredAt: null,
    order: 0,
    isPrimary: false,
    remark: '',
  }
}

/** 后端的时间转成日期选择器用的毫秒 */
function toTimestamp(value: null | string | undefined): null | number {
  return value
    ? new Date(value).getTime()
    : null
}

/** 日期选择器的毫秒转成提交用的 UTC 时间，没选为 null */
function toIso(value: null | number): null | string {
  return value === null
    ? null
    : new Date(value).toISOString()
}

/** 候选从哪里取：没有读用户 / 读岗位权限的主体不发对应请求，页面也不出对应字段 */
export interface MembershipOptionScope {
  users: boolean
  positions: boolean
}

/**
 * 任职弹窗：添加成员与编辑任职，用户与主部门不在编辑里改
 * 候选用户与启用中的岗位在打开时取（各前 100 条），取不到时打开返回的过程拒绝，由页面提示
 * 编辑时原岗位已停用也补进候选，免得选中值显示为空
 */
export function useMembershipEditor() {
  const open = ref(false)
  const mode = ref<MembershipEditorMode>('create')
  const departmentId = ref<string | null>(null)
  const editing = ref<MembershipRow | null>(null)
  const form = reactive<MembershipForm>(emptyMembershipForm())
  const userOptions = ref<UserOption[]>([])
  const positionOptions = ref<SelectOption[]>([])
  const optionsLoading = ref(false)
  const submitting = ref(false)

  const isEdit = computed(() => mode.value === 'edit')

  /** 取候选用户与启用中的岗位，没有权限的那类不取 */
  async function loadOptions(scope: MembershipOptionScope) {
    optionsLoading.value = true
    try {
      const [usersPage, positionsPage] = await Promise.all([
        scope.users
          ? usersApi.list({
              page: { index: 1, size: LIST_LIMIT },
              filters: [NOT_SUPPORT_MEMBER_FILTER],
              sorts: [
                { field: 'userName' },
              ],
            })
          : Promise.resolve(null),
        scope.positions
          ? positionsApi.list({
              page: { index: 1, size: LIST_LIMIT },
              filters: [
                { field: 'status', operator: 'eq', value: 'Active' },
              ],
              sorts: [
                { field: 'order' },
              ],
            })
          : Promise.resolve(null),
      ])
      if (usersPage)
        userOptions.value = usersPage.items.map(user => ({ label: user.displayName, value: user.id, description: user.userName }))
      if (positionsPage) {
        const options: SelectOption[] = positionsPage.items.map(position => ({ label: position.name, value: position.id }))
        // 原岗位停用后不在结果里，补进来才显示得出名字，也不会被误清掉
        const current = editing.value
        if (current?.positionId && !options.some(option => option.value === current.positionId))
          options.push({ label: current.positionName ?? current.positionId, value: current.positionId })
        positionOptions.value = options
      }
    }
    finally {
      optionsLoading.value = false
    }
  }

  /** 重置表单，给了值的字段按给的填 */
  function reset(next: Partial<MembershipForm> = {}) {
    Object.assign(form, emptyMembershipForm(), next)
  }

  /** 给指定部门添加成员；返回取候选的过程，失败由页面提示 */
  function startCreate(targetDepartmentId: string, scope: MembershipOptionScope) {
    mode.value = 'create'
    departmentId.value = targetDepartmentId
    editing.value = null
    reset()
    open.value = true
    return loadOptions(scope)
  }

  /** 编辑一条任职；用户不能换，所以不取候选用户 */
  function startEdit(member: MembershipRow, scope: MembershipOptionScope) {
    mode.value = 'edit'
    departmentId.value = member.departmentId
    editing.value = member
    reset({
      userId: member.userId,
      positionId: member.positionId ?? null,
      employeeNumber: member.employeeNumber ?? '',
      jobGrade: member.jobGrade ?? '',
      hiredAt: toTimestamp(member.hiredAt),
      order: member.order,
      isPrimary: member.isPrimary,
      remark: member.remark ?? '',
    })
    open.value = true
    return loadOptions({ users: false, positions: scope.positions })
  }

  /** 保存成功关掉弹窗并返回 true；被拒时抛出，弹窗保持打开 */
  async function submit(): Promise<boolean> {
    submitting.value = true
    try {
      const current = editing.value
      // 编辑不改主部门，原样带回：换主部门走 setPrimaryMembership
      if (mode.value === 'edit' && current) {
        await membershipsApi.update({
          id: current.id,
          positionId: form.positionId,
          isPrimary: current.isPrimary,
          employeeNumber: blankToNull(form.employeeNumber),
          jobGrade: blankToNull(form.jobGrade),
          hiredAt: toIso(form.hiredAt),
          order: form.order ?? 0,
          remark: blankToNull(form.remark),
        })
      }
      else {
        await membershipsApi.create({
          userId: form.userId ?? '',
          departmentId: departmentId.value ?? '',
          positionId: form.positionId,
          isPrimary: form.isPrimary,
          employeeNumber: blankToNull(form.employeeNumber),
          jobGrade: blankToNull(form.jobGrade),
          hiredAt: toIso(form.hiredAt),
          order: form.order ?? 0,
          remark: blankToNull(form.remark),
        })
      }
      // 走到这里才是保存成功；失败直接抛出，弹窗不关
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
    editing,
    form,
    userOptions,
    positionOptions,
    optionsLoading,
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}

/** 设为主部门：update 是整体替换，其余字段原样带回 */
export async function setPrimaryMembership(member: MembershipRow): Promise<void> {
  await membershipsApi.update({
    id: member.id,
    positionId: member.positionId ?? null,
    isPrimary: true,
    employeeNumber: member.employeeNumber ?? null,
    jobGrade: member.jobGrade ?? null,
    hiredAt: member.hiredAt ?? null,
    order: member.order,
    remark: member.remark ?? null,
  })
}

/** 移出部门：被后端逐项拒绝时带着错误码抛出 */
export async function removeMembership(id: string): Promise<void> {
  throwOnFailed(await membershipsApi.delete({
    ids: [id],
  }))
}
