import { describe, expect, it } from 'vitest'
import { fromDimensionPayload, isDimensionDirty, mergeOptions, toDimensionPayload } from '@/modules/access/views/roles/data-scope-dimensions'

const dimensions = [
  { code: 'customer', label: '客户' },
  { code: 'store', label: '门店' },
]

describe('数据范围的业务维度', () => {
  it('提交载荷带上每个登记了的维度，没选的给空数组（清除限制），没登记的不带', () => {
    expect(toDimensionPayload(dimensions, {
      customer: ['c1'],
      legacy: ['x'],
    })).toEqual([
      {
        dimension: 'customer',
        keys: ['c1'],
      },
      { dimension: 'store', keys: [] },
    ])
  })

  it('读回的取值按维度归并', () => {
    expect(fromDimensionPayload([
      {
        dimension: 'customer',
        keys: ['c1', 'c2'],
      },
    ])).toEqual({
      customer: ['c1', 'c2'],
    })
  })

  it('只比较登记了的维度，键的顺序无关', () => {
    expect(isDimensionDirty(dimensions, {
      customer: ['c2', 'c1'],
    }, {
      customer: ['c1', 'c2'],
    })).toBe(false)
    expect(isDimensionDirty(dimensions, {
      customer: ['c1'],
    }, {
      customer: ['c1', 'c2'],
    })).toBe(true)
    expect(isDimensionDirty(dimensions, {
      store: ['s1'],
    }, {})).toBe(true)
    expect(isDimensionDirty(dimensions, {
      legacy: ['x'],
    }, {})).toBe(false)
  })

  it('候选合并时已选的排前面并按键去重', () => {
    expect(mergeOptions([
      { label: 'A', value: 'a' },
    ], [
      { label: 'A2', value: 'a' },
      { label: 'B', value: 'b' },
    ])).toEqual([
      { label: 'A', value: 'a' },
      { label: 'B', value: 'b' },
    ])
  })
})
