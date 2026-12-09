/**
 * 审批流程步骤条（approval-steps.ts）的单元测试
 *
 * 锁定：进行中时待办那一步是当前步、末尾补「结束」占位；同一节点的多位待办人、连续抄送与一次催办各合成一步；
 * 按审批代理转出与管理员改派各单独一步，一次跳转作废的多条待办合成一步；通过、驳回、退回、撤回与终止的色调；没有待办时当前步落在「结束」上
 */
import type { ApprovalTimelineItem } from '@/modules/workflow/views/approvals/approval-steps'
import type { WorkflowApprovalTimelineKind } from '~/contracts'
import { describe, expect, it } from 'vitest'
import { buildApprovalSteps } from '@/modules/workflow/views/approvals/approval-steps'

/** 把键与参数原样拼出来，断言文案选择而不依赖语言包 */
function t(key: string, named?: Record<string, unknown>) {
  return named
    ? `${key}${JSON.stringify(named)}`
    : key
}

function item(kind: WorkflowApprovalTimelineKind, patch: Partial<ApprovalTimelineItem> = {}): ApprovalTimelineItem {
  return {
    kind,
    targetUserNames: [],
    time: '2026-10-14T14:34:57+08:00',
    ...patch,
  }
}

const started = item('Started', { userName: '李管理' })

describe('审批流程步骤条', () => {
  it('进行中：待办那一步是当前步，末尾补「结束」占位', () => {
    const { steps, value } = buildApprovalSteps(t, [
      started,
      item('Pending', { nodeId: 'admin', nodeName: '管理员审批', userName: '张总' }),
    ])

    expect(steps.map(step => step.title)).toEqual(['workflow.approvals.step_started', '管理员审批', 'workflow.approvals.step_end'])
    expect(value).toBe(1)
    expect(steps[0]?.lines).toEqual(['李管理'])
    expect(steps[1]?.lines).toEqual(['workflow.approvals.tl_pending{"user":"张总"}'])
    expect(steps[2]?.lines).toEqual([])
  })

  it('同一节点的多位待办人合成一步', () => {
    const { steps } = buildApprovalSteps(t, [
      started,
      item('Pending', { nodeId: 'admin', nodeName: '管理员审批', userName: '张总' }),
      item('Pending', { nodeId: 'admin', nodeName: '管理员审批', userName: '王主管' }),
    ])

    expect(steps).toHaveLength(3)
    expect(steps[1]?.lines).toEqual(['workflow.approvals.tl_pending{"user":"张总、王主管"}'])
  })

  it('通过后全部走完，办理与结束都标成功色，意见单独一行', () => {
    const { steps, value } = buildApprovalSteps(t, [
      started,
      item('Completed', {
        nodeId: 'admin',
        nodeName: '管理员审批',
        userName: '张总',
        outcome: 'approved',
        comment: '同意',
      }),
      item('Finished', { instanceStatus: 'Completed', outcome: 'approved' }),
    ])

    expect(value).toBe(steps.length)
    expect(steps.map(step => step.tone)).toEqual([undefined, 'success', 'success'])
    expect(steps[1]?.lines).toEqual(['workflow.approvals.tl_completed{"user":"张总","outcome":"workflow.instances.outcome_approved"}', '同意'])
    expect(steps[2]?.lines).toEqual(['workflow.instances.outcome_approved'])
  })

  it('驳回标危险色，撤回与终止标中性色', () => {
    const rejected = buildApprovalSteps(t, [
      started,
      item('Completed', { nodeName: '管理员审批', userName: '张总', outcome: 'rejected' }),
      item('Finished', { instanceStatus: 'Completed', outcome: 'rejected' }),
    ])
    expect(rejected.steps.map(step => step.tone)).toEqual([undefined, 'danger', 'danger'])

    const canceled = buildApprovalSteps(t, [
      started,
      item('Finished', { instanceStatus: 'Canceled' }),
    ])
    expect(canceled.value).toBe(2)
    expect(canceled.steps[1]).toMatchObject({
      tone: 'neutral',
      lines: ['workflow.instances.status_canceled'],
    })
  })

  it('退回单独一步，标警示色并写明退回到的节点', () => {
    const { steps, value } = buildApprovalSteps(t, [
      started,
      item('Completed', {
        nodeId: 'leader',
        nodeName: '主管审批',
        userName: '张总',
        outcome: 'approved',
      }),
      item('Returned', {
        nodeId: 'gm',
        nodeName: '总经理审批',
        userName: '王总',
        targetNodeName: '主管审批',
        comment: '金额不对',
      }),
      item('Pending', { nodeId: 'leader', nodeName: '主管审批', userName: '张总' }),
    ])

    expect(steps.map(step => step.title)).toEqual([
      'workflow.approvals.step_started',
      '主管审批',
      '总经理审批',
      '主管审批',
      'workflow.approvals.step_end',
    ])
    expect(steps[2]).toMatchObject({
      tone: 'warning',
      lines: ['workflow.approvals.tl_returned{"user":"王总","node":"主管审批"}', '金额不对'],
    })
    expect(value).toBe(3)
  })

  it('一次催办的多条待办合成一步；隔了冷却时间的再催另起一步', () => {
    const urged = (time: string, target: string) => item('Urged', {
      nodeId: 'leader',
      nodeName: '会签',
      userName: '李管理',
      targetUserNames: [target],
      time,
    })
    const { steps } = buildApprovalSteps(t, [
      started,
      urged('2026-10-14T15:00:00.100+08:00', '张总'),
      urged('2026-10-14T15:00:00.200+08:00', '王总'),
      urged('2026-10-14T15:40:00+08:00', '张总'),
      item('Pending', { nodeId: 'leader', nodeName: '会签', userName: '张总' }),
    ])

    expect(steps.slice(1, 3)).toMatchObject([
      {
        tone: 'neutral',
        lines: ['workflow.approvals.tl_urged{"user":"李管理","targets":"张总、王总"}'],
      },
      {
        tone: 'neutral',
        lines: ['workflow.approvals.tl_urged{"user":"李管理","targets":"张总"}'],
      },
    ])
  })

  it('按审批代理转出单独一步，写明委托人与代理人，备注另起一行', () => {
    const { steps, value } = buildApprovalSteps(t, [
      started,
      item('Delegated', {
        nodeId: 'leader',
        nodeName: '主管审批',
        userName: '张总',
        targetUserNames: ['王副总'],
        comment: '休假期间',
      }),
      item('Pending', { nodeId: 'leader', nodeName: '主管审批', userName: '王副总' }),
    ])

    expect(steps[1]).toMatchObject({
      title: '主管审批',
      lines: ['workflow.approvals.tl_delegated{"user":"张总","targets":"王副总"}', '休假期间'],
    })
    expect(value).toBe(2)
  })

  it('管理员改派单独一步；一次跳转作废的多条待办合成一步，标警示色', () => {
    const jumped = (userName: string) => item('Jumped', {
      nodeId: 'gm',
      nodeName: '会签',
      userName,
      targetNodeName: '主管审批',
      comment: '重新审',
      time: '2026-10-14T15:00:00+08:00',
    })
    const { steps } = buildApprovalSteps(t, [
      started,
      item('Reassigned', {
        nodeId: 'gm',
        nodeName: '会签',
        userName: '张总',
        targetUserNames: ['王总'],
        comment: '出差',
      }),
      jumped('王总'),
      jumped('李总'),
      item('Pending', { nodeId: 'leader', nodeName: '主管审批', userName: '赵经理' }),
    ])

    expect(steps.slice(1, 3)).toMatchObject([
      {
        title: '会签',
        lines: ['workflow.approvals.tl_reassigned{"user":"张总","targets":"王总"}', '出差'],
      },
      {
        title: '会签',
        tone: 'warning',
        lines: ['workflow.approvals.tl_jumped{"user":"王总、李总","node":"主管审批"}', '重新审'],
      },
    ])
  })

  it('同一节点连续抄送合成一步', () => {
    const { steps } = buildApprovalSteps(t, [
      started,
      item('CarbonCopied', { nodeId: 'admin', nodeName: '管理员审批', userName: '孙审计' }),
      item('CarbonCopied', { nodeId: 'admin', nodeName: '管理员审批', userName: '钱人事' }),
    ])

    expect(steps).toHaveLength(3)
    expect(steps[1]).toMatchObject({
      tone: 'neutral',
      lines: ['workflow.approvals.tl_cc{"user":"孙审计、钱人事"}'],
    })
  })

  it('进行中却没有待办（自动推进或故障）时当前步落在「结束」上', () => {
    const { steps, value } = buildApprovalSteps(t, [started])

    expect(value).toBe(steps.length - 1)
    expect(steps.at(-1)?.key).toBe('end')
  })
})

