/**
 * 流程定义推演（definition-simulation.ts）的单元测试
 *
 * 锁定：从定义文档读出审批节点与可选结论（没配白名单为同意与驳回、去掉超时）；初值每个节点同意；
 * 变量要是 JSON 对象；请求带上每个节点的结论；结束方式的文案与色调；每一步的标题与说明行
 */
import type { SimulationStep } from '@/modules/workflow/views/definitions/definition-simulation'
import { describe, expect, it } from 'vitest'
import { simulationEnd, simulationForm, simulationNodes, simulationProblems, simulationStepLines, simulationStepTitle, toSimulationRequest } from '@/modules/workflow/views/definitions/definition-simulation'

function t(key: string, named?: Record<string, unknown>) {
  return named
    ? `${key}${JSON.stringify(named)}`
    : key
}

const document = JSON.stringify({
  nodes: [
    { id: 'start', activityType: 'Start' },
    { id: 'first', activityType: 'UserTask', displayName: '初审' },
    {
      id: 'pick',
      activityType: 'UserTask',
      properties: {
        AllowedOutcomes: ['pass', 'timeout', 'back'],
      },
    },
    { id: 'end', activityType: 'End' },
  ],
})

function step(patch: Partial<SimulationStep> = {}): SimulationStep {
  return {
    nodeId: 'first',
    nodeName: '初审',
    activityType: 'UserTask',
    assignees: [],
    outcome: null,
    simulated: true,
    faultMessage: null,
    ...patch,
  }
}

describe('推演条件', () => {
  it('读出审批节点：没有显示名用 ID，白名单去掉超时', () => {
    expect(simulationNodes(document)).toEqual([
      {
        nodeId: 'first',
        nodeName: '初审',
        outcomes: ['approved', 'rejected'],
      },
      {
        nodeId: 'pick',
        nodeName: 'pick',
        outcomes: ['pass', 'back'],
      },
    ])
    expect(simulationNodes('not json')).toEqual([])
    expect(simulationNodes('{"nodes":{}}')).toEqual([])
  })

  it('初值：每个节点同意，没有同意时取第一个结论', () => {
    expect(simulationForm(simulationNodes(document))).toEqual({
      starterId: null,
      variables: '',
      outcomes: { first: 'approved', pick: 'pass' },
    })
  })

  it('变量为空或 JSON 对象', () => {
    const form = simulationForm([])
    expect(simulationProblems(t, form).variables).toBe(false)
    expect(simulationProblems(t, { ...form, variables: '{"amount":1}' }).variables).toBe(false)
    for (const bad of ['[1]', '1'])
      expect(simulationProblems(t, { ...form, variables: bad }).variables).toBe('common.input_problems.json_object')
    expect(simulationProblems(t, { ...form, variables: '{' }).variables).toBe('common.input_problems.json')
  })

  it('请求带上每个节点的结论，空变量不传', () => {
    const nodes = simulationNodes(document)
    const form = {
      ...simulationForm(nodes),
      starterId: 'u1',
      outcomes: { first: 'rejected' },
    }
    expect(toSimulationRequest('d1', form, nodes)).toEqual({
      id: 'd1',
      variables: null,
      starterId: 'u1',
      outcomes: [
        { nodeId: 'first', outcome: 'rejected' },
        { nodeId: 'pick', outcome: 'approved' },
      ],
    })
  })
})

describe('推演结果', () => {
  it('结束方式的文案与色调', () => {
    expect(simulationEnd(t, { end: 'Completed', outcome: 'approved', stoppedAtNodeName: null })).toEqual({ label: 'workflow.definitions.simulate_end_completed{"outcome":"workflow.instances.outcome_approved"}', tone: 'success' })
    expect(simulationEnd(t, { end: 'Completed', outcome: 'rejected', stoppedAtNodeName: null }).tone).toBe('danger')
    expect(simulationEnd(t, { end: 'Faulted', outcome: null, stoppedAtNodeName: '初审' })).toEqual({ label: 'workflow.definitions.simulate_end_faulted{"node":"初审"}', tone: 'danger' })
    expect(simulationEnd(t, { end: 'Looped', outcome: null, stoppedAtNodeName: '初审' }).tone).toBe('warning')
    expect(simulationEnd(t, { end: 'Stalled', outcome: null, stoppedAtNodeName: null }).label).toBe('workflow.definitions.simulate_end_stalled{"node":"-"}')
    expect(simulationEnd(t, { end: 'Terminated', outcome: null, stoppedAtNodeName: null }).label).toBe('workflow.definitions.simulate_end_terminated')
  })

  it('标题用显示名，没写显示名的开始与结束节点用「发起」「结束」', () => {
    expect(simulationStepTitle(t, step())).toBe('初审')
    expect(simulationStepTitle(t, step({ nodeId: 'start', nodeName: 'start', activityType: 'Start' }))).toBe('workflow.approvals.step_started')
    expect(simulationStepTitle(t, step({ nodeId: 'approved', nodeName: 'approved', activityType: 'End' }))).toBe('workflow.approvals.step_end')
    expect(simulationStepTitle(t, step({ nodeId: 'approved', nodeName: '通过', activityType: 'End' }))).toBe('通过')
    expect(simulationStepTitle(t, step({ nodeId: 'log', nodeName: 'log', activityType: 'Log' }))).toBe('log')
  })

  it('每一步列出受理人、结论、没执行的说明与出的错', () => {
    expect(simulationStepLines(t, step({
      assignees: [
        { userId: 'u1', name: '张三' },
        { userId: null, name: 'role:x' },
      ],
      outcome: 'approved',
    }))).toEqual([
      'workflow.definitions.simulate_assignees{"users":"张三、role:x"}',
      'workflow.definitions.simulate_outcome{"outcome":"workflow.instances.outcome_approved"}',
    ])
    expect(simulationStepLines(t, step({ activityType: 'Http', simulated: false }))).toEqual(['workflow.definitions.simulate_skipped'])
    expect(simulationStepLines(t, step({ faultMessage: '找不到受理人' }))).toEqual(['找不到受理人'])
    expect(simulationStepLines(t, step())).toEqual([])
  })
})
