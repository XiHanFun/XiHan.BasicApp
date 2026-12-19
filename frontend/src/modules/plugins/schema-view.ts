/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaFieldDataType, SchemaQueryParams } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageResult } from '~/types/contracts'
import { toSchemaPageResult } from '~/contracts'

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 声明式页面一列的值种类 */
export type PluginColumnType = 'text' | 'number' | 'boolean' | 'datetime'

/** 声明式页面一个字段的输入控件 */
export type PluginFieldType = 'text' | 'textarea' | 'number' | 'switch'

export interface PluginSchemaColumn {
  key: string
  titleKey: string
  type?: PluginColumnType | null
}

export interface PluginSchemaField {
  key: string
  labelKey: string
  helpKey?: string | null
  type?: PluginFieldType | null
  required?: boolean
}

/**
 * 声明式页面的描述（插件包里的 `pages/<页>.json`，安装时后端已按同一规则核对）
 * 列表、新建、修改、删除各绑插件的一个操作；按钮的权限取操作要的权限码
 */
export interface PluginSchemaView {
  list: string
  create?: string | null
  update?: string | null
  delete?: string | null
  rowKey?: string | null
  columns: PluginSchemaColumn[]
  form?: PluginSchemaField[] | null
}

export type PluginRow = Record<string, unknown>

export type PluginFormValue = string | number | boolean | null

/** 解析页面描述；格式在安装时由后端核对过，这里不再查 */
export function parseSchemaView(json: string): PluginSchemaView {
  return JSON.parse(json) as PluginSchemaView
}

/** 行键字段，没声明就是 `id` */
export function rowKeyOf(view: PluginSchemaView): string {
  return view.rowKey || 'id'
}

/** 列的值种类换成列表页的数据类型，没声明按文本 */
export function columnDataType(type: PluginColumnType | null | undefined): SchemaFieldDataType {
  switch (type) {
    case 'number': return 'number'
    case 'boolean': return 'boolean'
    case 'datetime': return 'datetime'
    default: return 'string'
  }
}

/**
 * 列表操作一次取回全部行：关键字在各列的显示文本里找，再按页切片
 * 插件的列表操作不分页、不收筛选（方案 6.2），筛选与分页都在浏览器里做
 */
export function pageRows(rows: readonly PluginRow[], view: PluginSchemaView, params: SchemaQueryParams): PageResult<PluginRow> {
  // 不分大小写，任一列的显示文本含关键字就算命中
  const keyword = String(params.filters.keyword ?? '').trim().toLowerCase()
  const matched = keyword
    ? rows.filter(row => view.columns.some(column => String(row[column.key] ?? '').toLowerCase().includes(keyword)))
    : [...rows]
  const start = (params.page - 1) * params.pageSize
  return toSchemaPageResult({
    items: matched.slice(start, start + params.pageSize),
    total: matched.length,
    page: {},
  }, params)
}

/** 弹窗表单的初值：编辑时取行里的值，新建时按控件给空值 */
export function initialForm(fields: readonly PluginSchemaField[], row?: PluginRow): Record<string, PluginFormValue> {
  const form: Record<string, PluginFormValue> = {}
  for (const field of fields) {
    const value = row?.[field.key]
    // 行里的值与控件对不上时不硬转：数字框只收数字，开关只认 true，其余写成文本
    switch (field.type) {
      case 'number':
        form[field.key] = typeof value === 'number'
          ? value
          : null
        break
      case 'switch':
        form[field.key] = value === true
        break
      default:
        form[field.key] = typeof value === 'string'
          ? value
          : value === undefined || value === null
            ? ''
            : String(value)
    }
  }
  return form
}

/**
 * 弹窗表单在前端查出的问题：声明了必填却什么都没填的字段，开关总有值不查
 * 与原生 required 同义，只看填没填；只有空白算不算填了等内容规则归插件判定，它的失败由页面提示
 * @param t 翻译
 * @param fields 声明的字段
 * @param form 表单
 */
export function schemaFormProblems(t: Translate, fields: readonly PluginSchemaField[], form: Readonly<Record<string, PluginFormValue>>): FieldProblems<string> {
  const problems: FieldProblems<string> = {}
  for (const field of fields) {
    const value = form[field.key]
    const missing = field.required === true && field.type !== 'switch' && (value === null || value === undefined || value === '')
    problems[field.key] = missing && t('common.messages.field_required', {
      field: t(field.labelKey),
    })
  }
  return problems
}

/** 表单交给插件操作的请求：文本去掉首尾空白，选填的空文本交 null；修改时带上行键 */
export function formRequest(fields: readonly PluginSchemaField[], form: Readonly<Record<string, PluginFormValue>>, key?: { name: string, value: unknown }): Record<string, unknown> {
  const request: Record<string, unknown> = key
    ? { [key.name]: key.value }
    : {}
  for (const field of fields) {
    const value = form[field.key] ?? null
    if (typeof value === 'string' && (field.type ?? 'text') !== 'switch') {
      const text = value.trim()
      // 必填却只填了空白的交空串，由插件判定；选填的交 null
      request[field.key] = text === '' && !field.required
        ? null
        : text
    }
    else {
      request[field.key] = value
    }
  }
  return request
}
