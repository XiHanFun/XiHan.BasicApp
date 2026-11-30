import type { InboundWebhookRow } from '@/modules/openplatform/views/inbound-webhooks/inbound-webhook'
import { describe, expect, it } from 'vitest'
import {
  canReplay,
  formatBytes,
  INBOUND_WEBHOOK_QUERY,
  inboundWebhookResource,
  replaySummary,
  requestLine,
  statusLabel,
  statusOptions,
  statusTone,
} from '@/modules/openplatform/views/inbound-webhooks/inbound-webhook'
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

const ROW: InboundWebhookRow = {
  id: '019a0000-0000-7000-8000-000000000001',
  kind: 'telegram',
  method: 'POST',
  path: '/webhooks/telegram/ops',
  subpath: 'ops',
  receivedAt: '2026-11-30T00:00:00Z',
  status: 'Succeeded',
  attempts: 1,
  businessKey: 'ops:1',
  operationId: null,
  remoteAddress: '149.154.167.1',
  contentType: 'application/json',
  bodySize: 2048,
  errorCode: null,
  errorMessage: null,
  verifiedAt: '2026-11-30T00:00:00Z',
  processedAt: '2026-11-30T00:00:00Z',
  traceId: 'abc',
}

describe('入站 Webhook：列表筛选', () => {
  it('接收时间区间拆成 ge / le，状态多选合成 in，类型、业务键等精确匹配', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: { keyword: ' ops ', kind: 'telegram', businessKey: 'ops:1' },
      conditionFilters: [
        {
          field: 'receivedAt',
          operator: QueryOperator.Between,
          values: ['2026-11-01T00:00:00Z', '2026-11-30T00:00:00Z'],
        },
        {
          field: 'status',
          operator: QueryOperator.In,
          values: ['Failed', 'Rejected'],
        },
      ],
    }, INBOUND_WEBHOOK_QUERY)
    expect(request.keyword).toBe('ops')
    expect(request.filters).toEqual([
      { field: 'receivedAt', operator: 'ge', value: '2026-11-01T00:00:00Z' },
      { field: 'receivedAt', operator: 'le', value: '2026-11-30T00:00:00Z' },
      { field: 'status', operator: 'in', value: 'Failed,Rejected' },
      { field: 'kind', operator: 'eq', value: 'telegram' },
      { field: 'businessKey', operator: 'eq', value: 'ops:1' },
    ])
  })

  it('资源分页走 inbound-webhooks.list', async () => {
    const calls = stub({
      items: [ROW],
      total: 1,
      page: { index: 1, size: 20 },
    })
    const result = await inboundWebhookResource().page!({ page: 1, pageSize: 20, filters: {} })
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/inbound-webhooks:list' })
    expect(result.items).toEqual([ROW])
    expect(result.page.totalCount).toBe(1)
  })
})

describe('入站 Webhook：展示', () => {
  it('状态有文案与配色，选项按契约的值集', () => {
    expect(statusLabel(t, 'Rejected')).toBe('openplatform.inbound_webhooks.statuses.rejected')
    expect([
      statusTone('Succeeded'),
      statusTone('Failed'),
      statusTone('Rejected'),
      statusTone('Verified'),
      statusTone('Received'),
    ]).toEqual([
      'success',
      'danger',
      'danger',
      'info',
      'neutral',
    ])
    expect(statusOptions(t).map(option => option.value)).toEqual([
      'Received',
      'Rejected',
      'Verified',
      'Succeeded',
      'Failed',
    ])
  })

  it('刚收下还没验签的不能重放，其余都能', () => {
    expect(canReplay({ status: 'Received' })).toBe(false)
    expect([
      'Rejected',
      'Verified',
      'Succeeded',
      'Failed',
    ].every(status => canReplay({ status: status as InboundWebhookRow['status'] }))).toBe(true)
  })

  it('字节数与请求行', () => {
    expect([
      formatBytes(512),
      formatBytes(2048),
      formatBytes(3 * 1024 * 1024),
    ]).toEqual(['512 B', '2.0 KB', '3.0 MB'])
    expect(requestLine({ method: 'POST', path: '/webhooks/pay', queryString: '?sign=***&page=2' })).toBe('POST /webhooks/pay?sign=***&page=2')
  })

  it('重放的提示：全部成功、部分失败（原因去重）与全部失败', () => {
    expect(replaySummary(t, {
      succeeded: ['a', 'b'],
      failed: [],
    })).toEqual({ tone: 'success', text: 'openplatform.inbound_webhooks.msg_replayed:{"count":2}' })
    expect(replaySummary(t, {
      succeeded: ['a'],
      failed: [
        { id: 'b', code: 'PROTOCOLS_DENIED_003', message: '验签不通过' },
        { id: 'c', code: 'PROTOCOLS_DENIED_003', message: '验签不通过' },
      ],
    })).toEqual({ tone: 'warning', text: 'openplatform.inbound_webhooks.msg_replay_partial:{"succeeded":1,"failed":2,"reasons":"验签不通过"}' })
    expect(replaySummary(t, {
      succeeded: [],
      failed: [
        { id: 'b', code: 'PROTOCOLS_NOTFOUND_006', message: '找不到' },
        { id: 'c', code: 'PROTOCOLS_DENIED_003', message: '验签不通过' },
      ],
    })).toEqual({ tone: 'danger', text: 'openplatform.inbound_webhooks.msg_replay_failed:{"count":2,"reasons":"找不到; 验签不通过"}' })
  })
})
