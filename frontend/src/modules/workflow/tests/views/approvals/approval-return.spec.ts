/**
 * 退回目标选项（approval-return.ts）的单元测试
 *
 * 锁定：第一个节点标为「上一步」、发起人排在节点之后；没有节点也不能退回给发起人时不能退回
 */
import { describe, expect, it } from 'vitest'
import { canReturn, returnOptions, STARTER_TARGET } from '@/modules/workflow/views/approvals/approval-return'

function t(key: string, named?: Record<string, unknown>) {
  return named
    ? `${key}${JSON.stringify(named)}`
    : key
}

const targets = [
  { nodeId: 'second', nodeName: '复核' },
  { nodeId: 'first', nodeName: '初审' },
]

describe('退回目标', () => {
  it('第一个节点是上一步，发起人排在最后', () => {
    expect(returnOptions(t, { returnTargets: targets, canReturnToStarter: true })).toEqual([
      { label: 'workflow.approvals.return_previous{"node":"复核"}', value: 'second' },
      { label: '初审', value: 'first' },
      { label: 'workflow.approvals.return_starter', value: STARTER_TARGET },
    ])
  })

  it('不能退回给发起人时只有节点', () => {
    expect(returnOptions(t, { returnTargets: targets, canReturnToStarter: false }).map(option => option.value)).toEqual(['second', 'first'])
  })

  it('没有节点时只剩发起人；两样都没有时不能退回', () => {
    expect(returnOptions(t, { returnTargets: [], canReturnToStarter: true }).map(option => option.value)).toEqual([STARTER_TARGET])
    expect(canReturn({ returnTargets: [], canReturnToStarter: true })).toBe(true)
    expect(canReturn({ returnTargets: targets, canReturnToStarter: false })).toBe(true)
    expect(canReturn({ returnTargets: [], canReturnToStarter: false })).toBe(false)
  })
})
