import type { McpServerDetail, McpServerForm } from '@/modules/ai/views/mcp-servers/use-mcp-servers'
import { describe, expect, it } from 'vitest'
import { emptyMcpServerForm, mcpServerProblems, mcpServersResource, needsParameterName, useMcpServerEditor } from '@/modules/ai/views/mcp-servers/use-mcp-servers'
import { configureRequest } from '~/request'

function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

function detail(extra: Partial<McpServerDetail> = {}): McpServerDetail {
  return {
    id: 's-1',
    code: 'weather',
    name: 'Weather',
    endpoint: 'https://mcp.example.com/mcp',
    authentication: 'Bearer',
    parameterName: null,
    hasSecret: true,
    timeoutSeconds: 30,
    allowTenants: false,
    status: 'Active',
    syncedAt: null,
    toolCount: 0,
    approvedToolCount: 0,
    order: 100,
    remark: null,
    concurrencyStamp: 'v1',
    createdAt: '2026-12-26T00:00:00Z',
    modifiedAt: null,
    ...extra,
  }
}

/** 只留报了问题的字段 */
function problemsOf(patch: Partial<McpServerForm>, saved: McpServerDetail | null = null) {
  return Object.fromEntries(Object.entries(mcpServerProblems(t, {
    ...emptyMcpServerForm(),
    code: 'weather',
    name: 'Weather',
    endpoint: 'https://mcp.example.com/mcp',
    secret: 'sk-1',
    ...patch,
  }, saved)).filter(([, message]) => message))
}

interface Call { method: string, url: string, body: unknown }

function record(respond: (call: Call) => { status?: number, body: object }): Call[] {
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
      const { status = 200, body } = respond(call)
      return new Response(JSON.stringify(body), {
        status,
        headers: {
          'Content-Type': status < 400
            ? 'application/json'
            : 'application/problem+json',
        },
      })
    }) as unknown as typeof fetch,
  })
  return calls
}

describe('mcpServerProblems', () => {
  it('编码、名称、地址与密钥必填，编码与地址按规则；编辑时编码不校验', () => {
    expect(problemsOf({})).toEqual({})
    expect(problemsOf({
      code: ' ',
      name: '',
      endpoint: '',
      secret: ' ',
    })).toEqual({
      code: 'common.messages.field_required{"field":"ai.mcp_servers.form_code"}',
      name: 'common.messages.field_required{"field":"ai.mcp_servers.form_name"}',
      endpoint: 'common.messages.field_required{"field":"ai.mcp_servers.form_endpoint"}',
      secret: 'common.messages.field_required{"field":"ai.mcp_servers.form_secret"}',
    })
    // 下划线留给「服务编码__工具名」的分隔
    expect(problemsOf({ code: 'my_weather' })).toEqual({ code: 'ai.mcp_servers.validate_code' })
    expect(problemsOf({
      code: 'a'.repeat(33),
    })).toEqual({ code: 'ai.mcp_servers.validate_code' })
    expect(problemsOf({ code: 'My Weather' }, detail())).toEqual({})
    for (const endpoint of ['/mcp', 'ftp://host/mcp', 'https://user:pass@host/mcp'])
      expect(problemsOf({ endpoint })).toEqual({ endpoint: 'ai.mcp_servers.validate_endpoint' })
  })

  it('放在自定义请求头或地址参数里才要名字', () => {
    expect(needsParameterName('Header')).toBe(true)
    expect(needsParameterName('Query')).toBe(true)
    expect(needsParameterName('Bearer')).toBe(false)
    expect(problemsOf({ authentication: 'Header', parameterName: ' ' })).toEqual({
      parameterName: 'common.messages.field_required{"field":"ai.mcp_servers.form_parameter_name"}',
    })
    expect(problemsOf({ authentication: 'Query', parameterName: 'a b' })).toEqual({ parameterName: 'ai.mcp_servers.validate_parameter_name' })
    expect(problemsOf({ authentication: 'Header', parameterName: 'X-API-Key' })).toEqual({})
  })

  it('密钥：能沿用原来的就可以留空，改了地址要重新填，不需要密钥时不看', () => {
    expect(problemsOf({ secret: '' }, detail())).toEqual({})
    expect(problemsOf({ secret: '' }, detail({ hasSecret: false }))).toEqual({
      secret: 'common.messages.field_required{"field":"ai.mcp_servers.form_secret"}',
    })
    expect(problemsOf({ secret: '', endpoint: 'https://other.example.com/mcp' }, detail())).toEqual({ secret: 'ai.mcp_servers.validate_secret_moved' })
    expect(problemsOf({ secret: '密钥' })).toEqual({ secret: 'ai.mcp_servers.validate_secret' })
    expect(problemsOf({ secret: '', authentication: 'None' })).toEqual({})
  })
})

