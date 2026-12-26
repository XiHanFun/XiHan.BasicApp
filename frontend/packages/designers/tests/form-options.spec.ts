/**
 * 表单字段的选项加载（form-options.ts）的单元测试
 *
 * 锁定：带上字段现有的值去取，太多时分次取并去重，可提及文本不带；平铺的写完整名称、停用的不能选，成树的按上级嵌套；
 * 打字停下来才查，输入框里是选中项的名称时不当作搜索；同样的请求短时间内只发一次，失败的提示后可以重试
 */
import type { MockInstance } from 'vitest'
import type { FormDocument } from '~/designers/form'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { formOptions } from '~/contracts'
import { createFormOptionLoader } from '~/designers/form-options'

/** 一个从来源取选项的字段 */
function field(id: string, kind: string) {
  return {
    id,
    type: 'field',
    kind,
    key: id,
    data: { optionSource: 'departments' },
  }
}

const DOCUMENT = {
  schemaVersion: 1,
  settings: {},
  children: [
    field('dept', 'select'),
    field('owner', 'combobox'),
    field('team', 'cascader'),
    field('note', 'mention'),
  ],
} as unknown as FormDocument

const DEPARTMENTS = [
  { value: 'hq', label: 'HQ' },
  {
    value: 'rd',
    label: 'R&D',
    parent: 'hq',
    path: 'HQ / R&D',
  },
  {
    value: 'legacy',
    label: 'Legacy',
    parent: 'gone',
    path: 'Gone / Legacy',
    disabled: true,
  },
]

let list: MockInstance<typeof formOptions.list>
const onError = vi.fn()

/** 建一个加载函数，按字段要一次选项 */
function setup() {
  const load = createFormOptionLoader(() => DOCUMENT, onError)
  return (nodeId: string, value?: unknown, query?: string) => load({
    source: 'departments',
    nodeId,
    path: [nodeId],
    values: (value === undefined
      ? {}
      : { [nodeId]: value }) as never,
    ...(query === undefined
      ? {}
      : { query }),
  })
}

beforeEach(() => {
  vi.useFakeTimers()
  onError.mockReset()
  list = vi.spyOn(formOptions, 'list').mockResolvedValue({ items: DEPARTMENTS })
})
afterEach(() => vi.useRealTimers())

describe('取选项', () => {
  it('平铺的字段写完整名称，停用的不能选', async () => {
    const ask = setup()

    await expect(ask('dept', 'legacy')).resolves.toEqual([
      { value: 'hq', label: 'HQ' },
      { value: 'rd', label: 'HQ / R&D' },
      { value: 'legacy', label: 'Gone / Legacy', disabled: true },
    ])
    expect(list).toHaveBeenCalledWith({
      source: 'departments',
      keyword: undefined,
      values: ['legacy'],
    })
  })

  it('成树的字段按上级嵌套，上级不在结果里的放在顶层', async () => {
    const ask = setup()

    await expect(ask('team', [
      ['hq', 'rd'],
      ['hq'],
    ])).resolves.toEqual([
      {
        value: 'hq',
        label: 'HQ',
        children: [
          { value: 'rd', label: 'R&D' },
        ],
      },
      { value: 'legacy', label: 'Legacy', disabled: true },
    ])
    // 级联选择的值是一条条路径，摊平去重后带上
    expect(list.mock.lastCall?.[0].values).toEqual(['hq', 'rd'])
  })

  it('可提及文本存的是正文，不当作选中的值', async () => {
    const ask = setup()

    await ask('note', 'Please ask @lead')
    expect(list.mock.lastCall?.[0].values).toEqual([])
  })

  it('现有的值超过一次能带的，分几次取，结果去重', async () => {
    const ask = setup()

    const options = await ask('dept', Array.from({ length: 120 }, (_, index) => `d${index}`))
    expect(list.mock.calls.map(([request]) => request.values?.length)).toEqual([50, 50, 20])
    expect(options).toHaveLength(3)
  })
})

describe('打字搜索', () => {
  it('停下来才查，前面没发出的作废', async () => {
    const ask = setup()

    const first = ask('owner', undefined, 'r')
    const second = ask('owner', undefined, ' rd ')
    await expect(first).resolves.toEqual([])
    await vi.runAllTimersAsync()
    await second
    expect(list.mock.calls.map(([request]) => request.keyword)).toEqual(['rd'])
  })

  it('字清空了立刻取全部，等着的那次不再发', async () => {
    const ask = setup()

    const typed = ask('owner', undefined, 'rd')
    await ask('owner', undefined, '')
    await vi.runAllTimersAsync()
    await expect(typed).resolves.toEqual([])
    expect(list.mock.calls.map(([request]) => request.keyword)).toEqual([undefined])
  })

  it('选中后输入框里是它的名称，不当作搜索', async () => {
    const ask = setup()

    await ask('owner')
    await ask('owner', 'rd', 'HQ / R&D')
    expect(list.mock.lastCall?.[0]).toMatchObject({
      keyword: undefined,
      values: ['rd'],
    })
  })

  it('过长的关键字只取后端收的长度', async () => {
    const ask = setup()

    const search = ask('owner', undefined, 'x'.repeat(100))
    await vi.runAllTimersAsync()
    await search
    expect(list.mock.lastCall?.[0].keyword).toHaveLength(64)
  })
})

describe('重复与失败', () => {
  it('子表各行要同样的选项只发一次，过一阵再取新的', async () => {
    const ask = setup()

    await Promise.all([
      ask('dept'),
      ask('dept'),
      ask('dept'),
    ])
    expect(list).toHaveBeenCalledTimes(1)
    vi.advanceTimersByTime(10_000)
    await ask('dept')
    expect(list).toHaveBeenCalledTimes(2)
  })

  it('没取到的只提示一次，重试时重新发', async () => {
    const ask = setup()
    list.mockRejectedValueOnce(new Error('offline'))

    const results = await Promise.allSettled([
      ask('dept'),
      ask('dept'),
    ])
    expect(results.map(({ status }) => status)).toEqual(['rejected', 'rejected'])
    expect(onError).toHaveBeenCalledTimes(1)
    await expect(ask('dept')).resolves.toHaveLength(3)
  })
})
