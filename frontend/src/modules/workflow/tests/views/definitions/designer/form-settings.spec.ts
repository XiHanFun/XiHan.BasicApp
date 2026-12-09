/**
 * 流程定义表单设置（form-settings.ts）的单元测试
 *
 * 锁定：读出绑定、可发起范围与开始节点和人工任务的字段权限；写回时只写与缺省不同的权限、空的可发起范围不写、
 * 不绑定表单时节点上不留字段权限，文档里别的内容原样保留；写回的文档经设计器编解码往返不丢表单设置
 */
import type { WorkflowJsonDefinition } from '~/designers/flow'
import { describe, expect, it } from 'vitest'
import { openDefinition, serializeDefinition } from '@/modules/workflow/views/definitions/designer/definition-codec'
import { accessOf, defaultAccess, keepFields, readFormSettings, withAccess, writeFormSettings } from '@/modules/workflow/views/definitions/designer/form-settings'

const definition: WorkflowJsonDefinition = {
  name: 'leave',
  displayName: '请假',
  nodes: [
    {
      id: 'start',
      activityType: 'Start',
      displayName: '开始',
      properties: {
        FormFields: { phone: 'Hidden', bogus: 'write' },
      },
    },
    {
      id: 'approve',
      activityType: 'UserTask',
      displayName: '主管审批',
      properties: {
        AssigneeRules: [
          {
            type: 'Role',
            values: ['manager'],
          },
        ],
        FormFields: { days: 'Write' },
      },
    },
    { id: 'gate', activityType: 'Decision', properties: {} },
    {
      id: 'end',
      activityType: 'End',
      properties: { Outcome: 'approved' },
    },
  ],
  transitions: [
    { id: 't1', sourceNodeId: 'start', targetNodeId: 'approve' },
    { id: 't2', sourceNodeId: 'approve', targetNodeId: 'gate' },
    { id: 't3', sourceNodeId: 'gate', targetNodeId: 'end' },
  ],
  properties: {
    form: { template: 'leave', version: 2 },
    starters: {
      roles: ['staff'],
      users: [],
    },
    designerLayout: {
      start: { x: 0, y: 0 },
    },
  },
}

describe('读出', () => {
  it('绑定、可发起范围与开始节点和人工任务的字段权限；写法不对的权限不读', () => {
    const settings = readFormSettings(definition)

    expect(settings.binding).toEqual({ template: 'leave', version: 2 })
    expect(settings.starters).toEqual({
      roles: ['staff'],
      departments: [],
      users: [],
    })
    expect(settings.nodes).toEqual([
      {
        id: 'start',
        name: '开始',
        activityType: 'Start',
        fields: { phone: 'Hidden' },
      },
      {
        id: 'approve',
        name: '主管审批',
        activityType: 'UserTask',
        fields: { days: 'Write' },
      },
    ])
  })

  it('没有绑定与可发起范围时为空', () => {
    const settings = readFormSettings({
      nodes: [
        { id: 'start', activityType: 'Start' },
      ],
    })

    expect(settings.binding).toBeNull()
    expect(settings.starters).toEqual({ roles: [], departments: [], users: [] })
    expect(settings.nodes[0]?.fields).toEqual({})
  })
})

describe('字段权限', () => {
  it('开始节点缺省可写、人工任务缺省只读；与缺省相同的不记', () => {
    const [start, approve] = readFormSettings(definition).nodes

    expect([
      defaultAccess('Start'),
      defaultAccess('UserTask'),
    ]).toEqual(['Write', 'Read'])
    expect([
      accessOf(start!, 'reason'),
      accessOf(start!, 'phone'),
      accessOf(approve!, 'reason'),
    ]).toEqual(['Write', 'Hidden', 'Read'])
    expect(withAccess(start!, 'phone', 'Write').fields).toEqual({})
    expect(withAccess(approve!, 'reason', 'Hidden').fields).toEqual({ days: 'Write', reason: 'Hidden' })
    expect(start!.fields).toEqual({ phone: 'Hidden' })
  })

  it('换模板时去掉新模板里没有的字段', () => {
    const nodes = keepFields(readFormSettings(definition).nodes, new Set(['days']))

    expect(nodes.map(node => node.fields)).toEqual([
      {},
      { days: 'Write' },
    ])
  })
})

describe('写回', () => {
  it('写绑定与非空的可发起范围，节点只写与缺省不同的权限，别的内容原样保留', () => {
    const settings = readFormSettings(definition)
    const written = writeFormSettings(definition, {
      binding: { template: 'leave', version: 3 },
      starters: {
        roles: [],
        departments: ['hr', 'hr'],
        users: [],
      },
      nodes: [
        withAccess(settings.nodes[0]!, 'phone', 'Write'),
        settings.nodes[1]!,
      ],
    })

    expect(written.properties).toEqual({
      form: { template: 'leave', version: 3 },
      starters: {
        departments: ['hr'],
      },
      designerLayout: {
        start: { x: 0, y: 0 },
      },
    })
    expect(written.nodes?.map(node => node.properties)).toEqual([
      {},
      {
        AssigneeRules: [
          {
            type: 'Role',
            values: ['manager'],
          },
        ],
        FormFields: { days: 'Write' },
      },
      {},
      { Outcome: 'approved' },
    ])
    expect(definition.properties?.form).toEqual({ template: 'leave', version: 2 })
  })

  it('不绑定表单时去掉绑定与节点上的字段权限；可发起范围都空时不写', () => {
    const written = writeFormSettings(definition, {
      ...readFormSettings(definition),
      binding: null,
      starters: { roles: [], departments: [], users: [] },
    })

    expect(written.properties).toEqual({
      designerLayout: {
        start: { x: 0, y: 0 },
      },
    })
    expect(written.nodes?.some(node => node.properties && 'FormFields' in node.properties)).toBe(false)
  })

  it('写回的文档经设计器编解码往返不丢表单设置', () => {
    const written = writeFormSettings(definition, readFormSettings(definition))
    const reopened = JSON.parse(serializeDefinition(openDefinition(JSON.stringify(written)))) as WorkflowJsonDefinition

    expect(readFormSettings(reopened)).toEqual(readFormSettings(written))
  })
})
