/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { configs as configsApi, exportCenter, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type ConfigRow = ResponseOf<'configs.list'>['items'][number]
export type ConfigDataType = ConfigRow['dataType']
export type ConfigStatus = ConfigRow['status']

export const CONFIG_DATA_TYPES: readonly ConfigDataType[] = [
  'Text',
  'Number',
  'Boolean',
  'Json',
  'Array',
]

/** 弹窗表单：新建、编辑与覆盖平台参数共用一份（键只在新建时可改） */
export interface ConfigForm {
  key: string
  name: string
  group: string
  dataType: ConfigDataType
  value: string
  defaultValue: string
  isEncrypted: boolean
  allowTenantOverride: boolean
  order: number
  description: string
  status: ConfigStatus
}

export type ConfigEditorMode = 'create' | 'edit' | 'override'

/** 提交前要校验的字段 */
export type ConfigField = 'defaultValue' | 'key' | 'name' | 'value'

/** 十进制数的写法：可带正负号、小数与指数，不收千分位、十六进制与 Infinity */
const DECIMAL_PATTERN = /^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?$/i

/** 后端按 decimal 解析，绝对值到 2 的 96 次方为止 */
const DECIMAL_LIMIT = 2 ** 96

/** 文本能不能当数字参数的值，与后端同一口径；首尾空白不计 */
export function isConfigNumber(text: string): boolean {
  const trimmed = text.trim()
  return DECIMAL_PATTERN.test(trimmed) && Math.abs(Number(trimmed)) <= DECIMAL_LIMIT
}

/** JSON 参数的问题：先看是不是合法 JSON，再看最外层是不是要的那一种 */
function jsonProblem(t: Translate, type: 'Array' | 'Json', text: string): false | string {
  let parsed: unknown
  try {
    parsed = JSON.parse(text)
  }
  catch {
    return t('settings.configs.problems.json')
  }
  if (type === 'Array')
    return !Array.isArray(parsed) && t('settings.configs.problems.json_array')
  // null 与数组的 typeof 也是 object，要另外排除
  const isObject = typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)
  return !isObject && t('settings.configs.problems.json_object')
}

/** 值或缺省值与数据类型不符时的文案，规则与后端保存时一致；空白即没有值，不校验 */
export function configValueProblem(t: Translate, type: ConfigDataType, text: string): false | string {
  if (text.trim() === '')
    return false
  switch (type) {
    case 'Number': return !isConfigNumber(text) && t('settings.configs.problems.number')
    case 'Boolean': return text !== 'true' && text !== 'false' && t('settings.configs.problems.boolean')
    case 'Json':
    case 'Array': return jsonProblem(t, type, text)
    default: return false
  }
}

/**
 * 表单的全部问题（必填、值与缺省值是否符合数据类型），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param mode 弹窗模式：键只在新建与覆盖时要填
 */
export function configProblems(t: Translate, form: ConfigForm, mode: ConfigEditorMode): FieldProblems<ConfigField> {
  return {
    name: !form.name.trim() && t('common.messages.field_required', {
      field: t('settings.configs.fields.name'),
    }),
    key: mode !== 'edit' && !form.key.trim() && t('common.messages.field_required', {
      field: t('settings.configs.fields.key'),
    }),
    value: configValueProblem(t, form.dataType, form.value),
    defaultValue: configValueProblem(t, form.dataType, form.defaultValue),
  }
}

/** 只有空白当作没填，提交 null；有内容的不去首尾空白，参数值里的空格可能有意义 */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value
}

/** 新建弹窗的初始值 */
function emptyForm(): ConfigForm {
  return {
    key: '',
    name: '',
    group: '',
    dataType: 'Text',
    value: '',
    defaultValue: '',
    isEncrypted: false,
    allowTenantOverride: true,
    order: 0,
    description: '',
    status: 'Active',
  }
}

/** 参数列表的筛选登记 */
const CONFIG_QUERY: PageQueryMapping = {
  filters: {
    group: 'eq',
    owner: 'eq',
    status: 'eq',
    isEncrypted: 'eq',
  },
  multiples: ['dataType'],
}

/**
 * SchemaPage 的资源：分页、删除、启停与导入新建
 * 读共享：列出平台参数与本侧参数；关键字匹配键与名称
 */
