/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

export type CronFieldKey = 'second' | 'minute' | 'hour' | 'day' | 'month' | 'week'
export type CronFieldMode = 'every' | 'interval' | 'range' | 'specific' | 'unspecified'

/** 构建器里一个字段的状态 */
export interface CronFieldState {
  mode: CronFieldMode
  start: number
  step: number
  from: number
  to: number
  values: number[]
}

/** 一个字段能取的范围；unspecified 表示能不能写问号 */
export interface CronFieldRange {
  key: CronFieldKey
  min: number
  max: number
  unspecified: boolean
}

const MONTH_NAMES = [
  'JAN',
  'FEB',
  'MAR',
  'APR',
  'MAY',
  'JUN',
  'JUL',
  'AUG',
  'SEP',
  'OCT',
  'NOV',
  'DEC',
]
const DAY_NAMES = [
  'SUN',
  'MON',
  'TUE',
  'WED',
  'THU',
  'FRI',
  'SAT',
]

/** 两头都是数字或英文缩写的区间 */
const RANGE_PATTERN = /^(\d+|[a-z]{3})-(\d+|[a-z]{3})$/i

/** 夹到范围内；输入框清空产生的 NaN 按最小值算 */
function clamp(v: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, Number.isFinite(v)
    ? v
    : min))
}

/** 表达式里能写到的最大值：星期数到 7，0 与 7 都是周日（同后端） */
function writableMax(def: CronFieldRange): number {
  return def.key === 'week'
    ? 7
    : def.max
}

/** 星期的 7 折成 0，构建器里周日只有一种写法；别的值原样 */
function foldSunday(value: number, def: CronFieldRange): number {
  return def.key === 'week' && value === 7
    ? 0
    : value
}

/** 段里的一个值转成数字：认数字，也认月份、星期的英文缩写；都不是就按最小值算 */
function toNumber(text: string, def: CronFieldRange): number {
  const parsed = Number.parseInt(text, 10)
  if (!Number.isNaN(parsed))
    return parsed
  const name = text.trim().toUpperCase()
  // 月份从 JAN = 1 起，星期从 SUN = 0 起
  const index = def.key === 'month'
    ? MONTH_NAMES.indexOf(name)
    : def.key === 'week'
      ? DAY_NAMES.indexOf(name)
      : -1
  return index < 0
    ? def.min
    : index + def.min
}

/** 拆出区间的起止，数字与名称都认（1-5、MON-FRI）；不是区间为 null，星期的 7 原样留着 */
function parseRange(text: string, def: CronFieldRange): { from: number, to: number } | null {
  const matched = RANGE_PATTERN.exec(text)
  return matched
    ? {
        from: toNumber(matched[1] ?? '', def),
        to: toNumber(matched[2] ?? '', def),
      }
    : null
}

/** 步长：没写、写错或小于 1 都按 1 */
function parseStep(text: string | undefined): number {
  return Math.max(1, Number.parseInt(text ?? '1', 10) || 1)
}

/** 把列表里的一项（值、区间、带步长的）展开成它命中的全部值 */
function expandItem(item: string, def: CronFieldRange): number[] {
  const [head = '', stepText] = item.split('/')
  const range = parseRange(head, def)
  const max = writableMax(def)
  const from = range?.from ?? (head === '*'
    ? def.min
    : toNumber(head, def))
  // 区间到它的终点；星号与只写了起点的步长到最大值；单个值只有它自己
  const to = range?.to ?? (head === '*' || stepText !== undefined
    ? max
    : from)
  const values: number[] = []
  // 写过头的终点截到最大值，不照着它空转
  for (let value = from; value <= Math.min(to, max); value += parseStep(stepText))
    values.push(foldSunday(value, def))
  return values
}

/** 一个字段的初始状态：不限，各输入框停在该字段的最小值 */
export function createCronField(min: number): CronFieldState {
  return {
    mode: 'every',
    start: min,
    step: 1,
    from: min,
    to: min,
    values: [],
  }
}

/** 字段状态 → 表达式里的那一段；「指定值」一个都没选时写成 *，等同不限 */
export function stringifyCronField(field: CronFieldState, def: CronFieldRange): string {
  switch (field.mode) {
    case 'every':
      return '*'
    case 'unspecified':
      return '?'
    case 'interval':
      return `${clamp(field.start, def.min, def.max)}/${Math.max(1, field.step)}`
    case 'range':
      return `${clamp(field.from, def.min, def.max)}-${clamp(field.to, def.min, def.max)}`
    case 'specific':
      return field.values.length
        ? [...field.values].sort((a, b) => a - b).join(',')
        : '*'
    default:
      return '*'
  }
}

