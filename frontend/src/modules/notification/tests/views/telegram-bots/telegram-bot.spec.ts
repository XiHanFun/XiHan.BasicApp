import type { TelegramBotCommand, TelegramBotForm, TelegramBotRow } from '@/modules/notification/views/telegram-bots/telegram-bot'
import { describe, expect, it } from 'vitest'
import { commandOptions, emptyTelegramBotForm, isChatId, TELEGRAM_BOT_QUERY, telegramBotProblems, telegramBotResource, toCreateBody, toMainCommands, toTelegramBotForm, toUpdateBody } from '@/modules/notification/views/telegram-bots/telegram-bot'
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

const COMMANDS: TelegramBotCommand[] = [
  {
    name: 'start',
    aliases: [],
    description: '开始使用',
    adminOnly: false,
  },
  {
    name: 'help',
    aliases: ['h'],
    description: '查看命令',
    adminOnly: false,
  },
  {
    name: 'close_day',
    aliases: ['cd', 'eod'],
    description: null,
    adminOnly: true,
  },
]

describe('平台托管的 Telegram 机器人：清单字段', () => {
  it('用户与会话 ID 是 64 位整数，可为负（与后端 long.TryParse 一致）', () => {
    for (const valid of [
      '123456789',
      '-1001234567890',
      '+5',
      '-9223372036854775808',
      '9223372036854775807',
    ])
      expect(isChatId(valid)).toBe(true)
    for (const invalid of [
      '',
      '9223372036854775808',
      '12a',
      '1.5',
      '1 2',
      '@channel',
    ])
      expect(isChatId(invalid)).toBe(false)
  })

  it('命令选项只列主命令，别名单独作附注，说明带上仅管理员；没有哪个包登记的已选命令也列出来', () => {
    expect(commandOptions(t, COMMANDS, ['help', 'gone'])).toEqual([
      {
        value: 'start',
        label: '/start',
        hint: '',
        description: '开始使用',
      },
      {
        value: 'help',
        label: '/help',
        hint: 'notification.telegram_bots.form.command_aliases',
        description: '查看命令',
      },
      {
        value: 'close_day',
        label: '/close_day',
        hint: 'notification.telegram_bots.form.command_aliases',
        description: 'notification.telegram_bots.form.command_admin_only',
      },
      {
        value: 'gone',
        label: '/gone',
        hint: '',
        description: 'notification.telegram_bots.form.command_unavailable',
      },
    ])
  })

  it('命令清单还没取到时，已选的照样有选项，不说它不存在', () => {
    expect(commandOptions(t, null, ['help'])).toEqual([
      {
        value: 'help',
        label: '/help',
        hint: '',
        description: '',
      },
    ])
  })

  it('白名单里存的别名按主命令显示并去重，清单还没取到时原样', () => {
    expect(toMainCommands(COMMANDS, ['h', 'help', 'eod', 'gone'])).toEqual(['help', 'close_day', 'gone'])
    expect(toMainCommands(null, ['h'])).toEqual(['h'])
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
    for (const field of ['adminUsers', 'allowedGroupChatIds', 'broadcastChatIds'] as const) {
      expect(problemsOf(form({
        [field]: ['-1001234567890', '@channel'],
      }))).toEqual({ [field]: 'notification.telegram_bots.message.id_invalid' })
    }
    expect(Object.keys(problemsOf(form({
      name: '',
      token: '',
      broadcastChatIds: ['@channel'],
    })))).toEqual(['name', 'token', 'broadcastChatIds'])
  })

  it('一份清单拼起来不能超过后端的 500 个字符', () => {
    // 每个 14 个字符，加上逗号：33 个是 494，34 个是 509
    const ids = (count: number) => Array.from({ length: count }, (_, index) => `-${1001234567800 + index}`)
    expect(problemsOf(form({
      broadcastChatIds: ids(33),
    }))).toEqual({})
    expect(problemsOf(form({
      broadcastChatIds: ids(34),
    }))).toEqual({ broadcastChatIds: 'notification.telegram_bots.message.list_too_long' })
    expect(problemsOf(form({
      allowedCommands: Array.from({ length: 20 }, (_, index) => `${'a'.repeat(28)}_${index}`),
    }))).toEqual({ allowedCommands: 'notification.telegram_bots.message.list_too_long' })
  })

  it('新建带上令牌、清单拼成逗号串、没有写 null；编辑回填不带令牌，修改时令牌留空写 null 即保留', () => {
    expect(toCreateBody(form({
      token: ` ${TOKEN} `,
      allowedCommands: ['start', 'help'],
    }))).toEqual({
      name: 'ops',
      token: TOKEN,
      adminUsers: null,
      allowedGroupChatIds: null,
      allowedCommands: 'start,help',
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
      adminUsers: ['123456789'],
      allowedCommands: ['start', 'help'],
      broadcastChatIds: ['-1001234567890', '-1009876543210'],
      language: 'en-US',
      enableFallbackReply: true,
      enableTranslation: true,
      remark: '',
    })
    expect(toUpdateBody({ ...filled, id: 'g1' })).toMatchObject({
      id: 'g1',
      enableTranslation: true,
      token: null,
      broadcastChatIds: '-1001234567890,-1009876543210',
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
