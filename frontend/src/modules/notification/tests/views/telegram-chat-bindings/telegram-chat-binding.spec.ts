import type { TelegramChatBindingForm, TelegramChatBindingRow } from '@/modules/notification/views/telegram-chat-bindings/telegram-chat-binding'
import { describe, expect, it } from 'vitest'
import {
  bindingDisplayStatus,
  bindingStatusLabel,
  bindingStatusTone,
  chatLabel,
  confirmBinding,
  emptyTelegramChatBindingForm,
  searchOwners,
  TELEGRAM_CHAT_BINDING_QUERY,
  telegramChatBindingProblems,
  telegramChatBindingResource,
  toCreateBody,
} from '@/modules/notification/views/telegram-chat-bindings/telegram-chat-binding'
import { toPageRequest } from '~/contracts'
import { configureRequest } from '~/request'
import { QueryOperator } from '~/types/contracts'

function t(key: string, values?: Record<string, unknown>) {
  return values
    ? `${key} ${JSON.stringify(values)}`
    : key
}

function json(status: number, body: object): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

function stub(...responses: object[]): { method: string, url: string, body: unknown }[] {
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
      return json(200, responses[calls.length - 1] ?? {})
    }) as unknown as typeof fetch,
  })
  return calls
}

const NOW = new Date('2026-11-30T08:00:00Z')

const ROW: TelegramChatBindingRow = {
  id: 'b1',
  botId: 'g1',
  botName: 'ops',
  ownerKind: 'identity.external-parties',
  ownerKindLabel: '外部主体',
  ownerKey: 'p1',
  ownerName: 'Contoso 上海',
  status: 'CodeIssued',
  codeExpiresAt: '2026-11-30T09:00:00Z',
  chatId: null,
  chatTitle: null,
  requestedBy: null,
  requestedAt: null,
  confirmedAt: null,
  remark: null,
  createdAt: '2026-11-30T07:00:00Z',
}

function form(patch: Partial<TelegramChatBindingForm> = {}): TelegramChatBindingForm {
  return {
    ...emptyTelegramChatBindingForm(),
    botId: 'g1',
    ownerKind: 'identity.external-parties',
    ownerKey: 'p1',
    ...patch,
  }
}

/** 只留报了问题的字段 */
function problemsOf(value: TelegramChatBindingForm) {
  return Object.fromEntries(Object.entries(telegramChatBindingProblems(t, value)).filter(([, message]) => message))
}

describe('群绑定：状态', () => {
  it('没用掉的绑定码过了到期时间单独算已过期，其余按后端状态', () => {
    expect(bindingDisplayStatus(ROW, NOW)).toBe('code_issued')
    expect(bindingDisplayStatus({ ...ROW, codeExpiresAt: '2026-11-30T08:00:00Z' }, NOW)).toBe('expired')
    expect(bindingDisplayStatus({ ...ROW, status: 'AwaitingConfirmation', codeExpiresAt: '2026-11-29T00:00:00Z' }, NOW)).toBe('awaiting')
    expect(bindingDisplayStatus({ ...ROW, status: 'Active', codeExpiresAt: '2026-11-29T00:00:00Z' }, NOW)).toBe('active')
    expect([
      bindingStatusTone('active'),
      bindingStatusTone('awaiting'),
      bindingStatusTone('code_issued'),
      bindingStatusTone('expired'),
    ]).toEqual([
      'success',
      'warning',
      'info',
      'neutral',
    ])
    expect(bindingStatusLabel(t, 'expired')).toBe('notification.telegram_chat_bindings.status.expired')
  })

  it('群：有名称时带上 chat ID，还没绑群为空', () => {
    expect(chatLabel(ROW)).toBe('')
    expect(chatLabel({ chatId: -1001234567890, chatTitle: 'Contoso Ops' })).toBe('Contoso Ops (-1001234567890)')
    expect(chatLabel({ chatId: -100100, chatTitle: null })).toBe('-100100')
  })

  it('状态可以多选', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: {
        keyword: 'contoso',
        status: ['CodeIssued', 'AwaitingConfirmation'],
      },
      conditionFilters: [
        {
          field: 'status',
          operator: QueryOperator.In,
          values: ['CodeIssued', 'AwaitingConfirmation'],
        },
      ],
      sorts: [
        { field: 'createdAt', order: 'desc' },
      ],
    }, TELEGRAM_CHAT_BINDING_QUERY)
    expect(request.filters).toEqual([
      { field: 'status', operator: 'in', value: 'CodeIssued,AwaitingConfirmation' },
    ])
    expect(request.keyword).toBe('contoso')
    expect(request.sorts).toEqual([
      { field: 'createdAt', descending: true },
    ])
  })
})

