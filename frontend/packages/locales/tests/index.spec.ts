/**
 * 附加语言：登记的校验、可选区域，以及只翻了一部分时缺的键回落 en-US
 */
import { describe, expect, it } from 'vitest'
import { additionalLanguages, availableLocales, i18n, isLocale, LOCALES, registerLanguage, setLocale } from '~/locales'

describe('附加语言', () => {
  it('区域要形如 hi-IN，不能与内置区域或已登记的重名', () => {
    expect(() => registerLanguage({ code: 'hindi', name: 'हिन्दी', loaders: [] })).toThrow('Invalid language code')
    expect(() => registerLanguage({ code: 'zh-CN', name: '中文', loaders: [] })).toThrow('already registered')
    registerLanguage({ code: 'th-TH', name: 'ไทย', loaders: [] })
    expect(() => registerLanguage({ code: 'th-TH', name: 'ไทย', loaders: [] })).toThrow('already registered')
    expect(additionalLanguages()).toContainEqual({ code: 'th-TH', name: 'ไทย' })
    expect(availableLocales()).toEqual([...LOCALES, 'th-TH'])
    expect(isLocale('th-TH')).toBe(true)
    expect(isLocale('xx-YY')).toBe(false)
  })

  it('切过去时先装 en-US：翻了的键用附加语言，没翻的回落英文', async () => {
    registerLanguage({
      code: 'hi-IN',
      name: 'हिन्दी',
      loaders: [
        async () => ({
          default: {
            common: {
              actions: { cancel: 'रद्द करें' },
            },
          },
        }),
      ],
    })
    await setLocale('hi-IN')
    expect(i18n.global.locale.value).toBe('hi-IN')
    expect(document.documentElement.lang).toBe('hi-IN')
    expect(i18n.global.t('common.actions.cancel')).toBe('रद्द करें')
    expect(i18n.global.t('common.actions.save')).toBe('Save')
    await setLocale('en-US')
  })
})
