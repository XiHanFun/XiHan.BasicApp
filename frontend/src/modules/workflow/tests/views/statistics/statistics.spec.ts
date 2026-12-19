import { describe, expect, it } from 'vitest'
import { defaultRange, definitionOptions, formatDuration, toStatisticsRequest } from '../../../views/statistics/statistics'

function t(key: string, named?: Record<string, unknown>) {
  return `${key}${named
    ? JSON.stringify(named)
    : ''}`
}

describe('defaultRange', () => {
  it('从 29 天前的零点到今天零点', () => {
    const now = new Date(2026, 11, 10, 15, 30).getTime()
    expect(defaultRange(now)).toEqual([
      new Date(2026, 10, 11).getTime(),
      new Date(2026, 11, 10).getTime(),
    ])
  })
})

describe('toStatisticsRequest', () => {
  it('止取结束日次日的零点，流程空着传 null', () => {
    const range: [number, number] = [
      new Date(2026, 11, 1, 8).getTime(),
      new Date(2026, 11, 10, 23, 59).getTime(),
    ]
    expect(toStatisticsRequest(range, '')).toEqual({
      from: new Date(2026, 11, 1).toISOString(),
      to: new Date(2026, 11, 11).toISOString(),
      definitionName: null,
    })
  })

  it('跨月末照样进到次日', () => {
    const range: [number, number] = [
      new Date(2026, 0, 31).getTime(),
      new Date(2026, 0, 31).getTime(),
    ]
    expect(toStatisticsRequest(range, 'leave').to).toBe(new Date(2026, 1, 1).toISOString())
    expect(toStatisticsRequest(range, 'leave').definitionName).toBe('leave')
  })
})

describe('formatDuration', () => {
  it('没有可算的为 -', () => {
    expect(formatDuration(t, null)).toBe('-')
    expect(formatDuration(t, undefined)).toBe('-')
  })

  it('按量级换单位', () => {
    expect(formatDuration(t, 42)).toBe('workflow.statistics.duration_seconds{"s":42}')
    expect(formatDuration(t, 125)).toBe('workflow.statistics.duration_minutes{"m":2}')
    expect(formatDuration(t, 3 * 3600 + 7 * 60)).toBe('workflow.statistics.duration_hours{"h":3,"m":7}')
    expect(formatDuration(t, 2 * 86400 + 5 * 3600 + 59)).toBe('workflow.statistics.duration_days{"d":2,"h":5}')
  })
})

describe('definitionOptions', () => {
  it('按编码去重，有显示名的带上，按标签排', () => {
    const options = definitionOptions(t, [
      { name: 'leave' },
      { name: 'expense', displayName: 'Expense' },
      { name: 'leave', displayName: 'Leave' },
      { name: 'leave' },
    ])
    expect(options).toEqual([
      { value: 'expense', label: 'workflow.statistics.definition_label{"name":"Expense","code":"expense"}' },
      { value: 'leave', label: 'workflow.statistics.definition_label{"name":"Leave","code":"leave"}' },
    ])
  })

  it('同一编码有几个版本时取先出现的显示名：列表按版本降序，先出现的就是最新那一版', () => {
    const options = definitionOptions(t, [
      { name: 'leave' },
      { name: 'leave', displayName: '请假（新）' },
      { name: 'leave', displayName: '请假' },
    ])
    expect(options).toEqual([
      { value: 'leave', label: 'workflow.statistics.definition_label{"name":"请假（新）","code":"leave"}' },
    ])
  })
})
