import type { McpServerRow } from '@/modules/ai/views/mcp-servers/use-mcp-servers'
import type { McpToolRow } from '@/modules/ai/views/mcp-servers/use-mcp-tools'
import { describe, expect, it, vi } from 'vitest'
import { pickApprovals, useMcpTools } from '@/modules/ai/views/mcp-servers/use-mcp-tools'
import { configureRequest } from '~/request'

const server = { id: 's-1', name: 'Weather', syncedAt: null } as McpServerRow

function tool(id: string, extra: Partial<McpToolRow> = {}): McpToolRow {
  return {
    id,
    serverId: 's-1',
    name: `weather__${id}`,
    remoteName: id,
    description: null,
    inputSchema: '{}',
    isReadOnly: true,
    isApproved: false,
    concurrencyStamp: `v-${id}`,
    ...extra,
  }
}

interface Call { url: string, body: Record<string, unknown> }

/** 按地址应答；能返回 Promise，用来摆布先后 */
function record(respond: (call: Call) => object | Promise<object>): Call[] {
  const calls: Call[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      const call = {
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : {},
      }
      calls.push(call)
      return new Response(JSON.stringify(await respond(call)), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as unknown as typeof fetch,
  })
  return calls
}

function pageOf(...items: McpToolRow[]) {
  return {
    items,
    total: 45,
    page: { index: 1, size: 20 },
  }
}

describe('useMcpTools', () => {
  it('只取这个服务的工具；换页带页码，换关键字回到第一页，勾选随之清掉', async () => {
    const calls = record(() => pageOf(tool('a')))
    const state = useMcpTools()
    await state.show(server)
    expect(calls[0]).toMatchObject({
      url: '/api/mcp-tools:list',
      body: {
        page: { index: 1, size: 20 },
        keyword: null,
        filters: [
          { field: 'serverId', operator: 'eq', value: 's-1' },
        ],
      },
    })
    expect(state.total.value).toBe(45)
    state.checked.value = ['a']
    await state.goTo(3)
    expect(calls[1]!.body.page).toEqual({ index: 3, size: 20 })
    expect(state.checked.value).toEqual([])
    state.keyword.value = ' rain '
    await state.restart()
    expect(calls[2]!.body).toMatchObject({
      page: { index: 1, size: 20 },
      keyword: 'rain',
    })
  })

  it('先发的后到时不盖掉新的', async () => {
    const waiting: ((value: object) => void)[] = []
    record(() => new Promise<object>(resolve => waiting.push(resolve)))
    const state = useMcpTools()
    const first = state.show(server)
    const second = state.goTo(2)
    await vi.waitFor(() => expect(waiting).toHaveLength(2))
    waiting[1]!(pageOf(tool('new')))
    await second
    waiting[0]!(pageOf(tool('old')))
    await first
    expect(state.tools.value.map(row => row.id)).toEqual(['new'])
    expect(state.loading.value).toBe(false)
  })

  it('拉到了就重取服务与第一页；对方不通时原样留着', async () => {
    let success = true
    const calls = record((call) => {
      if (call.url.endsWith(':sync')) {
        return {
          success,
          message: 'refused',
          added: 1,
          changed: 0,
          removed: 0,
          skipped: 0,
        }
      }
      return call.url.endsWith('/mcp-servers/s-1')
        ? { ...server, syncedAt: '2026-12-26T00:00:00Z' }
        : pageOf(tool('a'))
    })
    const state = useMcpTools()
    await state.show(server)
    await state.sync()
    expect(state.server.value?.syncedAt).toBe('2026-12-26T00:00:00Z')
    expect(calls.map(call => call.url)).toEqual([
      '/api/mcp-tools:list',
      '/api/mcp-servers/s-1:sync',
      '/api/mcp-servers/s-1',
      '/api/mcp-tools:list',
    ])
    success = false
    expect((await state.sync())?.message).toBe('refused')
    expect(calls).toHaveLength(5)
    expect(state.working.value).toBe(false)
  })

  it('放行带上看到的并发戳；有一个不成就抛出原因，仍重取当前页', async () => {
    const calls = record(call => call.url.endsWith(':set-approval')
      ? {
          succeeded: ['a'],
          failed: [
            { id: 'b', code: 'AI_CONFLICT_110', message: '工具已经变了' },
          ],
        }
      : pageOf(tool('a'), tool('b')))
    const state = useMcpTools()
    await state.show(server)
    await expect(state.setApproval(state.tools.value, true)).rejects.toThrow('工具已经变了')
    expect(calls[1]!.body).toEqual({
      items: [
        { id: 'a', concurrencyStamp: 'v-a' },
        { id: 'b', concurrencyStamp: 'v-b' },
      ],
      approved: true,
    })
    expect(calls[2]!.url).toBe('/api/mcp-tools:list')
    expect(state.working.value).toBe(false)
  })
})

describe('pickApprovals', () => {
  it('没声明只读的逐个问，取消的不放行；已放行的跳过', async () => {
    const asked: string[] = []
    const picked = await pickApprovals([
      tool('read'),
      tool('done', { isApproved: true, isReadOnly: false }),
      tool('write', { isReadOnly: false }),
      tool('drop', { isReadOnly: false }),
    ], async (row) => {
      asked.push(row.id)
      return row.id === 'write'
    })
    expect(asked).toEqual(['write', 'drop'])
    expect(picked.map(row => row.id)).toEqual(['read', 'write'])
  })
})
