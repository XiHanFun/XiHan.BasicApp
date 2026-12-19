/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 审批效率统计：范围换算、用时文案与流程选项（纯函数）
 */
import type { Translate } from '../approvals/approval-labels'
import type { RequestOf, ResponseOf } from '~/contracts'

export type WorkflowStatistics = ResponseOf<'workflow-instances.statistics'>
export type NodeStatistics = WorkflowStatistics['nodes'][number]
export type ApproverStatistics = WorkflowStatistics['approvers'][number]

/** 范围选择器的值：两端都是当天零点的时间戳（毫秒） */
export type DayRange = [number, number]

/** 缺省看近 30 天（含今天） */
const DEFAULT_DAYS = 30

/** 那一刻所在日子的零点，按浏览器的时区算 */
function startOfDay(time: number): number {
  const day = new Date(time)
  day.setHours(0, 0, 0, 0)
  return day.getTime()
}

/** 往后推几天，负数往前；按日历推，遇到夏令时切换也还是同一钟点 */
function addDays(time: number, days: number): number {
  const day = new Date(time)
  day.setDate(day.getDate() + days)
  return day.getTime()
}

/**
 * 缺省范围：近 30 天，到今天为止
 * @param now 现在（时间戳）
 */
export function defaultRange(now: number): DayRange {
  const today = startOfDay(now)
  return [
    addDays(today, 1 - DEFAULT_DAYS),
    today,
  ]
}

/**
 * 统计请求：起取起始日的零点，止取结束日次日的零点（后端的止不含），流程空着看全部
 * @param range 选中的日子
 * @param definitionName 流程编码
 */
export function toStatisticsRequest(range: DayRange, definitionName: string | null): RequestOf<'workflow-instances.statistics'> {
  return {
    from: new Date(startOfDay(range[0])).toISOString(),
    to: new Date(addDays(startOfDay(range[1]), 1)).toISOString(),
    definitionName: definitionName || null,
  }
}

/**
 * 用时（秒）的文案：一分钟内按秒，一小时内按分，一天内按时分，再长按天时；没有可算的为「-」
 * @param t 文案函数
 * @param seconds 秒
 */
export function formatDuration(t: Translate, seconds: number | null | undefined): string {
  if (seconds == null)
    return '-'
  if (seconds < 60) {
    return t('workflow.statistics.duration_seconds', {
      s: Math.max(0, Math.round(seconds)),
    })
  }
  const minutes = Math.floor(seconds / 60)
  if (minutes < 60)
    return t('workflow.statistics.duration_minutes', { m: minutes })
  const hours = Math.floor(minutes / 60)
  if (hours < 24)
    return t('workflow.statistics.duration_hours', { h: hours, m: minutes % 60 })
  return t('workflow.statistics.duration_days', {
    d: Math.floor(hours / 24),
    h: hours % 24,
  })
}

/** 流程筛选的选项 */
export interface DefinitionOption {
  label: string
  value: string
}

/**
 * 流程筛选的选项：按编码去重，有显示名的带上显示名，按标签排
 * @param t 文案函数
 * @param definitions 定义（编码与显示名）
 */
export function definitionOptions(t: Translate, definitions: readonly { name: string, displayName?: string | null }[]): DefinitionOption[] {
  const labels = new Map<string, string>()
  for (const definition of definitions) {
    // 同一编码会出现多次（多个版本、统计里攒来的只有编码）：带显示名的盖掉先前的，只有编码的不盖
    if (!labels.has(definition.name) || definition.displayName) {
      labels.set(definition.name, definition.displayName
        ? t('workflow.statistics.definition_label', { name: definition.displayName, code: definition.name })
        : definition.name)
    }
  }
  return [...labels].map(([value, label]) => ({ label, value })).sort((a, b) => a.label.localeCompare(b.label))
}