describe('群绑定：生成绑定码', () => {
  it('提交前要机器人、主体类型、主体，有效分钟数是 1 到 10080 的整数；没选类型时只报类型', () => {
    const minutesInvalid = 'notification.telegram_chat_bindings.message.valid_minutes_invalid {"min":1,"max":10080}'
    expect(problemsOf(form())).toEqual({})
    expect(problemsOf(form({ botId: null }))).toEqual({ botId: 'notification.telegram_chat_bindings.message.select_bot' })
    expect(problemsOf(form({ ownerKind: null, ownerKey: null }))).toEqual({ ownerKind: 'notification.telegram_chat_bindings.message.select_owner_kind' })
    expect(problemsOf(form({ ownerKey: null }))).toEqual({ ownerKey: 'notification.telegram_chat_bindings.message.select_owner' })
    expect(problemsOf(form({ validMinutes: null }))).toEqual({ validMinutes: minutesInvalid })
    expect(problemsOf(form({ validMinutes: 0 }))).toEqual({ validMinutes: minutesInvalid })
    expect(problemsOf(form({ validMinutes: 10081 }))).toEqual({ validMinutes: minutesInvalid })
    expect(problemsOf(form({ validMinutes: 1.5 }))).toEqual({ validMinutes: minutesInvalid })
    expect(problemsOf(form({ validMinutes: 10080 }))).toEqual({})
    expect(Object.keys(problemsOf(form({ botId: null, ownerKey: null, validMinutes: null })))).toEqual(['botId', 'ownerKey', 'validMinutes'])
  })

  it('缺省 60 分钟；备注空白写 null', () => {
    expect(emptyTelegramChatBindingForm().validMinutes).toBe(60)
    expect(toCreateBody(form({ remark: '  ' }))).toEqual({
      botId: 'g1',
      ownerKind: 'identity.external-parties',
      ownerKey: 'p1',
      validMinutes: 60,
      remark: null,
    })
  })

  it('主体候选按类型与关键字取，空关键字不带', async () => {
    const calls = stub({
      items: [
        { key: 'p1', label: 'Contoso 上海' },
      ],
    }, { items: [] })
    expect(await searchOwners('identity.external-parties', ' 上海 ')).toEqual([
      { label: 'Contoso 上海', value: 'p1' },
    ])
    expect(await searchOwners('identity.external-parties', '  ')).toEqual([])
    expect(calls[0]).toMatchObject({ method: 'GET', url: `/api/telegram-chat-bindings:owners?ownerKind=identity.external-parties&keyword=${encodeURIComponent('上海')}` })
    expect(calls[1]).toMatchObject({ method: 'GET', url: '/api/telegram-chat-bindings:owners?ownerKind=identity.external-parties' })
  })
})

describe('群绑定：确认与解绑', () => {
  it('确认与解绑都是批量形态，逐项拒绝时带着原因抛出', async () => {
    const calls = stub({
      succeeded: ['b1'],
      failed: [],
    }, {
      succeeded: [],
      failed: [
        { id: 'b1', code: 'NOTIFICATION_NOTFOUND_012', message: 'NOTIFICATION_NOTFOUND_012 的原因' },
      ],
    })
    await confirmBinding('b1')
    await expect(telegramChatBindingResource().remove!('b1')).rejects.toThrow('NOTIFICATION_NOTFOUND_012 的原因')
    expect(calls[0]).toMatchObject({
      method: 'POST',
      url: '/api/telegram-chat-bindings:confirm',
      body: {
        ids: ['b1'],
      },
    })
    expect(calls[1]).toMatchObject({ method: 'DELETE', url: '/api/telegram-chat-bindings?ids=b1' })
  })
})
