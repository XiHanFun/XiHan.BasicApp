/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 设计器上 BasicApp 自己的校验规则：预设覆盖不到、后端发布时同样拒绝的情况
 *
 * - 受理人规则里 BasicApp 注册的类型（角色、部门、岗位、发起人主管等）参数要填全；
 *   框架内置的 User / Expression 由预设检查，这里不重复报
 * - 关联了审批业务的流程：结束节点要声明业务认可的结果，终止节点让业务得不到结论
 * - 发布失败时后端给的逐条问题（见 server-diagnostics.ts）：标在对应的节点与连线上，对象已删掉的不再报；
 *   改没改好要再发布一次才知道，所以只标出来、不拦保存
 */

import type { ServerDiagnostic } from './server-diagnostics'
import type { FlowDocument, SchemaIssue, SchemaRule } from '~/designers/flow'
import { isRuleComplete, readRules, RULE_PROPERTY_KEYS } from './assignee-rules'

/** 规则所在扩展的 id；问题码以它的末段 workflow. 开头 */
export const WORKFLOW_EXTENSION_ID = '@xihan/workflow'

/** 问题码 → i18n 键后缀（workflow.designer.validate 下） */
export const WORKFLOW_ISSUE_KEYS: Readonly<Record<string, string>> = {
  'workflow.assignee-incomplete': 'assignee_incomplete',
  'workflow.business-end-outcome': 'business_end_outcome',
  'workflow.business-terminate': 'business_terminate',
}

/** 后端发布时报的问题：文案已翻译，放在参数 message 里 */
export const SERVER_DIAGNOSTIC_CODE = 'workflow.server-diagnostic'

/** 预设自己检查的规则类型 */
const PRESET_RULE_TYPES = new Set(['User', 'Starter', 'Expression'])

export interface WorkflowRuleOptions {
  /** 流程编码对应的审批业务允许的结果；没有关联业务时返回 undefined */
  businessOutcomes: (code: string) => readonly string[] | undefined
  /** 最近一次发布失败时后端给的问题；没有时返回空 */
  serverDiagnostics?: () => readonly ServerDiagnostic[]
}

/** 拦下保存的问题：设计器当场判出来的错误；后端上次发布时给的改好了也还标着，拿它拦就再也存不进去 */
export function blockingIssues<T extends Pick<SchemaIssue, 'code' | 'severity'>>(issues: readonly T[]): T[] {
  return issues.filter(issue => issue.severity === 'error' && issue.code !== SERVER_DIAGNOSTIC_CODE)
}

/** 造一条落在节点上的问题，设计器据 target 把它标在这个节点上 */
function nodeIssue(document: FlowDocument, index: number, code: string, severity: 'error' | 'warning'): SchemaIssue {
  return {
    code,
    path: ['nodes', index],
    target: { kind: 'node', id: document.nodes[index]!.id },
    severity,
  }
}

/** 节点的活动属性（受理人规则、结束结果等都在里面），没有或不是对象时当作空的 */
function propertiesOf(document: FlowDocument, index: number): Record<string, unknown> {
  const properties = document.nodes[index]!.data?.properties
  return typeof properties === 'object' && properties !== null && !Array.isArray(properties)
    ? properties as Record<string, unknown>
    : {}
}

/** 造出 BasicApp 自己的校验规则，设计器校验时与预设的规则一起跑；哪些拦下保存见 blockingIssues */
export function createWorkflowRules(options: WorkflowRuleOptions): SchemaRule<FlowDocument, unknown>[] {
  /** 人工任务的受理人、抄送与兜底规则参数要填全，缺了后端发布时也会拒绝 */
  const assigneeIncomplete: SchemaRule<FlowDocument, unknown> = document => document.nodes.flatMap((node, index) => {
    if (node.type !== 'UserTask')
      return []
    const properties = propertiesOf(document, index)
    // 预设自己会查的类型跳过，免得同一处报两次
    const incomplete = RULE_PROPERTY_KEYS.some(key => readRules(properties[key])
      .some(rule => !PRESET_RULE_TYPES.has(rule.type) && !isRuleComplete(rule)))
    return incomplete
      ? [
          nodeIssue(document, index, 'workflow.assignee-incomplete', 'error'),
        ]
      : []
  })

  /** 关联了审批业务的流程：不能有终止节点，结束节点的结果要是业务认可的；先给警告，发布时由后端拦 */
  const businessOutcomes: SchemaRule<FlowDocument, unknown> = (document) => {
    const code = typeof document.data?.code === 'string'
      ? document.data.code.trim()
      : ''
    const outcomes = code
      ? options.businessOutcomes(code)
      : undefined
    // 没有关联审批业务，怎么结束都行
    if (!outcomes)
      return []
    return document.nodes.flatMap((node, index) => {
      // 终止节点不带结果，业务单据等不到结论
      if (node.type === 'Terminate') {
        return [
          nodeIssue(document, index, 'workflow.business-terminate', 'warning'),
        ]
      }
      const outcome = propertiesOf(document, index).Outcome
      // 结束节点没写结果，或写了业务不认的结果
      if (node.type === 'End' && (typeof outcome !== 'string' || !outcomes.includes(outcome))) {
        return [
          nodeIssue(document, index, 'workflow.business-end-outcome', 'warning'),
        ]
      }
      return []
    })
  }

  /** 把发布失败时后端给的逐条问题标进设计器，文案后端已翻译好、原样显示 */
  const serverIssues: SchemaRule<FlowDocument, unknown> = document => (options.serverDiagnostics?.() ?? []).flatMap((diagnostic): SchemaIssue[] => {
    const params = { message: diagnostic.message }
    // 定义级的问题没有落点，只进问题列表
    if (!diagnostic.target) {
      return [
        {
          code: SERVER_DIAGNOSTIC_CODE,
          path: [],
          severity: 'error',
          params,
        },
      ]
    }
    const { kind, id } = diagnostic.target
    // 按 id 找它此刻的下标：节点或连线已经删掉就不再报
    const index = (kind === 'node'
      ? document.nodes
      : document.edges).findIndex(item => item.id === id)
    return index < 0
      ? []
      : [
          {
            code: SERVER_DIAGNOSTIC_CODE,
            path: [
              kind === 'node'
                ? 'nodes'
                : 'edges',
              index,
            ],
            target: { kind, id },
            severity: 'error',
            params,
          },
        ]
  })

  return [assigneeIncomplete, businessOutcomes, serverIssues]
}
