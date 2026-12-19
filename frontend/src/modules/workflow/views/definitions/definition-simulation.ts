/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 流程定义推演：条件表单、请求与结果展示（纯函数，推演抽屉与测试共用）
 * 审批节点与可选结论从定义文档里读，没配白名单时为同意与驳回；结论缺省同意，与后端的缺省一致
 */
import type { Tone } from '@xihan-ui/core'
import type { Translate } from '../approvals/approval-labels'
import type { RequestOf, ResponseOf } from '~/contracts'
import { handleOutcomes, outcomeLabel } from '../approvals/approval-labels'

export type SimulationResult = ResponseOf<'workflow-definitions.simulate'>
export type SimulationStep = SimulationResult['steps'][number]

/** 定义里的一个审批节点：推演时可以假定它的结论 */
export interface SimulationNode {
  nodeId: string
  nodeName: string
  outcomes: string[]
}

/** 推演条件 */
export interface SimulationForm {
  starterId: string | null
  variables: string
  /** 节点 ID → 假定的结论 */
  outcomes: Record<string, string>
}

/** 取去掉首尾空白的文字，空的与别的类型都为 null */
function textOf(value: unknown): string | null {
  return typeof value === 'string' && value.trim() !== ''
    ? value.trim()
    : null
}

/**
 * 定义文档里的审批节点，按文档里的先后（文档读不了时为空）
 * @param document 定义文档（WorkflowJson）
 */
export function simulationNodes(document: string): SimulationNode[] {
  let parsed: unknown
  try {
    parsed = JSON.parse(document)
  }
  catch {
    return []
  }
  const nodes = (parsed as { nodes?: unknown } | null)?.nodes
  if (!Array.isArray(nodes))
    return []
  // 只有人工任务要假定结论
  return nodes.flatMap((node: unknown) => {
    const item = node as { id?: unknown, activityType?: unknown, displayName?: unknown, properties?: { AllowedOutcomes?: unknown } } | null
    const id = textOf(item?.id)
    if (!id || item?.activityType !== 'UserTask')
      return []
    const allowed = Array.isArray(item.properties?.AllowedOutcomes)
      ? item.properties.AllowedOutcomes.filter((outcome): outcome is string => typeof outcome === 'string')
      : []
    return [
      {
        nodeId: id,
        nodeName: textOf(item.displayName) ?? id,
        outcomes: handleOutcomes(allowed),
      },
    ]
  })
}

/**
 * 推演条件的初值：发起人不填（即调用方），没有变量，每个审批节点同意（没有同意时取第一个结论）
 * @param nodes 审批节点
 */
export function simulationForm(nodes: readonly SimulationNode[]): SimulationForm {
  return {
    starterId: null,
    variables: '',
    outcomes: Object.fromEntries(nodes.map(node => [
      node.nodeId,
      node.outcomes.includes('approved')
        ? 'approved'
        : node.outcomes[0] ?? 'approved',
    ])),
  }
}

/** 变量文本是空的或一个 JSON 对象 */
function isObjectText(text: string): boolean {
  if (text.trim() === '')
    return true
  try {
    const value: unknown = JSON.parse(text)
    return typeof value === 'object' && value !== null && !Array.isArray(value)
  }
  catch {
    return false
  }
}

/**
 * 前端能查出的问题：变量要是 JSON 对象
 * @param t 文案函数
 * @param form 推演条件
 */
export function simulationProblems(t: Translate, form: SimulationForm): Record<string, string | false> {
  return {
    variables: !isObjectText(form.variables) && t('workflow.definitions.simulate_variables_invalid'),
  }
}

/**
 * 推演请求：每个审批节点都带上假定的结论
 * @param id 定义 ID
 * @param form 推演条件
 * @param nodes 审批节点
 */
export function toSimulationRequest(id: string, form: SimulationForm, nodes: readonly SimulationNode[]): RequestOf<'workflow-definitions.simulate'> {
  return {
    id,
    variables: form.variables.trim() || null,
    starterId: form.starterId,
    outcomes: nodes.map(node => ({ nodeId: node.nodeId, outcome: form.outcomes[node.nodeId] ?? 'approved' })),
  }
}

/**
 * 推演怎样结束：文案与色调
 * @param t 文案函数
 * @param result 推演结果
 */
export function simulationEnd(t: Translate, result: Pick<SimulationResult, 'end' | 'outcome' | 'stoppedAtNodeName'>): { label: string, tone: Tone } {
  // 没走到结束的，文案里写明停在哪个节点
  const node = result.stoppedAtNodeName ?? '-'
  switch (result.end) {
    case 'Completed':
      return {
        label: t('workflow.definitions.simulate_end_completed', { outcome: outcomeLabel(t, result.outcome) || '-' }),
        tone: result.outcome === 'rejected'
          ? 'danger'
          : 'success',
      }
    case 'Terminated': return {
      label: t('workflow.definitions.simulate_end_terminated'),
      tone: 'warning',
    }
    case 'Faulted': return {
      label: t('workflow.definitions.simulate_end_faulted', { node }),
      tone: 'danger',
    }
    case 'Looped': return {
      label: t('workflow.definitions.simulate_end_looped', { node }),
      tone: 'warning',
    }
    default: return {
      label: t('workflow.definitions.simulate_end_stalled', { node }),
      tone: 'warning',
    }
  }
}

/**
 * 一步的标题：节点的显示名，开始与结束节点没写显示名时用「发起」「结束」
 * @param t 文案函数
 * @param step 推演经过的一个节点
 */
export function simulationStepTitle(t: Translate, step: SimulationStep): string {
  // 没写显示名时后端拿节点 ID 当名字，两者不同就是写了
  if (step.nodeName !== step.nodeId)
    return step.nodeName
  if (step.activityType === 'Start')
    return t('workflow.approvals.step_started')
  if (step.activityType === 'End')
    return t('workflow.approvals.step_end')
  return step.nodeName
}

/**
 * 一步的说明行：受理人、结论、没执行的说明与出的错
 * @param t 文案函数
 * @param step 推演经过的一个节点
 */
export function simulationStepLines(t: Translate, step: SimulationStep): string[] {
  const lines: string[] = []
  if (step.assignees.length > 0) {
    lines.push(t('workflow.definitions.simulate_assignees', {
      users: step.assignees.map(user => user.name).join('、'),
    }))
  }
  if (step.outcome) {
    lines.push(t('workflow.definitions.simulate_outcome', {
      outcome: outcomeLabel(t, step.outcome),
    }))
  }
  // 有外部作用的节点（HTTP、子流程、延时等）推演时不执行，说明一句
  if (!step.simulated)
    lines.push(t('workflow.definitions.simulate_skipped'))
  if (step.faultMessage)
    lines.push(step.faultMessage)
  return lines
}
