import type { ConditionOperator, ConditionValueKind } from '@/modules/access/views/roles/permission-condition'
import { describe, expect, it } from 'vitest'
import { carryConditionValue, conditionValueProblem, fitsConditionControl, joinConditionRange, splitConditionList, splitConditionRange } from '@/modules/access/views/roles/condition-value'

function t(key: string, values?: Record<string, unknown>) {
  return `${key.replace('access.conditions.value_problems.', '')}${values
    ? JSON.stringify(values)
    : ''}`
}

/** 依次核对一组「条件值 → 问题」 */
function expectProblems(kind: ConditionValueKind, operator: ConditionOperator, cases: Array<[string, false | string]>) {
  for (const [text, problem] of cases)
    expect(conditionValueProblem(t, kind, operator, text), `${kind} ${operator} ${text}`).toBe(problem)
}

describe('条件值的拆与拼', () => {
  it('一串值：逗号、全角逗号、换行或 JSON 数组；JSON 写坏或有对象为 null', () => {
    expect(splitConditionList(' 6, 7，8\n9 ,')).toEqual(['6', '7', '8', '9'])
    expect(splitConditionList('["a,b", 2, true]')).toEqual(['a,b', '2', 'true'])
    expect(splitConditionList('["a"')).toBeNull()
    expect(splitConditionList('[{"a":1}]')).toBeNull()
  })

  it('区间：两段文本、JSON 数组或 min / max 对象，没填的一端是空串，多于两段为 null', () => {
    expect(splitConditionRange('09:00, 18:00')).toEqual(['09:00', '18:00'])
    expect(splitConditionRange('[9,18]')).toEqual(['9', '18'])
    expect(splitConditionRange('{"min":9,"max":"18"}')).toEqual(['9', '18'])
    expect(splitConditionRange('')).toEqual(['', ''])
    expect(splitConditionRange('9')).toEqual(['9', ''])
    expect(splitConditionRange(',18')).toEqual(['', '18'])
    expect(splitConditionRange('1,2,3')).toBeNull()
    expect(splitConditionRange('{"min":9}')).toBeNull()
    expect(splitConditionRange('[9')).toBeNull()
  })

  it('两端都空即没填', () => {
    expect(joinConditionRange('', '')).toBe('')
    expect(joinConditionRange('9', '')).toBe('9,')
    expect(joinConditionRange('9', '18')).toBe('9,18')
  })
})

