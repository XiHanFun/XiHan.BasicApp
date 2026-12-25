import type { TelegramBotForm, TelegramBotRow } from '@/modules/notification/views/telegram-bots/telegram-bot'
import { describe, expect, it } from 'vitest'
import { emptyTelegramBotForm, isCommandList, isIdList, TELEGRAM_BOT_QUERY, telegramBotProblems, telegramBotResource, toCreateBody, toTelegramBotForm, toUpdateBody } from '@/modules/notification/views/telegram-bots/telegram-bot'
import { toPageRequest } from '~/contracts'
import { configureRequest } from '~/request'

const t = (key: string) => key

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

const TOKEN = '123456789:AAEhBP0av28cdef_ghij-klmn'

function form(patch: Partial<TelegramBotForm> = {}): TelegramBotForm {
  return {
    ...emptyTelegramBotForm(),
    name: 'ops',
    token: TOKEN,
    ...patch,
  }
}

/** 只留报了问题的字段 */
function problemsOf(value: TelegramBotForm) {
  return Object.fromEntries(Object.entries(telegramBotProblems(t, value)).filter(([, message]) => message))
}

const ROW: TelegramBotRow = {
  id: 'g1',
  name: 'ops',
  hasToken: true,
  adminUsers: '123456789',
  allowedGroupChatIds: '-1001234567890',
  allowedCommands: 'start,help',
  enableFallbackReply: true,
  enableTranslation: true,
  broadcastChatIds: '-1001234567890,-1009876543210',
  language: 'en-US',
  isEnabled: true,
  order: 0,
  remark: null,
  createdAt: '2026-10-29T00:00:00Z',
  modifiedAt: null,
}

describe('平台托管的 Telegram 机器人：列表筛选', () => {
  it('是否启用、是否兜底回复与是否群内互译都按 true / false 精确匹配', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: {
        keyword: 'ops',
        isEnabled: 'true',
        enableFallbackReply: 'false',
        enableTranslation: 'true',
      },
      conditionFilters: [],
      sorts: [
        { field: 'name', order: 'asc' },
      ],
    }, TELEGRAM_BOT_QUERY)
    expect(request.filters).toEqual([
      { field: 'isEnabled', operator: 'eq', value: 'true' },
      { field: 'enableFallbackReply', operator: 'eq', value: 'false' },
      { field: 'enableTranslation', operator: 'eq', value: 'true' },
    ])
    expect(request.keyword).toBe('ops')
    expect(request.sorts).toEqual([
      { field: 'name', descending: false },
    ])
  })
})

describe('平台托管的 Telegram 机器人：清单字段', () => {
  it('管理员、群组白名单与广播群：逗号分隔的 64 位整数，可为负、可带空白与空项（与后端 long.TryParse 一致）', () => {
    expect(isIdList('')).toBe(true)
    expect(isIdList('123456789, -1001234567890')).toBe(true)
    expect(isIdList('1,,2, ')).toBe(true)
    expect(isIdList('+5')).toBe(true)
    expect(isIdList('-9223372036854775808,9223372036854775807')).toBe(true)
    expect(isIdList('9223372036854775808')).toBe(false)
    expect(isIdList('12a')).toBe(false)
    expect(isIdList('1.5')).toBe(false)
    expect(isIdList('1 2')).toBe(false)
  })

  it('命令白名单：去掉开头的 / 并转小写后只含小写字母、数字与下划线，最长 32', () => {
    expect(isCommandList('')).toBe(true)
    expect(isCommandList('/start, /help')).toBe(true)
    expect(isCommandList('START,my_cmd2')).toBe(true)
    expect(isCommandList(`/${'a'.repeat(32)}`)).toBe(true)
    expect(isCommandList('a'.repeat(33))).toBe(false)
    expect(isCommandList('my-cmd')).toBe(false)
    expect(isCommandList('/')).toBe(false)
    expect(isCommandList('命令')).toBe(false)
  })
})

