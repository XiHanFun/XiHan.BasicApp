import type { AssistantForm } from '@/modules/ai/views/assistants/use-assistants'
import { describe, expect, it } from 'vitest'
import { assistantProblems, assistantsResource, emptyAssistantForm, mixesInternalAndExternal, toolOptionLabel, useAssistantEditor } from '@/modules/ai/views/assistants/use-assistants'
import { configureRequest } from '~/request'

function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

/** 只留报了问题的字段 */
function problemsOf(patch: Partial<AssistantForm>, isEdit: boolean) {
  return Object.fromEntries(Object.entries(assistantProblems(t, {
    ...emptyAssistantForm(),
    ...patch,
  }, isEdit)).filter(([, message]) => message))
}

function json(status: number, body: object, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType },
  })
}

function detail(extra: Record<string, unknown> = {}) {
  return {
    id: 'a-1',
    code: 'doc-helper',
    name: 'Docs',
    avatar: null,
    description: null,
    greeting: null,
    promptCode: null,
    providerCode: null,
    enableKnowledge: true,
    knowledgeProviderCode: null,
    knowledgeTopK: 5,
    historyRounds: 10,
    tools: ['users_list'],
    isDefault: false,
    status: 'Active',
    order: 100,
    remark: null,
    concurrencyStamp: 's1',
    createdAt: '2026-11-04T00:00:00Z',
    modifiedAt: null,
    ...extra,
  }
}

interface Call { method: string, url: string, body: unknown }

function record(respond: (call: Call) => Response): Call[] {
  const calls: Call[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      const call = {
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      }
      calls.push(call)
      return respond(call)
    }) as unknown as typeof fetch,
  })
  return calls
}

describe('assistantsResource', () => {
  it('状态多选合成 in，关键字原样下发', async () => {
    const calls = record(() => json(200, {
      items: [],
      total: 0,
      page: { index: 1, size: 20 },
    }))
    await assistantsResource().page!({
      page: 1,
      pageSize: 20,
      filters: { keyword: ' doc ' },
      conditionFilters: [
        {
          field: 'status',
          operator: 3000,
          values: ['Disabled'],
        },
      ],
      sorts: [],
    } as never)
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/ai-assistants:list' })
    expect(calls[0]!.body).toMatchObject({
      keyword: 'doc',
      filters: [
        { field: 'status', operator: 'in', value: 'Disabled' },
      ],
    })
  })

  it('批量删除逐项调用，逐项失败抛出码', async () => {
    const calls = record(() => json(200, {
      succeeded: [],
      failed: [
        { id: 'x-1', code: 'AI_NOTFOUND_104', message: 'AI_NOTFOUND_104 的原因' },
      ],
    }))
    await expect(assistantsResource().remove!('x-1')).rejects.toThrow('AI_NOTFOUND_104 的原因')
    expect(calls[0]).toMatchObject({ method: 'DELETE', url: '/api/ai-assistants?ids=x-1' })
    record(() => json(200, {
      succeeded: ['x-2'],
      failed: [],
    }))
    await expect(assistantsResource().remove!('x-2')).resolves.toBeUndefined()
  })
})

