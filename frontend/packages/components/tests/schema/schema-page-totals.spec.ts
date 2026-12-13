/**
 * 列表的合计：整个查询结果的几组数随分页结果一起来，显示标了 inTotals 的列
 * 缺省固定在底部：用表尾行，与数据列对齐，按钮只管收放；表格设置里改成浮出时点按钮才看
 */
import type { PageSchema, SchemaPageResult } from '~/components/schema/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import SchemaPage from '~/components/schema/SchemaPage.vue'
import { i18n } from '~/locales'
import { storage } from '~/utils'

vi.mock('~/components/schema/useUserSettingSync', async () => {
  const { ref: vueRef } = await import('vue')
  return {
    useUserSettingSync: () => ({
      hydrate: async () => undefined,
      save: vi.fn(),
      subscribeRemote: () => () => {},
      bindSection: () => ({
        ready: vueRef(true),
        settled: Promise.resolve(),
        dispose: () => {},
      }),
    }),
  }
})

const PAGE_CODE = 'totals-test'
const TOTALS = [
  { currency: 'INR', amount: 300 },
  { currency: 'USDT', amount: 12 },
]

function schema(totals?: object[]): PageSchema {
  const column = (key: string, title: string, inTotals = false) => ({
    key,
    title,
    dataType: 'string',
    ...(inTotals
      ? { inTotals }
      : {}),
  })
  return {
    pageCode: PAGE_CODE,
    pageName: 'Totals',
    rowKey: 'id',
    resource: {
      page: async () => ({
        items: [
          {
            id: '1',
            day: '2026-01-01',
            currency: 'INR',
            amount: 100,
          },
        ],
        page: { totalCount: 3 },
        ...(totals
          ? { totals }
          : {}),
      } as unknown as SchemaPageResult<Record<string, unknown>>),
    },
    fields: [
      column('day', 'Day'),
      column('currency', 'Currency', true),
      column('amount', 'Amount', true),
    ],
  } as unknown as PageSchema
}

async function mountPage(page: PageSchema) {
  const wrapper = mount(SchemaPage, {
    props: { schema: page },
    global: {
      plugins: [i18n],
    },
    attachTo: document.body,
  })
  await flushPromises()
  return wrapper
}

const part = (name: string) => `[data-scope="table"][data-part="${name}"]`
const TRIGGER = '[data-guide="schema.totals"]'

/** 表尾的每一行，按列取文字 */
function footerRows(wrapper: Awaited<ReturnType<typeof mountPage>>): string[][] {
  return wrapper.findAll(`${part('footer')} ${part('row')}`)
    .map(row => row.findAll(part('cell')).map(cell => cell.text()))
}

/** 存一份本人的表格设置 */
function saveSettings(settings: object, columns = ['day', 'currency', 'amount']) {
  storage.set(`xh:table-settings:${PAGE_CODE}`, {
    columns: columns.map(key => ({ key, visible: true })),
    ...settings,
  })
}

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
})

afterEach(() => {
  localStorage.clear()
  document.body.innerHTML = ''
})

describe('列表的合计', () => {
  it('资源没给合计：不出按钮，也没有表尾', async () => {
    const wrapper = await mountPage(schema())

    expect(wrapper.find(TRIGGER).exists()).toBe(false)
    expect(wrapper.find(part('footer')).exists()).toBe(false)
  })

  it('改成浮出：没有表尾，点按钮列出每一项，一组合计一列', async () => {
    saveSettings({ totalsPlacement: 'popover' })
    const wrapper = await mountPage(schema(TOTALS))
    expect(wrapper.find(part('footer')).exists()).toBe(false)

    await wrapper.find(TRIGGER).trigger('click')
    await nextTick()
    const rows = [
      ...document.querySelectorAll('.schema-totals__panel tr'),
    ]
      .map(row => [...row.children].map(cell => cell.textContent?.trim()))

    expect(rows).toEqual([
      ['Currency', 'INR', 'USDT'],
      ['Amount', '300', '12'],
    ])
  })

  it('缺省固定在底部：一组一行，对着数据列，「合计」写在第一个没有合计的列', async () => {
    const wrapper = await mountPage(schema(TOTALS))

    // 前两格是勾选列与序号列
    expect(footerRows(wrapper)).toEqual([
      ['', '', '合计', 'INR', '300'],
      ['', '', '合计', 'USDT', '12'],
    ])
    expect(wrapper.find(part('root')).attributes('aria-rowcount')).toBe('4')
  })

  it('固定在底部时跟着本人的列顺序走', async () => {
    saveSettings({}, ['amount', 'day', 'currency'])
    const wrapper = await mountPage(schema(TOTALS))

    expect(footerRows(wrapper)[0]).toEqual(['', '', '300', '合计', 'INR'])
  })

  it('固定在底部时按钮收放合计行', async () => {
    const wrapper = await mountPage(schema(TOTALS))
    const trigger = wrapper.find(TRIGGER)
    expect(trigger.attributes('aria-pressed')).toBe('true')

    await trigger.trigger('click')
    expect(trigger.attributes('aria-pressed')).toBe('false')
    expect(wrapper.find(part('footer')).exists()).toBe(false)

    await trigger.trigger('click')
    expect(wrapper.find(part('footer')).exists()).toBe(true)
  })
})
