/**
 * cron-fields.ts：Cron 构建器里一个字段与表达式那一段的互转
 *
 * 锁定：区间认数字也认英文缩写；星期的 7 就是周日；构建器放不下的写法展开成若干个值，含义与后端一致，
 * 打开构建器改别的字段时，这一段写回去还是原来的意思
 */
import type { CronFieldRange } from '~/components/common/cron-fields'
import { describe, expect, it } from 'vitest'
import { matchedCronValues, parseCronField, stringifyCronField } from '~/components/common/cron-fields'

const hour: CronFieldRange = {
  key: 'hour',
  min: 0,
  max: 23,
  unspecified: false,
}
const day: CronFieldRange = {
  key: 'day',
  min: 1,
  max: 31,
  unspecified: true,
}
const month: CronFieldRange = {
  key: 'month',
  min: 1,
  max: 12,
  unspecified: false,
}
const week: CronFieldRange = {
  key: 'week',
  min: 0,
  max: 6,
  unspecified: true,
}

/** 读进构建器再写回表达式 */
function roundTrip(text: string, def: CronFieldRange): string {
  return stringifyCronField(parseCronField(text, def), def)
}

describe('读回再写出的含义不变', () => {
  it.each([
    ['*', '*'],
    ['?', '?'],
    ['1-5', '1-5'],
    ['MON-FRI', '1-5'],
    ['mon-fri', '1-5'],
    ['MON', '1'],
    ['MON,WED,FRI', '1,3,5'],
    ['MON-WED,SAT', '1,2,3,6'],
    ['7', '0'],
    ['5,7', '0,5'],
    ['5-7', '0,5,6'],
    ['1-7', '0,1,2,3,4,5,6'],
    ['1-5/2', '1,3,5'],
  ])('星期 %s → %s', (text, expected) => {
    expect(roundTrip(text, week)).toBe(expected)
  })

  it.each([
    ['JAN-MAR', '1-3'],
    ['jan,DEC', '1,12'],
    ['10-12', '10-12'],
  ])('月份 %s → %s', (text, expected) => {
    expect(roundTrip(text, month)).toBe(expected)
  })

  it.each([
    ['*/6', '0/6'],
    ['8/4', '8/4'],
    ['9-18', '9-18'],
    ['9-18/3', '9,12,15,18'],
    ['1,9-11', '1,9,10,11'],
    ['20/2,3', '3,20,22'],
  ])('小时 %s → %s', (text, expected) => {
    expect(roundTrip(text, hour)).toBe(expected)
  })

  it('问号只有日和周能写，别的字段当作不限', () => {
    expect(parseCronField('?', day).mode).toBe('unspecified')
    expect(parseCronField('?', hour).mode).toBe('every')
  })
})

describe('命中的值', () => {
  it('按名称写的工作日区间命中周一到周五', () => {
    expect([
      ...matchedCronValues(parseCronField('MON-FRI', week), week) ?? [],
    ]).toEqual([1, 2, 3, 4, 5])
  })

  it('星期的步长数到 7，落在 7 上的是周日', () => {
    expect([
      ...matchedCronValues(parseCronField('1/3', week), week) ?? [],
    ]).toEqual([1, 4, 0])
  })

  it('不限与没选值都不收窄', () => {
    expect(matchedCronValues(parseCronField('*', week), week)).toBeNull()
    expect(matchedCronValues(parseCronField('?', week), week)).toBeNull()
  })
})
