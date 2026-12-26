/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { McpServerRow } from './use-mcp-servers'
import type { ResponseOf } from '~/contracts'
import { ref, shallowRef } from 'vue'
import { mcpServers, mcpTools } from '~/contracts'
import { LONG_TIMEOUT_MS, throwOnFailed } from '~/request'

export type McpToolRow = ResponseOf<'mcp-tools.list'>['items'][number]
export type McpSyncResult = ResponseOf<'mcp-servers.sync'>

/**
 * 一个服务的外部工具：分页查看、拉取、放行与收回
 * 勾选只在当前页有效，换页、搜索与重取都清掉：放行要带上看到的那一份的并发戳
 */
export function useMcpTools() {
  const server = shallowRef<McpServerRow | null>(null)
  const tools = shallowRef<McpToolRow[]>([])
  const total = ref(0)
  const page = ref(1)
  const pageSize = ref(20)
  const keyword = ref('')
  const checked = ref<string[]>([])
  const loading = ref(false)
  /** 正在拉取或放行，期间按钮不再响应 */
  const working = ref(false)
  /** 第几次取数：先发的后到时不盖掉新的 */
  let sequence = 0

  /** 取当前页；失败原样抛出，由抽屉提示 */
  async function load() {
    const current = server.value
    if (!current)
      return
    const mine = ++sequence
    loading.value = true
    try {
      const result = await mcpTools.list({
        page: { index: page.value, size: pageSize.value },
        keyword: keyword.value.trim() || null,
        filters: [
          { field: 'serverId', operator: 'eq', value: current.id },
        ],
      })
      // 等的时候又发过一次，这次的作废
      if (mine !== sequence)
        return
      tools.value = [...result.items]
      total.value = Number(result.total)
      checked.value = []
    }
    finally {
      if (mine === sequence)
        loading.value = false
    }
  }

  /** 换成另一个服务，从第一页开始取 */
  async function show(row: McpServerRow) {
    server.value = row
    tools.value = []
    total.value = 0
    page.value = 1
    keyword.value = ''
    checked.value = []
    await load()
  }

  /** 换页 */
  async function goTo(next: number) {
    page.value = next
    await load()
  }

  /** 换关键字或条数，都从第一页重新取 */
  async function restart() {
    page.value = 1
    await load()
  }

  /**
   * 拉取工具，要连对方，超时放长
   * 拉到了就重取服务（上次拉取时间与工具数变了）与第一页
   */
  async function sync(): Promise<McpSyncResult | null> {
    const current = server.value
    if (!current)
      return null
    working.value = true
    try {
      const result = await mcpServers.sync({ id: current.id }, { timeoutMs: LONG_TIMEOUT_MS })
      if (result.success) {
        server.value = await mcpServers.get({ id: current.id })
        await restart()
      }
      return result
    }
    finally {
      working.value = false
    }
  }

  /** 放行或收回几个工具；有一个不成就抛出原因，成没成都重取当前页 */
  async function setApproval(rows: readonly McpToolRow[], approved: boolean) {
    working.value = true
    try {
      throwOnFailed(await mcpTools.setApproval({
        items: rows.map(row => ({ id: row.id, concurrencyStamp: row.concurrencyStamp })),
        approved,
      }))
    }
    finally {
      working.value = false
      await load()
    }
  }

  return {
    server,
    tools,
    total,
    page,
    pageSize,
    keyword,
    checked,
    loading,
    working,
    load,
    show,
    goTo,
    restart,
    sync,
    setApproval,
  }
}

/**
 * 挑出要放行的：没声明只读的逐个问过，点了取消的不放行
 * @param rows 勾选的工具；已经放行的跳过
 * @param confirm 问一个可能会改数据的工具，确认为真
 */
export async function pickApprovals(rows: readonly McpToolRow[], confirm: (row: McpToolRow) => Promise<boolean>): Promise<McpToolRow[]> {
  const picked: McpToolRow[] = []
  // 一次只弹一个确认框，按表格的先后问
  for (const row of rows) {
    if (!row.isApproved && (row.isReadOnly || await confirm(row)))
      picked.push(row)
  }
  return picked
}
