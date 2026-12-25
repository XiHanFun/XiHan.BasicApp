/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ExportValueType } from '~/types'
import dayjs from 'dayjs'
import timezone from 'dayjs/plugin/timezone'
import utc from 'dayjs/plugin/utc'
import { ref } from 'vue'

dayjs.extend(utc)
dayjs.extend(timezone)

/** 只有日历日（`YYYY-MM-DD`）：没有时刻也没有时区，显示时不换算 */
const CALENDAR_DATE = /^\d{4}-\d{2}-\d{2}$/

/** 是否是运行时认得的 IANA 时区名 */
export function isTimeZone(zone: string): boolean {
  if (!zone)
    return false
  try {
    // eslint-disable-next-line no-new
    new Intl.DateTimeFormat('en-US', { timeZone: zone })
    return true
  }
  catch {
    return false
  }
}

/** 浏览器所在的时区（IANA 名） */
export function browserTimeZone(): string {
  return new Intl.DateTimeFormat().resolvedOptions().timeZone
}

/**
 * 显示时间用的时区（IANA 名）
 *
 * 由偏好设置的应用时区写入（stores 的 appTimezone），写入之前是浏览器的时区
 * formatDate 在渲染时读它，模板随时区切换重新渲染
 */
const displayTimeZone = ref(browserTimeZone())

/** 显示时区的当前值；按时区算「今天」的请求（统计、看板）与显示用同一个时区 */
export function getDisplayTimeZone(): string {
  return displayTimeZone.value
}

/** 换显示时区；空串表示跟随浏览器，认不出的时区名抛出 RangeError */
export function setDisplayTimeZone(zone: string): void {
  if (zone === '') {
    displayTimeZone.value = browserTimeZone()
    return
  }
  if (!isTimeZone(zone))
    throw new RangeError(`Unknown time zone: ${zone}`)
  displayTimeZone.value = zone
}

/** 某个时区在某一时刻相对 UTC 的分钟数（东八区为 480，夏令时按那一刻算） */
export function utcOffsetMinutes(zone: string, at: Date = new Date()): number {
  return dayjs(at).tz(zone).utcOffset()
}

/**
 * 按 timeZone 格式化时间，与浏览器时区无关
 * 时刻串换到 timeZone 再格式化；只有日历日的串原样格式化（换算会把零点挪到前一天）
 * 只有 null / undefined / 空串判空，0 是 Unix 纪元照常格式化；NaN 与解析不出的串出占位符
 */
export function formatDateTime(
  value: string | Date | number | null | undefined,
  timeZone: string,
  format = 'YYYY-MM-DD HH:mm:ss',
): string {
  if (value === null || value === undefined || value === '')
    return '-'
  if (typeof value === 'string' && CALENDAR_DATE.test(value))
    return dayjs(value).format(format)
  const parsed = dayjs(value)
  if (!parsed.isValid())
    return '-'
  return parsed.tz(timeZone).format(format)
}

/** 按显示时区（偏好设置的应用时区）格式化时间，见 formatDateTime */
export function formatDate(
  date: string | Date | number | null | undefined,
  format = 'YYYY-MM-DD HH:mm:ss',
): string {
  return formatDateTime(date, displayTimeZone.value, format)
}

/** 字段类型在导出中心的取值形状：日期与日期时间交给后端按导出时区写，写法与 formatDate 一致，其余照原值 */
export function exportValueType(dataType: string): ExportValueType {
  switch (dataType) {
    case 'date':
      return 'Date'
    case 'datetime':
      return 'DateTime'
    default:
      return 'Text'
  }
}

/**
 * 字节数格式化成带单位的大小
 * 非有限数与负数返回 '-'，同 formatDate / getOptionLabel 的占位符
 * 单位下标两侧都夹住：0~1 字节的小数得 -1、≥1PB 得 5，越界会输出 'undefined'
 */
export function formatFileSize(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes < 0)
    return '-'
  if (bytes === 0)
    return '0 B'
  const k = 1024
  const sizes = ['B', 'KB', 'MB', 'GB', 'TB']
  const i = Math.min(Math.max(Math.floor(Math.log(bytes) / Math.log(k)), 0), sizes.length - 1)
  return `${Number.parseFloat((bytes / k ** i).toFixed(2))} ${sizes[i]}`
}

/**
 * 防抖函数
 */
export function debounce<T extends (...args: never[]) => unknown>(fn: T, delay = 300): T {
  let timer: ReturnType<typeof setTimeout> | null = null
  return ((...args: Parameters<T>) => {
    // 每次调用都重新计时，停下来够 delay 才执行一次
    if (timer)
      clearTimeout(timer)
    // 传参形式 setTimeout(fn, delay, ...args) 命中 DOM 重载、返回 number，与 timer 的 Timeout 类型不符
    // eslint-disable-next-line e18e/prefer-timer-args
    timer = setTimeout(() => fn(...args), delay)
  }) as T
}

