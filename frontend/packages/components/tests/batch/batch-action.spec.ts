import type { VueWrapper } from '@vue/test-utils'
/**
 * 批量操作流程（useBatchAction + XBatchActionDialog）
 * 职责边界：只提交适用的行并写明跳过几条、全部成功即提示并清空勾选、有失败列出哪条为什么且关闭后只留失败的行勾选、
 * 行按钮失败直接提示原因、必填原因当场校验、超过上限不提交
 */
import type { BatchActionController, BatchActionSpec, BatchOutcome } from '~/components/batch'
import type { SchemaPageInstance } from '~/components/schema/types'
import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { useBatchAction, XBatchActionDialog } from '~/components/batch'
import { i18n } from '~/locales'

const toast = vi.hoisted(() => ({
  success: vi.fn(),
  warning: vi.fn(),
  danger: vi.fn(),
}))
vi.mock('~/composables', async importOriginal => ({
  ...await importOriginal<typeof import('~/composables')>(),
  toast,
}))

interface Row { id: string, no: string, status: 'Disabled' | 'Enabled' }

const rows: Row[] = [
  { id: 'a', no: 'N001', status: 'Enabled' },
  { id: 'b', no: 'N002', status: 'Enabled' },
  { id: 'c', no: 'N003', status: 'Disabled' },
]

const page = {
  reload: vi.fn<() => Promise<void>>(),
  formatRow: () => ({}),
  clearSelection: vi.fn<() => void>(),
  select: vi.fn<(keys: ReadonlyArray<number | string>) => void>(),
} satisfies SchemaPageInstance

beforeEach(() => {
  i18n.global.locale.value = 'zh-CN'
  page.reload.mockReset().mockResolvedValue()
  page.clearSelection.mockReset()
  page.select.mockReset()
  toast.success.mockReset()
  toast.warning.mockReset()
  toast.danger.mockReset()
})

const mounted: VueWrapper[] = []

afterEach(() => {
  mounted.splice(0).forEach(wrapper => wrapper.unmount())
  document.body.innerHTML = ''
})

function setup() {
  let controller!: BatchActionController
  const Host = defineComponent({
    setup() {
      controller = useBatchAction(() => page)
      return () => h(XBatchActionDialog, { controller })
    },
  })
  const wrapper = mount(Host, {
    attachTo: document.body,
    global: {
      plugins: [i18n],
    },
  })
  mounted.push(wrapper)
  return { controller, wrapper }
}

function disableSpec(call: (ids: string[], reason: string) => Promise<BatchOutcome>, extra: Partial<BatchActionSpec<Row>> = {}): BatchActionSpec<Row> {
  return {
    title: '停用',
    tone: 'danger',
    applicable: row => row.status === 'Enabled',
    labelOf: row => row.no,
    call,
    ...extra,
  }
}

/** 对话框打开要等一个宏任务 */
async function settle() {
  await flushPromises()
  await new Promise(resolve => setTimeout(resolve, 0))
  await flushPromises()
}

function confirmButton(): HTMLButtonElement {
  return document.querySelector<HTMLButtonElement>('[data-testid="batch-action-confirm"]')!
}

/** 等确认框出现：负载高时打开要不止一个宏任务 */
async function opened() {
  await vi.waitFor(() => expect(document.querySelector('[data-testid="batch-action-confirm"]')).not.toBeNull())
}

