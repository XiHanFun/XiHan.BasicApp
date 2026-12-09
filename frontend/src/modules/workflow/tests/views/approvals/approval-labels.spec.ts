/**
 * 审批中心展示规则（approval-labels.ts）的单元测试
 *
 * 锁定：未配置白名单时办理结果为同意与驳回，白名单去掉超时与重复项；标准结果有文案、业务自定义结果原样显示；
 * 实例状态文案与流程实例页同一组键；运行、挂起与故障算进行中；每种审批记录动作都有各自的文案；
 * 批量同意全办掉是成功提示，有办不了的是警示并带上第一条原因
 */
import { describe, expect, it } from 'vitest'
import { approveSummary, handleOutcomes, instanceStatusLabel, isActiveInstance, outcomeLabel, recordActionLabel } from '@/modules/workflow/views/approvals/approval-labels'
import { WorkflowInstanceStatus, WorkflowTaskRecordAction } from '~/contracts'

/** 原样返回文案键，断言文案选择而不依赖语言包 */
const t = (key: string) => key

/** 文案键带上参数，断言传给文案的取值 */
const tn = (key: string, named?: Record<string, unknown>) => `${key}${JSON.stringify(named ?? {})}`

describe('审批中心展示规则', () => {
  it('未配置白名单时办理结果为同意与驳回', () => {
    expect(handleOutcomes([])).toEqual(['approved', 'rejected'])
    expect(handleOutcomes(['', '  '])).toEqual(['approved', 'rejected'])
  })

  it('白名单按原样给出，去掉超时与重复项', () => {
    expect(handleOutcomes([
      'approved',
      'returned',
      'timeout',
      'approved',
    ])).toEqual(['approved', 'returned'])
  })

  it('标准结果有文案，业务自定义结果原样显示，空值为空串', () => {
    expect(outcomeLabel(t, 'approved')).toBe('workflow.instances.outcome_approved')
    expect(outcomeLabel(t, 'timeout')).toBe('workflow.instances.outcome_timeout')
    expect(outcomeLabel(t, 'returned')).toBe('returned')
    expect(outcomeLabel(t, null)).toBe('')
  })

  it('实例状态文案复用流程实例页，每种状态各有一条', () => {
    expect(instanceStatusLabel(t, 'Running')).toBe('workflow.instances.status_running')
    const labels = WorkflowInstanceStatus.map(status => instanceStatusLabel(t, status))
    expect(new Set(labels).size).toBe(labels.length)
  })

  it('运行、挂起与故障都算进行中（发起人仍可撤回）', () => {
    expect(isActiveInstance('Running')).toBe(true)
    expect(isActiveInstance('Suspended')).toBe(true)
    expect(isActiveInstance('Faulted')).toBe(true)
    expect(isActiveInstance('Completed')).toBe(false)
    expect(isActiveInstance('Canceled')).toBe(false)
  })

  it('每种审批记录动作都有文案键', () => {
    const labels = WorkflowTaskRecordAction.map(action => recordActionLabel(t, action))
    expect(new Set(labels).size).toBe(labels.length)
  })
})

describe('批量同意的结果提示', () => {
  it('全办掉是成功，带办掉的条数', () => {
    expect(approveSummary(tn, {
      succeeded: ['a', 'b'],
      failed: [],
    })).toEqual({
      tone: 'success',
      text: 'workflow.approvals.msg_batch_approved{"count":2}',
    })
  })

  it('有办不了的是警示，带上条数与第一条原因', () => {
    expect(approveSummary(tn, {
      succeeded: ['a'],
      failed: [
        { message: '要填写表单' },
        { message: '找不到' },
      ],
    })).toEqual({
      tone: 'warning',
      text: 'workflow.approvals.msg_batch_partial{"ok":1,"failed":2,"message":"要填写表单"}',
    })
  })
})
