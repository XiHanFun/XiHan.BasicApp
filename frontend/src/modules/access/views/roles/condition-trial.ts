/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { csvCell } from '~/utils'
import { conditionValueProblem } from './condition-value'

export type ConditionTrialResult = ResponseOf<'permission-conditions.trial'>
export type ConditionTrialPath = ConditionTrialResult['paths'][number]
export type ConditionTrialSet = ConditionTrialResult['denies'][number]
export type ConditionVerdict = ConditionTrialResult['verdict']
export type ConditionOutcome = ConditionTrialSet['groups'][number]['outcome']
export type ConditionInventory = ResponseOf<'permission-conditions.inventory'>
export type ConditionInventoryItem = ConditionInventory['items'][number]
export type ConditionDiagnostic = ConditionInventoryItem['diagnostics'][number]
export type ConditionGroupConclusion = ConditionInventoryItem['groupConclusion']
export type ConditionBatchTrial = ResponseOf<'permission-conditions.batch-trial'>

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 条件试算要先选用户与权限码；填了来源地址的，得是一个 IP */
export function conditionTrialProblems(t: Translate, form: { userId: null | string, permission: null | string, ip: string }): FieldProblems<'ip' | 'permission' | 'userId'> {
  return {
    ip: conditionValueProblem(t, 'IpAddress', 'Equals', form.ip),
    userId: !form.userId && t('common.messages.field_required', {
      field: t('access.conditions.label_user'),
    }),
    permission: !form.permission && t('common.messages.field_required', {
      field: t('access.conditions.label_permission'),
    }),
  }
}

/** 色调，与 XiHan.UI 标签一致 */
export type ConditionTone = 'danger' | 'info' | 'neutral' | 'success' | 'warning'

/** 试算结果里的一块：用户本身有条件的拒绝，或一条授予路径 */
export interface TrialBlock {
  key: string
  source: 'denies' | ConditionTrialPath['source']
  roleName: null | string
  /** 授予路径是否成立；拒绝块没有 */
  holds: boolean | null
  hasUnconditionalGrant: boolean
  sets: ConditionTrialSet[]
}

/** 试算结果排成块：先列用户本身有条件的拒绝（有才列），再逐条授予路径 */
export function trialBlocks(result: ConditionTrialResult): TrialBlock[] {
  const blocks: TrialBlock[] = []
  if (result.denies.length > 0) {
    blocks.push({
      key: 'denies',
      source: 'denies',
      roleName: null,
      holds: null,
      hasUnconditionalGrant: false,
      sets: [...result.denies],
    })
  }
  // 不经角色的路径（用户直授、委托）没有角色 ID，列表键改用序号
  result.paths.forEach((path, index) => blocks.push({
    key: `${path.source}-${path.roleId ?? index}`,
    source: path.source,
    roleName: path.roleName ?? null,
    holds: path.holds,
    hasUnconditionalGrant: path.hasUnconditionalGrant,
    // 这条路径上有条件的授予在前、有条件的拒绝在后
    sets: [
      ...path.grantSets,
      ...path.denySets,
    ],
  }))
  return blocks
}

/** 求值结果的色调 */
export function outcomeTone(outcome: ConditionOutcome | null | undefined): ConditionTone {
  switch (outcome) {
    case 'Matched': return 'success'
    case 'NotMatched': return 'danger'
    // 待定是属性暂时取不到；其余（无法判定、条件编译不过）按警示
    case 'Pending': return 'info'
    default: return 'warning'
  }
}

/** 试算结论的色调 */
export function verdictTone(verdict: ConditionVerdict): ConditionTone {
  switch (verdict) {
    case 'Granted':
    case 'Unconditional':
      return 'success'
    case 'Denied': return 'danger'
    default: return 'neutral'
  }
}

/** 条件组结论的色调 */
export function conclusionTone(conclusion: ConditionGroupConclusion): ConditionTone {
  switch (conclusion) {
    case 'Evaluable': return 'success'
    case 'NeverMatches': return 'danger'
    case 'BindingInactive': return 'warning'
    default: return 'neutral'
  }
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对

/** 求值结果的显示名 */
export function outcomeLabel(t: Translate, outcome: ConditionOutcome): string {
  switch (outcome) {
    case 'Matched': return t('access.conditions.outcome.matched')
    case 'NotMatched': return t('access.conditions.outcome.not_matched')
    case 'Pending': return t('access.conditions.outcome.pending')
    default: return t('access.conditions.outcome.indeterminate')
  }
}

/** 试算结论的显示名 */
export function verdictLabel(t: Translate, verdict: ConditionVerdict): string {
  switch (verdict) {
    case 'Unconditional': return t('access.conditions.verdict.unconditional')
    case 'Granted': return t('access.conditions.verdict.granted')
    case 'Denied': return t('access.conditions.verdict.denied')
    default: return t('access.conditions.verdict.not_granted')
  }
}

/** 一块结果的来源说明：用户本身的拒绝、直接授予、委托，还是经哪个角色 */
export function pathLabel(t: Translate, source: TrialBlock['source'], roleName: null | string): string {
  switch (source) {
    case 'denies': return t('access.conditions.path_user_denies')
    case 'user': return t('access.conditions.path_user')
    case 'delegation': return t('access.conditions.path_delegation')
    case 'delegation-role': return t('access.conditions.path_delegation_role', { name: roleName ?? '-' })
    default: return t('access.conditions.path_role', { name: roleName ?? '-' })
  }
}

/** 盘点诊断的显示名 */
export function diagnosticLabel(t: Translate, diagnostic: ConditionDiagnostic): string {
  switch (diagnostic) {
    case 'UnregisteredAttribute': return t('access.conditions.diagnostics.unregistered_attribute')
    case 'LegacyName': return t('access.conditions.diagnostics.legacy_name')
    case 'InvalidCondition': return t('access.conditions.diagnostics.invalid_condition')
    default: return t('access.conditions.diagnostics.binding_inactive')
  }
}

/** 条件组结论的显示名 */
export function conclusionLabel(t: Translate, conclusion: ConditionGroupConclusion): string {
  switch (conclusion) {
    case 'Evaluable': return t('access.conditions.conclusion.evaluable')
    case 'NeverMatches': return t('access.conditions.conclusion.never_matches')
    case 'BindingInactive': return t('access.conditions.conclusion.binding_inactive')
    default: return t('access.conditions.conclusion.disabled')
  }
}

/** 盘点明细导出成 CSV；带 BOM，表格软件按 UTF-8 打开中文不乱码 */
export function inventoryToCsv(items: readonly ConditionInventoryItem[], headers: readonly string[], describe: (item: ConditionInventoryItem) => readonly string[]): string {
  const lines = [
    headers,
    ...items.map(describe),
  ].map(row => row.map(cell => csvCell(cell ?? '')).join(','))
  return `\uFEFF${lines.join('\r\n')}`
}