describe('mcpServersResource', () => {
  it('删除的逐项失败抛出原因', async () => {
    const calls = record(() => ({
      body: {
        succeeded: [],
        failed: [
          { id: 's-1', code: 'AI_CONFLICT_109', message: '还有助手在用' },
        ],
      },
    }))
    await expect(mcpServersResource().remove!('s-1')).rejects.toThrow('还有助手在用')
    expect(calls[0]).toMatchObject({ method: 'DELETE', url: '/api/mcp-servers?ids=s-1' })
  })
})

describe('useMcpServerEditor', () => {
  it('新建：缺省 Bearer、不开放给租户；用不上的名字提交 null', async () => {
    const calls = record(() => ({
      status: 201,
      body: detail(),
    }))
    const editor = useMcpServerEditor()
    editor.startCreate()
    expect(editor.form).toMatchObject({ authentication: 'Bearer', allowTenants: false, timeoutSeconds: 30 })
    Object.assign(editor.form, {
      code: ' weather ',
      name: ' Weather ',
      endpoint: ' https://mcp.example.com/mcp ',
      parameterName: 'X-Old',
      secret: 'sk-1',
    })
    await editor.submit()
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/mcp-servers' })
    expect(calls[0]!.body).toMatchObject({
      code: 'weather',
      name: 'Weather',
      endpoint: 'https://mcp.example.com/mcp',
      parameterName: null,
      secret: 'sk-1',
      status: 'Active',
    })
    expect(editor.open.value).toBe(false)
  })

  it('编辑：密钥不回显，留空提交 null；编码与状态不发，带上并发戳', async () => {
    const calls = record(() => ({
      body: detail({ authentication: 'Query', parameterName: 'key' }),
    }))
    const editor = useMcpServerEditor()
    await editor.startEdit('s-1')
    expect(editor.form).toMatchObject({ code: 'weather', parameterName: 'key', secret: '' })
    await editor.submit()
    const put = calls.find(call => call.method === 'PUT')!
    expect(put.url).toBe('/api/mcp-servers/s-1')
    expect(put.body).toMatchObject({
      authentication: 'Query',
      parameterName: 'key',
      secret: null,
      concurrencyStamp: 'v1',
    })
    expect(put.body).not.toHaveProperty('code')
    expect(put.body).not.toHaveProperty('status')
  })

  it('改成不需要密钥时，填过的密钥不发；失败抛出、弹窗留着', async () => {
    const calls = record(call => call.method === 'GET'
      ? {
          body: detail(),
        }
      : {
          status: 409,
          body: { code: 'KERNEL_CONFLICT_001', status: 409, detail: 'changed' },
        })
    const editor = useMcpServerEditor()
    await editor.startEdit('s-1')
    editor.form.secret = 'sk-2'
    editor.form.authentication = 'None'
    await expect(editor.submit()).rejects.toThrow('changed')
    expect(calls.find(call => call.method === 'PUT')!.body).toMatchObject({ authentication: 'None', secret: null })
    expect(editor.open.value).toBe(true)
    expect(editor.submitting.value).toBe(false)
  })
})
