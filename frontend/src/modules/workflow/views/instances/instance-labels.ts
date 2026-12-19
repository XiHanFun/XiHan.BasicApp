/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 流程实例页的状态、结果与运行轨迹着色规则（纯函数）
 *
 * 结果色调与标准结果放在这里、文案在 workflow.instances 下，
 * 审批中心（approvals/approval-labels）借用这里的色调、标准结果与状态 / 结果文案键
 */
import type { Tone } from '@xihan-ui/core'
import type { WorkflowInstanceStatus, WorkflowNodeInstanceStatus } from '~/contracts'
import type { FlowNodeStatus } from '~/designers/flow'

/** 标准办理结果（与后端 WorkflowUserTaskOutcomes 一致）；业务自定义的结果原样显示 */
export const STANDARD_OUTCOMES = ['approved', 'rejected', 'timeout'] as const
export type StandardOutcome = typeof STANDARD_OUTCOMES[number]

/** 实例状态色调 */
export function instanceStatusTone(status: WorkflowInstanceStatus): Tone {
  switch (status) {
    case 'Completed':
      return 'success'
    case 'Faulted':
      return 'danger'
    case 'Running':
      return 'info'
    case 'Suspended':
      return 'warning'
    default:
      return 'neutral'
  }
}

/** 节点执行状态色调 */
export function nodeStatusTone(status: WorkflowNodeInstanceStatus): Tone {
  switch (status) {
    case 'Completed':
      return 'success'
    case 'Faulted':
      return 'danger'
    case 'Suspended':
      return 'warning'
    case 'Running':
      return 'info'
    default:
      return 'neutral'
  }
}

/** 结果色调：通过绿、驳回红、超时黄、其余中性 */
export function outcomeTone(outcome?: string | null): Tone {
  if (outcome === 'approved')
    return 'success'
  if (outcome === 'rejected')
    return 'danger'
  if (outcome === 'timeout')
    return 'warning'
  return 'neutral'
}

/** 标准结果（有文案）；业务自定义结果与空值返回 null，调用方原样显示 */
export function standardOutcome(outcome?: string | null): StandardOutcome | null {
  return outcome && (STANDARD_OUTCOMES as readonly string[]).includes(outcome)
    ? outcome as StandardOutcome
    : null
}

/** 节点执行状态 → 流程图节点着色状态 */
const NODE_STATUS_MAP: Record<WorkflowNodeInstanceStatus, FlowNodeStatus> = {
  Running: 'running',
  Completed: 'completed',
  Faulted: 'faulted',
  Suspended: 'waiting',
  Canceled: 'canceled',
  Compensated: 'compensated',
}

/**
 * 节点 id 到运行态：取最近一次执行的状态，还在等待的补 waiting
 * @param nodes 节点执行历史，按开始时间排
 */
export function graphStatuses(
  nodes: readonly { nodeId: string, status: WorkflowNodeInstanceStatus }[],
  waits: readonly { nodeId: string }[],
): Record<string, FlowNodeStatus | null> {
  const result: Record<string, FlowNodeStatus | null> = {}
  // 历史按开始时间排，同一节点跑过多次时后一次盖掉前一次，留下的就是最近的状态
  for (const node of nodes)
    result[node.nodeId] = NODE_STATUS_MAP[node.status]
  // 只给历史里没有记录的节点补 waiting；有记录的以执行状态为准，挂起本来就映射成 waiting
  for (const wait of waits) {
    if (result[wait.nodeId] === undefined)
      result[wait.nodeId] = 'waiting'
  }
  return result
}

/**
 * 从定义文档（WorkflowJson）取节点 id 到显示名，读不出来时为空表
 * 执行历史只带节点 id，名字要从实例所用的定义里取
 */
export function nodeTitles(document: string | null | undefined): Record<string, string> {
  if (!document)
    return {}
  try {
    const raw: unknown = JSON.parse(document)
    // 文档形状逐层认过再取，不对就当没有节点
    const nodes = typeof raw === 'object' && raw !== null && Array.isArray((raw as { nodes?: unknown }).nodes)
      ? (raw as { nodes: unknown[] }).nodes
      : []
    return Object.fromEntries(nodes.flatMap((node) => {
      const { id, displayName } = (typeof node === 'object' && node !== null
        ? node
        : {}) as { id?: unknown, displayName?: unknown }
      // 没取名字的节点不进表，调用方查不到就显示节点 id
      return typeof id === 'string' && typeof displayName === 'string' && displayName !== ''
        ? [
            [id, displayName],
          ]
        : []
    }))
  }
  catch {
    // 文档不是合法 JSON，当作没有名字可取
    return {}
  }
}

/** 能作为跳转目标的活动：审批节点，或并行网关（整段并行重来），与后端 workflow-instances.jump 的判定一致 */
const JUMP_TARGET_TYPES = new Set(['UserTask', 'Parallel'])

/**
 * 实例所用的定义里能跳转到的节点（按定义里的顺序），节点名缺省用 id
 * @param document 实例详情的 document（WorkflowJson）
 */
export function jumpTargets(document: string | null | undefined): { id: string, title: string }[] {
  if (!document)
    return []
  try {
    const raw: unknown = JSON.parse(document)
    // 文档形状逐层认过再取，不对就当没有节点
    const nodes = typeof raw === 'object' && raw !== null && Array.isArray((raw as { nodes?: unknown }).nodes)
      ? (raw as { nodes: unknown[] }).nodes
      : []
    return nodes.flatMap((node) => {
      const { id, displayName, activityType } = (typeof node === 'object' && node !== null
        ? node
        : {}) as { id?: unknown, displayName?: unknown, activityType?: unknown }
      // 只留后端允许跳到的活动，别的节点选了也会被拒
      return typeof id === 'string' && typeof activityType === 'string' && JUMP_TARGET_TYPES.has(activityType)
        ? [
            {
              id,
              title: typeof displayName === 'string' && displayName !== ''
                ? displayName
                : id,
            },
          ]
        : []
    })
  }
  catch {
    // 文档不是合法 JSON，当作没有能跳的节点
    return []
  }
}
