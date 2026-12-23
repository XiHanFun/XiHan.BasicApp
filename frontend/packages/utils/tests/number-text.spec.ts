import { describe, expect, it } from 'vitest'
import { isDecimalText, numberTextProblem } from '~/utils/number-text'

const t = (key: string) => key

describe('数字文本', () => {
  it('认十进制写法：正负号、小数、指数与超出双精度的长整数，首尾空白不计', () => {
    for (const text of [
      '0',
      '-1.50',
      '+2',
      '.5',
      '3.',
      '1e3',
      '12345678901234567890',
      ' 7 ',
    ])
      expect(isDecimalText(text), text).toBe(true)
  })

  it('不认千分位、十六进制、非数与超出 decimal 的', () => {
    for (const text of [
      '',
      'abc',
      '1,000',
      '0x1F',
      'Infinity',
      'NaN',
      '1 2',
      '1e40',
    ])
      expect(isDecimalText(text), text).toBe(false)
  })

  it('空白即没填，不报问题', () => {
    expect(numberTextProblem(t, ' ')).toBe(false)
    expect(numberTextProblem(t, '1.5')).toBe(false)
    expect(numberTextProblem(t, 'abc')).toBe('common.input_problems.number')
  })
})
