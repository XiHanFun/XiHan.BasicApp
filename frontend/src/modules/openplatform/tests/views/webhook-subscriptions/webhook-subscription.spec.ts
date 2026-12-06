import type { WebhookSubscriptionForm, WebhookSubscriptionRow } from '@/modules/openplatform/views/webhook-subscriptions/webhook-subscription'
import { describe, expect, it } from 'vitest'
import {
  emptyWebhookSubscriptionForm,
  eventTypeOptions,
  failuresText,
  isWebhookUrl,
  OWNER_CANDIDATE_LIMIT,
  renderEventTypes,
  statusLabel,
  statusOptions,
  statusTone,
  toCreateBody,
  toUpdateBody,
  toWebhookSubscriptionForm,
  useOwnerOptions,
  WEBHOOK_SUBSCRIPTION_QUERY,
  webhookSubscriptionProblems,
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
      {
        type: 'basicapp.identity.user-created',
        name: '用户已创建',
        package: 'identity',
        description: 'A user was created.',
      },
    ])).toEqual([
      { label: '用户已创建', value: 'basicapp.identity.user-created', description: 'basicapp.identity.user-created' },
    ])
  })

  it('事件列显示名称、主题进悬停提示；下线的事件照旧显示主题', () => {
    const catalog = [
      {
        type: 'basicapp.identity.user-created',
        name: '用户已创建',
        package: 'identity',
        description: 'A user was created.',
      },
    ]
    const cell = renderEventTypes([...ROW.eventTypes], catalog)
    expect(cell.type).toBe('span')
    expect(cell.children).toBe('用户已创建, basicapp.tenancy.tenant-created')
    expect(cell.props?.title).toBe('basicapp.identity.user-created\nbasicapp.tenancy.tenant-created')
    const loading = renderEventTypes([...ROW.eventTypes], [])
    expect(loading.children).toBe('basicapp.identity.user-created, basicapp.tenancy.tenant-created')
    expect(loading.props?.title).toBeUndefined()
  })
})

describe('出站订阅：所属账号', () => {
  const user = (id: string, userName: string) => ({
    id,
    userName,
    displayName: userName.toUpperCase(),
  })

  it('平台侧只检索平台的在用账号，运维支持成员不算；按登录名排序', async () => {
    const calls = stub(() => ({
      items: [
        user('u-1', 'ann'),
      ],
      total: 1,
      page: { index: 1, size: 50 },
    }))
    const owner = useOwnerOptions(() => true, () => null)
    await owner.search(' an ')
    expect(calls[0]).toEqual({
      method: 'POST',
      url: '/api/users:list',
      body: {
        page: { index: 1, size: OWNER_CANDIDATE_LIMIT },
        filters: [
          { field: 'homeTenantId', operator: 'eq', value: 'platform' },
          { field: 'isSupportMember', operator: 'eq', value: 'false' },
          { field: 'status', operator: 'eq', value: 'Active' },
        ],
        sorts: [
          { field: 'userName', descending: false },
        ],
        keyword: 'an',
      },
    })
    expect(owner.options.value).toEqual([
      { label: 'ANN', value: 'u-1', description: '@ann' },
    ])
    expect(owner.loading.value).toBe(false)
  })

  it('租户侧不限注册地；已选的账号留在候选里', async () => {
    let page = [
      user('u-1', 'ann'),
    ]
    const calls = stub(() => ({
      items: page,
      total: page.length,
      page: { index: 1, size: 50 },
    }))
    let selected: null | string = null
    const owner = useOwnerOptions(() => false, () => selected)
    await owner.search('')
    expect((calls[0]?.body as { filters: unknown[], keyword: unknown })).toMatchObject({
      filters: [
        { field: 'isSupportMember', operator: 'eq', value: 'false' },
        { field: 'status', operator: 'eq', value: 'Active' },
      ],
      keyword: null,
    })
    selected = 'u-1'
    page = [
      user('u-2', 'bob'),
    ]
    await owner.search('bob')
    expect(owner.options.value.map(option => option.value)).toEqual(['u-1', 'u-2'])
    owner.reset()
    expect(owner.options.value).toEqual([])
  })
})

/** 只留报了问题的字段 */
function problemsOf(value: WebhookSubscriptionForm) {
  return Object.fromEntries(Object.entries(webhookSubscriptionProblems(t, value)).filter(([, message]) => message))
}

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

  it('提交前查出全部问题：名称、地址、事件必填，阈值在范围内', () => {
    const form = emptyWebhookSubscriptionForm()
    expect(problemsOf(form)).toEqual({
      name: 'openplatform.webhook_subscriptions.msg_input_name',
      url: 'openplatform.webhook_subscriptions.msg_url_invalid',
      eventTypes: 'openplatform.webhook_subscriptions.msg_select_event_types',
    })
    form.name = '订单'
    form.url = 'https://a.example.com/hooks'
    expect(problemsOf(form)).toEqual({ eventTypes: 'openplatform.webhook_subscriptions.msg_select_event_types' })
    form.eventTypes = ['basicapp.identity.user-created']
    form.failureThreshold = 0
    expect(problemsOf(form)).toEqual({ failureThreshold: 'openplatform.webhook_subscriptions.msg_threshold_invalid:{"min":1,"max":1000}' })
    form.failureThreshold = null
    expect(Object.keys(problemsOf(form))).toEqual(['failureThreshold'])
    form.failureThreshold = 10
    form.url = 'ftp://a.example.com'
    expect(problemsOf(form)).toEqual({ url: 'openplatform.webhook_subscriptions.msg_url_invalid' })
    form.url = 'https://a.example.com/hooks'
    expect(problemsOf(form)).toEqual({})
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
    expect(toCreateBody({ ...form, userId: ROW.userId }).userId).toBe(ROW.userId)
    const edited = toWebhookSubscriptionForm(ROW)
    expect(edited).toMatchObject({
      id: ROW.id,
      successText: 'ok',
      isEnabled: false,
      userId: null,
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