describe('减签、撤销与重新提交', () => {
  it('各占一步：减签列出减掉的人，撤销带撤掉的结论、标警示色，重新提交写明是谁', () => {
    const { steps } = buildApprovalSteps(t, [
      started,
      item('RemovedAssignees', {
        nodeId: 'sign',
        nodeName: '会签',
        userName: '张总',
        targetUserNames: ['王主管', '李经理'],
        comment: '不用等了',
      }),
      item('Revoked', {
        nodeId: 'sign',
        nodeName: '会签',
        userName: '张总',
        outcome: 'approved',
      }),
      item('Resubmitted', { nodeId: 'start', nodeName: '发起人', userName: '李管理' }),
      item('Pending', { nodeId: 'first', nodeName: '初审', userName: '张总' }),
    ])

    expect(steps.map(step => step.title)).toEqual([
      'workflow.approvals.step_started',
      '会签',
      '会签',
      '发起人',
      '初审',
      'workflow.approvals.step_end',
    ])
    expect(steps[1]?.lines).toEqual(['workflow.approvals.tl_removed{"user":"张总","targets":"王主管、李经理"}', '不用等了'])
    expect(steps[2]).toMatchObject({
      lines: ['workflow.approvals.tl_revoked{"user":"张总","outcome":"workflow.instances.outcome_approved"}'],
      tone: 'warning',
    })
    expect(steps[3]?.lines).toEqual(['workflow.approvals.tl_resubmitted{"user":"李管理"}'])
  })
})
