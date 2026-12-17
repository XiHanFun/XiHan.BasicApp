import { describe, expect, it } from 'vitest'
import { htmlPlainText } from '~/components/common/rich-text'

describe('富文本正文的纯文字', () => {
  it('去掉标签，块与块之间换行', () => {
    expect(htmlPlainText('<h1>停机通知</h1><p>今晚 <strong>22:00</strong> 起维护</p>')).toBe('停机通知\n今晚 22:00 起维护')
  })

  it('脚本与图片不成文字', () => {
    expect(htmlPlainText('<p>正文</p><script>alert(1)</script><img src="x.png">')).toBe('正文')
  })

  it('空串与只有空段落都是空', () => {
    expect(htmlPlainText('')).toBe('')
    expect(htmlPlainText('<p></p>')).toBe('')
  })
})
