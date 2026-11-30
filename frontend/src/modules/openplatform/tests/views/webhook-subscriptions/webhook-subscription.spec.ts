import type { WebhookSubscriptionRow } from '@/modules/openplatform/views/webhook-subscriptions/webhook-subscription'
import { describe, expect, it } from 'vitest'
import {
  emptyWebhookSubscriptionForm,
  eventTypeOptions,
  failuresText,
  findWebhookSubscriptionProblem,
  isWebhookUrl,
  statusLabel,
  statusOptions,
  statusTone,
  toCreateBody,
  toUpdateBody,
  toWebhookSubscriptionForm,
  WEBHOOK_SUBSCRIPTION_QUERY,
  webhookSubscriptionProblemMessage,
  webhookSubscriptionResource,
} from '@/modules/openplatform/views/webhook-subscriptions/webhook-subscription'
import { toPageRequest } from '~/contracts'
import { configureRequest } from '~/request'
import { QueryOperator } from '~/types/contracts'

/** 假翻译：键原样返回，带参数时拼上参数便于断言 */
function t(key: string, values?: Record<string, unknown>) {
  return values
    ? `${key}:${JSON.stringify(values)}`
    : key
}

function stub(respond: (url: string) => object): { method: string, url: string, body: unknown }[] {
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
      return new Response(JSON.stringify(respond(String(url))), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as unknown as typeof fetch,
  })
  return calls
}

const ROW: WebhookSubscriptionRow = {
  id: '019a0000-0000-7000-8000-000000000001',
  name: '订单系统',
  url: 'https://partner.example.com/hooks',
  eventTypes: ['basicapp.identity.user-created', 'basicapp.tenancy.tenant-created'],
  status: 'AutoDisabled',
  successText: 'ok',
  failureThreshold: 10,
  consecutiveFailures: 10,
  userId: '019a0000-0000-7000-8000-0000000000aa',
  userName: 'alice',
  autoDisabledAt: '2026-11-30T00:00:00Z',
  remark: null,
  createdAt: '2026-11-01T00:00:00Z',
  modifiedAt: null,
}

describe('出站订阅：列表与资源', () => {
  it('状态多选合成 in，事件类型精确匹配', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: { keyword: ' 订单 ', eventType: 'basicapp.identity.user-created' },
      conditionFilters: [
        {
          field: 'status',
          operator: QueryOperator.In,
          values: ['Enabled', 'AutoDisabled'],
        },
      ],
    }, WEBHOOK_SUBSCRIPTION_QUERY)
    expect(request.keyword).toBe('订单')
    expect(request.filters).toEqual([
      { field: 'status', operator: 'in', value: 'Enabled,AutoDisabled' },
      { field: 'eventType', operator: 'eq', value: 'basicapp.identity.user-created' },
    ])
  })

  it('分页走 webhook-subscriptions.list，删除按批量结果判定，启停走 set-status', async () => {
    const calls = stub((url) => {
      if (url.includes(':list')) {
        return {
          items: [ROW],
          total: 1,
          page: { index: 1, size: 20 },
        }
      }
      if (url.includes('?ids=')) {
        return {
          succeeded: [],
          failed: [
            { id: ROW.id, code: 'OPENPLATFORM_NOTFOUND_005', message: '订阅不存在' },
          ],
        }
      }
      return { ...ROW, status: 'Enabled' }
    })
    const resource = webhookSubscriptionResource()
    const result = await resource.page!({ page: 1, pageSize: 20, filters: {} })
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/webhook-subscriptions:list' })
    expect(result.items).toEqual([ROW])
    await resource.updateStatus!(ROW.id, true)
    expect(calls[1]).toEqual({
      method: 'POST',
      url: `/api/webhook-subscriptions/${ROW.id}:set-status`,
      body: { isEnabled: true },
    })
    await expect(resource.remove!(ROW.id)).rejects.toThrow('订阅不存在')
    expect(calls[2]).toMatchObject({ method: 'DELETE', url: `/api/webhook-subscriptions?ids=${ROW.id}` })
  })
})

