import { describe, expect, it } from 'vitest'
import { ApiError } from '~/request'
import { blankToNull, errorText, orDash } from '../text'

describe('blankToNull', () => {
  it('没填与只有空白都是 null，其余去掉首尾空白', () => {
    expect([null, undefined, '', '  '].map(blankToNull)).toEqual([null, null, null, null])
    expect(blankToNull(' 说明 文字 ')).toBe('说明 文字')
  })
})

describe('orDash', () => {
  it('空值显示成短横，0 与 false 照样显示', () => {
    expect([null, undefined, ''].map(orDash)).toEqual(['-', '-', '-'])
    expect([0, false, 'a'].map(orDash)).toEqual(['0', 'false', 'a'])
  })
})

describe('errorText', () => {
  it('后端返回的错误只取说明，不带错误码与类型前缀', () => {
    const error = new ApiError(409, { code: 'SETTINGS_CONFLICT_001', detail: '编码已存在' })
    expect(errorText(error)).toBe('编码已存在')
    expect(errorText(new Error('网络不通'))).toBe('网络不通')
  })

  it('抛出来的不是 Error 时能取到文字就取，取不到为空串', () => {
    expect(errorText('超时')).toBe('超时')
    expect(errorText({ message: '已取消' })).toBe('已取消')
    expect(errorText({})).toBe('')
    expect(errorText(undefined)).toBe('')
    expect(errorText(null)).toBe('')
  })
})
