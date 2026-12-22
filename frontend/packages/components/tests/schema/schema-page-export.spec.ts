/**
 * 列表页提交到导出中心时能选的范围（SchemaPage 的导出菜单）
 *
 * 「全部」会丢掉筛选；列表总带着页面自己的条件（当前模式、日期区间）时丢掉它就不是这张列表了，不给这一档
 */
import type { PageSchema, SchemaExportCenter } from '~/components/schema/types'
import { flushPromises, mount } from '@vue/test-utils'
import { XhMenuRoot } from '@xihan-ui/vue'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import SchemaPage from '~/components/schema/SchemaPage.vue'
import { i18n } from '~/locales'

vi.mock('~/hooks', async importOriginal => ({
  ...await importOriginal<object>(),
  usePermission: () => ({
    hasPermission: () => true,
  }),
}))

/** 菜单里提交到导出中心的项：center:<范围>:<格式>，范围 0 当前页 / 1 查询结果 / 2 全部 */
async function scopesOf(center: Partial<SchemaExportCenter>): Promise<string[]> {
  const wrapper = mount(SchemaPage, {
    props: {
      schema: {
        pageCode: 'export-test',
        pageName: 'Export',
        exportPermission: 'test.rows.read',
        resource: {
          page: async () => ({ items: [], total: 0 }),
          export: { businessType: 'users.list', ...center },
        },
        fields: [
          {
            key: 'name',
            title: 'Name',
            dataType: 'string',
            exportable: true,
          },
        ],
      } as unknown as PageSchema,
    },
    global: {
      plugins: [i18n],
    },
    attachTo: document.body,
  })
  await flushPromises()
  const menu = wrapper.findAllComponents(XhMenuRoot)
    .map(item => (item.props('collection') ?? []) as Array<{ value: string }>)
    .find(items => items.some(item => item.value === 'local'))!
  return menu.map(item => item.value).filter(value => value.endsWith(':0')).map(value => value.split(':')[1]!)
}

beforeEach(() => {
  setActivePinia(createPinia())
})

afterEach(() => {
  localStorage.clear()
  document.body.innerHTML = ''
})

describe('schemaPage 的导出范围', () => {
  it('缺省三档；一次返回整份的只有全部；总带着条件的没有全部', async () => {
    expect(await scopesOf({})).toEqual(['1', '0', '2'])
    expect(await scopesOf({ wholeList: true })).toEqual(['2'])
    expect(await scopesOf({ searchOnly: true })).toEqual(['1', '0'])
  })
})
