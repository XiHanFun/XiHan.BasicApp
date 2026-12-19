/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { storageConfigs as storageConfigsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

export type StorageConfigRow = ResponseOf<'storage-configs.list'>['items'][number]
export type StorageType = StorageConfigRow['type']
export type StorageConfigStatus = StorageConfigRow['status']

type Translate = (key: string, values?: Record<string, unknown>) => string

export const STORAGE_TYPES: readonly StorageType[] = ['Local', 'S3', 'Oss', 'Cos', 'MinIO']
export const STORAGE_CONFIG_STATUSES: readonly StorageConfigStatus[] = ['Active', 'Disabled']

/** 列表的后端筛选：关键字匹配编码、名称、桶与备注；类型、状态多选（合成 in），是否缺省按 true / false 精确匹配 */
export const STORAGE_CONFIG_QUERY: PageQueryMapping = {
  multiples: ['type', 'status'],
  filters: { isDefault: 'eq' },
}

/** 桶名规则（与后端一致）：3 到 63 个小写字母、数字或连字符，首尾是字母或数字；本地存储是根目录下的子目录名 */
export const BUCKET_PATTERN = /^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$/

/** 远程（S3 兼容）存储要服务地址与访问密钥；本地存储只用桶 */
export function isRemote(type: StorageType): boolean {
  return type !== 'Local'
}

/** 编辑弹窗的表单 */
export interface StorageConfigForm {
  id: null | string
  code: string
  name: string
  type: StorageType
  bucket: string
  endpoint: string
  region: string
  accessKeyId: string
  /** 新的访问密钥；编辑时留空即保留原值 */
  secretAccessKey: string
  /** 条件写入（S3 兼容存储）：服务不认 If-None-Match 时关掉，上传改为直接写入 */
  conditionalWrites: boolean
  isDefault: boolean
  status: StorageConfigStatus
  order: null | number
  remark: string
}

/** 新建时的表单：本地存储、条件写入打开、启用 */
export function emptyStorageConfigForm(): StorageConfigForm {
  return {
    id: null,
    code: '',
    name: '',
    type: 'Local',
    bucket: '',
    endpoint: '',
    region: '',
    accessKeyId: '',
    secretAccessKey: '',
    conditionalWrites: true,
    isDefault: false,
    status: 'Active',
    order: 100,
    remark: '',
  }
}

/** 已保存的配置回填表单（访问密钥不回显） */
export function toStorageConfigForm(row: StorageConfigRow): StorageConfigForm {
  return {
    id: row.id,
    code: row.code,
    name: row.name,
    type: row.type,
    bucket: row.bucket,
    endpoint: row.endpoint ?? '',
    region: row.region ?? '',
    accessKeyId: row.accessKeyId ?? '',
    secretAccessKey: '',
    conditionalWrites: row.conditionalWrites,
    isDefault: row.isDefault,
    status: row.status,
    order: row.order,
    remark: row.remark ?? '',
  }
}

/** 提交前要校验的字段 */
export type StorageConfigField = 'accessKeyId' | 'bucket' | 'code' | 'endpoint' | 'name' | 'secretAccessKey'

/**
 * 表单的全部问题（提交前校验，含桶名与地址规则），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param hasSecret 编辑的配置是否已存了访问密钥（已存的留空即保留）
 */
export function storageConfigProblems(t: Translate, form: StorageConfigForm, hasSecret: boolean): FieldProblems<StorageConfigField> {
  const code = form.code.trim()
  const remote = isRemote(form.type)
  return {
    code: !form.id && (!code || /\s/.test(code)) && t('files.storage_configs.problems.code'),
    name: !form.name.trim() && t('files.storage_configs.problems.name'),
    bucket: !BUCKET_PATTERN.test(form.bucket.trim()) && t('files.storage_configs.problems.bucket'),
    endpoint: remote && !isHttpUrl(form.endpoint.trim()) && t('files.storage_configs.problems.endpoint'),
    accessKeyId: remote && !form.accessKeyId.trim() && t('files.storage_configs.problems.access_key_id'),
    secretAccessKey: remote && !form.secretAccessKey.trim() && !(form.id && hasSecret) && t('files.storage_configs.problems.secret'),
  }
}

/** 是不是 http 或 https 地址；解析不了的也算不是 */
function isHttpUrl(value: string): boolean {
  try {
    const url = new URL(value)
    return url.protocol === 'http:' || url.protocol === 'https:'
  }
  catch {
    return false
  }
}

/** 去掉首尾空白，空的写成 null */
function blankToNull(value: string): null | string {
  return value.trim() || null
}

/** 远程设置：本地存储一律不带（后端也会清掉），条件写入恒为开 */
function remoteSettings(form: StorageConfigForm) {
  const remote = isRemote(form.type)
  return {
    endpoint: remote
      ? blankToNull(form.endpoint)
      : null,
    region: remote
      ? blankToNull(form.region)
      : null,
    accessKeyId: remote
      ? blankToNull(form.accessKeyId)
      : null,
    secretAccessKey: remote
      ? blankToNull(form.secretAccessKey)
      : null,
    conditionalWrites: remote ? form.conditionalWrites : true,
  }
}

/** 表单 → 新建请求 */
export function toCreateBody(form: StorageConfigForm): RequestOf<'storage-configs.create'> {
  return {
    code: form.code.trim(),
    name: form.name.trim(),
    type: form.type,
    bucket: form.bucket.trim(),
    ...remoteSettings(form),
    // 停用的配置不能设为缺省
    isDefault: form.status === 'Active' && form.isDefault,
    status: form.status,
    order: form.order ?? 0,
    remark: blankToNull(form.remark),
  }
}

/** 编辑：编码不改；访问密钥留空即保留原值 */
export function toUpdateBody(form: StorageConfigForm & { id: string }): RequestOf<'storage-configs.update'> {
  return {
    id: form.id,
    name: form.name.trim(),
    type: form.type,
    bucket: form.bucket.trim(),
    ...remoteSettings(form),
    order: form.order ?? 0,
    remark: blankToNull(form.remark),
  }
}

/**
 * SchemaPage 的资源：分页（缺省配置在前）、删除、启停
 * 删除逐项拒绝的原因（缺省配置、还有副本）拼成一条报错
 */
export function storageConfigResource(): SchemaResource<StorageConfigRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await storageConfigsApi.list(toPageRequest(params, STORAGE_CONFIG_QUERY)), params),
    remove: async (id) => {
      throwOnFailed(await storageConfigsApi.delete({
        ids: [
          String(id),
        ],
      }))
    },
    updateStatus: async (id, enabled) => storageConfigsApi.setStatus({
      id: String(id),
      status: enabled ? 'Active' : 'Disabled',
    }),
  }
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对

/** 存储类型的文案 */
export function storageTypeLabel(t: Translate, type: StorageType): string {
  switch (type) {
    case 'S3': return t('files.storage_configs.types.s3')
    case 'Oss': return t('files.storage_configs.types.oss')
    case 'Cos': return t('files.storage_configs.types.cos')
    case 'MinIO': return t('files.storage_configs.types.minio')
    default: return t('files.storage_configs.types.local')
  }
}

/** 启停状态的文案 */
export function storageConfigStatusLabel(t: Translate, status: StorageConfigStatus): string {
  return status === 'Disabled'
    ? t('files.storage_configs.statuses.disabled')
    : t('files.storage_configs.statuses.active')
}
