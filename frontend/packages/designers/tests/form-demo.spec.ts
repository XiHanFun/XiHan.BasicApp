/**
 * 表单演示种子（后端 backend/src/XiHan.BasicApp.Forms/Seeds/Demo）的模板文档
 *
 * 读后端随程序集发布的同一批 JSON：每张模板都要通过表单设计器的完整校验，初始值能过值校验以外的规则；
 * 演示流程（backend/src/XiHan.BasicApp.Workflow/Seeds/Demo）绑定的模板与字段权限里的字段都要在模板里
 */
import type { FormDocument } from '@xihan-form/core'
import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { scopeKeys, validateDocument, validateValues } from '@xihan-form/core'
import { describe, expect, it } from 'vitest'

const backend = join(__dirname, '..', '..', '..', '..', 'backend', 'src')
const formRoot = join(backend, 'XiHan.BasicApp.Forms', 'Seeds', 'Demo')
const workflowRoot = join(backend, 'XiHan.BasicApp.Workflow', 'Seeds', 'Demo')

const templates = readdirSync(formRoot)
  .filter(file => file.endsWith('.json'))
  .map(file => ({
    code: file.slice(0, -'.json'.length),
    document: JSON.parse(readFileSync(join(formRoot, file), 'utf8')) as FormDocument,
  }))

interface DemoWorkflow {
  name: string
  nodes: { id: string, properties?: { FormFields?: Record<string, string> } }[]
  properties?: { form?: { template: string, version: number } }
}

const workflows = readdirSync(workflowRoot)
  .filter(file => file.endsWith('.json'))
  .map(file => JSON.parse(readFileSync(join(workflowRoot, file), 'utf8')) as DemoWorkflow)

describe('演示表单模板', () => {
  it('至少有一张', () => {
    expect(templates.map(t => t.code)).toContain('demo.leave-form')
  })

  it.each(templates)('$code 通过设计器的完整校验', ({ document }) => {
    expect(validateDocument(document).filter(issue => issue.severity !== 'warning')).toEqual([])
  })

  it('请假申请单填好后通过值校验，空表报出必填项', () => {
    const leave = templates.find(t => t.code === 'demo.leave-form')!.document

    expect(validateValues(leave, {
      leaveType: 'annual',
      startDate: '2026-12-21',
      days: 2.5,
      reason: '回老家',
      handover: 'lead',
    })).toEqual([])
    expect(validateValues(leave, {}).map(issue => issue.path.join('.')).sort()).toEqual([
      'days',
      'leaveType',
      'reason',
      'startDate',
    ])
  })
})

describe('演示流程的表单绑定', () => {
  const bound = workflows.filter(w => w.properties?.form)

  it('有绑定表单的演示流程', () => {
    expect(bound.map(w => w.name)).toContain('demo-leave-form')
  })

  it.each(bound)('$name 绑定的模板存在，字段权限里的字段都在模板里', (workflow) => {
    const template = templates.find(t => t.code === workflow.properties!.form!.template)
    expect(template).toBeDefined()
    const keys = new Set(scopeKeys(template!.document, null))
    const referenced = workflow.nodes.flatMap(node => Object.keys(node.properties?.FormFields ?? {}))

    expect(referenced.filter(key => !keys.has(key))).toEqual([])
    expect(referenced.length).toBeGreaterThan(0)
  })
})
