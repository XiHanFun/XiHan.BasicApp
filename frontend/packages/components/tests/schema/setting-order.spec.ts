/**
 * 个人设置里还没有的条目放到缺省位置，存过的先后不变
 */
import { describe, expect, it } from 'vitest'
import { insertByDefaultOrder } from '~/components/schema/setting-order'

/** 用键列出合并后的顺序 */
function merge(saved: string[], defaults: string[]): string[] {
  const toItems = (keys: string[]) => keys.map(key => ({ key }))
  return insertByDefaultOrder(toItems(saved), toItems(defaults)).map(item => item.key)
}

describe('insertByDefaultOrder', () => {
  it('新条目跟在缺省顺序里前一项的后面', () => {
    expect(merge(['a', 'b', 'd'], ['a', 'b', 'c', 'd'])).toStrictEqual(['a', 'b', 'c', 'd'])
  })

  it('用户换过先后的照旧，新条目跟着它的前一项走', () => {
    expect(merge(['d', 'b', 'a'], ['a', 'b', 'c', 'd'])).toStrictEqual(['d', 'b', 'c', 'a'])
  })

  it('连着新加几项时保持它们的缺省先后', () => {
    expect(merge(['a', 'd'], ['a', 'b', 'c', 'd'])).toStrictEqual(['a', 'b', 'c', 'd'])
  })

  it('新条目本来排第一的放最前，本来排最后的放最后', () => {
    expect(merge(['b', 'c'], ['a', 'b', 'c', 'd'])).toStrictEqual(['a', 'b', 'c', 'd'])
  })

  it('什么都没存过时就是缺省顺序', () => {
    expect(merge([], ['a', 'b'])).toStrictEqual(['a', 'b'])
  })
})
