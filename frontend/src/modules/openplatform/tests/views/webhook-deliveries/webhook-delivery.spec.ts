import type { WebhookDeliveryRow } from '@/modules/openplatform/views/webhook-deliveries/webhook-delivery'
import { describe, expect, it } from 'vitest'
import {
  canRedeliver,
  DELIVERY_FAILURES,
  failureLabel,
  formatElapsed,
  redeliverSummary,
  statusLabel,
  statusOptions,
  statusTone,
  WEBHOOK_DELIVERY_QUERY,
  webhookDeliveryResource,
} from '@/modules/openplatform/views/webhook-deliveries/webhook-delivery'
import { toPageRequest } from '~/contracts'
import { configureRequest } from '~/request'
import { QueryOperator } from '~/types/contracts'

/** 假翻译：键原样返回，带参数时拼上参数便于断言 */
function t(key: string, values?: Record<string, unknown>) {
  return values
    ? `${key}:${JSON.stringify(values)}`
    : key
}

function stub(response: object): { method: string, url: string, body: unknown }[] {
  const calls: { method: string, url: string, body: unknown }[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      calls.push({
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      })
      return new Response(JSON.stringify(response), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as unknown as typeof fetch,
  })
  return calls
}

const ROW: WebhookDeliveryRow = {
  id: '019a0000-0000-7000-8000-000000000001',
  subscriptionId: '019a0000-0000-7000-8000-0000000000aa',
  subscriptionName: '订单系统',
  eventId: 'evt-1',
  eventType: 'basicapp.identity.user-created',
  targetUrl: 'https://partner.example.com/hooks',
  businessKey: 'u-1',
  status: 'Failed',
  attempts: 6,
  nextAt: null,
  lastAttemptAt: '2026-11-30T00:00:00Z',
  responseStatus: 500,
  elapsedMs: 120,
  failure: 'Status',
  errorMessage: null,
  redeliveryOf: null,
  createdAt: '2026-11-29T00:00:00Z',
}

describe('出站投递：列表筛选', () => {
  it('入队时间区间拆成 ge / le，状态多选合成 in，事件与业务键精确匹配', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: { keyword: ' evt ', eventType: 'basicapp.identity.user-created', businessKey: 'u-1' },
      conditionFilters: [
        {
          field: 'createdAt',
          operator: QueryOperator.Between,
          values: ['2026-11-01T00:00:00Z', '2026-11-30T00:00:00Z'],
        },
        {
          field: 'status',
          operator: QueryOperator.In,
          values: ['Failed', 'Canceled'],
        },
      ],
    }, WEBHOOK_DELIVERY_QUERY)
    expect(request.keyword).toBe('evt')
    expect(request.filters).toEqual([
      { field: 'createdAt', operator: 'ge', value: '2026-11-01T00:00:00Z' },
      { field: 'createdAt', operator: 'le', value: '2026-11-30T00:00:00Z' },
      { field: 'status', operator: 'in', value: 'Failed,Canceled' },
      { field: 'eventType', operator: 'eq', value: 'basicapp.identity.user-created' },
      { field: 'businessKey', operator: 'eq', value: 'u-1' },
    ])
  })

  it('资源分页走 webhook-deliveries.list', async () => {
    const calls = stub({
      items: [ROW],
      total: 1,
      page: { index: 1, size: 20 },
    })
    const result = await webhookDeliveryResource().page!({ page: 1, pageSize: 20, filters: {} })
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/webhook-deliveries:list' })
    expect(result.items).toEqual([ROW])
    expect(result.page.totalCount).toBe(1)
  })
})

describe('出站投递：展示', () => {
  it('状态有文案与配色，选项按契约的值集', () => {
    expect(statusLabel(t, 'Canceled')).toBe('openplatform.webhook_deliveries.statuses.canceled')
    expect([
      statusTone('Succeeded'),
      statusTone('Failed'),
      statusTone('Pending'),
      statusTone('Canceled'),
    ]).toEqual(['success', 'danger', 'info', 'neutral'])
    expect(statusOptions(t).map(option => option.value)).toEqual([
      'Pending',
      'Succeeded',
      'Failed',
      'Canceled',
    ])
  })

  it('每种失败原因都有文案', () => {
    expect(DELIVERY_FAILURES.map(failure => failureLabel(t, failure))).toEqual([
      'openplatform.webhook_deliveries.failures.status',
      'openplatform.webhook_deliveries.failures.text',
      'openplatform.webhook_deliveries.failures.timeout',
      'openplatform.webhook_deliveries.failures.network',
      'openplatform.webhook_deliveries.failures.blocked',
      'openplatform.webhook_deliveries.failures.secret',
    ])
  })

  it('还在等待的不能重推，其余都能', () => {
    expect(canRedeliver({ status: 'Pending' })).toBe(false)
    expect(['Succeeded', 'Failed', 'Canceled'].every(status => canRedeliver({ status: status as WebhookDeliveryRow['status'] }))).toBe(true)
  })

  it('耗时按毫秒或秒显示', () => {
    expect([
      formatElapsed(null),
      formatElapsed(120),
      formatElapsed(2500),
    ]).toEqual(['-', '120 ms', '2.5 s'])
  })

  it('重推的提示：全部成功、部分失败（原因去重）与全部失败', () => {
    expect(redeliverSummary(t, {
      succeeded: ['a', 'b'],
      failed: [],
    })).toEqual({ tone: 'success', text: 'openplatform.webhook_deliveries.msg_redelivered:{"count":2}' })
    expect(redeliverSummary(t, {
      succeeded: ['a'],
      failed: [
        { id: 'b', code: 'OPENPLATFORM_CONFLICT_006', message: '还在等待' },
        { id: 'c', code: 'OPENPLATFORM_CONFLICT_006', message: '还在等待' },
      ],
    })).toEqual({ tone: 'warning', text: 'openplatform.webhook_deliveries.msg_redeliver_partial:{"succeeded":1,"failed":2,"reasons":"还在等待"}' })
    expect(redeliverSummary(t, {
      succeeded: [],
      failed: [
        { id: 'b', code: 'OPENPLATFORM_NOTFOUND_006', message: '不存在' },
        { id: 'c', code: 'OPENPLATFORM_CONFLICT_007', message: '没有启用' },
      ],
    })).toEqual({ tone: 'danger', text: 'openplatform.webhook_deliveries.msg_redeliver_failed:{"count":2,"reasons":"不存在; 没有启用"}' })
  })
})
