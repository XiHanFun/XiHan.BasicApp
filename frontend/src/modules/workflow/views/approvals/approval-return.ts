/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 退回目标的选项（纯函数，退回表单与测试共用）
 * 后端给出可退回的节点（最近走过的在前）与能否退回给发起人；发起人排在节点之后，没有节点可退时缺省选它
 */
import type { Translate } from './approval-labels'

/** 「退回给发起人」选项的值：节点 ID 由定义给出，取一个不会是节点 ID 的值 */
export const STARTER_TARGET = '@starter'

export interface ReturnTargetSource {
  returnTargets: readonly { nodeId: string, nodeName: string }[]
  canReturnToStarter: boolean
}

export interface ReturnOption {
  label: string
  value: string
}

/**
 * 退回目标的选项，第一个节点标为「上一步」
 * @param t 文案函数
 * @param task 审批详情里的待办
 */
export function returnOptions(t: Translate, task: ReturnTargetSource): ReturnOption[] {
  // 后端按最近走过的在前给出，第一个就是上一步
  const options = task.returnTargets.map((node, index) => ({
    label: index === 0
      ? t('workflow.approvals.return_previous', { node: node.nodeName })
      : node.nodeName,
    value: node.nodeId,
  }))
  // 发起人不是节点，另加一项排在最后
  if (task.canReturnToStarter) {
    options.push({
      label: t('workflow.approvals.return_starter'),
      value: STARTER_TARGET,
    })
  }
  return options
}

/** 能否退回：有可退回的节点，或能退回给发起人 */
export function canReturn(task: ReturnTargetSource): boolean {
  return task.returnTargets.length > 0 || task.canReturnToStarter
}
