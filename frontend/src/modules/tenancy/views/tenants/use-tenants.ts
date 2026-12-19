/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { HintTone } from '../subscription/subscription'
import type { SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { computed, reactive, ref, shallowRef } from 'vue'
import { PLATFORM_TENANT_ID } from '~/constants'
import { editions as editionsApi, exportCenter, tenantMembers as tenantMembersApi, tenants as tenantsApi, toPageRequest, toSchemaPageResult, users as usersApi } from '~/contracts'
import { ApiError, throwOnFailed } from '~/request'
import { formatFileSize } from '~/utils'
import { formatSeats, quotaLevel, storageLimitBytes, usageText } from '../subscription/subscription'

export type TenantRow = ResponseOf<'tenants.list'>['items'][number]
export type TenantDetail = ResponseOf<'tenants.get'>
/** 当前到期时间的到期提醒；没有到期时间的租户没有 */
export type TenantExpiryReminder = NonNullable<TenantDetail['expiryReminder']>
export type TenantExpiryReminderItem = TenantExpiryReminder['sent'][number]
export type TenantQuota = ResponseOf<'tenants.quotas'>['items'][number]
export type EditionOption = ResponseOf<'editions.list'>['items'][number]
export type TenantMember = ResponseOf<'tenant-members.list'>['items'][number]
export type TenantStatus = TenantRow['status']
export type TenantMemberType = TenantMember['memberType']
export type UserRow = ResponseOf<'users.list'>['items'][number]
export type TenantIsolationMode = TenantRow['isolationMode']
export type TenantDatabaseStatus = TenantRow['databaseStatus']
/** tenants.configure-database 除租户主键以外的部分：隔离方式与独立库的连接 */
export type DatabaseConfiguration = Omit<RequestOf<'tenants.configure-database'>, 'id'>

/** 租户状态：生效、停用，到期由后端到期作业标出（延长到期时间后恢复） */
export const TENANT_STATUSES: readonly TenantStatus[] = ['Active', 'Suspended', 'Expired']

/** 状态标签的色调：生效绿、停用红、到期黄 */
export function tenantStatusTone(status: TenantStatus): 'success' | 'danger' | 'warning' {
  if (status === 'Active')
    return 'success'
  return status === 'Suspended'
    ? 'danger'
    : 'warning'
}
/** 隔离方式：共库（与平台同一个库、按租户字段隔离）与独立库（租户的业务数据在自己的库里） */
export const TENANT_ISOLATION_MODES: readonly TenantIsolationMode[] = ['Field', 'Database']
/** 独立库的状态：共库即无需独立库；独立库从待初始化起，初始化成功即就绪、失败可改正连接后再试 */
export const TENANT_DATABASE_STATUSES: readonly TenantDatabaseStatus[] = [
  'NotRequired',
  'Pending',
  'Ready',
  'Failed',
]
/** 独立库的库类型（与 tenants.configure-database 接受的取值一致）；不选即与平台库相同 */
export const TENANT_DATABASE_PROVIDERS = [
  'postgresql',
  'sqlite',
  'mysql',
  'sqlserver',
] as const
/** 库类型的显示名是产品名，不随区域翻译 */
export const DATABASE_PROVIDER_NAMES: Readonly<Record<string, string>> = {
  postgresql: 'PostgreSQL',
  sqlite: 'SQLite',
  mysql: 'MySQL',
  sqlserver: 'SQL Server',
}
/** 成员类型：普通成员（注册地在别的租户的用户，占席位）与运维支持（平台账号，不占席位、不能当所有者）；所有者是租户上的 adminUserId，不是成员类型 */
export const TENANT_MEMBER_TYPES: readonly TenantMemberType[] = ['Member', 'Support']

/** 成员弹窗里用户候选每次取回的条数 */
export const MEMBER_USER_PAGE_SIZE = 20

/** 用户候选（组合框选项）：登录名为主、显示名与注册地作副文本，成员与所有者两个弹窗同一写法 */
export interface UserOption {
  label: string
  value: string
  description: string
}

/** 把用户或成员变成组合框的候选项 */
function userOption(user: { userName: string, displayName: string, homeTenantId: string }, id: string): UserOption {
  return { label: user.userName, value: id, description: `${user.displayName} · ${user.homeTenantId}` }
}

/** 弹窗表单：开通与编辑共用一份（租户 ID 只在开通时可填） */
export interface TenantForm {
  tenantId: string
  name: string
  description: string
  /** 自定义域名：登录前按它显示租户的品牌、预填租户；空即不绑定 */
  domain: string
  /** 到期时间（毫秒时间戳，日期选择的取值）；空即长期有效 */
  expiresAt: number | null
  order: number
  /** 套餐主键：开通时空即缺省套餐，编辑时空即不受套餐限制 */
  editionId: null | string
  /** 租户自己的席位上限，覆盖套餐的；空即沿用套餐 */
  userLimit: number | null
  /** 租户自己的存储上限（MB），覆盖套餐的；空即沿用套餐 */
  storageLimitMb: number | null
  /** 隔离方式：开通与更新都不带，存好后另走 tenants.configure-database */
  isolationMode: TenantIsolationMode
  /** 独立库的库类型；空即与平台库相同 */
  databaseProvider: null | string
  /** 独立库的连接串：后端从不返回，编辑时留空即沿用已配置的 */
  connectionString: string
}

export type TenantEditorMode = 'create' | 'edit'

export interface AdminForm {
  userName: string
  password: string
  displayName: string
  email: string
}

export interface MemberForm {
  userId: null | string
  memberType: TenantMemberType
  /** 生效时间（毫秒时间戳，日期选择的取值）；空即加入即生效 */
  effectiveAt: number | null
  /** 到期时间（毫秒时间戳）；空即不到期，须晚于生效时间 */
  expiresAt: number | null
}

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 去掉首尾空白，空的当作没填，提交 null */
function blankToNull(value: string): null | string {
  const trimmed = value.trim()
  return trimmed === ''
    ? null
    : trimmed
}

/** 后端给的时间转成日期选择用的毫秒时间戳，没有为 null */
function toTimestamp(value: null | string | undefined): number | null {
  return value
    ? new Date(value).getTime()
    : null
}

/** 日期选择的毫秒时间戳转成提交用的 ISO 时间，没选为 null */
function toIso(value: number | null): null | string {
  return value === null
    ? null
    : new Date(value).toISOString()
}

/** 给用户看的失败原因：后端返回的取它的详情，其余转成文字 */
function describe(error: unknown): string {
  return error instanceof ApiError
    ? error.detail
    : String(error)
}

/** 成员是否在有效期里，与后端 IsInEffect 同口径 */
export function isMemberInEffect(member: Pick<TenantMember, 'effectiveAt' | 'expiresAt'>, now = Date.now()): boolean {
  const from = toTimestamp(member.effectiveAt)
  const until = toTimestamp(member.expiresAt)
  return (from === null || from <= now) && (until === null || until > now)
}

/** 成员是否已到期（到了到期时间，不能再进入该租户） */
export function isMemberExpired(member: Pick<TenantMember, 'expiresAt'>, now = Date.now()): boolean {
  const until = toTimestamp(member.expiresAt)
  return until !== null && until <= now
}

/**
 * 成员候选的用户范围：运维支持只能是平台账号，普通成员只能是租户用户
 * 注册地就是本租户的另由调用方去掉
 */
export function memberUserFilters(memberType: TenantMemberType): { field: string, operator: 'eq' | 'ne', value: string }[] {
  return [
    {
      field: 'homeTenantId',
      operator: memberType === 'Support'
        ? 'eq'
        : 'ne',
      value: PLATFORM_TENANT_ID,
    },
  ]
}

/** 租户列表的筛选登记 */
const TENANT_QUERY: PageQueryMapping = {
  filters: { status: 'eq' },
}

/**
 * 租户的 SchemaPage 资源；启停与删除是集合操作，逐项拒绝以错误码抛出
 * 关键字匹配租户 ID 与名称；排序只放租户 ID / 名称 / 排序 / 到期 / 创建时间
 * 给了 quotas 就随每次取页并行取全部租户的配额与用量，用量列按租户 ID 对上
 */
export function tenantsResource(quotas?: { load: () => Promise<void> }): SchemaResource<TenantRow> {
  return {
    page: async (params) => {
      const [page] = await Promise.all([
        tenantsApi.list(toPageRequest(params, TENANT_QUERY)),
        quotas?.load(),
      ])
      return toSchemaPageResult(page, params)
    },
    export: exportCenter('tenants.list', TENANT_QUERY),
    // 还有用户的租户由后端逐项拒绝（TENANCY_CONFLICT_003）
    remove: async id => throwOnFailed(await tenantsApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => throwOnFailed(await (enabled ? tenantsApi.resume : tenantsApi.suspend)({
      ids: [
        String(id),
      ],
    })),
  }
}

/**
 * 开通 / 编辑弹窗的套餐下拉与列表里的套餐名
 * 需要 tenancy.editions.read，页面按权限决定是否加载
 */
export function useEditionOptions() {
  const editions = ref<EditionOption[]>([])
  const error = ref<null | string>(null)

  /** 取全部套餐；取不到即空，原因留在 error */
  async function load() {
    error.value = null
    try {
      editions.value = (await editionsApi.list({})).items
    }
    catch (e) {
      editions.value = []
      error.value = describe(e)
    }
  }

  /** 套餐名：没绑定为 null（不受限），不在选项里（没有读套餐的权限）显示主键 */
  function editionName(id: null | string | undefined): null | string {
    if (!id)
      return null
    return editions.value.find(e => e.id === id)?.name ?? id
  }

  return { editions, error, load, editionName }
}

/**
 * 弹窗下拉能选的套餐：停用的不能再分配
 * 租户当前绑着的停用套餐仍留在下拉里，否则选中值显示不出名字
 */
export function selectableEditions(editions: readonly EditionOption[], currentId: null | string | undefined): EditionOption[] {
  return editions.filter(e => e.status === 'Active' || e.id === currentId)
}

/**
 * 上限留空时沿用的套餐：选了即所选，没选时开通取缺省套餐、编辑为 null（不限）
 * 所选不在选项里、或开通时没有缺省套餐为 undefined（说不出沿用多少）
 */
export function inheritedEdition(editions: readonly EditionOption[], editionId: null | string, creating: boolean): EditionOption | null | undefined {
  // 显式选了，就按所选的算
  if (editionId)
    return editions.find(e => e.id === editionId)
  return creating
    ? editions.find(e => e.isDefault)
    : null
}

/** 一项用量的单元格：「已用 / 上限」与水位（到 80% 吃紧、到上限超限，与订阅页同一口径） */
export interface UsageCell {
  text: string
  tone: HintTone
}

/** 席位用量：席位 = 注册地是该租户的用户 + 租户成员 */
export function seatUsage(quota: Pick<TenantQuota, 'usedSeats' | 'userLimit'>, unlimited: string): UsageCell {
  const limit = quota.userLimit ?? null
  return {
    text: usageText(quota.usedSeats, limit, formatSeats, unlimited),
    tone: quotaLevel(quota.usedSeats, limit).tone,
  }
}

/** 存储用量：上限以 MB 表达、已用以字节统计，换算到字节再比 */
export function storageUsage(quota: Pick<TenantQuota, 'storageLimitMb' | 'usedStorageBytes'>, unlimited: string): UsageCell {
  const limit = storageLimitBytes(quota.storageLimitMb)
  return {
    text: usageText(quota.usedStorageBytes, limit, formatFileSize, unlimited),
    tone: quotaLevel(quota.usedStorageBytes, limit).tone,
  }
}

/**
 * 列表用量列的数据，按租户 ID 存、随每次取页重取
 * 有效上限 = 租户自己的 → 套餐的 → 不限
 * 取不到时清空（用量列显示 -）并把原因交给 onError，不拖垮列表本身
 */
export function useTenantQuotas(onError?: (message: string) => void) {
  const byTenant = shallowRef<ReadonlyMap<string, TenantQuota>>(new Map())
  const error = ref<null | string>(null)

  /** 取全部租户的配额与用量 */
  async function load() {
    error.value = null
    try {
      const { items } = await tenantsApi.quotas({})
      byTenant.value = new Map(items.map(quota => [quota.tenantId, quota]))
    }
    catch (e) {
      // 清掉旧的，免得把上次的用量当成现在的
      byTenant.value = new Map()
      error.value = describe(e)
      onError?.(error.value)
    }
  }

  /** 这个租户的配额与用量，没取到为 undefined */
  function of(tenantId: string): TenantQuota | undefined {
    return byTenant.value.get(tenantId)
  }

  return { byTenant, error, load, of }
}

/**
 * 配额核对抽屉：只列超出席位或存储上限的租户
 * 配额只拦截租户自己新增用户与上传文件，已经超额的不回收，在这里报告
 */
export function useQuotaAudit() {
  const open = ref(false)
  const loading = ref(false)
  const items = ref<TenantQuota[]>([])
  const error = ref<null | string>(null)

  /** 取超出上限的租户 */
  async function load() {
    loading.value = true
    error.value = null
    try {
      items.value = (await tenantsApi.quotas({ overOnly: true })).items
    }
    catch (e) {
      // 取失败不留旧名单，抽屉里显示原因
      items.value = []
      error.value = describe(e)
    }
    finally {
      loading.value = false
    }
  }

  /** 打开抽屉，每次都重新核对 */
  async function start() {
    open.value = true
    await load()
  }

  return {
    open,
    loading,
    items,
    error,
    load,
    start,
  }
}

// ── 独立库（开通三步：开通 →（独立库）初始化数据库 → 初始化管理员） ──

/**
 * 隔离设置相对现状的变更，开通与更新都不带，另走 `tenants.configure-database`
 * 独立库已就绪即不能再改（TENANCY_CONFLICT_013）；改回共库只发隔离方式，后端清掉连接
 * 连接串留空发 null：已配过的沿用，没配过的由后端拒绝（TENANCY_VALIDATION_008）
 */
export function databaseConfiguration(
  form: Pick<TenantForm, 'connectionString' | 'databaseProvider' | 'isolationMode'>,
  tenant: Pick<TenantRow, 'databaseProvider' | 'databaseStatus' | 'isolationMode'>,
): DatabaseConfiguration | null {
  // 已就绪的库正在用，隔离方式与连接不能再改，什么都不提交
  if (tenant.databaseStatus === 'Ready')
    return null
  // 选共库：本来就是共库即没有变化，从独立库改回来只发隔离方式
  if (form.isolationMode === 'Field') {
    return tenant.isolationMode === 'Field'
      ? null
      : { isolationMode: 'Field' }
  }
  const connectionString = blankToNull(form.connectionString)
  const databaseProvider = form.databaseProvider ?? null
  // 选独立库，而连接串没填、库类型没换，即与现状一致
  if (tenant.isolationMode === 'Database' && connectionString === null && databaseProvider === (tenant.databaseProvider ?? null))
    return null
  return { isolationMode: 'Database', connectionString, databaseProvider }
}

/** 能否初始化独立库：还没就绪即可，已就绪的后端拒绝 TENANCY_CONFLICT_013 */
export function canInitializeDatabase(row: Pick<TenantRow, 'databaseStatus' | 'isolationMode'>): boolean {
  return row.isolationMode === 'Database' && row.databaseStatus !== 'Ready'
}

/** 能否初始化管理员；独立库没就绪时后端拒绝 TENANCY_CONFLICT_014 */
export function canInitializeAdmin(row: Pick<TenantRow, 'adminUserId' | 'databaseStatus' | 'isolationMode'>): boolean {
  return !row.adminUserId && (row.isolationMode === 'Field' || row.databaseStatus === 'Ready')
}

/** 初始化独立库的结果：ready 即已就绪；没就绪时 error 是原因 */
export interface DatabaseInitOutcome {
  ready: boolean
  /** 初始化后的租户；请求本身被拒（不是独立库、已就绪等）时为 null */
  tenant: null | TenantRow
  /** 初始化失败（照常 200、状态为 Failed）取 databaseError，请求被拒取错误详情；成功为 null */
  error: null | string
}

/**
 * 初始化独立库：建库、建表并登记结构版本
 * 初始化失败不是请求失败：照常返回 Failed 状态与 databaseError，改正连接后可再试
 */
export async function initializeTenantDatabase(row: Pick<TenantRow, 'id'>): Promise<DatabaseInitOutcome> {
  try {
    const tenant = await tenantsApi.initializeDatabase({ id: row.id })
    // 请求成功不等于初始化成功，看返回的状态
    const ready = tenant.databaseStatus === 'Ready'
    return {
      ready,
      tenant,
      error: ready
        ? null
        : (tenant.databaseError ?? null),
    }
  }
  // 请求本身被拒（不是独立库、已就绪等），没有初始化后的租户可给
  catch (e) {
    return {
      ready: false,
      tenant: null,
      error: describe(e),
    }
  }
}

/** 开通弹窗的初始值：共库，套餐与上限留空 */
function emptyForm(): TenantForm {
  return {
    tenantId: '',
    name: '',
    description: '',
    domain: '',
    expiresAt: null,
    order: 0,
    editionId: null,
    userLimit: null,
    storageLimitMb: null,
    isolationMode: 'Field',
    databaseProvider: null,
    connectionString: '',
  }
}

/** 租户弹窗提交前要校验的字段 */
export type TenantField = 'connectionString' | 'name' | 'tenantId'

/**
 * 租户弹窗的问题，字段名 → 文案：名称必填，租户 ID 只在开通时填
 * 选了独立库、还没配过连接时连接串必填（与后端 TENANCY_VALIDATION_008 同一口径）
 * @param t 翻译
 * @param form 表单
 * @param isEdit 是否编辑
 * @param connectionRequired 连接串是否必填
 */
export function tenantFormProblems(t: Translate, form: TenantForm, isEdit: boolean, connectionRequired: boolean): FieldProblems<TenantField> {
  const required = (field: string) => t('common.messages.field_required', { field })
  return {
    tenantId: !isEdit && !form.tenantId.trim() && required(t('tenancy.tenants.fields.tenant_id')),
    name: !form.name.trim() && required(t('tenancy.tenants.fields.name')),
    connectionString: connectionRequired && !form.connectionString.trim() && required(t('tenancy.tenants.fields.connection_string')),
  }
}

/**
 * 开通 / 编辑租户的弹窗：先存资料，套餐变了再走 `tenants.change-edition`
 * 隔离方式与连接在开通或更新之后另走 `tenants.configure-database`（canConfigureDatabase 为真且有变化时）
 * 开通成功而配库失败时转为编辑这个已开通的租户，再保存不会重复开通
 */
export function useTenantEditor(canConfigureDatabase: () => boolean) {
  const open = ref(false)
  const mode = ref<TenantEditorMode>('create')
  const editing = ref<TenantRow | null>(null)
  const form = reactive<TenantForm>(emptyForm())
  const submitting = ref(false)

  const isEdit = computed(() => mode.value === 'edit')
  /** 独立库已就绪：隔离方式与连接不能再改 */
  const databaseLocked = computed(() => isEdit.value && editing.value?.databaseStatus === 'Ready')
  /** 已配过独立库的连接：编辑时连接串留空即沿用（连接串从不回显） */
  const hasConnection = computed(() => isEdit.value && editing.value?.isolationMode === 'Database')

  /** 表单回到初始值，再盖上要预填的内容 */
  function reset(next: Partial<TenantForm> = {}) {
    Object.assign(form, emptyForm(), next)
  }

  /** 打开空白的开通弹窗 */
  function startCreate() {
    mode.value = 'create'
    editing.value = null
    reset()
    open.value = true
  }

  /** 用这个租户填好表单，打开编辑弹窗；连接串后端不回显，留空 */
  function startEdit(row: TenantRow) {
    mode.value = 'edit'
    editing.value = row
    reset({
      tenantId: row.tenantId,
      name: row.name,
      description: row.description ?? '',
      domain: row.domain ?? '',
      expiresAt: toTimestamp(row.expiresAt),
      order: row.order,
      editionId: row.editionId ?? null,
      userLimit: row.userLimit ?? null,
      storageLimitMb: row.storageLimitMb ?? null,
      isolationMode: row.isolationMode,
      databaseProvider: row.databaseProvider ?? null,
    })
    open.value = true
  }

  /**
   * 开通成功、后面一步失败：转为编辑这个已开通的租户，套餐按建好的回填
   * 开通时留空即缺省套餐，回填后再存不会误换成不受限
   */
  function adopt(created: TenantRow) {
    mode.value = 'edit'
    editing.value = created
    form.tenantId = created.tenantId
    form.editionId = created.editionId ?? null
  }

  /**
   * 保存，成功返回保存后的租户并关掉弹窗，开通时页面据此接着初始化数据库或管理员
   * 被拒时抛出、弹窗保持打开；开通成功而配库失败也抛出，此时 isEdit 已为真，页面据此刷新列表
   */
  async function submit(): Promise<TenantRow> {
    submitting.value = true
    let created: null | TenantRow = null
    try {
      const current = editing.value
      let saved: TenantRow
      if (mode.value === 'edit' && current) {
        // 更新是整体覆盖：上限清空即改回沿用套餐
        saved = await tenantsApi.update({
          id: current.id,
          name: form.name.trim(),
          description: blankToNull(form.description),
          expiresAt: toIso(form.expiresAt),
          order: form.order,
          userLimit: form.userLimit,
          storageLimitMb: form.storageLimitMb,
          domain: blankToNull(form.domain),
        })
        // 空选即不受套餐限制（显式选择）；后端写入后立即失效该租户的门控缓存
        if ((form.editionId ?? null) !== (current.editionId ?? null))
          saved = await tenantsApi.changeEdition({ id: current.id, editionId: form.editionId })
      }
      else {
        saved = created = await tenantsApi.create({
          tenantId: form.tenantId.trim(),
          name: form.name.trim(),
          description: blankToNull(form.description),
          expiresAt: toIso(form.expiresAt),
          order: form.order,
          editionId: form.editionId,
          userLimit: form.userLimit,
          storageLimitMb: form.storageLimitMb,
          domain: blankToNull(form.domain),
        })
      }
      // 更新与换套餐不动隔离设置：保存后的租户就是配库前的现状（开通的即共库）
      const database = canConfigureDatabase()
        ? databaseConfiguration(form, saved)
        : null
      if (database)
        saved = await tenantsApi.configureDatabase({ id: saved.id, ...database })
      open.value = false
      return saved
    }
    catch (error) {
      if (created)
        adopt(created)
      throw error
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
    databaseLocked,
    hasConnection,
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}

/** 初始化管理员弹窗的初始值 */
function emptyAdminForm(): AdminForm {
  return {
    userName: '',
    password: '',
    displayName: '',
    email: '',
  }
}

/** 登录名的格式，与后端同一口径：小写字母开头，3–64 位小写字母、数字与 . _ - */
const USER_NAME_PATTERN = /^[a-z][a-z0-9._-]{2,63}$/

/** 初始化管理员弹窗提交前要校验的字段 */
export type AdminField = 'password' | 'userName'

/** 初始化管理员弹窗的问题：登录名必填且合格式，初始密码必填，强度由后端按密码策略判 */
export function adminFormProblems(t: Translate, form: AdminForm): FieldProblems<AdminField> {
  const userName = form.userName.trim()
  return {
    userName: !userName
      ? t('common.messages.field_required', {
          field: t('tenancy.tenants.admin_form.user_name'),
        })
      : !USER_NAME_PATTERN.test(userName) && t('page.auth.username_rule'),
    password: !form.password && t('common.messages.field_required', {
      field: t('tenancy.tenants.admin_form.password'),
    }),
  }
}

/**
 * 初始化管理员的弹窗，每个租户一次（后端拒绝重复初始化）
 * 建的用户持有租户侧全部权限，首次登录须改密
 */
export function useAdminInitializer() {
  const open = ref(false)
  const tenant = ref<TenantRow | null>(null)
  const form = reactive<AdminForm>(emptyAdminForm())
  const submitting = ref(false)

  /** 对这个租户打开弹窗，上次填的全部清空 */
  function start(row: TenantRow) {
    tenant.value = row
    Object.assign(form, emptyAdminForm())
    open.value = true
  }

  /** 建好返回 true 并关掉弹窗；没有目标租户返回 false；被拒时抛出、弹窗保持打开 */
  async function submit(): Promise<boolean> {
    const current = tenant.value
    // 没有目标租户，不提交
    if (!current)
      return false
    submitting.value = true
    try {
      await tenantsApi.initializeAdmin({
        id: current.id,
        userName: form.userName.trim(),
        password: form.password,
        displayName: blankToNull(form.displayName),
        email: blankToNull(form.email),
      })
      open.value = false
      return true
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    tenant,
    form,
    submitting,
    start,
    submit,
  }
}

/**
 * 详情抽屉：概览与成员，成员一次全列、按加入时间排
 * 成员按 tenancy.tenant-members.read 门控，没有权限就不取
 */
export function useTenantDetail(canReadMembers: () => boolean) {
  const open = ref(false)
  const loading = ref(false)
  const detail = ref<null | TenantDetail>(null)
  const error = ref<null | string>(null)
  const members = ref<TenantMember[]>([])
  const membersLoading = ref(false)
  const membersError = ref<null | string>(null)

  /** 取当前租户的全部成员 */
  async function loadMembers() {
    const current = detail.value
    // 详情还没取到，不知道是哪个租户
    if (!current)
      return
    membersLoading.value = true
    membersError.value = null
    try {
      members.value = (await tenantMembersApi.list({ tenantId: current.tenant.tenantId })).items
    }
    catch (e) {
      // 取失败不留旧成员，原因显示在成员表的位置
      members.value = []
      membersError.value = describe(e)
    }
    finally {
      membersLoading.value = false
    }
  }

  /** 打开详情抽屉，先取概览再取成员 */
  async function show(row: TenantRow) {
    open.value = true
    loading.value = true
    error.value = null
    // 清掉上一个租户的内容，加载期间不显示旧的
    detail.value = null
    members.value = []
    membersError.value = null
    try {
      detail.value = await tenantsApi.get({ id: row.id })
    }
    catch (e) {
      error.value = describe(e)
    }
    finally {
      loading.value = false
    }
    // 概览没取到或没有读成员的权限，就不取成员
    if (detail.value && canReadMembers())
      await loadMembers()
  }

  /** 转移所有权后原地重取详情与成员：不清空已显示的内容，读失败原样抛出 */
  async function refresh() {
    const current = detail.value
    // 抽屉里没有租户，无需刷新
    if (!current)
      return
    detail.value = await tenantsApi.get({ id: current.tenant.id })
    if (canReadMembers())
      await loadMembers()
  }

  /**
   * 移除成员，成功后重取成员
   * 成员行不存在（TENANCY_NOTFOUND_002）、是租户所有者（TENANCY_CONFLICT_012）由后端逐项拒绝
   */
  async function removeMember(member: TenantMember) {
    throwOnFailed(await tenantMembersApi.delete({
      ids: [member.id],
    }))
    await loadMembers()
  }

  return {
    open,
    loading,
    detail,
    error,
    members,
    membersLoading,
    membersError,
    show,
    refresh,
    loadMembers,
    removeMember,
  }
}

/** 添加成员弹窗的初始值：普通成员、加入即生效、不到期 */
function emptyMemberForm(): MemberForm {
  return {
    userId: null,
    memberType: 'Member',
    effectiveAt: null,
    expiresAt: null,
  }
}

/** 添加成员弹窗提交前要校验的字段 */
export type MemberField = 'expiresAt'

/** 添加成员弹窗的问题：两个时间都填了时到期须晚于生效（与后端 TENANCY_VALIDATION_007 同一口径） */
export function memberFormProblems(t: Translate, form: MemberForm): FieldProblems<MemberField> {
  return {
    expiresAt: form.effectiveAt !== null && form.expiresAt !== null && form.expiresAt <= form.effectiveAt && t('tenancy.tenants.members.window_invalid'),
  }
}

/**
 * 添加成员弹窗：先选成员类型，用户按类型远程检索，换类型即清掉已选用户
 * 已有成员（TENANCY_CONFLICT_005）、类型与账号不符（TENANCY_VALIDATION_006）由后端拒绝
 * @param onError 检索用户失败时的提示
 */
export function useMemberEditor(onError: (message: string) => void) {
  const open = ref(false)
  /** 目标租户的目录键（成员按目录键挂，不是租户主键） */
  const tenantId = ref<null | string>(null)
  const form = reactive<MemberForm>(emptyMemberForm())
  const userOptions = ref<UserOption[]>([])
  const userLoading = ref(false)
  const submitting = ref(false)
  let searchSeq = 0

  /** 只认最后一次检索的结果，慢请求不盖掉新结果；当前选中的用户始终留在候选里 */
  async function searchUsers(keyword: string) {
    // 记下这次检索的序号，回来时据此判断还是不是最后一次
    const seq = ++searchSeq
    const home = tenantId.value
    userLoading.value = true
    try {
      const result = await usersApi.list({
        page: { index: 1, size: MEMBER_USER_PAGE_SIZE },
        filters: memberUserFilters(form.memberType),
        sorts: [],
        keyword: blankToNull(keyword),
      })
      // 后面又搜了新的，这份丢掉
      if (seq !== searchSeq)
        return
      // 注册地就是本租户的本来就能进，不用加成成员
      const options = result.items.filter(user => user.homeTenantId !== home).map(user => userOption(user, user.id))
      const selected = userOptions.value.find(option => option.value === form.userId)
      // 已选的用户不在这次结果里也要留着，否则框里显示不出名字
      if (selected && !options.some(option => option.value === selected.value))
        options.unshift(selected)
      userOptions.value = options
    }
    catch (e) {
      // 过期请求的失败不打扰用户
      if (seq !== searchSeq)
        return
      userOptions.value = []
      onError(describe(e))
    }
    finally {
      if (seq === searchSeq)
        userLoading.value = false
    }
  }

  /** 换成员类型：候选范围跟着换，已选的用户不再适用，清掉后按空关键字重新检索 */
  function changeMemberType(value: unknown) {
    const next = TENANT_MEMBER_TYPES.find(type => type === value)
    // 值不认识或没有变化
    if (!next || next === form.memberType)
      return
    form.memberType = next
    form.userId = null
    userOptions.value = []
    void searchUsers('')
  }

  /** 给目录键为 target 的租户加成员：缺省普通成员、加入即生效、不到期 */
  function start(target: string) {
    tenantId.value = target
    Object.assign(form, emptyMemberForm())
    userOptions.value = []
    open.value = true
    void searchUsers('')
  }

  /** 加好返回 true 并关掉弹窗；没选用户返回 false；被拒时抛出、弹窗保持打开 */
  async function submit(): Promise<boolean> {
    const target = tenantId.value
    // 没有目标租户或还没选用户
    if (!target || !form.userId)
      return false
    submitting.value = true
    try {
      await tenantMembersApi.create({
        tenantId: target,
        userId: form.userId,
        memberType: form.memberType,
        effectiveAt: toIso(form.effectiveAt),
        expiresAt: toIso(form.expiresAt),
      })
      open.value = false
      return true
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    tenantId,
    form,
    userOptions,
    userLoading,
    submitting,
    searchUsers,
    changeMemberType,
    start,
    submit,
  }
}

/**
 * 所有权候选：注册地是该租户的用户在前，生效中的普通成员在后，去掉现任所有者
 * users 已按注册地与启用状态筛过；成员已全量取回，在本地按关键字匹配
 * 运维支持与不在有效期里的成员不能接任（与后端 tenants.transfer-owner 同口径）
 */
export function ownerCandidates(users: readonly UserRow[], members: readonly TenantMember[], keyword: string, ownerId: null | string | undefined, now = Date.now()): UserOption[] {
  const term = keyword.trim().toLowerCase()
  // 已经列出的用户，现任所有者先占上，后面自然跳过
  const seen = new Set<string>(ownerId
    ? [ownerId]
    : [])
  const options: UserOption[] = []
  // 先放本租户的用户，后端已按关键字筛过
  for (const user of users) {
    if (seen.has(user.id))
      continue
    seen.add(user.id)
    options.push(userOption(user, user.id))
  }
  // 再放能接任的成员，已作为用户列出的不重复
  for (const member of members) {
    if (member.memberType !== 'Member' || !isMemberInEffect(member, now) || seen.has(member.userId))
      continue
    // 成员在本地匹配登录名与显示名
    if (term && !member.userName.toLowerCase().includes(term) && !member.displayName.toLowerCase().includes(term))
      continue
    seen.add(member.userId)
    options.push(userOption(member, member.userId))
  }
  return options
}

/** 能接任所有者的成员（成员行「设为所有者」）：生效中的普通成员、不是现任所有者 */
export function isOwnerCandidate(member: TenantMember, ownerId: null | string | undefined, now = Date.now()): boolean {
  return !!ownerId && member.memberType === 'Member' && member.userId !== ownerId && isMemberInEffect(member, now)
}

/**
 * 转移所有权弹窗（平台侧）：新所有者获得管理员角色，原所有者保留已有的角色
 * 还没有所有者（TENANCY_CONFLICT_010）、已是所有者（TENANCY_CONFLICT_011）、
 * 不合格（TENANCY_VALIDATION_005：停用、锁定、不在有效期或是运维支持）由后端拒绝
 * @param onError 检索用户失败时的提示
 */
export function useOwnerTransfer(onError: (message: string) => void) {
  const open = ref(false)
  const tenant = ref<null | TenantRow>(null)
  const userId = ref<null | string>(null)
  const options = ref<UserOption[]>([])
  const loading = ref(false)
  const submitting = ref(false)
  /** 详情抽屉已取的成员，每次检索都并进候选 */
  let roster: readonly TenantMember[] = []
  let searchSeq = 0

  /** 只认最后一次检索；当前选中的始终留在候选里。用户检索失败时成员候选照给，原因另报 */
  async function search(keyword: string) {
    const current = tenant.value
    // 弹窗还没指定租户
    if (!current)
      return
    const seq = ++searchSeq
    loading.value = true
    let users: UserRow[] = []
    try {
      users = (await usersApi.list({
        page: { index: 1, size: MEMBER_USER_PAGE_SIZE },
        filters: [
          { field: 'homeTenantId', operator: 'eq', value: current.tenantId },
          { field: 'status', operator: 'eq', value: 'Active' },
        ],
        sorts: [],
        keyword: blankToNull(keyword),
      })).items
    }
    catch (e) {
      // 过期请求的失败不打扰用户；报完继续往下，用成员凑候选
      if (seq === searchSeq)
        onError(describe(e))
    }
    finally {
      if (seq === searchSeq)
        loading.value = false
    }
    // 后面又搜了新的，这份丢掉
    if (seq !== searchSeq)
      return
    const next = ownerCandidates(users, roster, keyword, current.adminUserId)
    const selected = options.value.find(option => option.value === userId.value)
    // 已选的人不在这次结果里也要留着，否则框里显示不出名字
    if (selected && !next.some(option => option.value === selected.value))
      next.unshift(selected)
    options.value = next
  }

  /**
   * 打开弹窗；members 是详情抽屉已取的成员，读不了成员时传空、只在本租户用户里挑
   * preset 是成员行「设为所有者」预选的用户，须是能接任的成员
   */
  function start(target: TenantRow, members: readonly TenantMember[], preset: null | string = null) {
    tenant.value = target
    roster = members
    // 预选的人先进候选，框里才显示得出名字；不能接任的当作没预选
    const seeded = preset
      ? ownerCandidates([], members, '', target.adminUserId).filter(option => option.value === preset)
      : []
    userId.value = seeded.length > 0
      ? preset
      : null
    options.value = seeded
    open.value = true
    void search('')
  }

  /** 转移所有权，成功返回转移后的租户并关掉弹窗；没选人返回 null；被拒时抛出、弹窗保持打开 */
  async function submit(): Promise<null | TenantRow> {
    const current = tenant.value
    // 没有目标租户或还没选人
    if (!current || !userId.value)
      return null
    submitting.value = true
    try {
      const saved = await tenantsApi.transferOwner({ id: current.id, userId: userId.value })
      open.value = false
      return saved
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    tenant,
    userId,
    options,
    loading,
    submitting,
    search,
    start,
    submit,
  }
}
