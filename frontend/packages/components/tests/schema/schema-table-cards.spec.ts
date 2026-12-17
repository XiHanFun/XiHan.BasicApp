/**
 * 列表排成卡片（手机上用）：一行一张卡，卡头放勾选、序号与行操作，正文逐行排列名与值
 * 卡片没有列头，本页全选放在列表顶上；没有表尾，合计一律浮出
 */
import type { SchemaColumn } from '~/components/schema/types'
import { mount } from '@vue/test-utils'
import { XhTableRoot } from '@xihan-ui/vue'
import { describe, expect, it } from 'vitest'
import { h } from 'vue'
import SchemaTablePanel from '~/components/schema/SchemaTablePanel.vue'
import { i18n } from '~/locales'

interface Row { basicId: string, name: string, path: string }

// 面板按 object 收行：这里在渲染时再认回具体行型
const columns: SchemaColumn<object>[] = [
  {
    key: 'name',
    title: '名称',
    render: row => (row as Row).name,
  },
  {
    key: 'path',
    title: '路径',
    render: row => (row as Row).path,
  },
  {
    key: '__actions__',
    title: '操作',
    render: row => h('button', { class: 'row-action' }, `更多 ${(row as Row).name}`),
  },
]
const data: Row[] = [
  { basicId: '1', name: '甲', path: '/a' },
  { basicId: '2', name: '乙', path: '/b' },
]

function mountCards(props: Record<string, unknown> = {}) {
  return mount(SchemaTablePanel, {
    props: {
      columns,
      data,
      cards: true,
      selectable: true,
      showIndex: true,
      ...props,
    },
    global: {
      plugins: [i18n],
    },
  })
}

describe('schemaTablePanel 排成卡片', () => {
  it('一行一张卡：不出表格，卡头是序号与行操作，正文逐行是列名与值', () => {
    const wrapper = mountCards()
    expect(wrapper.findComponent(XhTableRoot).exists()).toBe(false)
    const cards = wrapper.findAll('.xh-table-card')
    expect(cards).toHaveLength(2)
    expect(cards[1]!.find('.xh-table-card__index').text()).toContain('2')
    expect(cards[1]!.find('.xh-table-card__head .row-action').text()).toBe('更多 乙')
    const fields = cards[1]!.findAll('.xh-table-card__field').map(field => [
      field.find('dt').text(),
      field.find('dd').text(),
    ])
    expect(fields).toStrictEqual([
      ['名称', '乙'],
      ['路径', '/b'],
    ])
  })

  it('勾选一张卡与全选本页都回报行主键', async () => {
    const wrapper = mountCards()
    const cardBoxes = wrapper.findAll('.xh-table-card__head [role="checkbox"]')
    await cardBoxes[1]!.trigger('click')
    expect(wrapper.emitted('update:checkedKeys')?.at(-1)).toStrictEqual([
      ['2'],
    ])

    await wrapper.setProps({
      checkedKeys: ['2'],
    })
    expect(wrapper.findAll('.xh-table-card')[1]!.attributes('data-selected')).toBeDefined()
    const all = wrapper.find('.xh-table-cards__bar [role="checkbox"]')
    expect(all.attributes('data-state')).toBe('indeterminate')
    await all.trigger('click')
    expect(wrapper.emitted('update:checkedKeys')?.at(-1)).toStrictEqual([
      ['1', '2'],
    ])
  })

  it('不能多选时卡头和列表顶上都没有勾选框', () => {
    const wrapper = mountCards({ selectable: false })
    expect(wrapper.find('.xh-table-cards__bar').exists()).toBe(false)
    expect(wrapper.find('.xh-table-card__head [data-scope="checkbox"]').exists()).toBe(false)
  })

  it('没有数据时出「暂无数据」', () => {
    const wrapper = mountCards({ data: [] })
    expect(wrapper.find('.xh-table-cards__list').exists()).toBe(false)
    expect(wrapper.find('.xh-table-cards__state').text()).toBe(i18n.global.t('component.schema_table.empty'))
  })

  it('合计固定在底部时，卡片下也改为点按钮浮出', () => {
    const totalsColumns = [columns[1]!]
    const wrapper = mountCards({
      totals: [
        { path: '共 2' },
      ],
      totalsColumns,
      totalsPlacement: 'footer',
    })
    // 固定在底部时按钮是收放开关（aria-pressed），浮出时是浮层的触发器
    const button = wrapper.find('[data-guide="schema.totals"]')
    expect(button.exists()).toBe(true)
    expect(button.attributes('aria-pressed')).toBeUndefined()
    expect(button.attributes('aria-expanded')).toBe('false')
  })
})
