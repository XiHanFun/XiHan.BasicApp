/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ConditionOperator, ConditionValueKind } from './permission-condition'
import { isoToTimestamp, timestampToIso } from '~/components/common/date-picker-value'
import { ipAllowListProblem, isDecimalText, isIpAddress, jsonTextProblem, numberTextProblem } from '~/utils'

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 条件值要写成的样子：不要值、一个值、起止两端或一串值 */
export type ConditionValueShape = 'list' | 'none' | 'range' | 'scalar'

/** 时分，框架另收带秒的写法 */
const TIME_PATTERN = /^(?:[01]?\d|2[0-3]):[0-5]\d(?::[0-5]\d(?:\.\d{1,7})?)?$/

/** 时刻控件能显示的写法 */
const FIELD_TIME_PATTERN = /^(?:[01]\d|2[0-3]):[0-5]\d$/

/** 运算符要的条件值形状 */
export function conditionValueShape(operator: ConditionOperator): ConditionValueShape {
  switch (operator) {
    case 'IsNull':
    case 'IsNotNull': return 'none'
    case 'Between': return 'range'
    case 'In':
    case 'NotIn': return 'list'
    default: return 'scalar'
  }
}

/** JSON 里的一项换成文本；对象、数组与 null 不能当条件值，为 null */
function scalarText(value: unknown): null | string {
  return ['string', 'number', 'boolean'].includes(typeof value)
    ? String(value)
    : null
}

/** 读 JSON 写法的条件值；写坏了或有不能当条件值的项时为 null */
function parseJsonItems(text: string): null | string[] {
  let parsed: unknown
  try {
    parsed = JSON.parse(text)
  }
  catch {
    return null
  }
  // 对象只有区间在用，取 min 与 max 两个键
  const source = Array.isArray(parsed)
    ? parsed
    : [(parsed as { min?: unknown }).min, (parsed as { max?: unknown }).max]
  const items = source.map(scalarText)
  return items.includes(null)
    ? null
    : items as string[]
}

/** 拆开一串值：逗号、全角逗号或换行分隔，也认 JSON 数组；JSON 写坏时为 null */
export function splitConditionList(text: string): null | string[] {
  const trimmed = text.trim()
  if (trimmed.startsWith('['))
    return parseJsonItems(trimmed)
  return trimmed.split(/[,，\r\n]/).map(item => item.trim()).filter(Boolean)
}

