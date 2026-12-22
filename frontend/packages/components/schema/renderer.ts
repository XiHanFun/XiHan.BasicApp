/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { VNodeChild } from 'vue'
import type { ListFieldSchema } from './types'
import { XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { h, isVNode } from 'vue'
import { i18n } from '~/locales'
import { formatDate, getOptionLabel } from '~/utils'
import SchemaFileRefCell from './SchemaFileRefCell.vue'

/** 安全读取行字段值（兼容具名 DTO 接口，无索引签名） */
function readField(row: object, key: string): unknown {
  return (row as Record<string, unknown>)[key]
}

/** options 转可变数组（getOptionLabel 形参要求可变） */
function toMutableOptions(
  options: ReadonlyArray<{ label: string, value: string | number }>,
): Array<{ label: string, value: string | number }> {
  return options as Array<{ label: string, value: string | number }>
}

/** 行值 → 选项值：布尔筛选项是后端认的 'true' / 'false'，行里是布尔，严格比较对不上 */
function toOptionValue(raw: unknown): string | number {
  return typeof raw === 'boolean'
    ? String(raw)
    : raw as string | number
}

/** 布尔值显示成是 / 否 */
export function yesNoText(value: boolean): string {
  return value
    ? i18n.global.t('common.statuses.yes')
    : i18n.global.t('common.statuses.no')
}

/**
 * 字段脱敏：内置常用 formatter，供字段权限脱敏使用
 * S2 可由后端 FLS 规则下发，覆盖此处默认
 */
const maskers: Record<string, (value: string) => string> = {
  maskPhone: value => (value.length >= 11
    ? `${value.slice(0, 3)}****${value.slice(-4)}`
    : value),
  /** 邮箱脱敏：只留首字母与 @ 之后的部分 */
  maskEmail: (value) => {
    const at = value.indexOf('@')
    // 没有 @，或 @ 前只有一位，没有可遮的
    if (at <= 1) {
      return value
    }
    return `${value[0]}***${value.slice(at)}`
  },
  maskIdCard: value => (value.length >= 15
    ? `${value.slice(0, 3)}************${value.slice(-4)}`
    : value),
}

/**
 * 解析格式化文本值（不含富渲染，供导出/详情复用）
 */
export function formatFieldText<TRow extends object>(
  field: ListFieldSchema<TRow>,
  row: TRow,
): string {
  const raw = readField(row, field.key)

  // 声明了脱敏方式的先脱敏，不再按类型格式化
  const masker = field.formatter ? maskers[field.formatter] : undefined
  if (masker && raw != null) {
    return masker(String(raw))
  }

  if (raw == null || raw === '') {
    return '-'
  }

  switch (field.dataType) {
    case 'date':
      return formatDate(String(raw), 'YYYY-MM-DD')
    case 'datetime':
      return formatDate(String(raw))
    case 'boolean':
      return yesNoText(Boolean(raw))
    case 'enum':
    case 'tag':
      return field.options
        ? getOptionLabel(toMutableOptions(field.options), toOptionValue(raw))
        : String(raw)
    case 'percent':
      return `${raw}%`
    case 'money':
      return `¥ ${Number(raw).toLocaleString()}`
    default:
      return String(raw)
  }
}

/** 取出单元格里的文字：标签、多段内容逐层往下找，段与段之间空一格 */
function nodeText(node: unknown): string {
  if (typeof node === 'string' || typeof node === 'number') {
    return String(node)
  }
  if (Array.isArray(node)) {
    return node.map(nodeText).filter(text => text !== '').join(' ')
  }
  if (!isVNode(node)) {
    return ''
  }
  const children = node.children
  // 子内容写成插槽的（如标签组件），取缺省插槽画出来的内容
  if (children && typeof children === 'object' && !Array.isArray(children)) {
    return typeof children.default === 'function'
      ? nodeText(children.default())
      : ''
  }
  return nodeText(children)
}

/**
 * 解析与单元格一致的文字（供悬停速览）
 * 列写了 render 就取它画出来的文字；画的是图标、开关这类没有文字的，按类型格式化
 */
export function formatCellText<TRow extends object>(
  field: ListFieldSchema<TRow>,
  row: TRow,
): string {
  return (field.render && nodeText(field.render(row))) || formatFieldText(field, row)
}

/** 渲染表格单元格：field.render 优先，其次按 dataType 内置渲染 */
export function renderFieldCell<TRow extends object>(
  field: ListFieldSchema<TRow>,
  row: TRow,
): VNodeChild {
  if (field.render) {
    return field.render(row)
  }

  const raw = readField(row, field.key)

  // 标签型：按 options 映射名称，出中性标签；要按状态着色的列写 render + renderTag
  if ((field.dataType === 'tag' || field.dataType === 'enum') && field.options) {
    if (raw == null) {
      return '-'
    }
    const label = getOptionLabel(toMutableOptions(field.options), toOptionValue(raw))
    return h(XhTagRoot, { variant: 'subtle', tone: 'neutral' }, () => h(XhTagLabel, () => label))
  }

  // 文件引用（文件主键或直链）：图片出缩略图，文件出打开入口
  if (field.dataType === 'image' || field.dataType === 'file') {
    if (raw == null || raw === '') {
      return '-'
    }
    return h(SchemaFileRefCell, {
      value: String(raw),
      kind: field.dataType,
    })
  }

  if (field.dataType === 'boolean') {
    if (raw == null) {
      return '-'
    }
    // 是 / 否是状态，不是身份
    return h(XhTagRoot, {
      variant: 'subtle',
      tone: raw ? 'success' : 'neutral',
    }, () => h(XhTagLabel, () => yesNoText(Boolean(raw))))
  }

  return formatFieldText(field, row)
}
