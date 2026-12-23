import { describe, expect, it } from 'vitest'
import { jsonTextProblem } from '~/utils/json-text'

const t = (key: string) => key

describe('jsonTextProblem', () => {
  it('空白即没填，不校验', () => {
    for (const shape of ['any', 'object', 'array'] as const) {
      expect(jsonTextProblem(t, '', shape)).toBe(false)
      expect(jsonTextProblem(t, ' \n ', shape)).toBe(false)
    }
  })

  it('先看是不是合法 JSON，再看最外层的形状', () => {
    expect(jsonTextProblem(t, '{a:1}')).toBe('common.input_problems.json')
    expect(jsonTextProblem(t, '{"a":1,}', 'object')).toBe('common.input_problems.json')
    expect(jsonTextProblem(t, '[1', 'array')).toBe('common.input_problems.json')
    for (const text of ['1', '"a"', 'null', '[]', '{}'])
      expect(jsonTextProblem(t, text), text).toBe(false)
    for (const text of ['1', '"a"', 'null', '[]'])
      expect(jsonTextProblem(t, text, 'object'), text).toBe('common.input_problems.json_object')
    for (const text of ['1', '"a"', 'null', '{}'])
      expect(jsonTextProblem(t, text, 'array'), text).toBe('common.input_problems.json_array')
    expect(jsonTextProblem(t, '{"a":1}', 'object')).toBe(false)
    expect(jsonTextProblem(t, '[1]', 'array')).toBe(false)
  })
})