describe('出站订阅：展示', () => {
  it('状态有文案与配色，选项按契约的值集', () => {
    expect(statusLabel(t, 'AutoDisabled')).toBe('openplatform.webhook_subscriptions.statuses.auto_disabled')
    expect([
      statusTone('Enabled'),
      statusTone('Disabled'),
      statusTone('AutoDisabled'),
    ]).toEqual(['success', 'neutral', 'danger'])
    expect(statusOptions(t).map(option => option.value)).toEqual(['Enabled', 'Disabled', 'AutoDisabled'])
  })

  it('连续失败与阈值、事件选项', () => {
    expect(failuresText(ROW)).toBe('10 / 10')
    expect(eventTypeOptions([
      { type: 'basicapp.identity.user-created', package: 'identity', description: 'A user was created.' },
    ])).toEqual([
      { label: 'basicapp.identity.user-created', value: 'basicapp.identity.user-created' },
    ])
  })
})

describe('出站订阅：表单', () => {
  it('推送地址只收 http / https 的完整地址，不带用户信息与片段', () => {
    expect(isWebhookUrl('https://a.example.com/hooks?x=1')).toBe(true)
    expect(isWebhookUrl(' http://10.0.0.1:8080/hooks ')).toBe(true)
    expect([
      '',
      'ftp://a.example.com',
      'a.example.com/hooks',
      'https://user:pass@a.example.com',
      'https://a.example.com/hooks#top',
    ].some(isWebhookUrl)).toBe(false)
  })

  it('按名称、地址、事件、阈值的顺序报第一处问题', () => {
    const form = emptyWebhookSubscriptionForm()
    expect(findWebhookSubscriptionProblem(form)).toBe('name')
    form.name = '订单'
    expect(findWebhookSubscriptionProblem(form)).toBe('url')
    form.url = 'https://a.example.com/hooks'
    expect(findWebhookSubscriptionProblem(form)).toBe('event_types')
    form.eventTypes = ['basicapp.identity.user-created']
    form.failureThreshold = 0
    expect(findWebhookSubscriptionProblem(form)).toBe('failure_threshold')
    form.failureThreshold = 10
    expect(findWebhookSubscriptionProblem(form)).toBeNull()
    expect(webhookSubscriptionProblemMessage(t, 'failure_threshold')).toBe('openplatform.webhook_subscriptions.msg_threshold_invalid:{"min":1,"max":1000}')
  })

  it('新建带启用开关、所属账号留空；编辑不带启停，空白的约定文本与备注写 null', () => {
    const form = {
      ...emptyWebhookSubscriptionForm(),
      name: ' 订单 ',
      url: ' https://a.example.com/hooks ',
      eventTypes: ['basicapp.identity.user-created'],
      successText: '  ',
      isEnabled: false,
      remark: ' 备注 ',
    }
    expect(toCreateBody(form)).toEqual({
      name: '订单',
      url: 'https://a.example.com/hooks',
      eventTypes: ['basicapp.identity.user-created'],
      successText: null,
      failureThreshold: 10,
      isEnabled: false,
      userId: null,
      remark: '备注',
    })
    const edited = toWebhookSubscriptionForm(ROW)
    expect(edited).toMatchObject({
      id: ROW.id,
      successText: 'ok',
      isEnabled: false,
      remark: '',
    })
    expect(toUpdateBody({ ...edited, id: ROW.id })).toEqual({
      id: ROW.id,
      name: '订单系统',
      url: 'https://partner.example.com/hooks',
      eventTypes: ['basicapp.identity.user-created', 'basicapp.tenancy.tenant-created'],
      successText: 'ok',
      failureThreshold: 10,
      userId: null,
      remark: null,
    })
  })
})
