/**
 * 条件预设的文字说明：筛选与排序各写成一串「名称：值」，没填的不列，页面字段里没有的照键名列出
 * 值按字段类型写：选项取名称，布尔写成是 / 否，日期只到日、按显示时区换算；连接符与「无」跟随界面语言
 */
import type { ListFieldSchema } from '~/components/schema/types'
import type { PresetSnapshot } from '~/components/schema/usePresetManager'
import { beforeEach, describe, expect, it } from 'vitest'
import { conditionSentence, conditionText, describeConditions } from '~/components/schema/condition-summary'
import { i18n } from '~/locales'
import { setDisplayTimeZone } from '~/utils'

const fields: ListFieldSchema[] = [
  {
    key: 'status',
    title: '状态',
    dataType: 'enum',
    options: [
      { label: '失败', value: 'Failed' },
      { label: '成功', value: 'Succeeded' },
    ],
  },
  {
    key: 'level',
    title: '级别',
    dataType: 'enum',
    options: [
      { label: '高', value: 1 },
      { label: '低', value: 2 },
    ],
  },
  {
    key: 'createdAt',
    title: '创建时间',
    dataType: 'datetime',
    searchRange: true,
  },
  { key: 'birthday', title: '生日', dataType: 'date' },
  { key: 'enabled', title: '启用', dataType: 'boolean' },
  { key: 'size', title: '大小', dataType: 'number' },
]

/** 一组筛选的逐项说明 */
function filtersOf(filters: PresetSnapshot['filters']): string[] {
  return describeConditions(fields, { filters }).filters
}

beforeEach(() => {
  i18n.global.locale.value = 'zh-CN'
  setDisplayTimeZone('')
})

describe('describeConditions', () => {
  it('什么条件都没有时两组都空，每页条数原样带出', () => {
    expect(describeConditions(fields, { filters: {}, pageSize: 20 })).toEqual({
      filters: [],
      sorts: [],
      pageSize: 20,
    })
  })

  it('没填的不列：空值、空串、每一格都空的多选；多选里空着的格子跳过', () => {
    expect(filtersOf({ status: null, level: undefined, size: '' })).toEqual([])
    expect(filtersOf({
      status: ['', null, undefined],
    })).toEqual([])
    expect(filtersOf({
      status: ['Failed', '', null],
    })).toEqual(['状态：失败'])
  })

  it('0 与 false 是填了的，照样列出', () => {
    expect(filtersOf({ size: 0, enabled: false })).toEqual(['大小：0', '启用：否'])
  })

  it('有选项的取选项名称，不在选项里的写原值', () => {
    expect(filtersOf({ status: 'Succeeded', level: 2 })).toEqual(['状态：成功', '级别：低'])
    expect(filtersOf({ level: 9 })).toEqual(['级别：9'])
  })

  it('布尔写成是 / 否', () => {
    expect(filtersOf({ enabled: true })).toEqual(['启用：是'])
    expect(filtersOf({ enabled: false })).toEqual(['启用：否'])
  })

  it('日期只到日，时刻按显示时区换算', () => {
    setDisplayTimeZone('Asia/Shanghai')

    // UTC 1 月 1 日 16:30，东八区已是 1 月 2 日
    expect(filtersOf({
      birthday: '2026-01-02',
      createdAt: Date.UTC(2026, 0, 1, 16, 30),
    })).toEqual(['生日：2026-01-02', '创建时间：2026-01-02'])
  })

  it('日期区间用 ~ 相连，其余多选按「或」连成一项', () => {
    expect(filtersOf({
      createdAt: ['2026-01-01', '2026-01-31'],
      status: ['Failed', 'Succeeded'],
    })).toEqual(['创建时间：2026-01-01 ~ 2026-01-31', '状态：失败或成功'])
  })

  it('按筛选键的先后列出，不照页面字段的顺序重排', () => {
    expect(filtersOf({ size: 10, birthday: '2026-03-04' })).toEqual(['大小：10', '生日：2026-03-04'])
  })

  it('排序写成升序 / 降序', () => {
    expect(describeConditions(fields, {
      filters: {},
      sorts: [
        { field: 'createdAt', order: 'desc' },
        { field: 'size', order: 'asc' },
      ],
    }).sorts).toEqual(['创建时间：降序', '大小：升序'])
  })

  it('页面字段里没有的筛选键与排序字段照键名列出，不丢条件', () => {
    expect(describeConditions(fields, {
      filters: { removed: 5 },
      sorts: [
        { field: 'removed', order: 'asc' },
      ],
    })).toMatchObject({
      filters: ['removed：5'],
      sorts: ['removed：升序'],
    })
  })
})

describe('conditionText', () => {
  it('没有就写「无」，一项原样返回，多项连成一串', () => {
    expect(conditionText([])).toBe('无')
    expect(conditionText(['状态：失败'])).toBe('状态：失败')
    expect(conditionText(['状态：失败', '大小：10'])).toBe('状态：失败、大小：10')
  })

  it('连接符与「无」跟随界面语言', () => {
    i18n.global.locale.value = 'en-US'

    expect(conditionText([])).toBe('None')
    expect(conditionText(['Status: Failed', 'Size: 10'])).toBe('Status: Failed, Size: 10')
  })
})

describe('conditionSentence', () => {
  it('筛选与排序合成一句，没有的那一边写「无」', () => {
    expect(conditionSentence({
      filters: ['状态：失败'],
      sorts: ['创建时间：降序'],
    })).toBe('筛选：状态：失败；排序：创建时间：降序')
    expect(conditionSentence({ filters: [], sorts: [] })).toBe('筛选：无；排序：无')
  })

  it('每页条数不写进这句话，浮层里单独列一项', () => {
    expect(conditionSentence({
      filters: ['大小：10'],
      sorts: [],
      pageSize: 50,
    })).toBe('筛选：大小：10；排序：无')
  })
})