describe('条件值的校验', () => {
  it('空白不查，判空的运算符不看值', () => {
    expectProblems('Number', 'Equals', [
      ['', false],
      ['  ', false],
    ])
    expectProblems('Number', 'IsNull', [
      ['abc', false],
    ])
  })

  it('单个值按种类查', () => {
    expectProblems('Number', 'GreaterThan', [
      ['9', false],
      ['-1.5', false],
      ['abc', 'common.input_problems.number'],
      ['1e3', 'format{"value":"1e3"}'],
    ])
    expectProblems('Boolean', 'Equals', [
      ['true', false],
      ['FALSE', false],
      ['1', false],
      ['yes', 'format{"value":"yes"}'],
    ])
    expectProblems('TimeOfDay', 'LessThan', [
      ['09:30', false],
      ['9:30', false],
      ['09:30:15', false],
      ['24:00', 'format{"value":"24:00"}'],
      ['9点', 'format{"value":"9点"}'],
    ])
    expectProblems('Date', 'Equals', [
      ['2026-10-01', false],
      ['2026-02-30', 'format{"value":"2026-02-30"}'],
      ['10-01', 'format{"value":"10-01"}'],
    ])
    expectProblems('DateTime', 'Equals', [
      ['2026-10-01T08:00', false],
      ['2026-10-01T08:00:00+08:00', false],
      ['明天', 'format{"value":"明天"}'],
    ])
    expectProblems('IpAddress', 'Equals', [
      ['10.0.0.8', false],
      ['2001:db8::1', false],
      ['10.0.0.0/8', 'ip'],
      ['10.0.0', 'ip'],
    ])
    expectProblems('String', 'Contains', [
      ['随便写', false],
    ])
  })

  it('区间要两端齐、各自写对、不颠倒；时刻可以跨零点', () => {
    expectProblems('Number', 'Between', [
      ['9,18', false],
      ['[9,18]', false],
      ['9,9', false],
      ['9,', 'range'],
      ['1,2,3', 'range'],
      ['9,abc', 'common.input_problems.number'],
      ['18,9', 'range_reversed'],
    ])
    expectProblems('Date', 'Between', [
      ['2026-10-01,2026-10-07', false],
      ['2026-10-07,2026-10-01', 'range_reversed'],
    ])
    expectProblems('TimeOfDay', 'Between', [
      ['22:00,06:00', false],
      ['22:00,25:00', 'format{"value":"25:00"}'],
    ])
  })

  it('一串值逐项查，IP 可以写网段，指出写错的那一条', () => {
    expectProblems('Number', 'In', [
      ['6,7', false],
      ['[6,7]', false],
      ['6,x', 'common.input_problems.number'],
      ['[6,', 'common.input_problems.json'],
      ['[{"a":1}]', 'format{"value":"[{\\"a\\":1}]"}'],
      [',,', 'access.conditions.msg_value_required'],
    ])
    expectProblems('IpAddress', 'NotIn', [
      ['10.0.0.0/8, 192.168.1.1', false],
      ['10.0.0.0/8,10.0.0.5/24', 'common.ip_allow_list.invalid_entry{"index":2,"value":"10.0.0.5/24"}'],
    ])
    expectProblems('String', 'In', [
      ['admin,ops', false],
      ['["admin"', 'common.input_problems.json'],
    ])
  })
})

describe('换控件', () => {
  it('控件显示不了的写法退回文本框', () => {
    expect(fitsConditionControl('TimeOfDay', '09:00')).toBe(true)
    expect(fitsConditionControl('TimeOfDay', '09:00:30')).toBe(false)
    expect(fitsConditionControl('Date', '2026-10-01')).toBe(true)
    expect(fitsConditionControl('Date', '2026/10/01')).toBe(false)
    expect(fitsConditionControl('DateTime', '2026-10-01T08:00')).toBe(true)
    expect(fitsConditionControl('DateTime', '2026-10-01T08:00:00+08:00')).toBe(false)
    expect(fitsConditionControl('Date', '')).toBe(true)
    // 数字框自己留着读不出的原文，不必退回
    expect(fitsConditionControl('Number', 'abc')).toBe(true)
  })

  it('换种类清空，原来没选属性的留着', () => {
    const number = { kind: 'Number' as const, operator: 'Equals' as const }
    expect(carryConditionValue('9', number, { kind: 'TimeOfDay', operator: 'Equals' })).toBe('')
    expect(carryConditionValue('9', { kind: undefined, operator: 'Equals' }, number)).toBe('9')
  })

  it('换运算符按形状留用得上的几项，字符串与判空原样留着', () => {
    /** 同一种类里换运算符之后的条件值 */
    const carry = (kind: ConditionValueKind, text: string, from: ConditionOperator, to: ConditionOperator) =>
      carryConditionValue(text, { kind, operator: from }, { kind, operator: to })
    expect(carry('Number', '9', 'Equals', 'GreaterThan')).toBe('9')
    expect(carry('Number', '9', 'Equals', 'Between')).toBe('9,')
    expect(carry('Number', '9,18', 'Between', 'Equals')).toBe('9')
    expect(carry('Number', '[1,2,3]', 'In', 'Between')).toBe('1,2')
    expect(carry('Number', '9,18', 'Between', 'In')).toBe('9,18')
    expect(carry('Number', '', 'Equals', 'Between')).toBe('')
    expect(carry('Number', '1,2,3', 'In', 'IsNull')).toBe('1,2,3')
    expect(carry('String', 'a,b', 'In', 'Equals')).toBe('a,b')
  })
})
