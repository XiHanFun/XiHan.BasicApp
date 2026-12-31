import type { TelegramRelayRuleForm, TelegramRelayRuleRow } from '@/modules/notification/views/telegram-relay-rules/telegram-relay-rule'
import { describe, expect, it } from 'vitest'
import {
  emptyTelegramRelayRuleForm,
  isSender,
  sendersLabel,
  TELEGRAM_RELAY_RULE_QUERY,
  telegramRelayRuleProblems,
  telegramRelayRuleResource,
  toCreateBody,
  toTelegramRelayRuleForm,
  toUpdateBody,
} from '@/modules/notification/views/telegram-relay-rules/telegram-relay-rule'
import { toPageRequest } from '~/contracts'
import { configureRequest } from '~/request'

function t(key: string, values?: Record<string, unknown>) {
  return values
    ? `${key} ${JSON.stringify(values)}`
    : key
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
      return new Response(JSON.stringify(responses[calls.length - 1] ?? {}), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as unknown as typeof fetch,
  })
  return calls
}

function form(patch: Partial<TelegramRelayRuleForm> = {}): TelegramRelayRuleForm {
  return {
    ...emptyTelegramRelayRuleForm(),
    botId: 'b1',
    sourceChatId: '-1001',
    targetChatId: '-1002',
    sourceSenders: ['ask_bot'],
    targetSenders: ['5003'],
    ...patch,
  }
}

/** 只留报了问题的字段 */
function problemsOf(value: TelegramRelayRuleForm) {
  return Object.fromEntries(Object.entries(telegramRelayRuleProblems(t, value)).filter(([, message]) => message))
}

const MESSAGE = 'notification.telegram_relay_rules.message'

const ROW: TelegramRelayRuleRow = {
  id: 'r1',
  botId: 'b1',
  botName: 'ops',
  sourceChatId: -1001234567890,
  sourceSenders: 'ask_bot,5001',
  pattern: null,
  targetChatId: -1009876543210,
  targetSenders: 'answer_bot',
  template: '/check {{text}}',
  waitMinutes: 10,
  notifyOnTimeout: true,
  acceptUnquoted: false,
  isEnabled: true,
  remark: null,
  createdAt: '2026-12-31T00:00:00Z',
  modifiedAt: null,
}

describe('群间中转：列表', () => {
  it('是否启用按 true / false 精确匹配，关键字单独带', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: {
        keyword: 'ask',
        isEnabled: 'true',
      },
    }, TELEGRAM_RELAY_RULE_QUERY)
    expect(request.keyword).toBe('ask')
    expect(request.filters).toEqual([
      { field: 'isEnabled', operator: 'eq', value: 'true' },
    ])
  })

  it('名单里的用户名带上 @，用户 ID 原样', () => {
    expect(sendersLabel('ask_bot,5001')).toBe('@ask_bot, 5001')
  })
})

describe('群间中转：校验', () => {
  it('用户名可以带 @，用户 ID 是正整数', () => {
    expect(['ask_bot', '@Ask_Bot', '5001'].map(isSender)).toEqual([true, true, true])
    expect([
      'ab',
      'a b_c',
      '1bot',
      '-1001',
      '0',
      '@',
      'https://t.me/ask_bot',
    ].some(isSender)).toBe(false)
  })

  it('机器人、两边的群与名单都必填', () => {
    expect(problemsOf(form())).toEqual({})
    expect(problemsOf(emptyTelegramRelayRuleForm())).toEqual({
      botId: `${MESSAGE}.select_bot`,
      sourceChatId: `${MESSAGE}.input_chat`,
      targetChatId: `${MESSAGE}.input_chat`,
      sourceSenders: `${MESSAGE}.input_senders`,
      targetSenders: `${MESSAGE}.input_senders`,
    })
  })

  it('群的 ID 是负整数，两边不能是同一个群', () => {
    expect(problemsOf(form({ sourceChatId: '1001', targetChatId: 'ops' }))).toEqual({
      sourceChatId: `${MESSAGE}.chat_invalid`,
      targetChatId: `${MESSAGE}.chat_invalid`,
    })
    expect(problemsOf(form({ targetChatId: ' -1001 ' }))).toEqual({ targetChatId: `${MESSAGE}.chats_same` })
  })

  it('名单指出第一个写错的，总长最多 500；写法不能空，等待时间是 1 到 1440 的整数', () => {
    expect(problemsOf(form({
      sourceSenders: ['ask_bot', 'a b', '?'],
    }))).toEqual({ sourceSenders: `${MESSAGE}.sender_invalid {"item":"a b"}` })
    expect(problemsOf(form({
      targetSenders: Array.from({ length: 60 }, (_, index) => `answer_${index + 100}`),
    }))).toEqual({ targetSenders: `${MESSAGE}.list_too_long {"max":500}` })
    expect(problemsOf(form({ template: '  ' }))).toEqual({ template: `${MESSAGE}.input_template` })
    for (const waitMinutes of [null, 0, 1441, 1.5])
      expect(problemsOf(form({ waitMinutes }))).toEqual({ waitMinutes: `${MESSAGE}.wait_minutes_invalid {"min":1,"max":1440}` })
  })
})

describe('群间中转：保存', () => {
  it('缺省原样转、等 5 分钟、没等到不提示、只认引用的回复；没填的写 null', () => {
    expect(toCreateBody(form({ pattern: ' ', remark: '' }))).toEqual({
      botId: 'b1',
      sourceChatId: -1001,
      sourceSenders: 'ask_bot',
      targetChatId: -1002,
      targetSenders: '5003',
      pattern: null,
      template: '{{text}}',
      waitMinutes: 5,
      notifyOnTimeout: false,
      acceptUnquoted: false,
      isEnabled: true,
      remark: null,
    })
  })

  it('回填后原样存回去', () => {
    const body = toUpdateBody({
      ...toTelegramRelayRuleForm(ROW),
      id: ROW.id,
    })
    // 机器人名称与两个时间由后端给，不提交
    expect({
      ...body,
      botName: ROW.botName,
      createdAt: ROW.createdAt,
      modifiedAt: ROW.modifiedAt,
    }).toEqual(ROW)
  })

  it('启停取最新一份，只改启用状态', async () => {
    const calls = stub({ ...ROW, waitMinutes: 30 }, ROW)
    await telegramRelayRuleResource().updateStatus?.('r1', false)
    expect(calls.map(call => `${call.method} ${call.url}`)).toEqual([
      'GET /api/telegram-relay-rules/r1',
      'PUT /api/telegram-relay-rules/r1',
    ])
    expect(calls[1]!.body).toMatchObject({ sourceChatId: -1001234567890, waitMinutes: 30, isEnabled: false })
  })

  it('删除被拒时抛出原因', async () => {
    stub({
      succeeded: [],
      failed: [
        { id: 'r1', code: 'NOTIFICATION_NOTFOUND_013', message: '不存在' },
      ],
    })
    await expect(telegramRelayRuleResource().remove?.('r1')).rejects.toThrow('不存在')
  })
})
