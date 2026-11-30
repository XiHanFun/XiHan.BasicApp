/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Tone } from '@xihan-ui/core'
import type { SchemaQueryParams, SchemaResource, SchemaSelectOption } from '~/components'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { toPageRequest, toSchemaPageResult, WebhookSubscriptionStatus as WEBHOOK_SUBSCRIPTION_STATUSES, webhookSubscriptions } from '~/contracts'
import { ApiError, throwOnFailed } from '~/request'

export type Translate = (key: string, values?: Record<string, unknown>) => string

export type WebhookSubscriptionRow = ResponseOf<'webhook-subscriptions.list'>['items'][number]
export type WebhookSubscriptionStatus = WebhookSubscriptionRow['status']
/** 新建与重置密钥的结果：签名密钥明文只此一次 */
export type WebhookSubscriptionSecret = ResponseOf<'webhook-subscriptions.create'>
export type WebhookEventType = ResponseOf<'webhook-subscriptions.event-types'>['items'][number]

/** 失败阈值的取值范围与新建的缺省值（与后端请求的 Range 一致） */
export const FAILURE_THRESHOLD_RANGE = { min: 1, max: 1000 } as const
export const DEFAULT_FAILURE_THRESHOLD = 10

/** 推送地址最长字符数（与后端一致） */
export const MAX_URL_LENGTH = 2000

/** 列表的后端筛选（WebhookQueries 的白名单）：状态多选合成 in，事件类型与所属账号精确匹配 */
export const WEBHOOK_SUBSCRIPTION_QUERY: PageQueryMapping = {
  multiples: ['status'],
  filters: {
    eventType: 'eq',
    userId: 'eq',
  },
}

/** SchemaPage 的资源：分页、删除与启停 */
export function webhookSubscriptionResource(): SchemaResource<WebhookSubscriptionRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await webhookSubscriptions.list(toPageRequest(params, WEBHOOK_SUBSCRIPTION_QUERY)), params),
    remove: async id => throwOnFailed(await webhookSubscriptions.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => webhookSubscriptions.setStatus({
      id: String(id),
      isEnabled: enabled,
    }),
  }
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对

export function statusLabel(t: Translate, status: WebhookSubscriptionStatus): string {
  switch (status) {
    case 'Disabled': return t('openplatform.webhook_subscriptions.statuses.disabled')
    case 'AutoDisabled': return t('openplatform.webhook_subscriptions.statuses.auto_disabled')
    default: return t('openplatform.webhook_subscriptions.statuses.enabled')
  }
}

/** 状态配色：启用绿、手动停用中性、连续失败自动停用红 */
export function statusTone(status: WebhookSubscriptionStatus): Tone {
  switch (status) {
    case 'Enabled': return 'success'
    case 'AutoDisabled': return 'danger'
    default: return 'neutral'
  }
}

/** 状态的下拉选项（按契约的值集） */
export function statusOptions(t: Translate): SchemaSelectOption<WebhookSubscriptionStatus>[] {
  return WEBHOOK_SUBSCRIPTION_STATUSES.map(status => ({
    label: statusLabel(t, status),
    value: status,
  }))
}

/** 连续失败与阈值：`3 / 10` */
export function failuresText(row: Pick<WebhookSubscriptionRow, 'consecutiveFailures' | 'failureThreshold'>): string {
  return `${row.consecutiveFailures} / ${row.failureThreshold}`
}

/** 事件类型的选项：值与标签都是主题 */
export function eventTypeOptions(items: readonly WebhookEventType[]): { label: string, value: string }[] {
  return items.map(item => ({
    label: item.type,
    value: item.type,
  }))
}

/**
 * 报错文案：问题详情取正文（已本地化），其余取消息
 * 都没有时为空串，由调用点补兜底文案
 */
export function errorText(error: unknown): string {
  if (error instanceof ApiError)
    return error.detail
  return error instanceof Error
    ? error.message
    : String(error ?? '')
}

