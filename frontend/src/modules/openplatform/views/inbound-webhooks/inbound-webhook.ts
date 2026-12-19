/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Tone } from '@xihan-ui/core'
import type { SchemaQueryParams, SchemaResource, SchemaSelectOption } from '~/components'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import { InboundWebhookStatus as INBOUND_WEBHOOK_STATUSES, inboundWebhooks, toPageRequest, toSchemaPageResult } from '~/contracts'

export type InboundWebhookRow = ResponseOf<'inbound-webhooks.list'>['items'][number]
export type InboundWebhookStatus = InboundWebhookRow['status']
export type InboundWebhookDetail = ResponseOf<'inbound-webhooks.get'>
export type ReplayResult = ResponseOf<'inbound-webhooks.replay'>

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 列表的筛选登记：接收时间按区间、状态多选，其余精确匹配（后端 InboundWebhookQueries 的白名单） */
export const INBOUND_WEBHOOK_QUERY: PageQueryMapping = {
  ranges: ['receivedAt'],
  multiples: ['status'],
  filters: {
    kind: 'eq',
    method: 'eq',
    businessKey: 'eq',
    remoteAddress: 'eq',
    operationId: 'eq',
    traceId: 'eq',
  },
}

/** SchemaPage 的资源：只读分页 */
export function inboundWebhookResource(): SchemaResource<InboundWebhookRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await inboundWebhooks.list(toPageRequest(params, INBOUND_WEBHOOK_QUERY)), params),
  }
}

/** 状态文案 */
export function statusLabel(t: Translate, status: InboundWebhookStatus): string {
  return t(`openplatform.inbound_webhooks.statuses.${status.toLowerCase()}`)
}

/** 状态配色：成功绿、失败与验签不过红、待处理蓝、刚收下中性 */
export function statusTone(status: InboundWebhookStatus): Tone {
  switch (status) {
    case 'Succeeded': return 'success'
    case 'Failed':
    case 'Rejected': return 'danger'
    case 'Verified': return 'info'
    default: return 'neutral'
  }
}

/** 状态的下拉选项（按契约的值集） */
export function statusOptions(t: Translate): SchemaSelectOption<InboundWebhookStatus>[] {
  return INBOUND_WEBHOOK_STATUSES.map(status => ({
    label: statusLabel(t, status),
    value: status,
  }))
}

/** 能重放的：验签不过的也能（对方修好了密钥），刚收下还没验签的不行（还在处理） */
export function canReplay(row: Pick<InboundWebhookRow, 'status'>): boolean {
  return row.status !== 'Received'
}

/** 字节数的可读写法 */
export function formatBytes(size: number): string {
  // 取装得下的最小单位：不足 1 KB 按字节，不足 1 MB 按 KB，其余一律按 MB
  if (size < 1024)
    return `${size} B`
  if (size < 1024 * 1024)
    return `${(size / 1024).toFixed(1)} KB`
  return `${(size / 1024 / 1024).toFixed(1)} MB`
}

/** 请求路径加查询串（查询串已打码） */
export function requestLine(detail: Pick<InboundWebhookDetail, 'method' | 'path' | 'queryString'>): string {
  return `${detail.method} ${detail.path}${detail.queryString}`
}

/**
 * 重放结果的提示：全部成功、部分失败与全部失败
 * 失败项的原因由后端按调用方区域给出，去重后附在后面
 */
export function replaySummary(t: Translate, result: ReplayResult): { tone: 'success' | 'warning' | 'danger', text: string } {
  const succeeded = result.succeeded.length
  const failed = result.failed.length
  if (failed === 0) {
    return {
      tone: 'success',
      text: t('openplatform.inbound_webhooks.msg_replayed', { count: succeeded }),
    }
  }
  // 多半是同一个原因，去重后只说一遍
  const reasons = [
    ...new Set(result.failed.map(failure => failure.message)),
  ].join('; ')
  // 一条都没成是失败；有成有败是警告，把两边的条数都说清
  return succeeded === 0
    ? {
        tone: 'danger',
        text: t('openplatform.inbound_webhooks.msg_replay_failed', { count: failed, reasons }),
      }
    : {
        tone: 'warning',
        text: t('openplatform.inbound_webhooks.msg_replay_partial', { succeeded, failed, reasons }),
      }
}