describe('useAssistantEditor', () => {
  it('新建带编码与状态，空白的可选项发 null，带上缺省值', async () => {
    const calls = record(() => json(201, detail()))
    const editor = useAssistantEditor(t)
    editor.startCreate()
    expect(editor.form).toMatchObject({
      enableKnowledge: true,
      knowledgeTopK: 5,
      historyRounds: 10,
      order: 100,
      status: 'Active',
    })
    editor.form.code = ' doc-helper '
    editor.form.name = ' Docs '
    editor.form.providerCode = '  '
    await editor.submit()
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/ai-assistants' })
    expect(calls[0]!.body).toMatchObject({
      code: 'doc-helper',
      name: 'Docs',
      status: 'Active',
      providerCode: null,
      tools: [],
    })
    expect(editor.open.value).toBe(false)
  })

  it('编辑先取详情；编码与状态不发，带上读到的并发戳', async () => {
    const calls = record(call => json(200, call.method === 'GET'
      ? detail()
      : detail({ concurrencyStamp: 's2' })))
    const editor = useAssistantEditor(t)
    await editor.startEdit('a-1')
    expect(editor.isEdit.value).toBe(true)
    expect(editor.form).toMatchObject({
      code: 'doc-helper',
      tools: ['users_list'],
    })
    editor.form.name = 'Renamed'
    await editor.submit()
    const put = calls.find(c => c.method === 'PUT')!
    expect(put.url).toBe('/api/ai-assistants/a-1')
    expect(put.body).toMatchObject({
      name: 'Renamed',
      concurrencyStamp: 's1',
      tools: ['users_list'],
    })
    expect(put.body).not.toHaveProperty('code')
    expect(put.body).not.toHaveProperty('status')
  })

  it('工具目录给出可选项与知识库能否使用；已勾选而目录里没有的工具留着可见并标出来', async () => {
    record(call => call.url.endsWith(':tools')
      ? json(200, {
          items: [
            { name: 'users_list', description: 'List users' },
            { name: 'bare', description: null },
          ],
          knowledgeAvailable: false,
        })
      : json(200, detail({
          tools: ['users_list', 'gone_tool'],
        })))
    const editor = useAssistantEditor(t)
    // 目录还没取回来，先不说不可用
    await editor.startEdit('a-1')
    expect(editor.toolOptions.value).toEqual([
      { value: 'users_list', label: 'users_list' },
      { value: 'gone_tool', label: 'gone_tool' },
    ])
    await editor.loadTools()
    expect(editor.knowledgeAvailable.value).toBe(false)
    expect(editor.toolOptions.value).toEqual([
      { value: 'users_list', label: 'users_list - List users' },
      { value: 'bare', label: 'bare' },
      { value: 'gone_tool', label: 'ai.assistants.tool_unavailable{"name":"gone_tool"}' },
    ])
  })

  it('后端的失败原样抛出由页面提示，弹窗留着', async () => {
    record(() => json(400, {
      code: 'KERNEL_VALIDATION_003',
      status: 400,
      detail: 'bad',
      errors: {
        name: ['blank'],
      },
    }, 'application/problem+json'))
    const editor = useAssistantEditor(t)
    editor.startCreate()
    await expect(editor.submit()).rejects.toThrow('bad')
    expect(editor.open.value).toBe(true)
    expect(editor.submitting.value).toBe(false)

    record(() => json(409, { code: 'AI_CONFLICT_105', status: 409, detail: 'taken' }, 'application/problem+json'))
    await expect(editor.submit()).rejects.toThrow('taken')
    expect(editor.open.value).toBe(true)
  })
})

describe('toolOptionLabel', () => {
  it('外部工具写成「服务 · 工具」，说明只留第一行的开头；自带的写全', () => {
    const external = { name: 'weather__get_forecast', server: '天气', remoteName: 'get_forecast' }
    expect(toolOptionLabel({ ...external, description: ' 查天气\n第二行 ' })).toBe('天气 · get_forecast - 查天气')
    expect(toolOptionLabel({
      ...external,
      description: 'x'.repeat(61),
    })).toBe(`天气 · get_forecast - ${'x'.repeat(60)}…`)
    expect(toolOptionLabel({ ...external, description: null })).toBe('天气 · get_forecast')
    expect(toolOptionLabel({
      name: 'users_list',
      description: 'x'.repeat(61),
    })).toBe(`users_list - ${'x'.repeat(61)}`)
  })
})

describe('mixesInternalAndExternal', () => {
  it('外部工具与知识库或自带工具同在时提醒', () => {
    expect(mixesInternalAndExternal({
      enableKnowledge: true,
      tools: ['weather__get_forecast'],
    })).toBe(true)
    expect(mixesInternalAndExternal({
      enableKnowledge: false,
      tools: ['weather__get_forecast', 'users_list'],
    })).toBe(true)
    expect(mixesInternalAndExternal({
      enableKnowledge: false,
      tools: ['weather__get_forecast'],
    })).toBe(false)
    expect(mixesInternalAndExternal({
      enableKnowledge: true,
      tools: ['users_list'],
    })).toBe(false)
  })
})

describe('assistantProblems', () => {
  it('新建时编码与名称必填、编码不能含空白；编辑时编码不校验', () => {
    expect(problemsOf({ code: 'doc-helper', name: 'Docs' }, false)).toEqual({})
    expect(problemsOf({ code: ' ', name: '' }, false)).toEqual({
      code: 'common.messages.field_required{"field":"ai.assistants.form_code"}',
      name: 'common.messages.field_required{"field":"ai.assistants.form_name"}',
    })
    expect(problemsOf({ code: 'doc helper', name: 'Docs' }, false)).toEqual({ code: 'ai.assistants.validate_code' })
    expect(problemsOf({ code: 'doc helper', name: 'Docs' }, true)).toEqual({})
  })
})