/**
 * 节流函数
 */
export function throttle<T extends (...args: never[]) => unknown>(fn: T, delay = 300): T {
  let lastTime = 0
  return ((...args: Parameters<T>) => {
    const now = Date.now()
    // 距上次执行不够 delay 的调用直接丢掉，不补最后一次
    if (now - lastTime >= delay) {
      lastTime = now
      return fn(...args)
    }
  }) as T
}

/**
 * 深拷贝
 */
export function deepClone<T>(obj: T): T {
  if (obj === null || typeof obj !== 'object')
    return obj
  // Date 与数组单独处理，其余对象只拷自身的属性
  if (obj instanceof Date)
    return new Date(obj.getTime()) as unknown as T
  if (Array.isArray(obj))
    return obj.map(item => deepClone(item)) as unknown as T
  const cloned = {} as T
  for (const key in obj) {
    if (Object.hasOwn(obj, key)) {
      cloned[key] = deepClone(obj[key])
    }
  }
  return cloned
}

/**
 * 判断是否为空值，Date 与 Map / Set 按内容判
 * Date 只有 Invalid Date 算空，集合看 size；落到 Object.keys 会一律判空，裁参数时静默丢条件
 */
export function isEmpty(value: unknown): boolean {
  if (value === null || value === undefined)
    return true
  if (typeof value === 'string')
    return value.trim() === ''
  if (Array.isArray(value))
    return value.length === 0
  if (value instanceof Date)
    return Number.isNaN(value.getTime())
  if (value instanceof Map || value instanceof Set)
    return value.size === 0
  if (typeof value === 'object')
    return Object.keys(value).length === 0
  return false
}

/**
 * 生成随机字符串
 */
export function randomString(length = 8): string {
  const chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'
  return Array.from({ length }, () => chars.charAt(Math.floor(Math.random() * chars.length))).join(
    '',
  )
}

/**
 * URL参数解析
 */
export function parseQuery(search: string): Record<string, string> {
  const params = new URLSearchParams(search)
  const result: Record<string, string> = {}
  params.forEach((value, key) => {
    result[key] = value
  })
  return result
}

/** 会困住焦点的弹出层：焦点一离开就被拉回来 */
const FOCUS_TRAPS = '[role="dialog"], [role="alertdialog"], [role="menu"]'

/**
 * 借临时文本框执行复制命令
 *
 * 命令复制的是当前选中的内容，所以要先把文本放进文本框选中；做完移除文本框，焦点还给原来的元素
 * @param text 要复制的文本
 * @returns 浏览器照办返回 true
 */
function copyByCommand(text: string): boolean {
  const focused = document.activeElement instanceof HTMLElement
    ? document.activeElement
    : null
  // 还焦点时照原样决定画不画聚焦环：鼠标点的按钮不该因此多出一道环
  const focusVisible = focused?.matches(':focus-visible') ?? false
  const el = document.createElement('textarea')
  el.value = text
  // 只读不弹出手机键盘；固定定位加全透明，不撑动页面也看不见
  el.readOnly = true
  el.style.position = 'fixed'
  el.style.opacity = '0'
  // 在弹出层里复制时放进弹出层：放到外面，一选中焦点就被拉回去，什么也复制不到
  const host = focused?.closest(FOCUS_TRAPS) ?? document.body
  host.appendChild(el)
  try {
    // 先聚焦再选中：有的浏览器选中时不带上焦点，复制命令只认有焦点的选区
    el.focus({ preventScroll: true })
    el.select()
    return document.execCommand('copy')
  }
  finally {
    el.remove()
    focused?.focus({ preventScroll: true, focusVisible })
  }
}

/**
 * 复制到剪贴板
 * @param text 要复制的文本
 * @returns 复制成功返回 true；浏览器不许写剪贴板返回 false，由调用方提示
 */
export async function copyToClipboard(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text)
    return true
  }
  catch {
    // 剪贴板接口只在 https 与 localhost 下有，有时也会被拒：改用复制命令
    return copyByCommand(text)
  }
}

/**
 * 获取状态对应的语气档
 */
export function getStatusType(
  status: number,
): 'success' | 'warning' | 'danger' | 'info' | 'neutral' {
  const map: Record<number, 'success' | 'warning' | 'danger' | 'info' | 'neutral'> = {
    1: 'success',
    0: 'danger',
    2: 'warning',
  }
  return map[status] ?? 'neutral'
}

/**
 * 根据选项数组获取标签
 */
export function getOptionLabel(
  options: Array<{ label: string, value: number | string }>,
  value: number | string | null | undefined,
  fallback = '-',
) {
  const matched = options.find(item => item.value === value)
  return matched?.label ?? fallback
}
