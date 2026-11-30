/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/** 订阅里的一个事件：名称按当前语言，主题作辅助信息 */
export interface WebhookEventLabel {
  /** 主题 */
  type: string
  /** 当前语言的名称；可订阅的事件里没有这个主题（事件已下线）时就是主题本身 */
  name: string
  /** 名称是否取自可订阅的事件 */
  named: boolean
}

/**
 * 订阅的事件按可订阅事件的目录换成名称，顺序照订阅里的
 * 目录还没取回或主题已不在目录里时照旧显示主题
 */
export function webhookEventLabels(
  types: readonly string[],
  catalog: readonly { type: string, name: string }[],
): WebhookEventLabel[] {
  const names = new Map(catalog.map(item => [item.type, item.name]))
  return types.map((type) => {
    const name = names.get(type)
    return name
      ? { type, name, named: true }
      : { type, name: type, named: false }
  })
}

/** 名称之间的分隔 */
const SEPARATOR = ', '

/** 显示的文字：名称照订阅里的顺序连起来 */
export function webhookEventNamesText(labels: readonly WebhookEventLabel[]): string {
  return labels.map(label => label.name).join(SEPARATOR)
}

/** 悬停提示：按同一顺序逐行列出主题；一个名称都没取到时显示的已是主题，为空串 */
export function webhookEventTypesHint(labels: readonly WebhookEventLabel[]): string {
  return labels.some(label => label.named)
    ? labels.map(label => label.type).join('\n')
    : ''
}