export function configsResource(): SchemaResource<ConfigRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await configsApi.list(toPageRequest(params, CONFIG_QUERY)),
      params,
    ),
    export: exportCenter('configs.list', CONFIG_QUERY),
    remove: async id => throwOnFailed(await configsApi.delete({
      ids: [
        String(id),
      ],
    })),
    // 更新是整体覆盖：先取当前值再只改状态；加密参数的值传空即保留原值
    updateStatus: async (id, enabled) => {
      const row = await configsApi.get({
        id: String(id),
      })
      return configsApi.update({
        id: row.id,
        name: row.name,
        group: row.group,
        dataType: row.dataType,
        value: row.isEncrypted ? null : row.value,
        defaultValue: row.defaultValue,
        isEncrypted: row.isEncrypted,
        allowTenantOverride: row.allowTenantOverride,
        order: row.order,
        description: row.description,
        status: enabled ? 'Active' : 'Disabled',
      })
    },
    // 导入：importable 字段组装的记录 → 新建请求（缺省值在此兜底）
    create: record => configsApi.create({
      key: String(record.key ?? '').trim(),
      name: String(record.name ?? '').trim(),
      group: blankToNull(String(record.group ?? '')),
      dataType: (record.dataType as ConfigDataType | undefined) ?? 'Text',
      value: blankToNull(String(record.value ?? '')),
      defaultValue: blankToNull(String(record.defaultValue ?? '')),
      isEncrypted: false,
      allowTenantOverride: true,
      order: typeof record.order === 'number'
        ? record.order
        : 0,
      description: blankToNull(String(record.description ?? '')),
    }),
  }
}

/**
 * 参数的新建、编辑与覆盖弹窗，两侧都有
 * 租户新建同键即覆盖平台参数，也可按平台参数预填覆盖；另一侧的参数只读
 * 加密参数不回显值，编辑时值留空即保留原值
 */
export function useConfigEditor(isPlatformCaller: () => boolean) {
  const open = ref(false)
  const mode = ref<ConfigEditorMode>('create')
  const editing = ref<ConfigRow | null>(null)
  const form = reactive<ConfigForm>(emptyForm())
  const submitting = ref(false)

  /** 这行参数是否属于调用方这一侧（只有本侧的能改、能删） */
  function isOwn(row: ConfigRow): boolean {
    return row.isPlatform === isPlatformCaller()
  }

  /** 租户可以覆盖允许覆盖的平台参数 */
  function canOverride(row: ConfigRow): boolean {
    return !isPlatformCaller() && row.isPlatform && row.allowTenantOverride
  }

  const isEdit = computed(() => mode.value === 'edit')

  /** 表单回到初始值，再盖上要预填的内容 */
  function reset(next: Partial<ConfigForm> = {}) {
    Object.assign(form, emptyForm(), next)
  }

  /** 打开空白的新建弹窗 */
  function startCreate() {
    mode.value = 'create'
    editing.value = null
    reset()
    open.value = true
  }

  /** 用这行参数填好表单，打开编辑弹窗 */
  function startEdit(row: ConfigRow) {
    mode.value = 'edit'
    editing.value = row
    reset({
      key: row.key,
      name: row.name,
      group: row.group ?? '',
      dataType: row.dataType,
      // 加密参数拿不到原值，留空提交即保留原值
      value: row.isEncrypted
        ? ''
        : (row.value ?? ''),
      defaultValue: row.defaultValue ?? '',
      isEncrypted: row.isEncrypted,
      allowTenantOverride: row.allowTenantOverride,
      order: row.order,
      description: row.description ?? '',
      status: row.status,
    })
    open.value = true
  }

  /** 租户覆盖平台参数：用平台参数的键、名称、分组与数据类型预填新建表单 */
  function startOverride(row: ConfigRow) {
    mode.value = 'override'
    editing.value = null
    reset({
      key: row.key,
      name: row.name,
      group: row.group ?? '',
      dataType: row.dataType,
      allowTenantOverride: false,
    })
    open.value = true
  }

  /** 保存；失败原样抛出（弹窗保持打开），由页面提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      const current = editing.value
      // 编辑改这一条；新建与覆盖都是在自己这一侧新建，键此后不能再改
      if (mode.value === 'edit' && current) {
        await configsApi.update({
          id: current.id,
          name: form.name.trim(),
          group: blankToNull(form.group),
          dataType: form.dataType,
          value: blankToNull(form.value),
          defaultValue: blankToNull(form.defaultValue),
          isEncrypted: form.isEncrypted,
          allowTenantOverride: form.allowTenantOverride,
          order: form.order,
          description: blankToNull(form.description),
          status: form.status,
        })
      }
      else {
        await configsApi.create({
          key: form.key.trim(),
          name: form.name.trim(),
          group: blankToNull(form.group),
          dataType: form.dataType,
          value: blankToNull(form.value),
          defaultValue: blankToNull(form.defaultValue),
          isEncrypted: form.isEncrypted,
          allowTenantOverride: form.allowTenantOverride,
          order: form.order,
          description: blankToNull(form.description),
        })
      }
      // 存成才关弹窗
      open.value = false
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
    isOwn,
    canOverride,
    startCreate,
    startEdit,
    startOverride,
    submit,
  }
}
