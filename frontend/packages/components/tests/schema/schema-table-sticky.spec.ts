/**
 * 列表页表格的固定列：展开、勾选、序号这些前缀列一律钉在行首，与钉在行尾的操作列一样，
 * 列多横向滚动时不会滑出视口；业务列左固定时接着前缀列往后排
 */
import type { SchemaColumn } from '~/components/schema/types'
import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import SchemaTablePanel from '~/components/schema/SchemaTablePanel.vue'
import { i18n } from '~/locales'

interface Row { basicId: string, name: string }

const nameColumn: SchemaColumn<object> = {
  key: 'name',
  title: '名称',
  render: row => (row as Row).name,
}
const actionColumn: SchemaColumn<object> = {
  key: '__actions__',
  title: '操作',
  width: 90,
  fixed: 'right',
  render: () => '更多',
}
const data: Row[] = [
  { basicId: '1', name: '甲' },
]

/** 挂起表格，返回按列键取固定情况的函数：侧别加偏移，没固定为空；列头与数据格必须一致 */
function mountFrozen(props: Record<string, unknown>) {
  const wrapper = mount(SchemaTablePanel, {
    props: {
      columns: [nameColumn, actionColumn],
      data,
      ...props,
    },
    global: {
      plugins: [i18n],
    },
  })
  return (key: string) => {
    const [head, cell] = ['column-header', 'cell'].map((part) => {
      const el = wrapper.find<HTMLElement>(`[data-scope="table"][data-part="${part}"][data-value="${key}"]`)
      const inset = el.element.style.getPropertyValue('--xh-table-sticky-inset')
      return `${el.attributes('data-frozen') ?? ''} ${inset}`.trim()
    })
    expect(cell).toBe(head)
    return head
  }
}

describe('schemaTablePanel 的固定列', () => {
  it('没有左固定的业务列时，勾选与序号也钉在行首', () => {
    const frozen = mountFrozen({ selectable: true, showIndex: true })

    expect(frozen('__select__')).toBe('start')
    expect(frozen('__index__')).toBe('start 48px')
    expect(frozen('name')).toBe('')
    expect(frozen('__actions__')).toBe('end')
  })

  it('只开序号时序号贴着行首', () => {
    const frozen = mountFrozen({ showIndex: true })

    expect(frozen('__index__')).toBe('start')
  })

  it('展开列排在勾选前面，一起钉住，后面的偏移接着累加', () => {
    const frozen = mountFrozen({
      selectable: true,
      showIndex: true,
      renderExpand: () => '详情',
    })

    expect(frozen('__expand__')).toBe('start')
    expect(frozen('__select__')).toBe('start 48px')
    expect(frozen('__index__')).toBe('start 96px')
  })

  it('业务列左固定时接在前缀列后面', () => {
    const frozen = mountFrozen({
      selectable: true,
      showIndex: true,
      columns: [
        { ...nameColumn, fixed: 'left' },
        actionColumn,
      ],
    })

    expect(frozen('name')).toBe('start 108px')
  })
})
