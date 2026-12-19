/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { PermissionGrantItem, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { editions as editionsApi, exportCenter, permissions as permissionsApi, toSchemaPageResult } from '~/contracts'
import { ApiError, throwOnFailed } from '~/request'
import { randomString } from '~/utils'

export type EditionRow = ResponseOf<'editions.list'>['items'][number]
export type EditionStatus = EditionRow['status']
export type EditionDetail = ResponseOf<'editions.get'>
export type CatalogItem = ResponseOf<'permissions.list'>['items'][number]

/** 白名单穿梭框的条目：权限码即主键；白名单里有、租户侧目录里没有的码标 outside */
export interface WhitelistItem extends PermissionGrantItem {
  basicId: string
  outside: boolean
}

/** 弹窗表单：新建与编辑共用一份（编码只在新建时可填）；上限、价格与周期为空即不限 / 不标 */
export interface EditionForm {
  code: string
  name: string
  description: string
  isDefault: boolean
  /** 状态：新建时可选；编辑时原样带回（启停走行操作） */
  status: EditionStatus
  order: number
  /** 席位上限；为空不限 */
  userLimit: number | null
  /** 存储上限（MB）；为空不限 */
  storageLimitMb: number | null
  /** 价格（两位小数）；为空不标价 */
  price: number | null
  /** 计费周期（月）；为空不标周期 */
  billingPeriodMonths: number | null
  /** 免费套餐不能标价 */
  isFree: boolean
}

/** 套餐弹窗提交前要校验的字段 */
export type EditionField = 'code' | 'name' | 'price'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type EditionEditorMode = 'create' | 'edit'

const CODE_LETTERS = 'abcdefghijklmnopqrstuvwxyz'

/**
 * 套餐弹窗的问题，字段名 → 文案：名称必填、编码只在新建时填
 * 免费套餐标了大于 0 的价格即不合法（价格为 0 不算标价），与后端 TENANCY_VALIDATION_004 同一口径
 * @param t 翻译
 * @param form 表单
 * @param isEdit 是否编辑
 */
export function editionFormProblems(t: Translate, form: EditionForm, isEdit: boolean): FieldProblems<EditionField> {
  const required = (field: string) => t('common.messages.field_required', { field })
  return {
    code: !isEdit && !form.code.trim() && required(t('tenancy.editions.fields.code')),
    name: !form.name.trim() && required(t('tenancy.editions.fields.name')),
    price: form.isFree && form.price !== null && form.price > 0 && t('tenancy.editions.validation.free_priced'),
  }
}

/** 套餐的配额、价格与周期：新建与更新的请求、设为缺省时原样带回（更新是整体覆盖） */
function quotaOf(source: Pick<EditionRow, 'billingPeriodMonths' | 'isFree' | 'price' | 'storageLimitMb' | 'userLimit'>) {
  return {
    userLimit: source.userLimit ?? null,
    storageLimitMb: source.storageLimitMb ?? null,
    price: source.price ?? null,
    billingPeriodMonths: source.billingPeriodMonths ?? null,
    isFree: source.isFree,
  }
}

/** 搜索值是否等于没填 */
function isBlank(value: unknown): boolean {
  return value === undefined || value === null || (typeof value === 'string' && value.trim() === '')
}

/** 去掉首尾空白，空的当作没填，提交 null */
function blankToNull(value: string): null | string {
  const trimmed = value.trim()
  return trimmed === ''
    ? null
    : trimmed
}

/** 给用户看的失败原因：后端返回的取它的详情，其余转成文字 */
function describe(error: unknown): string {
  return error instanceof ApiError
    ? error.detail
    : String(error)
}

/** 两组权限码是否相同，不看顺序 */
function sameSet(left: readonly string[], right: readonly string[]): boolean {
  const set = new Set(right)
  return left.length === set.size && left.every(code => set.has(code))
}

/**
 * 套餐的 SchemaPage 资源：`editions.list` 一次全列，在前端按页切片
 * 不收筛选与排序（后端按排序号、编码排好），查询里出现即报错，不静默丢掉条件
 */
export function editionsResource(): SchemaResource<EditionRow> {
  return {
    page: async (params) => {
      // 收集这次查询带了哪些条件，这个操作一个都不支持
      const conditions = [
        ...Object.entries(params.filters).filter(([, value]) => !isBlank(value)).map(([field]) => field),
        ...(params.sorts ?? []).map(sort => sort.field),
        ...(params.conditionFilters ?? []).map(filter => filter.field),
      ]
      // 宁可报错，也不悄悄丢掉条件给出错误的列表
      if (conditions.length > 0)
        throw new Error(`editions.list 不接受筛选与排序：${conditions.join(', ')}`)
      // 整份取回，再切出当前页
      const { items } = await editionsApi.list({})
      const start = (params.page - 1) * params.pageSize
      return toSchemaPageResult({
        items: items.slice(start, start + params.pageSize),
        total: items.length,
        page: { index: params.page, size: params.pageSize },
      }, params)
    },
    export: exportCenter('editions.list', () => ({}), { wholeList: true }),
    // 还有租户绑定的套餐由后端逐项拒绝（TENANCY_CONFLICT_007）
    remove: async id => throwOnFailed(await editionsApi.delete({
      ids: [
        String(id),
      ],
    })),
    // 更新是整体覆盖：先取当前值再只改状态；停用缺省套餐由后端拒绝（TENANCY_CONFLICT_017）
    updateStatus: async (id, enabled) => {
      const { edition } = await editionsApi.get({
        id: String(id),
      })
      return editionsApi.update({
        id: edition.id,
        name: edition.name,
        description: edition.description ?? null,
        isDefault: edition.isDefault,
        order: edition.order,
        ...quotaOf(edition),
        status: enabled ? 'Active' : 'Disabled',
      })
    },
  }
}

/**
 * 设为缺省：更新是整体覆盖，先取当前值再只改缺省标记
 * 后端随之清掉其余套餐的缺省；停用的套餐不能设为缺省（TENANCY_CONFLICT_017）
 */
export async function setDefaultEdition(id: string): Promise<EditionRow> {
  const { edition } = await editionsApi.get({ id })
  return (await editionsApi.update({
    id: edition.id,
    name: edition.name,
    description: edition.description ?? null,
    isDefault: true,
    order: edition.order,
    ...quotaOf(edition),
    status: edition.status,
  })).edition
}

/**
 * 租户侧权限目录 + 白名单 → 穿梭框条目，按「包.资源」分段、段名取资源显示名
 * 白名单里有、目录里没有的码（权限已下线或改了作用侧）也列出并标 outside
 * 不列出来，一动穿梭框它们就被悄悄丢掉
 */
export function toWhitelistItems(catalog: readonly CatalogItem[], whitelist: readonly string[], outsideGroup: string): WhitelistItem[] {
  const items: WhitelistItem[] = catalog.map(item => ({
    basicId: item.code,
    permissionCode: item.code,
    permissionName: item.displayName,
    groupCode: `${item.package}.${item.resource}`,
    groupName: item.resourceName,
    outside: false,
  }))
  // 再补上目录里没有的码，单独归成一组
  const known = new Set(catalog.map(item => item.code))
  for (const code of whitelist) {
    if (!known.has(code)) {
      items.push({
        basicId: code,
        permissionCode: code,
        permissionName: code,
        groupCode: outsideGroup,
        groupName: outsideGroup,
        outside: true,
      })
    }
  }
  return items
}

/** 新建套餐的初始值，各项上限与价格为空即不限、不标 */
function emptyForm(): EditionForm {
  return {
    code: '',
    name: '',
    description: '',
    isDefault: false,
    status: 'Active',
    order: 0,
    userLimit: null,
    storageLimitMb: null,
    price: null,
    billingPeriodMonths: null,
    isFree: false,
  }
}

/**
 * 新建 / 编辑套餐的弹窗；编码创建后不可改
 * 新建时白名单为空（什么都不放行），页面接着打开白名单抽屉
 * 免费与价格互斥：打开免费即清空价格；提交前由页面按 editionFormProblems 再核对
 */
export function useEditionEditor() {
  const open = ref(false)
  const mode = ref<EditionEditorMode>('create')
  const editing = ref<EditionRow | null>(null)
  const form = reactive<EditionForm>(emptyForm())
  const submitting = ref(false)

  const isEdit = computed(() => mode.value === 'edit')

  /** 表单回到初始值，再盖上要预填的内容 */
  function reset(next: Partial<EditionForm> = {}) {
    Object.assign(form, emptyForm(), next)
  }

  /** 打开空白的新建弹窗 */
  function startCreate() {
    mode.value = 'create'
    editing.value = null
    reset()
    open.value = true
  }

  /** 用这个套餐填好表单，打开编辑弹窗 */
  function startEdit(row: EditionRow) {
    mode.value = 'edit'
    editing.value = row
    reset({
      code: row.code,
      name: row.name,
      description: row.description ?? '',
      isDefault: row.isDefault,
      status: row.status,
      order: row.order,
      ...quotaOf(row),
    })
    open.value = true
  }

  /** 随机编码，合后端格式：小写字母开头、只含小写字母与数字；重复由后端拒绝 */
  function generateCode() {
    form.code = `${CODE_LETTERS.charAt(Math.floor(Math.random() * CODE_LETTERS.length))}${randomString(7).toLowerCase()}`
  }

  /** 切换免费：打开即清空价格（免费套餐不能标价）；关掉不回填 */
  function setFree(value: boolean) {
    form.isFree = value
    if (value)
      form.price = null
  }

  /** 保存成功返回保存后的套餐并关掉弹窗；被拒时抛出，弹窗保持打开 */
  async function submit(): Promise<EditionRow> {
    submitting.value = true
    try {
      const current = editing.value
      const saved = mode.value === 'edit' && current
        ? await editionsApi.update({
            id: current.id,
            name: form.name.trim(),
            description: blankToNull(form.description),
            isDefault: form.isDefault,
            order: form.order,
            ...quotaOf(form),
            status: form.status,
          })
        : await editionsApi.create({
            code: form.code.trim(),
            name: form.name.trim(),
            description: blankToNull(form.description),
            isDefault: form.isDefault,
            order: form.order,
            ...quotaOf(form),
            status: form.status,
            // 白名单先留空，建好后在抽屉里勾选
            permissions: [],
          })
      // 存成才关弹窗
      open.value = false
      return saved.edition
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
    submitting,
    startCreate,
    startEdit,
    generateCode,
    setFree,
    submit,
  }
}

/**
 * 白名单抽屉：本地勾选、整体替换保存，租户侧目录一次取全后缓存
 * 后端只接受租户能生效的权限，并立即作用到绑定该套餐的租户
 * 加载失败时只读：拿不到现有白名单就算不出该存什么
 */
export function useEditionPermissions() {
  const open = ref(false)
  const edition = ref<EditionRow | null>(null)
  const catalog = ref<CatalogItem[]>([])
  /** 已保存的白名单 */
  const whitelist = ref<string[]>([])
  /** 本地勾选（穿梭框右栏） */
  const checked = ref<string[]>([])
  const loading = ref(false)
  const loadError = ref<null | string>(null)
  const saving = ref(false)
  const saveError = ref<null | string>(null)

  /** 勾选与已保存的白名单不同，有东西可存 */
  const dirty = computed(() => !sameSet(checked.value, whitelist.value))

  /** 取租户侧权限目录，取到过就不再取 */
  async function loadCatalog() {
    if (catalog.value.length === 0)
      catalog.value = (await permissionsApi.list({ side: 'tenant' })).items
  }

  /** 打开白名单抽屉，取这个套餐当前的白名单 */
  async function start(row: EditionRow) {
    // 先清掉上一个套餐的内容再开抽屉，加载期间不显示旧勾选
    edition.value = row
    whitelist.value = []
    checked.value = []
    loadError.value = null
    saveError.value = null
    open.value = true
    loading.value = true
    try {
      const [, detail] = await Promise.all([
        loadCatalog(),
        editionsApi.get({ id: row.id }),
      ])
      edition.value = detail.edition
      whitelist.value = [...detail.permissions]
      checked.value = [...detail.permissions]
    }
    catch (error) {
      // 留下原因，抽屉转为只读，保存也会被挡住
      loadError.value = describe(error)
    }
    finally {
      loading.value = false
    }
  }

  /** 穿梭框勾选变化，只改本地，按保存才提交 */
  function setChecked(next: ReadonlyArray<number | string>) {
    checked.value = next.map(String)
  }

  /** 用当前勾选整体替换白名单；存成返回 true，没存成返回 false，原因在 saveError */
  async function save(): Promise<boolean> {
    const current = edition.value
    // 没取到现有白名单就不能存，否则会把原来的冲掉
    if (!current || loadError.value)
      return false
    saving.value = true
    saveError.value = null
    try {
      const detail = await editionsApi.setPermissions({
        id: current.id,
        permissions: [...checked.value].sort(),
      })
      // 以后端存下的为准，本地勾选与之对齐
      edition.value = detail.edition
      whitelist.value = [...detail.permissions]
      checked.value = [...detail.permissions]
      return true
    }
    catch (error) {
      saveError.value = describe(error)
      return false
    }
    finally {
      saving.value = false
    }
  }

  return {
    open,
    edition,
    catalog,
    whitelist,
    checked,
    dirty,
    loading,
    loadError,
    saving,
    saveError,
    start,
    setChecked,
    save,
  }
}