/** 编辑弹窗的表单 */
export interface WebhookSubscriptionForm {
  id: null | string
  name: string
  url: string
  eventTypes: string[]
  /** 约定文本：留空即响应 2xx 算成功 */
  successText: string
  failureThreshold: null | number
  /** 只在新建时选，之后经启停改 */
  isEnabled: boolean
  remark: string
}

export function emptyWebhookSubscriptionForm(): WebhookSubscriptionForm {
  return {
    id: null,
    name: '',
    url: '',
    eventTypes: [],
    successText: '',
    failureThreshold: DEFAULT_FAILURE_THRESHOLD,
    isEnabled: true,
    remark: '',
  }
}

/** 已保存的订阅回填表单 */
export function toWebhookSubscriptionForm(row: WebhookSubscriptionRow): WebhookSubscriptionForm {
  return {
    id: row.id,
    name: row.name,
    url: row.url,
    eventTypes: [...row.eventTypes],
    successText: row.successText ?? '',
    failureThreshold: row.failureThreshold,
    isEnabled: row.status === 'Enabled',
    remark: row.remark ?? '',
  }
}

/** 推送地址是否是 http / https 的绝对地址（不带用户信息与片段）；内网与回环由后端按出站策略再核对 */
export function isWebhookUrl(value: string): boolean {
  const text = value.trim()
  if (!text || text.length > MAX_URL_LENGTH)
    return false
  try {
    const url = new URL(text)
    return (url.protocol === 'http:' || url.protocol === 'https:') && !url.username && !url.password && !url.hash
  }
  catch {
    return false
  }
}

/** 表单的第一处问题（提交前校验）；都好为空 */
export type WebhookSubscriptionProblem = 'event_types' | 'failure_threshold' | 'name' | 'url'

export function findWebhookSubscriptionProblem(form: WebhookSubscriptionForm): WebhookSubscriptionProblem | null {
  if (!form.name.trim())
    return 'name'
  if (!isWebhookUrl(form.url))
    return 'url'
  if (form.eventTypes.length === 0)
    return 'event_types'
  const threshold = form.failureThreshold
  if (threshold === null || !Number.isInteger(threshold) || threshold < FAILURE_THRESHOLD_RANGE.min || threshold > FAILURE_THRESHOLD_RANGE.max)
    return 'failure_threshold'
  return null
}

export function webhookSubscriptionProblemMessage(t: Translate, problem: WebhookSubscriptionProblem): string {
  switch (problem) {
    case 'name': return t('openplatform.webhook_subscriptions.msg_input_name')
    case 'url': return t('openplatform.webhook_subscriptions.msg_url_invalid')
    case 'event_types': return t('openplatform.webhook_subscriptions.msg_select_event_types')
    case 'failure_threshold': return t('openplatform.webhook_subscriptions.msg_threshold_invalid', FAILURE_THRESHOLD_RANGE)
  }
}

function blankToNull(value: string): null | string {
  return value.trim() || null
}

/** 阈值须已经 findWebhookSubscriptionProblem 校验，未填即抛错而不补缺省值 */
function threshold(value: null | number): number {
  if (value === null)
    throw new Error('失败阈值未填写：提交前须先经 findWebhookSubscriptionProblem 校验')
  return value
}

/** 新建与修改共用的内容，空白的约定文本与备注写 null */
function draft(form: WebhookSubscriptionForm) {
  return {
    name: form.name.trim(),
    url: form.url.trim(),
    eventTypes: [...form.eventTypes],
    successText: blankToNull(form.successText),
    failureThreshold: threshold(form.failureThreshold),
    remark: blankToNull(form.remark),
  }
}

/** 新建：所属账号不填即调用人 */
export function toCreateBody(form: WebhookSubscriptionForm): RequestOf<'webhook-subscriptions.create'> {
  return {
    ...draft(form),
    isEnabled: form.isEnabled,
    userId: null,
  }
}

/** 编辑：整体覆盖内容，状态、密钥与所属账号不变 */
export function toUpdateBody(form: WebhookSubscriptionForm & { id: string }): RequestOf<'webhook-subscriptions.update'> {
  return {
    id: form.id,
    ...draft(form),
    userId: null,
  }
}
