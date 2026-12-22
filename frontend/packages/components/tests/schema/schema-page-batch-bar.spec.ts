/**
 * 页脚的批量浮条：电脑上一排按钮；手机上一排放不下，批量启停、页面声明的批量操作与批量删除收进一颗「批量操作」菜单
 * useIsMobile 换成可控 ref：jsdom 的 matchMedia 替身恒为 false，驱动不了断点
 */
import type { PageSchema, SchemaPageInstance, SchemaPageResult } from '~/components/schema/types'
import { flushPromises, mount } from '@vue/test-utils'
import { XhMenuRoot } from '@xihan-ui/vue'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import SchemaPage from '~/components/schema/SchemaPage.vue'
import { dialog } from '~/composables'
import { i18n } from '~/locales'

const mobile = vi.hoisted(() => ({ ref: null as null | { value: boolean } }))

vi.mock('~/composables/useIsMobile', async () => {
  const vue = await import('vue')
  const isMobile = vue.ref(true)
  mobile.ref = isMobile
  return {
    MOBILE_BREAKPOINT: 768,
    useIsMobile: () => ({
      isMobile: vue.readonly(isMobile),
    }),
  }
})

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

function schema(actions: object[] = [
  { key: 'export-selected', title: '导出所选', scope: 'batch' },
]): PageSchema {
  return {
    pageCode: 'batch-bar-test',
    pageName: 'Batch',
    rowKey: 'id',
    batchRemovable: true,
    resource: {
      page: async () => ({
        items: [
          { id: '1', name: '甲' },
          { id: '2', name: '乙' },
        ],
        page: { totalCount: 2 },
      } as unknown as SchemaPageResult<Record<string, unknown>>),
      updateStatus: vi.fn(),
      remove: vi.fn(),
    },
    fields: [
      { key: 'name', title: '名称', dataType: 'string' },
    ],
    actions,
  } as unknown as PageSchema
}

async function mountWithFirstChecked(actions?: object[]) {
  const wrapper = mount(SchemaPage, {
    props: {
      schema: schema(actions),
    },
    global: {
      plugins: [i18n],
    },
    attachTo: document.body,
  })
  await flushPromises()
  await wrapper.find('.xh-table-card__head [role="checkbox"]').trigger('click')
  await nextTick()
  return wrapper
}

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
  mobile.ref!.value = true
})

afterEach(() => {
  localStorage.clear()
  document.body.innerHTML = ''
  vi.restoreAllMocks()
})

describe('页脚的批量浮条', () => {
  it('手机上收进一颗「批量操作」菜单：启停在前、页面声明的居中、删除放最后，停用与删除着色', async () => {
    const wrapper = await mountWithFirstChecked()
    const bar = wrapper.find('.xh-batch-bar')
    expect(bar.text()).toContain('已选择 1 条')
    expect(bar.text()).not.toContain('批量启用')

    const menu = wrapper.findComponent(XhMenuRoot)
    expect(menu.exists()).toBe(true)
    expect(bar.text()).toContain('批量操作')
    const collection = menu.props('collection') as Array<{ label: string, tone?: string }>
    expect(collection.map(item => [item.label, item.tone])).toStrictEqual([
      ['批量启用', undefined],
      ['批量停用', 'warning'],
      ['导出所选', undefined],
      ['批量删除', 'danger'],
    ])
  })

  it('菜单里选中的条目走与按钮相同的处理', async () => {
    const confirm = vi.spyOn(dialog, 'confirm').mockResolvedValue(false as never)
    const wrapper = await mountWithFirstChecked()
    const menu = wrapper.findComponent(XhMenuRoot)
    const values = (menu.props('collection') as Array<{ value: string }>).map(item => item.value)

    menu.vm.$emit('itemSelect', { value: 'export-selected' })
    expect(wrapper.emitted('action')?.at(-1)).toStrictEqual([
      {
        key: 'export-selected',
        scope: 'batch',
        rows: [
          { id: '1', name: '甲' },
        ],
      },
    ])

    menu.vm.$emit('itemSelect', {
      value: values.at(-1),
    })
    expect(confirm).toHaveBeenLastCalledWith(expect.objectContaining({ title: '批量删除', tone: 'danger' }))
    menu.vm.$emit('itemSelect', { value: values[1] })
    expect(confirm).toHaveBeenLastCalledWith(expect.objectContaining({ title: '批量停用' }))
  })

  it('电脑上照旧是一排按钮，没有菜单', async () => {
    const wrapper = await mountWithFirstChecked()
    mobile.ref!.value = false
    await nextTick()
    const bar = wrapper.find('.xh-batch-bar')
    expect(wrapper.findComponent(XhMenuRoot).exists()).toBe(false)
    expect(bar.findAll('button').map(button => button.text())).toStrictEqual(['清空选择', '批量启用', '批量停用', '批量删除', '导出所选'])
  })

  it('声明了适用行的按钮写明适用的条数，一条都不适用时置灰；勾选可以由页面换掉', async () => {
    const wrapper = await mountWithFirstChecked([
      {
        key: 'first',
        title: '重发',
        scope: 'batch',
        applicable: (row: { id: string }) => row.id === '1',
      },
      {
        key: 'second',
        title: '取消',
        scope: 'batch',
        applicable: (row: { id: string }) => row.id === '2',
      },
    ])
    const menuItems = wrapper.findComponent(XhMenuRoot).props('collection') as Array<{ disabled?: boolean, label: string }>
    expect(menuItems.slice(2, 4).map(item => [item.label, item.disabled])).toStrictEqual([
      ['重发（1）', false],
      ['取消（0）', true],
    ])

    mobile.ref!.value = false
    await nextTick()
    const states = () => wrapper.find('.xh-batch-bar').findAll('button').slice(-2).map(button => [
      button.text(),
      button.attributes('disabled') !== undefined,
    ])
    expect(states()).toStrictEqual([
      ['重发（1）', false],
      ['取消（0）', true],
    ])

    ;(wrapper.vm as unknown as SchemaPageInstance).select(['2'])
    await nextTick()
    expect(states()).toStrictEqual([
      ['重发（0）', true],
      ['取消（1）', false],
    ])
  })
})
