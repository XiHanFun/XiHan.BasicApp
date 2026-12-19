/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ResponseOf, TraceItemStatus, TraceLogType } from '~/contracts'

export type TraceItem = ResponseOf<'traces.timeline'>['items'][number]

/** 结果分类：以后端归并的 item.status 为准（与卡片着色同一口径），按 成功 → 信息 → 警告 → 失败 排 */
export const TRACE_RESULTS = [
  'Success',
  'Info',
  'Warning',
  'Failure',
] as const satisfies readonly TraceItemStatus[]
export type TraceResult = typeof TRACE_RESULTS[number]

/** 条目的结果分类，直接取后端归并好的状态 */
export function traceResultOf(item: TraceItem): TraceResult {
  return item.status
}

/** 路径只取 pathname：查询串与锚点不参与归类 */
function pathnameOf(raw?: string | null): string {
  const value = raw?.trim() ?? ''
  // 相对路径直接截掉查询串与锚点；完整地址（出站调用等）取路径部分，解析不了的当作没有路径
  if (!/^https?:\/\//i.test(value)) {
    return value.split(/[?#]/)[0] ?? ''
  }
  return URL.canParse(value)
    ? new URL(value).pathname
    : ''
}

/**
 * 日志所属模块，不可归类的（登录、权限变更等）为 null
 * 依次取 /api 路径的资源段（/api/roles/{id}:grant → roles）、其余路径的前两段
 * 没有路径时取操作 ID 的资源段，数据变更取实体类型名
 */
export function traceModuleOf(item: TraceItem): string | null {
  const segments = pathnameOf(item.path).split('/').filter(Boolean)
  if (segments.length > 0) {
    if (segments[0]!.toLowerCase() === 'api' && segments[1]) {
      return segments[1].split(':')[0] || segments[1]
    }
    return segments.slice(0, 2).join('/')
  }
  if ((item.logType === 'Access' || item.logType === 'Operation') && item.title.includes('.')) {
    // 操作 ID 形如 roles.list，点号前是资源段
    return item.title.split('.')[0]!
  }
  if (item.logType === 'Diff' && item.title) {
    // 实体类型名带命名空间的只取最后一段
    const name = item.title.trim()
    return name.slice(name.lastIndexOf('.') + 1) || null
  }
  return null
}

export interface TraceFlowNode {
  id: string
  name: string
  group: string
}

export interface TraceFlowLink {
  source: string
  target: string
  value: number
}

export interface TraceFlowLabels {
  logType: (type: TraceLogType) => string
  result: (result: TraceResult) => string
  otherModules: string
  groupLogType: string
  groupModule: string
  groupResult: string
}

const OTHER_MODULE_ID = 'module:*'

/**
 * 流向：类型 → 模块 → 结果，流量为条数，没有模块的直接流到结果
 * 只留条数最多的 maxModules 个模块，其余并成「其他模块」，免得一列挤满节点
 * 节点次序即展示次序：类型、模块按条数降序，结果按成功 → 信息 → 警告 → 失败
 */
export function buildTraceFlow(items: readonly TraceItem[], labels: TraceFlowLabels, maxModules = 10) {
  // 第一遍：数各模块的条数，选出要单独列出的
  const moduleCounts = new Map<string, number>()
  for (const item of items) {
    const module = traceModuleOf(item)
    if (module) {
      moduleCounts.set(module, (moduleCounts.get(module) ?? 0) + 1)
    }
  }
  const keptModules = new Set(
    [
      ...moduleCounts.entries(),
    ]
      .sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]))
      .slice(0, maxModules)
      .map(([module]) => module),
  )

  // 第二遍：逐条连线，同时记下出现过的类型、结果与并进「其他模块」的条数
  const typeCounts = new Map<TraceLogType, number>()
  const resultSeen = new Set<TraceResult>()
  const linkCounts = new Map<string, TraceFlowLink>()
  /** 两个节点之间的流量加一；第一次出现时建这条线 */
  function addLink(source: string, target: string) {
    const key = `${source}\u0000${target}`
    const link = linkCounts.get(key)
    if (link) {
      link.value++
    }
    else {
      linkCounts.set(key, { source, target, value: 1 })
    }
  }

  let otherModuleCount = 0
  for (const item of items) {
    const typeId = `type:${item.logType}`
    const result = traceResultOf(item)
    const resultId = `result:${result}`
    typeCounts.set(item.logType, (typeCounts.get(item.logType) ?? 0) + 1)
    resultSeen.add(result)

    const module = traceModuleOf(item)
    // 归不了模块的从类型直接连到结果
    if (!module) {
      addLink(typeId, resultId)
      continue
    }

    let moduleId = `module:${module}`
    if (!keptModules.has(module)) {
      moduleId = OTHER_MODULE_ID
      otherModuleCount++
    }
    addLink(typeId, moduleId)
    addLink(moduleId, resultId)
  }

  // 只放出现过的节点，次序即展示次序
  const nodes: TraceFlowNode[] = [
    ...[
      ...typeCounts.entries(),
    ]
      .sort((a, b) => b[1] - a[1])
      .map(([type]) => ({
        id: `type:${type}`,
        name: labels.logType(type),
        group: labels.groupLogType,
      })),
    ...[...keptModules].map(module => ({ id: `module:${module}`, name: module, group: labels.groupModule })),
    ...(otherModuleCount > 0
      ? [
          { id: OTHER_MODULE_ID, name: labels.otherModules, group: labels.groupModule },
        ]
      : []),
    ...TRACE_RESULTS
      .filter(result => resultSeen.has(result))
      .map(result => ({
        id: `result:${result}`,
        name: labels.result(result),
        group: labels.groupResult,
      })),
  ]

  return {
    nodes,
    links: [
      ...linkCounts.values(),
    ],
  }
}

