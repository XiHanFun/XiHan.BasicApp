/**
 * src/languages/<区域>/ 的发现：目录名是区域，language.ts 给出名字，同目录的其余文件是文案加载器
 */
import { describe, expect, it } from 'vitest'
import { registerLanguages } from '@/app/languages'
import { additionalLanguages, i18n, setLocale } from '~/locales'

describe('registerLanguages', () => {
  it('按目录登记附加语言，只带自己目录里的文案', async () => {
    registerLanguages(
      {
        '/src/languages/vi-VN/language.ts': {
          default: { name: 'Tiếng Việt' },
        },
      },
      {
        '/src/languages/vi-VN/shell.ts': async () => ({
          default: {
            common: {
              actions: { save: 'Lưu' },
            },
          },
        }),
        '/src/languages/sw-KE/shell.ts': async () => ({
          default: {
            common: {
              actions: { save: 'Hifadhi' },
            },
          },
        }),
      },
    )
    expect(additionalLanguages()).toContainEqual({ code: 'vi-VN', name: 'Tiếng Việt' })
    expect(additionalLanguages().some(language => language.code === 'sw-KE')).toBe(false)
    await setLocale('vi-VN')
    expect(i18n.global.t('common.actions.save')).toBe('Lưu')
    expect(i18n.global.t('common.actions.cancel')).toBe('Cancel')
    await setLocale('en-US')
  })
})
