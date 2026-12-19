/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 发起中心的分组与检索：按分类分组，组内与组间保持后端给的顺序（后端已按分类、标题排好），没有分类的归到最后一组
 */
import type { ResponseOf } from '~/contracts'

/** 能发起的一个流程 */
export type WorkflowLaunch = ResponseOf<'workflow-launches.list'>['items'][number]

/** 一组流程；category 为 null 是没有分类 */
export interface WorkflowLaunchGroup {
  category: string | null
  items: WorkflowLaunch[]
}

/** 关键字匹配标题、说明、分类、流程编码与表单名称，不分大小写 */
export function matchesLaunch(launch: WorkflowLaunch, keyword: string): boolean {
  const needle = keyword.trim().toLowerCase()
  // 没填关键字，全都算匹配
  if (!needle)
    return true
  return [
    launch.title,
    launch.description,
    launch.category,
    launch.name,
    launch.templateName,
  ]
    .some(text => typeof text === 'string' && text.toLowerCase().includes(needle))
}

/** 按分类分组；没有分类的放在最后 */
export function groupLaunches(items: readonly WorkflowLaunch[], keyword = ''): WorkflowLaunchGroup[] {
  const groups = new Map<string | null, WorkflowLaunch[]>()
  for (const item of items) {
    if (!matchesLaunch(item, keyword))
      continue
    // 只有空白的分类也当作没有分类
    const category = item.category?.trim() || null
    groups.set(category, [
      ...(groups.get(category) ?? []),
      item,
    ])
  }
  // Map 按放入的先后给出各组，顺序就是后端给的；没有分类的单独拿出来接在最后
  const named = [
    ...groups.entries(),
  ].filter(([category]) => category !== null)
  const unnamed = groups.get(null)
  return [
    ...named.map(([category, list]) => ({ category, items: list })),
    ...(unnamed
      ? [
          { category: null, items: unnamed },
        ]
      : []),
  ]
}
