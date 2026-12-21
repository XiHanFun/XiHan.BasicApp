/**
 * packages/components/schema/condition-summary.ts 单元测试
 *
 * 职责边界：条件预设浮层把「存下来的筛选、排序与每页条数」说成人话（列表里的逐项说明 + 悬停提示）。
 * SchemaPresetMenu 的组件测试只断言了「状态：失败」这一路，纯函数里的分支没走到：
 * 空值裁剪（null / 空串 / 全空数组）、未知键照键名列出、选项映射与找不到选项时的回退、
 * 布尔译成是 / 否、日期与区间（searchRange）的格式化、多选值的「或」连接、排序文案，
 * 以及列表连接符与「无」跟随当前界面语言。这里逐条锁住。
 */
import type { ListFieldSchema } from '~/components/schema/types'
import { afterEach, beforeEach, describe, expect, it, onTestFinished } from 'vitest'
import {
  conditionSentence,
  conditionText,
  describeConditions,
} from '~/components/schema/condition-summary'
import { i18n } from '~/locales'
import { setDisplayTimeZone } from '~/utils'

const originalLocale = i18n.global.locale.value as string

beforeEach(() => {
  i18n.global.locale.value = 'zh-CN'
  setDisplayTimeZone('')
})

afterEach(() => {
  i18n.global.locale.value = originalLocale
  setDisplayTimeZone('')
})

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
  {
    key: 'birthday',
    title: '生日',
    dataType: 'date',
  },
  {
    key: 'enabled',
    title: '启用',
    dataType: 'boolean',
  },
  {
    key: 'size',
    title: '大小',
    dataType: 'number',
  },
]

describe('describeConditions 的筛选说明', () => {
  it('没有筛选与排序时两个列表都为空，每页条数原样带出', () => {
    expect(describeConditions(fields, { filters: {}, sorts: [], pageSize: 20 })).toEqual({
      filters: [],
      sorts: [],
      pageSize: 20,
    })
  })

  it('null、undefined 与空串视为没填，不进说明', () => {
    const summary = describeConditions(fields, {
      filters: { status: null, level: undefined, size: '' },
      sorts: [],
    })

    expect(summary.filters).toEqual([])
  })

  it('全空的多选数组视为没填，部分为空时只留填了的那些值', () => {
    const empty = describeConditions(fields, {
      filters: {
        status: ['', null, undefined],
      },
      sorts: [],
    })
    expect(empty.filters).toEqual([])

    const partial = describeConditions(fields, {
      filters: {
        status: ['Failed', '', null],
      },
      sorts: [],
    })
    expect(partial.filters).toEqual(['状态：失败'])
  })

  it('0 与 false 是填了的条件，不能被当成空值裁掉', () => {
    const summary = describeConditions(fields, {
      filters: { size: 0, enabled: false },
      sorts: [],
    })

    expect(summary.filters).toEqual(['大小：0', '启用：否'])
  })

  it('页面字段里没有的筛选键照键名列出，值原样说是多少', () => {
    const summary = describeConditions(fields, {
      filters: { unknownKey: 5 },
      sorts: [],
    })

    expect(summary.filters).toEqual(['unknownKey：5'])
  })

  it('枚举字段把值换成选项文案', () => {
    const summary = describeConditions(fields, {
      filters: { status: 'Succeeded', level: 2 },
      sorts: [],
    })

    expect(summary.filters).toEqual(['状态：成功', '级别：低'])
  })

  it('枚举值不在选项里时按原值列出，不吞掉这个条件', () => {
    const summary = describeConditions(fields, {
      filters: { level: 9 },
      sorts: [],
    })

    expect(summary.filters).toEqual(['级别：9'])
  })

  it('多选值按「或」连成一个值，不是拆成多条条件', () => {
    const summary = describeConditions(fields, {
      filters: {
        status: ['Failed', 'Succeeded'],
      },
      sorts: [],
    })

    expect(summary.filters).toEqual(['状态：失败或成功'])
  })

  it('布尔字段没有选项时译成是 / 否', () => {
    expect(describeConditions(fields, {
      filters: { enabled: true },
      sorts: [],
    }).filters).toEqual(['启用：是'])
    expect(describeConditions(fields, {
      filters: { enabled: false },
      sorts: [],
    }).filters).toEqual(['启用：否'])
  })

  it('日期字段只留日历日，按显示时区换算时刻字段', () => {
    setDisplayTimeZone('Asia/Shanghai')
    onTestFinished(() => setDisplayTimeZone(''))

    // 2026-01-01T16:30:00Z 在东八区已是 1 月 2 日
    const summary = describeConditions(fields, {
      filters: {
        birthday: '2026-01-02',
        createdAt: Date.UTC(2026, 0, 1, 16, 30),
      },
      sorts: [],
    })

    expect(summary.filters).toEqual(['生日：2026-01-02', '创建时间：2026-01-02'])
  })

  it('区间字段的两个端点用波浪号连起来，其它多选字段仍按「或」', () => {
    const summary = describeConditions(fields, {
      filters: {
        createdAt: ['2026-01-01', '2026-01-31'],
        status: ['Failed', 'Succeeded'],
      },
      sorts: [],
    })

    expect(summary.filters).toEqual([
      '创建时间：2026-01-01 ~ 2026-01-31',
      '状态：失败或成功',
    ])
  })

  it('说明的顺序跟着筛选键的顺序，不按键名重排', () => {
    const summary = describeConditions(fields, {
      filters: { size: 10, birthday: '2026-03-04' },
      sorts: [],
    })

    expect(summary.filters).toEqual(['大小：10', '生日：2026-03-04'])
  })
})

