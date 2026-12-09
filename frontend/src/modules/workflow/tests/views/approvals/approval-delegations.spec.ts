/**
 * 审批代理表单（approval-delegations.ts）的单元测试
 *
 * 锁定：新建缺省从现在开始；行回填成表单；必填与结束晚于开始的校验；请求里的时间是 ISO 串、空备注为 null；每种状态都有文案与色调
 */
import type { DelegationRow } from '@/modules/workflow/views/approvals/approval-delegations'
import { describe, expect, it } from 'vitest'
import { DELEGATION_STATUS_TONE, delegationForm, delegationProblems, delegationStatusLabel, emptyDelegationForm, toDelegationRequest } from '@/modules/workflow/views/approvals/approval-delegations'
import { WorkflowDelegationStatus } from '~/contracts'

const t = (key: string) => key

const row: DelegationRow = {
  id: 'd1',
  delegateUserId: 'u2',
  delegateUserName: '王副总',
  startsAt: '2026-12-10T01:00:00+00:00',
  endsAt: '2026-12-12T01:00:00+00:00',
  remark: '休假期间',
  status: 'Active',
  createdAt: '2026-12-09T01:00:00+00:00',
}

describe('审批代理表单', () => {
  it('新建从现在开始、没有结束时间；编辑按行回填', () => {
    expect(emptyDelegationForm(1000)).toEqual({
      id: null,
      delegateUserId: null,
      startsAt: 1000,
      endsAt: null,
      remark: '',
    })
    expect(delegationForm(row)).toEqual({
      id: 'd1',
      delegateUserId: 'u2',
      startsAt: Date.parse('2026-12-10T01:00:00Z'),
      endsAt: Date.parse('2026-12-12T01:00:00Z'),
      remark: '休假期间',
    })
  })

  it('代理人与两个时间必填，结束要晚于开始', () => {
    expect(delegationProblems(t, emptyDelegationForm(1000))).toMatchObject({
      delegateUserId: 'workflow.delegations.msg_delegate_required',
      endsAt: 'workflow.delegations.msg_ends_required',
    })
    expect(delegationProblems(t, {
      ...emptyDelegationForm(1000),
      delegateUserId: 'u2',
      startsAt: null,
      endsAt: 1000,
    }).startsAt).toBe('workflow.delegations.msg_starts_required')
    expect(delegationProblems(t, {
      ...emptyDelegationForm(1000),
      delegateUserId: 'u2',
      endsAt: 1000,
    }).endsAt).toBe('workflow.delegations.msg_ends_after_start')
    expect(Object.values(delegationProblems(t, {
      ...emptyDelegationForm(1000),
      delegateUserId: 'u2',
      endsAt: 2000,
    })).filter(Boolean)).toEqual([])
  })

  it('请求里的时间是 ISO 串，备注去掉首尾空白、空的为 null', () => {
    expect(toDelegationRequest({
      ...delegationForm(row),
      remark: '  ',
    })).toEqual({
      delegateUserId: 'u2',
      startsAt: '2026-12-10T01:00:00.000Z',
      endsAt: '2026-12-12T01:00:00.000Z',
      remark: null,
    })
    expect(toDelegationRequest({
      ...delegationForm(row),
      remark: ' 出差 ',
    }).remark).toBe('出差')
  })

  it('每种状态都有各自的文案键与色调', () => {
    const labels = WorkflowDelegationStatus.map(status => delegationStatusLabel(t, status))
    expect(new Set(labels).size).toBe(WorkflowDelegationStatus.length)
    expect(WorkflowDelegationStatus.map(status => DELEGATION_STATUS_TONE[status])).toEqual(['warning', 'success', 'neutral'])
  })
})
