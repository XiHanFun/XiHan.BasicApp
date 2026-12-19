/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Tone } from '@xihan-ui/core'
import type { SchemaQueryParams, SchemaResource, SchemaSelectOption } from '~/components'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import { toPageRequest, toSchemaPageResult, WebhookDeliveryFailure as WEBHOOK_DELIVERY_FAILURES, WebhookDeliveryStatus as WEBHOOK_DELIVERY_STATUSES, webhookDeliveries } from '~/contracts'

export type WebhookDeliveryRow = ResponseOf<'webhook-deliveries.list'>['items'][number]
export type WebhookDeliveryStatus = WebhookDeliveryRow['status']
export type WebhookDeliveryFailure = NonNullable<WebhookDeliveryRow['failure']>
export type WebhookDeliveryDetail = ResponseOf<'webhook-deliveries.get'>
export type RedeliverResult = ResponseOf<'webhook-deliveries.redeliver'>

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 列表的筛选登记：入队时间按区间、状态多选，事件、业务键与订阅精确匹配（后端 WebhookQueries 的白名单） */
export const WEBHOOK_DELIVERY_QUERY: PageQueryMapping = {
  ranges: ['createdAt'],
  multiples: ['status'],
  filters: {
    eventType: 'eq',
    eventId: 'eq',
    businessKey: 'eq',
    subscriptionId: 'eq',
  },
}

/** SchemaPage 的资源：只读分页 */
export function webhookDeliveryResource(): SchemaResource<WebhookDeliveryRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await webhookDeliveries.list(toPageRequest(params, WEBHOOK_DELIVERY_QUERY)), params),
  }
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对

/** 投递状态的文案 */
export function statusLabel(t: Translate, status: WebhookDeliveryStatus): string {
  switch (status) {
    case 'Succeeded': return t('openplatform.webhook_deliveries.statuses.succeeded')
    case 'Failed': return t('openplatform.webhook_deliveries.statuses.failed')
    case 'Canceled': return t('openplatform.webhook_deliveries.statuses.canceled')
    default: return t('openplatform.webhook_deliveries.statuses.pending')
  }
}

/** 状态配色：成功绿、失败红、等待蓝、取消中性 */
export function statusTone(status: WebhookDeliveryStatus): Tone {
  switch (status) {
    case 'Succeeded': return 'success'
    case 'Failed': return 'danger'
    case 'Pending': return 'info'
    default: return 'neutral'
  }
}

/** 状态的下拉选项（按契约的值集） */
export function statusOptions(t: Translate): SchemaSelectOption<WebhookDeliveryStatus>[] {
  return WEBHOOK_DELIVERY_STATUSES.map(status => ({
    label: statusLabel(t, status),
    value: status,
  }))
}

/** 失败原因的文案：响应不是 2xx、没回约定文本、超时、连不上、地址被出站策略拦下、签名密钥不可用 */
export function failureLabel(t: Translate, failure: WebhookDeliveryFailure): string {
  switch (failure) {
    case 'Status': return t('openplatform.webhook_deliveries.failures.status')
    case 'Text': return t('openplatform.webhook_deliveries.failures.text')
    case 'Timeout': return t('openplatform.webhook_deliveries.failures.timeout')
    case 'Network': return t('openplatform.webhook_deliveries.failures.network')
    case 'Blocked': return t('openplatform.webhook_deliveries.failures.blocked')
    case 'Secret': return t('openplatform.webhook_deliveries.failures.secret')
  }
}

/** 失败原因的全部取值（按契约的值集） */
export const DELIVERY_FAILURES: readonly WebhookDeliveryFailure[] = WEBHOOK_DELIVERY_FAILURES

/** 还在等待的不能重推（下一次尝试已经排着），其余都能 */
export function canRedeliver(row: Pick<WebhookDeliveryRow, 'status'>): boolean {
  return row.status !== 'Pending'
}

/** 耗时：不足一秒按毫秒，其余按秒保留一位 */
export function formatElapsed(ms: null | number | undefined): string {
  // 还没尝试过，没有耗时
  if (ms === null || ms === undefined)
    return '-'
  return ms < 1000
    ? `${ms} ms`
    : `${(ms / 1000).toFixed(1)} s`
}

/**
 * 重推结果的提示：全部成功、部分失败与全部失败
 * 失败项的原因由后端按调用方区域给出，去重后附在后面
 */
export function redeliverSummary(t: Translate, result: RedeliverResult): { tone: 'success' | 'warning' | 'danger', text: string } {
  const succeeded = result.succeeded.length
  const failed = result.failed.length
  if (failed === 0) {
    return {
      tone: 'success',
      text: t('openplatform.webhook_deliveries.msg_redelivered', { count: succeeded }),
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
        text: t('openplatform.webhook_deliveries.msg_redeliver_failed', { count: failed, reasons }),
      }
    : {
        tone: 'warning',
        text: t('openplatform.webhook_deliveries.msg_redeliver_partial', { succeeded, failed, reasons }),
      }
}