/** 时间桶的候选宽度（分钟）：都是整分、整时或整天，刻度落在读者习惯的位置 */
const BUCKET_MINUTES = [
  1,
  2,
  5,
  10,
  15,
  30,
  60,
  120,
  180,
  360,
  720,
  1440,
] as const

/** 按本地时间对齐到桶的起点：5 分钟桶落在 :00 :05 …，小时桶落在整点，天桶落在零点 */
function floorToBucket(time: number, minutes: number): Date {
  const date = new Date(time)
  date.setSeconds(0, 0)
  if (minutes < 60) {
    date.setMinutes(Math.floor(date.getMinutes() / minutes) * minutes)
  }
  else if (minutes < 1440) {
    const hours = minutes / 60
    date.setHours(Math.floor(date.getHours() / hours) * hours, 0)
  }
  else {
    date.setHours(0, 0)
  }
  return date
}

/** 从最早一条所在的桶铺到最晚一条所在的桶：起点（对齐到整刻度）与一共几个桶 */
function bucketSpan(min: number, max: number, minutes: number): { origin: number, count: number } {
  const origin = floorToBucket(min, minutes).getTime()
  return { origin, count: Math.floor((max - origin) / (minutes * 60_000)) + 1 }
}

/** 从 min 到 max 选最细、又不超过 maxBuckets 个桶的宽度；起点对齐后可能多出一桶，按对齐后的算 */
export function pickTraceBucketMinutes(min: number, max: number, maxBuckets = 60): number {
  // 从细到粗试，第一个装得下的就用；都装不下按天分
  for (const minutes of BUCKET_MINUTES) {
    if (bucketSpan(min, max, minutes).count <= maxBuckets) {
      return minutes
    }
  }
  return BUCKET_MINUTES.at(-1)!
}

export type TraceTimeBucket = { start: Date, end: Date } & Record<TraceResult, number>

/** 时间分布：从最早到最晚一条连续铺桶，空时段也计 0 占位 */
export function buildTraceTimeBuckets(items: readonly TraceItem[], maxBuckets = 60) {
  // 时间解析不了的不参与分桶；一条有效的都没有就没有图
  const times = items.map(item => new Date(item.occurredAt).getTime())
  const valid = times.filter(Number.isFinite)
  if (valid.length === 0) {
    return { bucketMinutes: 1, buckets: [] as TraceTimeBucket[] }
  }

  const min = Math.min(...valid)
  const max = Math.max(...valid)
  const bucketMinutes = pickTraceBucketMinutes(min, max, maxBuckets)
  const bucketMs = bucketMinutes * 60_000
  const { origin, count } = bucketSpan(min, max, bucketMinutes)

  const buckets: TraceTimeBucket[] = Array.from({ length: count }, (_, index) => ({
    start: new Date(origin + index * bucketMs),
    end: new Date(origin + (index + 1) * bucketMs),
    Success: 0,
    Info: 0,
    Warning: 0,
    Failure: 0,
  }))
  // 每条按时间落进对应的桶，按结果分别计数
  items.forEach((item, index) => {
    const time = times[index]!
    if (Number.isFinite(time)) {
      buckets[Math.floor((time - origin) / bucketMs)]![traceResultOf(item)]++
    }
  })

  return { bucketMinutes, buckets }
}
