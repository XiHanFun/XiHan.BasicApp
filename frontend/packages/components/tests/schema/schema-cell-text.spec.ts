/**
 * 悬停速览的文字：与单元格画出来的一致，画不出文字的列按类型格式化
 */
import type { ListFieldSchema } from '~/components/schema/types'
import { describe, expect, it } from 'vitest'
import { h } from 'vue'
import { renderTag } from '~/components/common/tag-cell'
import { formatCellText } from '~/components/schema/renderer'

/** 一个带 render 的字段 */
function field(render: ListFieldSchema['render'], dataType: ListFieldSchema['dataType'] = 'string'): ListFieldSchema {
  return {
    key: 'value',
    title: '列',
    dataType,
    render,
  }
}

describe('悬停速览的文字', () => {
  it('render 给的是文字时原样取用，不显示原始值', () => {
    expect(formatCellText(field(() => '出款'), { value: 'PayOut' })).toBe('出款')
  })

  it('标签取标签上的文字', () => {
    expect(formatCellText(field(() => renderTag('无需审批')), { value: 'NotRequired' })).toBe('无需审批')
  })

  it('一格里有几段时依次取出，段间空一格', () => {
    const cell = field(() => h('span', [
      renderTag('正常'),
      h('span', '今日 1 / 2'),
    ]))
    expect(formatCellText(cell, {
      value: { breakerState: 'Closed' },
    })).toBe('正常 今日 1 / 2')
  })

  it('画的是没有文字的内容时按类型格式化', () => {
    expect(formatCellText(field(() => h('i')), { value: 'A-1' })).toBe('A-1')
    expect(formatCellText(field(() => null), { value: null })).toBe('-')
  })

  it('没有 render 的列按类型格式化', () => {
    expect(formatCellText({ key: 'value', title: '列', dataType: 'percent' }, { value: 12 })).toBe('12%')
  })
})