describe('describeConditions 的排序说明', () => {
  it('升序与降序各有自己的文案，字段名取页面字段标题', () => {
    const summary = describeConditions(fields, {
      filters: {},
      sorts: [
        { field: 'createdAt', order: 'desc' },
        { field: 'size', order: 'asc' },
      ],
    })

    expect(summary.sorts).toEqual(['创建时间：降序', '大小：升序'])
  })

  it('页面字段里没有的排序字段照字段名列，不丢这条排序', () => {
    const summary = describeConditions(fields, {
      filters: {},
      sorts: [
        { field: 'ghostSort', order: 'asc' },
      ],
    })

    expect(summary.sorts).toEqual(['ghostSort：升序'])
  })

  it('快照里没给排序时按空列表处理', () => {
    expect(describeConditions(fields, { filters: {} }).sorts).toEqual([])
  })
})

describe('conditionText', () => {
  it('没有条件时写「无」', () => {
    expect(conditionText([])).toBe('无')
  })

  it('一条条件原样返回，多条按当前语言连成一串', () => {
    expect(conditionText(['状态：失败'])).toBe('状态：失败')
    expect(conditionText(['状态：失败', '大小：10'])).toBe('状态：失败、大小：10')
  })

  it('连接符与「无」跟随界面语言', () => {
    i18n.global.locale.value = 'en-US'
    onTestFinished(() => {
      i18n.global.locale.value = 'zh-CN'
    })

    expect(conditionText([])).toBe('None')
    expect(conditionText(['Status: Failed', 'Size: 10'])).toBe('Status: Failed, Size: 10')
  })
})

describe('conditionSentence', () => {
  it('筛选与排序各成一串，合成悬停提示的一句话', () => {
    const summary = describeConditions(fields, {
      filters: { status: 'Failed' },
      sorts: [
        { field: 'createdAt', order: 'desc' },
      ],
    })

    expect(conditionSentence(summary)).toBe('筛选：状态：失败；排序：创建时间：降序')
  })

  it('没有任何条件时两边都写「无」', () => {
    expect(conditionSentence({ filters: [], sorts: [] })).toBe('筛选：无；排序：无')
  })

  it('每页条数不进这句话，它是浮层里单独一项', () => {
    const summary = describeConditions(fields, {
      filters: { size: 10 },
      sorts: [],
      pageSize: 50,
    })

    expect(conditionSentence(summary)).toBe('筛选：大小：10；排序：无')
  })
})