/**
 * 表达式里的一段 → 字段状态
 * 构建器只有「起点/步长」「一个区间」「若干个值」三种写法，别的（列表里夹区间、带步长的区间、跨到周日的区间）展开成若干个值，含义不变
 */
export function parseCronField(raw: string, def: CronFieldRange): CronFieldState {
  const field = createCronField(def.min)
  const text = raw.trim()
  if (text === '' || text === '*')
    return field
  // 问号只有日和周能写，出现在别的字段就当作不限
  if (text === '?') {
    field.mode = def.unspecified
      ? 'unspecified'
      : 'every'
    return field
  }

  const [head = '', stepText] = text.split('/')
  const isList = text.includes(',')
  const range = parseRange(head, def)
  // 起点/步长：起点写 * 或没写就从最小值起
  if (!isList && stepText !== undefined && !range) {
    field.mode = 'interval'
    field.start = head === '*' || head === ''
      ? def.min
      : foldSunday(toNumber(head, def), def)
    field.step = parseStep(stepText)
    return field
  }
  // 整段就是一个区间；终点写成 7 的星期区间跨过了周日，区间两头放不下，走下面的展开
  if (!isList && stepText === undefined && range && range.to <= def.max) {
    field.mode = 'range'
    field.from = range.from
    field.to = range.to
    return field
  }

  // 其余逐项展开，去重、丢掉越界的值再排序
  const values = text.split(',').map(item => item.trim()).filter(Boolean).flatMap(item => expandItem(item, def))
  field.mode = 'specific'
  field.values = [
    ...new Set(values),
  ].filter(value => value >= def.min && value <= def.max).sort((a, b) => a - b)
  return field
}

/** 字段命中的值；不限为 null */
export function matchedCronValues(field: CronFieldState, def: CronFieldRange): Set<number> | null {
  switch (field.mode) {
    case 'interval': {
      const values = new Set<number>()
      // 星期的步长数到 7，落在 7 上的是周日
      for (let value = clamp(field.start, def.min, def.max); value <= writableMax(def); value += Math.max(1, field.step))
        values.add(foldSunday(value, def))
      return values
    }
    case 'range': {
      const values = new Set<number>()
      for (let value = clamp(field.from, def.min, def.max); value <= clamp(field.to, def.min, def.max); value++)
        values.add(value)
      return values
    }
    case 'specific':
      // 未选值时视为不限（与写进表达式的 * 一致），避免空集导致永不匹配的长循环
      return field.values.length
        ? new Set(field.values)
        : null
    default:
      return null
  }
}

/** 各字段命中的值；不限为 null */
export type CronMatches = Record<CronFieldKey, Set<number> | null>

/** 往后最多找多久（分钟，约 5 年，同后端）：写得出却永远到不了的日期（2 月 30 日）找到这里为止 */
const SEARCH_LIMIT_MINUTES = 366 * 24 * 60 * 5

/** 这个值命不命中；不限的字段什么值都命中 */
function hits(values: Set<number> | null, value: number): boolean {
  return values === null || values.has(value)
}

/**
 * 这一天执不执行，口径同后端调度
 * 日与周都写了限定，命中任一个就执行；只写了一个就只看它，都没写每天执行
 */
function hitsDate(matches: CronMatches, date: Date): boolean {
  if (!hits(matches.month, date.getMonth() + 1))
    return false
  const onDay = hits(matches.day, date.getDate())
  const onWeekday = hits(matches.week, date.getDay())
  // 不限的一边恒为命中，取「且」就只剩写了的那一边
  return matches.day && matches.week
    ? onDay || onWeekday
    : onDay && onWeekday
}

/**
 * 从 from 的下一秒起，接下来几次执行（本地时间）
 * 按分钟推进、命中后再扫秒，免得 6 段表达式逐秒找上几千万次
 */
export function nextCronRuns(matches: CronMatches, from: Date, count: number): Date[] {
  // 有一段什么都命中不了，就永远不会执行，不必空转
  if (Object.values(matches).some(values => values?.size === 0))
    return []
  const runs: Date[] = []
  const cursor = new Date(from)
  cursor.setSeconds(0, 0)
  for (let minute = 0; minute < SEARCH_LIMIT_MINUTES && runs.length < count; minute++) {
    if (hitsDate(matches, cursor) && hits(matches.hour, cursor.getHours()) && hits(matches.minute, cursor.getMinutes())) {
      // 起始那一分钟里，过去的秒不再算
      const firstSecond = minute === 0
        ? from.getSeconds() + 1
        : 0
      for (let second = firstSecond; second <= 59 && runs.length < count; second++) {
        if (hits(matches.second, second)) {
          const run = new Date(cursor)
          run.setSeconds(second)
          runs.push(run)
        }
      }
    }
    cursor.setMinutes(cursor.getMinutes() + 1)
  }
  return runs
}
