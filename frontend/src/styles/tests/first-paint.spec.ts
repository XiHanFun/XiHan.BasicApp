/**
 * 首屏加载圈的颜色写在 index.html 里（应用挂载前取不到常量），亮暗两套都与缺省主色一致
 */
import { readFileSync } from 'node:fs'
import { describe, expect, it } from 'vitest'
import { DEFAULT_THEME_COLOR } from '~/constants'

// 地址先存变量：字面量直接写进 new URL 会被 Vite 换成资源地址，读不到文件
const INDEX_HTML = '../../../index.html'

describe('首屏加载圈', () => {
  it('亮暗两套的颜色都是缺省主色', () => {
    const html = readFileSync(new URL(INDEX_HTML, import.meta.url), 'utf8')
    const colors = [
      ...html.matchAll(/border-top-color: ([^;]+);/g),
    ].map(match => match[1])

    expect(colors).toEqual([DEFAULT_THEME_COLOR, DEFAULT_THEME_COLOR])
  })
})
