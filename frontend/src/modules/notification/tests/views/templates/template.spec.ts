import type { TemplateForm, TemplateRow } from '@/modules/notification/views/templates/template'
import { describe, expect, it } from 'vitest'
import { contentFormatLabel, templateChannelLabel } from '@/modules/notification/labels'
import { canOverrideTemplate, defaultContentFormat, emptyTemplateForm, isOwnTemplate, TEMPLATE_QUERY, templateProblems, templateResource, toCreateBody, toOverrideForm, toTemplateForm, toUpdateBody } from '@/modules/notification/views/templates/template'
import { toPageRequest } from '~/contracts'
import { configureRequest } from '~/request'
import { QueryOperator } from '~/types/contracts'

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

function form(patch: Partial<TemplateForm> = {}): TemplateForm {
  return {
    ...emptyTemplateForm(),
    code: 'email-login-code',
    name: '登录验证码',
    subject: '您的验证码',
    content: '验证码 {{ code }}',
    ...patch,
  }
}

/** 只留报了问题的字段 */
function problemsOf(value: TemplateForm) {
  return Object.fromEntries(Object.entries(templateProblems(t, value)).filter(([, message]) => message))
}

const ROW: TemplateRow = {
  id: 'tp1',
  isPlatform: false,
  code: 'sms-login-code',
  channel: 'Sms',
  name: '短信验证码',
  subject: null,
  content: '验证码 {{ code }}',
  contentFormat: 'Text',
  description: 'code=验证码',
  isEnabled: true,
  order: 10,
  remark: null,
  createdAt: '2026-10-29T00:00:00Z',
  modifiedAt: null,
}

describe('消息模板的列表筛选', () => {
  it('渠道与语言多选合成 in，是否启用按 true / false 精确匹配，编码可排序', () => {
    const request = toPageRequest({
      page: 1,
      pageSize: 20,
      filters: {
        keyword: ' login ',
        channel: ['Email'],
        language: ['ja-JP', 'de-DE'],
        isEnabled: 'true',
      },
      conditionFilters: [
        {
          field: 'channel',
          operator: QueryOperator.In,
          values: ['Email'],
        },
        {
          field: 'language',
          operator: QueryOperator.In,
          values: ['ja-JP', 'de-DE'],
        },
      ],
      sorts: [
        { field: 'code', order: 'asc' },
      ],
    }, TEMPLATE_QUERY)
    expect(request).toEqual({
      page: { index: 1, size: 20 },
      keyword: 'login',
      filters: [
        { field: 'channel', operator: 'in', value: 'Email' },
        { field: 'language', operator: 'in', value: 'ja-JP,de-DE' },
        { field: 'isEnabled', operator: 'eq', value: 'true' },
      ],
      sorts: [
        { field: 'code', descending: false },
      ],
    })
  })
})

