/**
 * cron-fields.ts：Cron 构建器里一个字段与表达式那一段的互转
 *
 * 锁定：区间认数字也认英文缩写；星期的 7 就是周日；构建器放不下的写法展开成若干个值，含义与后端一致，
 * 打开构建器改别的字段时，这一段写回去还是原来的意思
 */
import type { CronFieldRange } from '~/components/common/cron-fields'
import { describe, expect, it } from 'vitest'
import { matchedCronValues, nextCronRuns, parseCronField, stringifyCronField } from '~/components/common/cron-fields'

const second: CronFieldRange = {
  key: 'second',
  min: 0,
  max: 59,
  unspecified: false,
}
const minute: CronFieldRange = {
  key: 'minute',
  min: 0,
  max: 59,
  unspecified: false,
}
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

/** 6 段表达式从某一刻（本地时间）起的头几次执行，写成「月-日 星期 时:分:秒」 */
function runsOf(expression: string, from: string, count: number): string[] {
  const [sec = '*', min = '*', hr = '*', dom = '*', mon = '*', dow = '*'] = expression.split(' ')
  const matched = (text: string, def: CronFieldRange) => matchedCronValues(parseCronField(text, def), def)
  const pad = (value: number) => String(value).padStart(2, '0')
  return nextCronRuns({
    second: matched(sec, second),
    minute: matched(min, minute),
    hour: matched(hr, hour),
    day: matched(dom, day),
    month: matched(mon, month),
    week: matched(dow, week),
  }, new Date(from), count).map(run => `${pad(run.getMonth() + 1)}-${pad(run.getDate())} ${'日一二三四五六'[run.getDay()]} ${pad(run.getHours())}:${pad(run.getMinutes())}:${pad(run.getSeconds())}`)
}

describe('接下来几次执行', () => {
  // 2026-12-19 是周六
  const from = '2026-12-19T10:00:00'

  it('日与周都写了：任一命中就执行（13 号，或每个周五）', () => {
    expect(runsOf('0 0 0 13 * 5', from, 5)).toEqual([
      '12-25 五 00:00:00',
      '01-01 五 00:00:00',
      '01-08 五 00:00:00',
      '01-13 三 00:00:00',
      '01-15 五 00:00:00',
    ])
  })

  it('同一天日与周都命中只执行一次', () => {
    // 2027-08-13 既是 13 号又是周五
    expect(runsOf('0 0 0 13 * 5', '2027-08-07T00:00:00', 2)).toEqual([
      '08-13 五 00:00:00',
      '08-20 五 00:00:00',
    ])
  })

  it('带步长的日也算写了：10 天一次与每个周一取并集', () => {
    expect(runsOf('0 0 8 */10 * 1', from, 4)).toEqual([
      '12-21 一 08:00:00',
      '12-28 一 08:00:00',
      '12-31 四 08:00:00',
      '01-01 五 08:00:00',
    ])
  })

  it.each([
    [
      '0 0 0 ? * 1',
      ['12-21 一 00:00:00', '12-28 一 00:00:00'],
    ],
    [
      '0 0 0 * * 1',
      ['12-21 一 00:00:00', '12-28 一 00:00:00'],
    ],
    [
      '0 0 0 1 * ?',
      ['01-01 五 00:00:00', '02-01 一 00:00:00'],
    ],
    [
      '0 0 0 1 * *',
      ['01-01 五 00:00:00', '02-01 一 00:00:00'],
    ],
  ])('只写了日或周的一个，只看写了的那个：%s', (expression, expected) => {
    expect(runsOf(expression, from, 2)).toEqual(expected)
  })

  it('月份仍要命中：并集只在日与周之间', () => {
    expect(runsOf('0 30 9 15 3 1', from, 3)).toEqual([
      '03-01 一 09:30:00',
      '03-08 一 09:30:00',
      '03-15 一 09:30:00',
    ])
  })

  it('从下一秒算起，当前这一秒不算', () => {
    expect(runsOf('*/20 * * * * ?', '2026-12-19T10:00:20', 3)).toEqual([
      '12-19 六 10:00:40',
      '12-19 六 10:01:00',
      '12-19 六 10:01:20',
    ])
  })

  it('有一段什么都命中不了：没有执行时间', () => {
    expect(nextCronRuns({
      second: new Set([0]),
      minute: new Set(),
      hour: null,
      day: null,
      month: null,
      week: null,
    }, new Date(from), 3)).toEqual([])
  })
})