describe('平台托管的 Telegram 机器人：表单', () => {
  it('提交前查出全部问题：名称必填；新建要令牌，填了就要合规；编辑留空即保留', () => {
    expect(problemsOf(form())).toEqual({})
    expect(problemsOf(form({ name: ' ' }))).toEqual({ name: 'notification.telegram_bots.message.input_bot_name' })
    expect(problemsOf(form({ token: ' ' }))).toEqual({ token: 'notification.telegram_bots.message.input_token' })
    expect(problemsOf(form({ token: '123:short' }))).toEqual({ token: 'notification.telegram_bots.message.token_invalid' })
    expect(problemsOf(form({ id: 'g1', token: '' }))).toEqual({})
    expect(problemsOf(form({ id: 'g1', token: 'abc' }))).toEqual({ token: 'notification.telegram_bots.message.token_invalid' })
    expect(problemsOf(form({ adminUsers: 'alice' }))).toEqual({ adminUsers: 'notification.telegram_bots.message.admin_users_invalid' })
    expect(problemsOf(form({ allowedGroupChatIds: '-100x' }))).toEqual({ allowedGroupChatIds: 'notification.telegram_bots.message.group_chat_ids_invalid' })
    expect(problemsOf(form({ allowedCommands: '/start,/a-b' }))).toEqual({ allowedCommands: 'notification.telegram_bots.message.commands_invalid' })
    expect(problemsOf(form({ broadcastChatIds: '@channel' }))).toEqual({ broadcastChatIds: 'notification.telegram_bots.message.broadcast_chat_ids_invalid' })
    expect(Object.keys(problemsOf(form({ name: '', token: '', broadcastChatIds: '@channel' })))).toEqual(['name', 'token', 'broadcastChatIds'])
  })

  it('新建带上令牌、空白写 null；编辑回填不带令牌，修改时令牌留空写 null 即保留', () => {
    expect(toCreateBody(form({ token: ` ${TOKEN} `, allowedCommands: ' /start ', broadcastChatIds: ' ' }))).toEqual({
      name: 'ops',
      token: TOKEN,
      adminUsers: null,
      allowedGroupChatIds: null,
      allowedCommands: '/start',
      enableFallbackReply: false,
      enableTranslation: false,
      broadcastChatIds: null,
      language: 'zh-CN',
      isEnabled: true,
      order: 100,
      remark: null,
    })
    const filled = toTelegramBotForm(ROW)
    expect(filled).toMatchObject({
      id: 'g1',
      token: '',
      broadcastChatIds: '-1001234567890,-1009876543210',
      language: 'en-US',
      enableFallbackReply: true,
      enableTranslation: true,
      remark: '',
    })
    expect(toUpdateBody({ ...filled, id: 'g1' })).toMatchObject({
      id: 'g1',
      enableTranslation: true,
      token: null,
      allowedCommands: 'start,help',
      language: 'en-US',
      remark: null,
    })
  })

  it('启停取最新一份再整体修改（不带令牌）；删除逐项拒绝时带着原因抛出', async () => {
    const calls = stub(ROW, ROW, {
      succeeded: [],
      failed: [
        { id: 'g1', code: 'NOTIFICATION_NOTFOUND_009', message: 'NOTIFICATION_NOTFOUND_009 的原因' },
      ],
    })
    const resource = telegramBotResource()
    await resource.updateStatus!('g1', false)
    await expect(resource.remove!('g1')).rejects.toThrow('NOTIFICATION_NOTFOUND_009 的原因')
    expect(calls[0]).toMatchObject({ method: 'GET', url: '/api/telegram-bots/g1' })
    expect(calls[1]).toMatchObject({
      method: 'PUT',
      url: '/api/telegram-bots/g1',
      body: { isEnabled: false, token: null, broadcastChatIds: '-1001234567890,-1009876543210' },
    })
    expect(calls[2]).toMatchObject({ method: 'DELETE', url: '/api/telegram-bots?ids=g1' })
  })
})