describe('批量操作', () => {
  it('只提交适用的行并写明跳过几条，全部成功即提示、清空勾选并刷新', async () => {
    const call = vi.fn(async (ids: string[]) => ({ succeeded: ids, failed: [] }))
    const { controller } = setup()
    controller.run(disableSpec(call), { rows })
    await opened()

    expect(document.body.textContent).toContain('确定停用所选的 2 条？')
    expect(document.body.textContent).toContain('另有 1 条不适用，会跳过。')
    expect(confirmButton().textContent).toContain('停用（2）')

    confirmButton().click()
    await vi.waitFor(() => expect(controller.state.open).toBe(false))

    expect(call).toHaveBeenCalledWith(['a', 'b'], '')
    expect(toast.success).toHaveBeenCalledWith('已停用 2 条。')
    expect(page.clearSelection).toHaveBeenCalled()
    expect(page.reload).toHaveBeenCalled()
    expect(controller.state.open).toBe(false)
  })

  it('有失败时列出哪条为什么，关闭后刷新并只留失败的行勾选', async () => {
    const call = vi.fn(async () => ({
      succeeded: ['a'],
      failed: [
        { id: 'b', code: 'SAMPLE_CONFLICT_001', message: '还有下级在用' },
      ],
    }))
    const { controller } = setup()
    controller.run(disableSpec(call), { rows })
    await opened()
    confirmButton().click()
    await vi.waitFor(() => expect(controller.state.phase).toBe('result'))
    await settle()

    expect(document.body.textContent).toContain('成功 1 条，失败 1 条。')
    expect(document.body.textContent).toContain('N002')
    expect(document.body.textContent).toContain('还有下级在用')
    expect(page.clearSelection).not.toHaveBeenCalled()

    await controller.close()
    expect(page.reload).toHaveBeenCalled()
    expect(page.select).toHaveBeenCalledWith(['b'])
  })

  it('行按钮传一条：不先确认的直接执行，失败直接提示原因、不弹结果框', async () => {
    const call = vi.fn(async () => ({
      succeeded: [],
      failed: [
        { id: 'a', code: 'SAMPLE_UNAVAILABLE_001', message: '对方没有收下通知' },
      ],
    }))
    const { controller } = setup()
    controller.run(disableSpec(call, { confirmRow: false }), { row: rows[0] })
    await settle()

    expect(call).toHaveBeenCalledWith(['a'], '')
    expect(toast.danger).toHaveBeenCalledWith('对方没有收下通知')
    expect(controller.state.open).toBe(false)
  })

  it('必填原因当场校验，提交时去掉首尾空白', async () => {
    const call = vi.fn(async (ids: string[]) => ({ succeeded: ids, failed: [] }))
    const { controller } = setup()
    controller.run(disableSpec(call, {
      title: '驳回',
      reason: { label: '驳回原因', required: true },
    }), { row: rows[0] })
    await opened()

    controller.confirm()
    await vi.waitFor(() => expect(document.body.textContent).toContain('请填写驳回原因。'))
    expect(call).not.toHaveBeenCalled()

    controller.state.reasonText = '  账号不对 '
    controller.confirm()
    await vi.waitFor(() => expect(toast.success).toHaveBeenCalledWith('已驳回「N001」。'))
    expect(call).toHaveBeenCalledWith(['a'], '账号不对')
  })

  it('打开时焦点落到第一个输入，越过字段名后面的问号', async () => {
    const { controller } = setup()
    controller.run(disableSpec(vi.fn(), {
      title: '驳回',
      reason: { label: '驳回原因', help: '对方看得到', required: true },
    }), { row: rows[0] })
    await opened()

    expect(document.querySelector('[data-help-tip]')).not.toBeNull()
    await vi.waitFor(() => expect(document.activeElement?.getAttribute('name')).toBe('reason'))
  })

  it('一条都不适用或超过上限时不提交', async () => {
    const call = vi.fn(async (ids: string[]) => ({ succeeded: ids, failed: [] }))
    const { controller } = setup()
    controller.run(disableSpec(call), {
      rows: [rows[2]!],
    })
    controller.run(disableSpec(call), {
      rows: Array.from({ length: 101 }, (_, i) => ({ id: `${i}`, no: `N${i}`, status: 'Enabled' as const })),
    })
    await settle()

    expect(toast.warning).toHaveBeenCalledTimes(2)
    expect(call).not.toHaveBeenCalled()
    expect(controller.state.open).toBe(false)
  })

  it('提交抛错时提示并留在确认框', async () => {
    const call = vi.fn(async () => {
      throw new Error('没有权限')
    })
    const { controller } = setup()
    controller.run(disableSpec(call), { rows })
    await opened()
    confirmButton().click()
    await vi.waitFor(() => expect(toast.danger).toHaveBeenCalledWith('没有权限'))

    expect(controller.state.open).toBe(true)
    expect(controller.state.phase).toBe('confirm')
  })
})
