/**
 * 列表页的卡片：工具条与表格同在一张卡片里，搜索另成一张
 */
import type { PageSchema } from '~/components/schema/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import SchemaPage from '~/components/schema/SchemaPage.vue'
import { i18n } from '~/locales'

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

const CARD = '[data-scope="card"][data-part="root"]'

const schema = {
  pageCode: 'card-test',
  pageName: 'Card',
  rowKey: 'id',
  resource: {
    page: async () => ({
      items: [
        { id: '1', name: 'A' },
      ],
      page: { totalCount: 1 },
    }),
  },
  fields: [
    {
      key: 'name',
      title: 'Name',
      dataType: 'string',
      searchable: true,
    },
  ],
} as unknown as PageSchema

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
})

afterEach(() => {
  localStorage.clear()
  document.body.innerHTML = ''
})

describe('列表页的卡片', () => {
  it('工具条在表格上方、同一张卡片里，搜索是另一张', async () => {
    const wrapper = mount(SchemaPage, {
      props: { schema },
      global: {
        plugins: [i18n],
      },
      attachTo: document.body,
    })
    await flushPromises()

    const search = wrapper.find('[data-guide="schema.search"]').element
    const toolbar = wrapper.find('[data-guide="schema.toolbar"]').element
    const table = wrapper.find('[data-guide="schema.table"]').element

    expect(wrapper.findAll(CARD)).toHaveLength(2)
    expect(toolbar.closest(CARD)).toBe(table.closest(CARD))
    expect(search.closest(CARD)).not.toBe(table.closest(CARD))
    // 工具条不在表格那一段里：页面引导分别圈出两处
    expect(table.contains(toolbar)).toBe(false)
    expect(toolbar.compareDocumentPosition(table) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    wrapper.unmount()
  })
})
