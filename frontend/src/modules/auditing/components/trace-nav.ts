/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Router } from 'vue-router'
import type { ListFieldSchema } from '~/components'
import { XhButton } from '@xihan-ui/vue'
import { h, ref } from 'vue'

const DAY_MS = 24 * 60 * 60 * 1000
const FALLBACK_WINDOW_MS = 7 * DAY_MS

/** 链路追踪深链预设（跨标签共享，避免 query 造成重复标签页） */
export interface TracePreset {
  dimension: string
  end: number
  start: number
  value: string
}

/** 待消费的追踪预设；由日志页发起、追踪页消费（每次赋新对象以触发 watch） */
export const tracePreset = ref<TracePreset | null>(null)

/** 链路追踪页的路由（页面登记 auditing.traces） */
export const TRACE_ROUTE = '/auditing/traces'

/** 列键 → 追踪维度（与后端 TraceDimension 序列化值一致） */
const DIMENSION_BY_KEY: Record<string, string> = {
  userName: 'UserName',
  sessionId: 'SessionId',
  traceId: 'TraceId',
  clientIp: 'ClientIp',
}

/** 可发起链路追踪的行（各日志列表项的公共维度字段） */
export interface TraceNavRow {
  sessionId?: string | null
  traceId?: string | null
  userName?: string | null
}

export interface TraceFieldOptions {
  /** 额外的「列键 → 追踪维度」映射（页面特有列） */
  extraDimensions?: Record<string, string>
  /** 行时间字段名，用于把追踪时间窗口居中到该行 ±1 天（各日志都是 occurredAt） */
  timeField?: string
}

/**
 * 按维度深链到链路追踪页，值为空时不跳转并返回 false
 * 时间窗口以给定时间为中心 ±1 天，没有时间取近 7 天
 */
export function gotoTraceDimension(router: Router, dimension: string, value: string | number | null | undefined, time?: string | null): boolean {
  if (value == null || value === '')
    return false

  const at = time
    ? new Date(time).getTime()
    : Number.NaN
  const hasAt = Number.isFinite(at)
  const now = Date.now()
  const start = hasAt
    ? at - DAY_MS
    : now - FALLBACK_WINDOW_MS
  const end = hasAt
    ? at + DAY_MS
    : now

  // 经共享预设传参并跳转到无 query 的固定路径，保证链路追踪始终复用同一标签页
  tracePreset.value = {
    dimension,
    value: String(value),
    start,
    end,
  }
  void router.push(TRACE_ROUTE)
  return true
}

/**
 * 从某条日志行深链到链路追踪页（维度优先级：TraceId → 会话标识 → 用户名）
 * @returns 三个维度值都为空时返回 false
 */
export function gotoTrace(router: Router, row: TraceNavRow, time?: string | null): boolean {
  // 链路标识最准，没有再退到会话、用户名
  const value = row.traceId || row.sessionId || row.userName
  if (!value)
    return false

  const dimension = row.traceId
    ? 'TraceId'
    : row.sessionId ? 'SessionId' : 'UserName'
  return gotoTraceDimension(router, dimension, value, time)
}

/** 维度列渲染成跳转链路追踪的链接，已带 render 的列不变 */
export function decorateTraceFields(fields: ListFieldSchema[], router: Router, options: TraceFieldOptions = {}): ListFieldSchema[] {
  const timeField = options.timeField ?? 'occurredAt'
  return fields.map((field) => {
    // 页面自己登记的维度优先，没有再按列键认
    const dimension = options.extraDimensions?.[field.key] ?? DIMENSION_BY_KEY[field.key]
    // 不是维度列，或页面已经自己写了渲染
    if (!dimension || field.render)
      return field

    return {
      ...field,
      render: (row: Record<string, unknown>) =>
        traceLink(router, dimension, row[field.key], row[timeField] as string | null | undefined),
    }
  })
}

/** 渲染一个跳转链路追踪的链接单元格 */
function traceLink(router: Router, dimension: string, value: unknown, time: string | null | undefined) {
  // 没有值就没什么可查的，只显示短横
  if (value == null || value === '')
    return '-'

  return h(XhButton, {
    class: 'xh-link-button',
    variant: 'link',
    onClick: () => gotoTraceDimension(router, dimension, value as string, time),
  }, () => String(value))
}
