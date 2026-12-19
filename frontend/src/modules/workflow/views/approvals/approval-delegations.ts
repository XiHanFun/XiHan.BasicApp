/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { FieldProblems } from '~/composables'
import type { RequestOf, ResponseOf, WorkflowDelegationStatus } from '~/contracts'

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 本人的一条审批代理 */
export type DelegationRow = ResponseOf<'my-workflow-delegations.list'>['items'][number]

/** 新建 / 修改审批代理的表单；时间是毫秒时间戳（日期选择器的值） */
export interface DelegationForm {
  id: null | string
  delegateUserId: null | string
  startsAt: null | number
  endsAt: null | number
  remark: string
}

export type DelegationField = 'delegateUserId' | 'endsAt' | 'startsAt'

/** 新建：开始时间缺省为现在，保存即生效 */
export function emptyDelegationForm(now = Date.now()): DelegationForm {
  return {
    id: null,
    delegateUserId: null,
    startsAt: now,
    endsAt: null,
    remark: '',
  }
}

/** 已有的代理转成编辑表单 */
export function delegationForm(row: DelegationRow): DelegationForm {
  return {
    id: row.id,
    delegateUserId: row.delegateUserId,
    startsAt: Date.parse(row.startsAt),
    endsAt: Date.parse(row.endsAt),
    remark: row.remark ?? '',
  }
}

/** 表单的全部问题，字段名 → 文案；结束时间已过、与别的代理重叠由后端判 */
export function delegationProblems(t: Translate, form: DelegationForm): FieldProblems<DelegationField> {
  return {
    delegateUserId: !form.delegateUserId && t('workflow.delegations.msg_delegate_required'),
    startsAt: form.startsAt === null && t('workflow.delegations.msg_starts_required'),
    endsAt: form.endsAt === null
      ? t('workflow.delegations.msg_ends_required')
      : form.startsAt !== null && form.endsAt <= form.startsAt && t('workflow.delegations.msg_ends_after_start'),
  }
}

/** 表单转成新建的请求（修改另带 id）；调用前先过 {@link delegationProblems} */
export function toDelegationRequest(form: DelegationForm): RequestOf<'my-workflow-delegations.create'> {
  return {
    delegateUserId: form.delegateUserId ?? '',
    startsAt: new Date(form.startsAt ?? 0).toISOString(),
    endsAt: new Date(form.endsAt ?? 0).toISOString(),
    remark: form.remark.trim() || null,
  }
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对
export function delegationStatusLabel(t: Translate, status: WorkflowDelegationStatus): string {
  switch (status) {
    case 'Pending': return t('workflow.delegations.status_pending')
    case 'Ended': return t('workflow.delegations.status_ended')
    default: return t('workflow.delegations.status_active')
  }
}

export const DELEGATION_STATUS_TONE: Record<WorkflowDelegationStatus, 'neutral' | 'success' | 'warning'> = {
  Pending: 'warning',
  Active: 'success',
  Ended: 'neutral',
}
