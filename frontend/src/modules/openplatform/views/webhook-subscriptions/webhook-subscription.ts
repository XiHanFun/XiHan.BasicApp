/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Tone } from '@xihan-ui/core'
import type { VNode } from 'vue'
import type { SchemaQueryParams, SchemaResource, SchemaSelectOption } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { h, ref } from 'vue'
import { NOT_SUPPORT_MEMBER_FILTER, sideUserFilters } from '~/constants'
import { toPageRequest, toSchemaPageResult, users as usersApi, WebhookSubscriptionStatus as WEBHOOK_SUBSCRIPTION_STATUSES, webhookSubscriptions } from '~/contracts'
import { ApiError, throwOnFailed } from '~/request'
import { webhookEventLabels, webhookEventNamesText, webhookEventTypesHint } from '~/utils'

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

/** 订阅状态的文案 */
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

/** 事件类型的选项：标签是当前语言的名称，主题作副文本，值是主题 */
export function eventTypeOptions(items: readonly WebhookEventType[]): { label: string, value: string, description: string }[] {
  return items.map(item => ({
    label: item.name,
    value: item.type,
    description: item.type,
  }))
}

/** 事件列的单元格：显示名称，悬停看主题；可订阅的事件里已没有的主题（事件下线）照旧显示主题 */
export function renderEventTypes(types: readonly string[], catalog: readonly WebhookEventType[]): VNode {
  const labels = webhookEventLabels(types, catalog)
  return h('span', { title: webhookEventTypesHint(labels) || undefined }, webhookEventNamesText(labels))
}

/** 所属账号的候选：显示名为标签，登录名作副文本 */
export interface OwnerOption {
  label: string
  value: string
  description: string
}

/** 所属账号候选一次取回的条数 */
export const OWNER_CANDIDATE_LIMIT = 50

/**
 * 所属账号的检索：本侧在用的账号（平台侧只列平台账号，运维支持成员不算），与后端的校验口径一致
 * 只认最后一次检索，慢请求不盖掉新结果；当前选中的账号始终留在候选里
 */
export function useOwnerOptions(isPlatformCaller: () => boolean, selected: () => null | string) {
  const options = ref<OwnerOption[]>([])
  const loading = ref(false)
  /** 检索的序号，用来认出哪一次是最后一次 */
  let seq = 0

  /** 按关键字取第一页候选；不给关键字即取前几十个 */
  async function search(keyword: string): Promise<void> {
    const current = ++seq
    loading.value = true
    try {
      const result = await usersApi.list({
        page: { index: 1, size: OWNER_CANDIDATE_LIMIT },
        filters: [
          ...sideUserFilters(isPlatformCaller()),
          NOT_SUPPORT_MEMBER_FILTER,
          { field: 'status', operator: 'eq', value: 'Active' },
        ],
        sorts: [
          { field: 'userName', descending: false },
        ],
        keyword: keyword.trim() || null,
      })
      // 等结果时又搜了一次：这份已经过期，丢掉
      if (current !== seq)
        return
      const next: OwnerOption[] = result.items.map(user => ({ label: user.displayName, value: user.id, description: `@${user.userName}` }))
      // 选中的账号不在新结果里就补到最前，免得显示不出名字
      const kept = options.value.find(option => option.value === selected())
      if (kept && !next.some(option => option.value === kept.value))
        next.unshift(kept)
      options.value = next
    }
    finally {
      // 只有最后一次检索能收掉加载态，否则还在等的那次会提前停转
      if (current === seq)
        loading.value = false
    }
  }

  /** 清空候选，打开新建弹窗时调用 */
  function reset() {
    options.value = []
  }

  return { options, loading, search, reset }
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
  /** 所属账号：只在新建时选，留空即本人 */
  userId: null | string
  remark: string
}

/** 新建时的初值：启用，失败阈值取缺省 */
export function emptyWebhookSubscriptionForm(): WebhookSubscriptionForm {
  return {
    id: null,
    name: '',
    url: '',
    eventTypes: [],
    successText: '',
    failureThreshold: DEFAULT_FAILURE_THRESHOLD,
    isEnabled: true,
    userId: null,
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
    userId: null,
    remark: row.remark ?? '',
  }
}

/** 推送地址是否是 http / https 的绝对地址（不带用户信息与片段）；内网与回环由后端按出站策略再核对 */
export function isWebhookUrl(value: string): boolean {
  const text = value.trim()
  if (!text || text.length > MAX_URL_LENGTH)
    return false
  // 解析不了就不是地址；能解析的再看协议，并拒掉带用户名密码或 # 片段的
  try {
    const url = new URL(text)
    return (url.protocol === 'http:' || url.protocol === 'https:') && !url.username && !url.password && !url.hash
  }
  catch {
    return false
  }
}

/** 提交前要校验的字段 */
export type WebhookSubscriptionField = 'eventTypes' | 'failureThreshold' | 'name' | 'url'

/**
 * 表单的全部问题（提交前校验），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 */
export function webhookSubscriptionProblems(t: Translate, form: WebhookSubscriptionForm): FieldProblems<WebhookSubscriptionField> {
  const threshold = form.failureThreshold
  return {
    name: !form.name.trim() && t('openplatform.webhook_subscriptions.msg_input_name'),
    failureThreshold: (threshold === null || !Number.isInteger(threshold) || threshold < FAILURE_THRESHOLD_RANGE.min || threshold > FAILURE_THRESHOLD_RANGE.max)
      && t('openplatform.webhook_subscriptions.msg_threshold_invalid', FAILURE_THRESHOLD_RANGE),
    url: !isWebhookUrl(form.url) && t('openplatform.webhook_subscriptions.msg_url_invalid'),
    eventTypes: form.eventTypes.length === 0 && t('openplatform.webhook_subscriptions.msg_select_event_types'),
  }
}

/** 去掉首尾空白，空的写 null */
function blankToNull(value: string): null | string {
  return value.trim() || null
}

/** 阈值须已经 webhookSubscriptionProblems 校验，未填即抛错而不补缺省值 */
function threshold(value: null | number): number {
  if (value === null)
    throw new Error('失败阈值未填写：提交前须先经 webhookSubscriptionProblems 校验')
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

/** 新建：所属账号不选即调用人，选了须是本侧在用的账号（后端校验） */
export function toCreateBody(form: WebhookSubscriptionForm): RequestOf<'webhook-subscriptions.create'> {
  return {
    ...draft(form),
    isEnabled: form.isEnabled,
    userId: form.userId || null,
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