/** 拆开区间的两端，没填的一端是空串；不是两端的写法为 null */
export function splitConditionRange(text: string): [string, string] | null {
  const trimmed = text.trim()
  const parts = /^[[{]/.test(trimmed)
    ? parseJsonItems(trimmed)
    : trimmed.split(/[,，]/).map(item => item.trim())
  return parts && parts.length <= 2
    ? [parts[0] ?? '', parts[1] ?? '']
    : null
}

/** 区间两端拼回条件值；两端都空即没填 */
export function joinConditionRange(from: string, to: string): string {
  return from || to
    ? `${from},${to}`
    : ''
}

/** 单个值能不能用这一种的控件显示：显示不了的写法（如带秒的时刻、带时区的日期时间）改用文本框，免得看着像没填 */
export function fitsConditionControl(kind: ConditionValueKind, text: string): boolean {
  if (text === '')
    return true
  switch (kind) {
    case 'TimeOfDay': return FIELD_TIME_PATTERN.test(text)
    // 换成时间戳再写回来一样，才说明控件显示的就是它
    case 'Date':
    case 'DateTime': {
      const timestamp = isoToTimestamp(text)
      return timestamp !== null && timestampToIso(timestamp, kind === 'DateTime') === text
    }
    default: return true
  }
}

/** 一个值写得对不对，与后端解析同一口径 */
function isConditionScalar(kind: ConditionValueKind, text: string): boolean {
  switch (kind) {
    // 后端按数值读，不认指数写法
    case 'Number': return isDecimalText(text) && !/e/i.test(text)
    case 'Boolean': return /^(?:true|false|0|1)$/i.test(text)
    case 'TimeOfDay': return TIME_PATTERN.test(text)
    case 'Date': return fitsConditionControl(kind, text)
    // 可以带秒、毫秒与时区，交给浏览器认
    case 'DateTime': return !Number.isNaN(Date.parse(text))
    case 'IpAddress': return isIpAddress(text)
    default: return true
  }
}

/** 单个值不对时的文案；对的为 false */
function scalarProblem(t: Translate, kind: ConditionValueKind, text: string): false | string {
  if (isConditionScalar(kind, text))
    return false
  switch (kind) {
    case 'Number': return numberTextProblem(t, text) || t('access.conditions.value_problems.format', { value: text })
    case 'IpAddress': return t('access.conditions.value_problems.ip')
    default: return t('access.conditions.value_problems.format', { value: text })
  }
}

/** 区间的问题：两端缺一、某一端写得不对或起止颠倒 */
function rangeProblem(t: Translate, kind: ConditionValueKind, text: string): false | string {
  const range = splitConditionRange(text)
  if (!range || range.includes(''))
    return t('access.conditions.value_problems.range')
  const [from, to] = range
  const problem = scalarProblem(t, kind, from) || scalarProblem(t, kind, to)
  if (problem)
    return problem
  // 时刻的起始可以晚于结束，表示跨零点
  if (kind === 'TimeOfDay')
    return false
  const reversed = kind === 'Number'
    ? Number(from) > Number(to)
    : Date.parse(from) > Date.parse(to)
  return reversed && t('access.conditions.value_problems.range_reversed')
}

/** 一串值的问题：JSON 数组写坏、一项也没有或某一项写得不对；IP 可以写网段 */
function listProblem(t: Translate, kind: ConditionValueKind, text: string): false | string {
  const items = splitConditionList(text)
  if (!items) {
    return jsonTextProblem(t, text, 'array') || t('access.conditions.value_problems.format', {
      value: text.trim(),
    })
  }
  if (items.length === 0)
    return t('access.conditions.msg_value_required')
  if (kind === 'IpAddress')
    return ipAllowListProblem(t, items) ?? false
  const wrong = items.find(item => !isConditionScalar(kind, item))
  return wrong !== undefined && scalarProblem(t, kind, wrong)
}

/**
 * 条件值写得对不对，规则与后端编译条件时一致；空白即没填，由调用方另报必填
 * @param t 翻译
 * @param kind 属性的值种类
 * @param operator 运算符
 * @param text 条件值
 */
export function conditionValueProblem(t: Translate, kind: ConditionValueKind, operator: ConditionOperator, text: string): false | string {
  if (text.trim() === '')
    return false
  switch (conditionValueShape(operator)) {
    case 'none': return false
    case 'range': return rangeProblem(t, kind, text)
    case 'list': return listProblem(t, kind, text)
    default: return scalarProblem(t, kind, text.trim())
  }
}

/** 一条条件的值种类与运算符；还没选属性时没有种类 */
export interface ConditionValueType {
  kind: ConditionValueKind | undefined
  operator: ConditionOperator
}

/**
 * 换属性或运算符之后条件值怎么留：种类变了清空，形状变了取用得上的几项，其余原样
 * @param text 现在的条件值
 * @param from 换之前
 * @param to 换之后
 */
export function carryConditionValue(text: string, from: ConditionValueType, to: ConditionValueType): string {
  // 原属性没选或没登记的，说不准填的是哪一种，留给校验去看
  if (!from.kind)
    return text
  if (from.kind !== to.kind)
    return ''
  const shape = conditionValueShape(to.operator)
  // 字符串里的逗号可能就是内容，不拆；判空用不上值，换回来还要用
  if (to.kind === 'String' || shape === 'none' || shape === conditionValueShape(from.operator))
    return text
  const items = splitConditionList(text) ?? []
  if (shape === 'range')
    return joinConditionRange(items[0] ?? '', items[1] ?? '')
  return shape === 'list'
    ? items.join(',')
    : items[0] ?? ''
}
