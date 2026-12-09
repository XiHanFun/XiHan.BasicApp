/**
 * 发起中心分组与检索（launch-groups.ts）的单元测试
 *
 * 锁定：按分类分组、保持后端给的顺序，没有分类的归到最后；关键字匹配标题、说明、分类、编码与表单名称，不分大小写
 */
import type { WorkflowLaunch } from '@/modules/workflow/views/launch/launch-groups'
import { describe, expect, it } from 'vitest'
import { groupLaunches, matchesLaunch } from '@/modules/workflow/views/launch/launch-groups'

function launch(name: string, category: string | null, extra: Partial<WorkflowLaunch> = {}): WorkflowLaunch {
  return {
    name,
    version: 1,
    title: name,
    description: null,
    category,
    templateCode: 'leave',
    templateName: 'Leave form',
    ...extra,
  }
}

const items = [
  launch('expense', 'Finance'),
  launch('misc', null),
  launch('leave', 'HR', { title: 'Leave request', description: 'Annual and sick leave' }),
  launch('travel', 'Finance', { templateName: 'Trip sheet' }),
  launch('blank', '  '),
]

describe('分组', () => {
  it('按分类分组、保持原顺序，没有分类的放在最后', () => {
    expect(groupLaunches(items).map(group => [
      group.category,
      group.items.map(item => item.name),
    ])).toEqual([
      [
        'Finance',
        ['expense', 'travel'],
      ],
      [
        'HR',
        ['leave'],
      ],
      [
        null,
        ['misc', 'blank'],
      ],
    ])
  })

  it('先按关键字筛，再分组；空组不出现', () => {
    expect(groupLaunches(items, 'trip').map(group => group.items.map(item => item.name))).toEqual([
      ['travel'],
    ])
    expect(groupLaunches(items, 'nothing')).toEqual([])
  })
})

describe('检索', () => {
  it('匹配标题、说明、分类、编码与表单名称，不分大小写；空关键字都匹配', () => {
    const leave = items[2]!

    expect([
      'leave request',
      'SICK',
      'hr',
      'LEAVE',
      'leave form',
      '  ',
    ].map(keyword => matchesLaunch(leave, keyword))).toEqual([true, true, true, true, true, true])
    expect(matchesLaunch(leave, 'finance')).toBe(false)
  })
})
