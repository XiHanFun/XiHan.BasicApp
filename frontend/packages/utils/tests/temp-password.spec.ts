import { describe, expect, it } from 'vitest'
import { generateTempPassword } from '~/utils/temp-password'

describe('generateTempPassword', () => {
  it('满足后端密码策略（至少 8 位、含字母与数字），且不含易混淆字符', () => {
    for (let i = 0; i < 20; i++) {
      const password = generateTempPassword()
      expect(password).toHaveLength(12)
      expect(password).toMatch(/[a-z]/i)
      expect(password).toMatch(/\d/)
      expect(password).not.toMatch(/[0O1lI]/)
    }
  })
})
