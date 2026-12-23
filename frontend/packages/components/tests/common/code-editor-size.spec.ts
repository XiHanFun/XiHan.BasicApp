import { describe, expect, it } from 'vitest'
import { inlineEditorHeight } from '~/components/common/code-editor-size'

describe('inlineEditorHeight', () => {
  const autosize = { minRows: 2, maxRows: 4 }

  it('还没加载出来按最少行数，之后随内容走，最多到最多行数', () => {
    expect(inlineEditorHeight(autosize)).toBe('54px')
    expect(inlineEditorHeight(autosize, 32)).toBe('54px')
    expect(inlineEditorHeight(autosize, 72)).toBe('74px')
    expect(inlineEditorHeight(autosize, 900)).toBe('94px')
  })
})
