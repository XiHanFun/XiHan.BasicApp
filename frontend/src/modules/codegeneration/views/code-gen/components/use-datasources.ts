/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { codegenDatasources, toPageRequest, toSchemaPageResult } from '~/contracts'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type DatasourceRow = ResponseOf<'codegen-datasources.list'>['items'][number]
export type DatasourceDetail = ResponseOf<'codegen-datasources.get'>
export type DatabaseType = DatasourceRow['databaseType']
export type DatasourceStatus = DatasourceRow['status']

/** 数据库类型下拉（五种与显示名） */
export const DATABASE_TYPE_OPTIONS: { label: string, value: DatabaseType }[] = [
  { label: 'MySQL', value: 'MySql' },
  { label: 'SQL Server', value: 'SqlServer' },
  { label: 'PostgreSQL', value: 'PostgreSql' },
  { label: 'Oracle', value: 'Oracle' },
  { label: 'SQLite', value: 'Sqlite' },
]

/** 各数据库的缺省端口；SQLite 是文件库，不走端口 */
export const DEFAULT_DATABASE_PORTS: Record<DatabaseType, number> = {
  MySql: 3306,
  SqlServer: 1433,
  PostgreSql: 5432,
  Oracle: 1521,
  Sqlite: 0,
}

/** 数据库类型的显示名 */
export function databaseTypeLabel(type: DatabaseType): string {
  return DATABASE_TYPE_OPTIONS.find(option => option.value === type)?.label ?? type
}

/** 编辑弹窗的表单：新建与编辑共用；口令与连接串编辑时留空即不改 */
export interface DatasourceForm {
  sourceName: string
  sourceDescription: string
  databaseType: DatabaseType
  host: string
  port: number
  databaseName: string
  userName: string
  password: string
  connectionString: string
  connectionTimeout: number
  isDefault: boolean
  order: number
  status: DatasourceStatus
}

/** 新建数据源的缺省表单 */
export function emptyDatasourceForm(): DatasourceForm {
  return {
    sourceName: '',
    sourceDescription: '',
    databaseType: 'MySql',
    host: '',
    port: DEFAULT_DATABASE_PORTS.MySql,
    databaseName: '',
    userName: '',
    password: '',
    connectionString: '',
    connectionTimeout: 30,
    isDefault: false,
    order: 100,
    status: 'Active',
  }
}

/** 只有空白的交 null，其余去掉首尾空白 */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 提交前要校验的字段 */
export type DatasourceField = 'databaseName' | 'host' | 'sourceName' | 'userName'

/**
 * 表单的全部问题（提交前校验），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 */
export function datasourceProblems(t: Translate, form: DatasourceForm): FieldProblems<DatasourceField> {
  return {
    sourceName: !form.sourceName.trim() && t('codegeneration.code_gen.datasource.validate_source_name'),
    host: !form.host.trim() && t('codegeneration.code_gen.datasource.validate_host'),
    databaseName: !form.databaseName.trim() && t('codegeneration.code_gen.datasource.validate_database_name'),
    userName: !form.userName.trim() && t('codegeneration.code_gen.datasource.validate_user_name'),
  }
}

/** SchemaPage 的资源：分页与删除，关键字匹配名称、描述、主机与库名 */
export function datasourcesResource(): SchemaResource<DatasourceRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await codegenDatasources.list(toPageRequest(params, {
        multiples: ['databaseType', 'status'],
      })),
      params,
    ),
  }
}

/**
 * 数据源的新建与编辑弹窗
 * 编辑时口令留空即不改，状态变了另调启停
 * 详情不回显口令与连接串，只说有没有显式连接串
 */
export function useDatasourceEditor() {
  const open = ref(false)
  const editing = ref<DatasourceDetail | null>(null)
  const form = reactive<DatasourceForm>(emptyDatasourceForm())
  const submitting = ref(false)
  const isEdit = computed(() => editing.value !== null)

  /** 表单回到缺省值，再盖上给定的字段 */
  function reset(next: Partial<DatasourceForm> = {}) {
    Object.assign(form, emptyDatasourceForm(), next)
  }

  /** 打开新建弹窗 */
  function startCreate() {
    editing.value = null
    reset()
    open.value = true
  }

  /** 取详情填进表单，再打开编辑弹窗；口令与连接串不回显，保持为空 */
  async function startEdit(id: string) {
    const detail = await codegenDatasources.get({ id })
    editing.value = detail
    reset({
      sourceName: detail.sourceName,
      sourceDescription: detail.sourceDescription ?? '',
      databaseType: detail.databaseType,
      host: detail.host,
      port: detail.port,
      databaseName: detail.databaseName,
      userName: detail.userName,
      connectionTimeout: detail.connectionTimeout,
      isDefault: detail.isDefault,
      order: detail.order,
      status: detail.status,
    })
    open.value = true
  }

  /** 换数据库类型：端口没填或还是原类型的缺省值时换成新类型的缺省端口，手填的端口保留 */
  function changeDatabaseType(next: DatabaseType) {
    if (form.port == null || form.port === DEFAULT_DATABASE_PORTS[form.databaseType])
      form.port = DEFAULT_DATABASE_PORTS[next]
    form.databaseType = next
  }

  /** 保存成功关弹窗；失败原样抛出，由页面提示 */
  async function submit(statusRemark: string) {
    submitting.value = true
    try {
      const current = editing.value
      const common = {
        sourceName: form.sourceName.trim(),
        sourceDescription: blankToNull(form.sourceDescription),
        databaseType: form.databaseType,
        host: form.host.trim(),
        port: form.port,
        databaseName: form.databaseName.trim(),
        userName: form.userName.trim(),
        password: blankToNull(form.password),
        connectionString: blankToNull(form.connectionString),
        connectionTimeout: form.connectionTimeout,
        isDefault: form.isDefault,
        order: form.order,
      }
      if (current) {
        const updated = await codegenDatasources.update({ id: current.id, concurrencyStamp: current.concurrencyStamp, ...common })
        // 状态变了另调启停，带上刚写入的并发戳
        if (updated.status !== form.status) {
          await codegenDatasources.setStatus({
            id: current.id,
            concurrencyStamp: updated.concurrencyStamp,
            status: form.status,
            remark: statusRemark,
          })
        }
      }
      else {
        await codegenDatasources.create({ ...common, status: form.status })
      }
      open.value = false
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    editing,
    isEdit,
    form,
    changeDatabaseType,
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}
