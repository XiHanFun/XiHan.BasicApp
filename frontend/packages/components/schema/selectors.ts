/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ListFieldSchema, PageSchema, SchemaColumn } from './types'
import type { QueryFilter } from '~/types/contracts'
import { QueryOperator } from '~/types/contracts'
import { renderFieldCell } from './renderer'

/** 展开列与勾选列的宽度。取皮肤给单元格的下限 3rem，声明值与渲染值一致，吸附偏移才累加得准 */
export const PREFIX_COL_W = 48

/** 序号列的宽度：树表的序号格里还有缩进与展开钮 */
export function indexColWidth(tree: boolean): number {
  return tree ? 90 : 60
}

/** 字段是否对当前用户可见，can 取 usePermission().hasPermission */
function isFieldPermitted(field: { permission?: string }, can: (code: string) => boolean): boolean {
  return !field.permission || can(field.permission)
}

/**
 * 按 order 升序稳定排序
 */
function byOrder<T extends { order?: number }>(list: T[]): T[] {
  return [...list].sort((a, b) => (a.order ?? 0) - (b.order ?? 0))
}

/**
 * 派生：常用搜索字段（searchable=true 且有权限）
 */
export function toSearchFields<TRow extends object>(
  schema: PageSchema<TRow>,
  can: (code: string) => boolean,
): ListFieldSchema<TRow>[] {
  return byOrder(schema.fields.filter(f => f.searchable && isFieldPermitted(f, can)))
}

/**
 * 派生：高级搜索字段（advancedSearch=true 且有权限）
 */
export function toAdvancedFields<TRow extends object>(
  schema: PageSchema<TRow>,
  can: (code: string) => boolean,
): ListFieldSchema<TRow>[] {
  return byOrder(schema.fields.filter(f => f.advancedSearch && isFieldPermitted(f, can)))
}

/**
 * 派生：导出字段（exportable=true 且有权限）
 */
export function toExportFields<TRow extends object>(
  schema: PageSchema<TRow>,
  can: (code: string) => boolean,
): ListFieldSchema<TRow>[] {
  return byOrder(schema.fields.filter(f => f.exportable && isFieldPermitted(f, can)))
}

/**
 * 派生：导入字段（显式的 importFields，缺省为 importable=true 的字段；都要有权限）—— 导入模板列与解析校验的事实源
 */
export function toImportFields<TRow extends object>(
  schema: PageSchema<TRow>,
  can: (code: string) => boolean,
): ListFieldSchema<TRow>[] {
  const source = schema.importFields ?? schema.fields.filter(f => f.importable)
  return byOrder(source.filter(f => isFieldPermitted(f, can)))
}

/**
 * 区间与多选字段的值 → 后端通用过滤 conditions.filters
 * 区间为 Between（ISO 串，date 粒度末值补到当天 23:59:59.999 以含整日），多选为 In
 * 其余字段由各页 buildXxxQuery 映射为 DTO 顶层字段
 */
export function queryFiltersFromSchema<TRow extends object>(
  fields: ReadonlyArray<ListFieldSchema<TRow>>,
  values: Record<string, unknown>,
): QueryFilter[] {
  const result: QueryFilter[] = []
  for (const field of fields) {
    const value = values[field.key]
    if (field.searchRange) {
      // 区间两端都填了才下发
      if (Array.isArray(value) && value.length === 2 && value[0] != null && value[1] != null) {
        const startIso = new Date(value[0] as number).toISOString()
        const endRaw = value[1] as number
        // 只到日的末值补到当天末刻，带时刻的原样用
        const endTs = field.dataType === 'date'
          ? endOfDayTimestamp(endRaw)
          : endRaw
        result.push({
          field: field.key,
          operator: QueryOperator.Between,
          values: [
            startIso,
            new Date(endTs).toISOString(),
          ],
        })
      }
    }
    else if (field.searchMultiple) {
      // 多选至少选了一个才下发
      if (Array.isArray(value) && value.length > 0) {
        result.push({ field: field.key, operator: QueryOperator.In, values: value as Array<string | number> })
      }
    }
  }
  return result
}

/** 当天的最后一毫秒 */
function endOfDayTimestamp(timestamp: number): number {
  const date = new Date(timestamp)
  date.setHours(23, 59, 59, 999)
  return date.getTime()
}

/**
 * 派生表格列（visible 为 true 且有权限）
 * options 叠加列设置的可见列、顺序、固定方向与列宽（px），没给的项沿用 schema
 */
export function toColumns<TRow extends object>(
  schema: PageSchema<TRow>,
  can: (code: string) => boolean,
  options?: {
    visibleKeys?: string[]
    columnOrder?: string[]
    fixedMap?: Record<string, 'left' | 'right' | undefined>
    widthMap?: Record<string, number | undefined>
  },
): SchemaColumn<TRow>[] {
  let fields = schema.fields.filter(f => f.visible !== false && isFieldPermitted(f, can))

  if (options?.visibleKeys) {
    const allow = new Set(options.visibleKeys)
    fields = fields.filter(f => allow.has(f.key))
  }

  fields = byOrder(fields)

  if (options?.columnOrder) {
    /** 列在自定义顺序里的位置；没排过的放到最后 */
    const indexOf = (key: string) => {
      const i = options.columnOrder!.indexOf(key)
      return i === -1
        ? Number.MAX_SAFE_INTEGER
        : i
    }
    fields = [...fields].sort((a, b) => indexOf(a.key) - indexOf(b.key))
  }

  // 按需写入可选属性，规避 exactOptionalPropertyTypes 下显式 undefined 报错
  return fields.map<SchemaColumn<TRow>>((field) => {
    const column: SchemaColumn<TRow> = {
      key: field.key,
      title: field.title,
      render: (row: TRow) => renderFieldCell(field, row),
      // 拖拽调宽的下限；字段声明了更大的 minWidth 就以它为准
      minWidth: field.minWidth ?? 80,
    }
    // 截断：内置渲染出的是纯文本或标签，一律开；写了 render 的列内容形态不定，须自己声明
    if (field.ellipsis ?? !field.render) {
      column.ellipsis = true
    }
    // 树形列：承载展开箭头（仅当 schema.tree 启用、页面 schema 标记 treeColumn）
    if (field.treeColumn) {
      column.tree = true
    }
    // 列宽：列设置覆盖优先，否则用字段默认 width
    const overriddenWidth = options?.widthMap?.[field.key]
    if (overriddenWidth !== undefined) {
      column.width = overriddenWidth
    }
    else if (field.width !== undefined) {
      column.width = field.width
    }
    // 固定方向：列设置覆盖优先（含「取消固定」），否则用字段默认
    const overriddenFixed = options?.fixedMap && field.key in options.fixedMap
      ? options.fixedMap[field.key]
      : field.fixed
    if (overriddenFixed !== undefined) {
      column.fixed = overriddenFixed
      // 吸附列须有确定宽度，否则左右偏移算不出来、吸附会错位
      if (column.width === undefined) {
        column.width = field.minWidth ?? 120
      }
    }
    if (field.sortable) {
      column.sortable = true
    }
    if (field.inTotals) {
      column.inTotals = true
    }
    return column
  })
}
