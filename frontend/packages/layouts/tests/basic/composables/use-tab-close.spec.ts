/**
 * 关闭标签的算法：要关哪些、由谁接替；不可关闭的一律留着
 */
import type { TabItem } from '~/types'
import { describe, expect, it } from 'vitest'
import { planTabClose } from '~/layouts/basic/composables/use-tab-close'

/** 名字以 ! 开头的是不可关闭的标签 */
function tabs(...names: string[]): TabItem[] {
  return names.map((name) => {
    const path = name.replace('!', '')
    return {
      key: path,
      path,
      title: path,
      closable: !name.startsWith('!'),
    }
  })
}

const HOME = '/home'

describe('planTabClose', () => {
  it('只关这一个：左邻接替，关的是第一个就由右邻接替', () => {
    const open = tabs('/a', '/b', '/c')
    expect(planTabClose(open, 'self', '/b', HOME)).toEqual({
      keys: ['/b'],
      next: '/a',
    })
    expect(planTabClose(open, 'self', '/a', HOME)).toEqual({
      keys: ['/a'],
      next: '/b',
    })
  })

  it('最后一个也关掉：回首页', () => {
    expect(planTabClose(tabs('/only'), 'self', '/only', HOME)).toEqual({
      keys: ['/only'],
      next: HOME,
    })
  })

  it('不可关闭的标签关不掉', () => {
    expect(planTabClose(tabs('!/a', '/b'), 'self', '/a', HOME).keys).toEqual([])
  })

  it.each([
    [
      'others',
      ['/a', '/c'],
    ],
    [
      'left',
      ['/a'],
    ],
    [
      'right',
      ['/c'],
    ],
  ] as const)('%s：作准的那个与不可关闭的都留着，由作准的接替', (scope, keys) => {
    expect(planTabClose(tabs('!/pin', '/a', '/b', '/c', '!/fixed'), scope, '/b', HOME)).toEqual({ keys, next: '/b' })
  })

  it('全部关闭：留下的第一个接替，一个都不剩就回首页', () => {
    expect(planTabClose(tabs('/a', '!/pin', '/b'), 'all', '/b', HOME)).toEqual({
      keys: ['/a', '/b'],
      next: '/pin',
    })
    expect(planTabClose(tabs('/a', '/b'), 'all', '/b', HOME)).toEqual({
      keys: ['/a', '/b'],
      next: HOME,
    })
  })

  it.each(['self', 'left', 'right'] as const)('作准的标签已经不在：%s 什么都不关', (scope) => {
    expect(planTabClose(tabs('/a', '/b'), scope, '/gone', HOME).keys).toEqual([])
  })
})