describe('消息模板的表单', () => {
  it('提交前查出全部问题：新建时编码不合文法、名称或正文空白；编辑时不看编码', () => {
    expect(problemsOf(form())).toEqual({})
    expect(problemsOf(form({ code: '' }))).toEqual({ code: 'notification.templates.msg_code_invalid' })
    expect(problemsOf(form({ code: 'Auth Code' }))).toEqual({ code: 'notification.templates.msg_code_invalid' })
    expect(problemsOf(form({ name: ' ' }))).toEqual({ name: 'notification.templates.msg_name_required' })
    expect(problemsOf(form({ content: '  ' }))).toEqual({ content: 'notification.templates.msg_content_required' })
    expect(problemsOf(form({ id: 'tp1', code: '' }))).toEqual({})
    expect(Object.keys(problemsOf(form({ code: '', name: '', content: '' })))).toEqual(['code', 'name', 'content'])
  })

  it('邮件模板带主题；正文原样，空白写 null，排序缺省为 0', () => {
    expect(toCreateBody(form({
      code: ' email-login-code ',
      description: ' ',
      order: null,
      content: '  <p>{{ code }}</p>\n',
    }))).toEqual({
      code: 'email-login-code',
      channel: 'Email',
      language: 'zh-CN',
      name: '登录验证码',
      content: '  <p>{{ code }}</p>\n',
      contentFormat: 'Html',
      subject: '您的验证码',
      description: null,
      isEnabled: true,
      order: 0,
      remark: null,
    })
  })

  it('短信模板不带主题；修改不带编码与渠道', () => {
    const filled = toTemplateForm(ROW)
    expect(filled).toMatchObject({
      id: 'tp1',
      channel: 'Sms',
      subject: '',
      description: 'code=验证码',
      remark: '',
    })
    const body = toUpdateBody({
      ...filled,
      id: 'tp1',
      subject: '残留主题',
      contentFormat: 'Markdown',
    })
    expect(body).toEqual({
      id: 'tp1',
      name: '短信验证码',
      content: '验证码 {{ code }}',
      contentFormat: 'Markdown',
      subject: null,
      description: 'code=验证码',
      isEnabled: true,
      order: 10,
      remark: null,
    })
    expect(body).not.toHaveProperty('code')
    expect(body).not.toHaveProperty('channel')
    expect(body).not.toHaveProperty('language')
  })

  it('除站内通知外都带语言，新建缺省简体中文；覆盖平台模板时语言照旧', () => {
    expect((['Email', 'Sms', 'Bot'] as const).map(channel => toCreateBody(form({ channel })).language)).toEqual(['zh-CN', 'zh-CN', 'zh-CN'])
    expect((['Email', 'Sms', 'Bot'] as const).map(channel => toCreateBody(form({ channel, language: 'ja-JP' })).language)).toEqual(['ja-JP', 'ja-JP', 'ja-JP'])
    // 先选了语言再换成站内通知：选过的语言不带
    expect(toCreateBody(form({ channel: 'InApp', language: 'ja-JP' })).language).toBeNull()
    const platformRow: TemplateRow = {
      ...ROW,
      isPlatform: true,
      channel: 'Bot',
      language: 'en-US',
    }
    expect(toCreateBody(toOverrideForm(platformRow))).toMatchObject({ channel: 'Bot', language: 'en-US' })
  })

  it('站内通知带主题（通知标题），机器人与短信一样不带；四种渠道各有文案', () => {
    expect(toCreateBody(form({ channel: 'InApp', subject: '欢迎 {{ name }}' }))).toMatchObject({ channel: 'InApp', subject: '欢迎 {{ name }}' })
    expect(toCreateBody(form({ channel: 'Bot', subject: '残留主题' }))).toMatchObject({ channel: 'Bot', subject: null })
    expect((['InApp', 'Email', 'Sms', 'Bot'] as const).map(channel => templateChannelLabel(t, channel))).toEqual([
      'notification.messaging.channels.in_app',
      'notification.messaging.channels.email',
      'notification.messaging.channels.sms',
      'notification.messaging.channels.bot',
    ])
  })

  it('换渠道带出的正文格式：邮件 HTML、机器人 Markdown、短信与站内通知纯文本；编辑回填存下的', () => {
    const formats = (['Email', 'Bot', 'Sms', 'InApp'] as const).map(defaultContentFormat)
    expect(emptyTemplateForm().contentFormat).toBe('Html')
    expect(toTemplateForm({ ...ROW, contentFormat: 'Markdown' }).contentFormat).toBe('Markdown')
    expect(formats).toEqual(['Html', 'Markdown', 'Text', 'Text'])
    expect(formats.slice(0, 3).map(format => contentFormatLabel(t, format))).toEqual([
      'notification.notifications.format_html',
      'notification.notifications.format_markdown',
      'notification.notifications.format_text',
    ])
  })

  it('平台的模板租户只读、可覆盖：覆盖照平台那份预填成新建（不带 ID，编码与渠道照旧）', () => {
    const platformRow = { ...ROW, isPlatform: true, isEnabled: false }
    expect([
      isOwnTemplate(platformRow, false),
      canOverrideTemplate(platformRow, false),
    ]).toEqual([false, true])
    expect([
      isOwnTemplate(platformRow, true),
      canOverrideTemplate(platformRow, true),
    ]).toEqual([true, false])
    expect([
      isOwnTemplate(ROW, false),
      canOverrideTemplate(ROW, false),
    ]).toEqual([true, false])
    const override = toOverrideForm(platformRow)
    expect(override).toMatchObject({
      id: null,
      code: 'sms-login-code',
      channel: 'Sms',
      content: '验证码 {{ code }}',
      isEnabled: true,
    })
    expect(problemsOf(override)).toEqual({})
    expect(toCreateBody(override)).toMatchObject({ code: 'sms-login-code', channel: 'Sms', name: '短信验证码' })
  })

  it('启停取最新一份再整体修改；删除逐项拒绝时带着原因抛出', async () => {
    const calls = stub(ROW, { ...ROW, isEnabled: false }, {
      succeeded: [],
      failed: [
        { id: 'tp1', code: 'NOTIFICATION_NOTFOUND_003', message: 'NOTIFICATION_NOTFOUND_003 的原因' },
      ],
    })
    const resource = templateResource()
    await resource.updateStatus!('tp1', false)
    await expect(resource.remove!('tp1')).rejects.toThrow('NOTIFICATION_NOTFOUND_003 的原因')
    expect(calls[0]).toMatchObject({ method: 'GET', url: '/api/message-templates/tp1' })
    expect(calls[1]).toMatchObject({
      method: 'PUT',
      url: '/api/message-templates/tp1',
      body: {
        name: '短信验证码',
        content: '验证码 {{ code }}',
        isEnabled: false,
        order: 10,
      },
    })
    expect(calls[2]).toMatchObject({ method: 'DELETE', url: '/api/message-templates?ids=tp1' })
  })

  it('租户删平台的模板被逐项拒绝（NOTIFICATION_DENIED_002）时带着原因抛出', async () => {
    stub({
      succeeded: [],
      failed: [
        { id: 'tp1', code: 'NOTIFICATION_DENIED_002', message: 'NOTIFICATION_DENIED_002 的原因' },
      ],
    })
    await expect(templateResource().remove!('tp1')).rejects.toThrow('NOTIFICATION_DENIED_002 的原因')
  })
})
