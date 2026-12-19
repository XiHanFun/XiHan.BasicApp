/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ConditionGroupModel } from '../policies/access-policy'
import type { ConditionAttribute } from '../roles/permission-condition'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { constraintRules as constraintRulesApi, exportCenter, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { conditionsProblem } from '../policies/access-policy'

export type ConstraintRuleRow = ResponseOf<'constraint-rules.list'>['items'][number]
export type ConstraintRuleItem = ConstraintRuleRow['items'][number]
export type ConstraintType = ConstraintRuleRow['type']
export type ConstraintTargetType = ConstraintRuleRow['targetType']
export type ConstraintViolationAction = ConstraintRuleRow['violationAction']
export type ConstraintRuleStatus = ConstraintRuleRow['status']
export type ConstraintItemInput = RequestOf<'constraint-rules.create'>['items'][number]

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 色调，与 XiHan.UI 标签一致 */
export type ConstraintTone = 'danger' | 'info' | 'neutral' | 'success' | 'warning'

export const CONSTRAINT_TYPES: readonly ConstraintType[] = [
  'Ssd',
  'Dsd',
  'MutualExclusion',
  'Cardinality',
  'Condition',
]
export const CONSTRAINT_TARGET_TYPES: readonly ConstraintTargetType[] = ['Role', 'Permission', 'User']
export const CONSTRAINT_ACTIONS: readonly ConstraintViolationAction[] = [
  'Deny',
  'Warning',
  'Log',
  'RequireApproval',
]
export const CONSTRAINT_STATUSES: readonly ConstraintRuleStatus[] = ['Active', 'Disabled']

/** 批量结果里「已转审批」的错误码：触犯需审批的约束规则，已替用户发起授权申请，审批通过后生效 */
export const APPROVAL_SUBMITTED = 'ACCESS_CONFLICT_019'

/** 把批量结果的失败项分成已转审批的与真正失败的：前者不是失败，单独提示 */
export function partitionApprovals<T extends { code: string }>(failed: readonly T[]): { submitted: T[], failed: T[] } {
  return {
    submitted: failed.filter(item => item.code === APPROVAL_SUBMITTED),
    failed: failed.filter(item => item.code !== APPROVAL_SUBMITTED),
  }
}

/** 约束类型可用的处理方式（与后端一致）：动态职责分离在激活会话角色时判定，没有可审批的变更 */
export function actionsOf(type: ConstraintType): readonly ConstraintViolationAction[] {
  return type === 'Dsd'
    ? CONSTRAINT_ACTIONS.filter(action => action !== 'RequireApproval')
    : CONSTRAINT_ACTIONS
}

/** 约束类型可用的目标类型（与后端一致） */
export function targetTypesOf(type: ConstraintType): readonly ConstraintTargetType[] {
  switch (type) {
    case 'MutualExclusion': return ['Permission']
    case 'Cardinality': return ['Role', 'User']
    default: return ['Role']
  }
}

/** 这类约束至少几个规则项（职责分离与互斥按组判定，至少两个） */
export function minItemsOf(type: ConstraintType): number {
  return type === 'Ssd' || type === 'Dsd' || type === 'MutualExclusion'
    ? 2
    : 1
}

/** 用不用数量上限（条件类不用） */
export function usesMaxAllowed(type: ConstraintType): boolean {
  return type !== 'Condition'
}

/** 编辑器里的一个规则项 */
export interface ConstraintItemModel {
  key: number
  targetId: string
  groupNo: number
  remark: string
}

let nextKey = 1

/** 空白规则项；列表键自增，增删别的行时不变 */
export function emptyItem(groupNo = 0): ConstraintItemModel {
  return {
    key: nextKey++,
    targetId: '',
    groupNo,
    remark: '',
  }
}

/** 已保存的规则项 → 编辑器的行 */
export function toItemModels(items: readonly ConstraintRuleItem[]): ConstraintItemModel[] {
  return items.map(item => ({
    key: nextKey++,
    targetId: item.targetId,
    groupNo: item.groupNo,
    remark: item.remark ?? '',
  }))
}

/** 编辑器的行 → 提交用的规则项 */
export function toItemInputs(items: readonly ConstraintItemModel[]): ConstraintItemInput[] {
  return items.map(item => ({ targetId: item.targetId, groupNo: item.groupNo, remark: item.remark.trim() || null }))
}

/** 规则项里没选目标或目标重复的行（列表键），报出问题后标红 */
export function invalidItemKeys(items: readonly ConstraintItemModel[]): ReadonlySet<number> {
  const seen = new Set<string>()
  const keys = new Set<number>()
  for (const item of items) {
    // 重复的从第二次出现起标红，第一次出现的那行不标
    if (!item.targetId || seen.has(item.targetId))
      keys.add(item.key)
    seen.add(item.targetId)
  }
  return keys
}

/** 规则项的问题：太少，或第一处没选目标、目标重复的；都好为 false */
export function itemsProblem(t: Translate, type: ConstraintType, items: readonly ConstraintItemModel[]): false | string {
  const min = minItemsOf(type)
  if (items.length < min)
    return t('access.constraint_rules.warn_items_too_few', { min })
  const seen = new Set<string>()
  for (const [index, item] of items.entries()) {
    if (!item.targetId)
      return t('access.constraint_rules.warn_item_no_target', { index: index + 1 })
    if (seen.has(item.targetId))
      return t('access.constraint_rules.warn_item_duplicate', { index: index + 1 })
    seen.add(item.targetId)
  }
  return false
}

/** 规则表单里提交前校验的部分：时间是日期选择器的毫秒时间戳 */
export interface ConstraintRuleDraft {
  code: string
  name: string
  type: ConstraintType
  effectiveAt: null | number
  expiresAt: null | number
}

/** 提交前要校验的字段：规则项与条件按整块报 */
export type ConstraintRuleField = 'code' | 'conditions' | 'expiresAt' | 'items' | 'name'

/** 约束规则表单的全部问题，字段名 → 文案；生效与失效的先后挂在失效时间上，条件只有条件类要填 */
export function constraintRuleProblems(
  t: Translate,
  form: ConstraintRuleDraft,
  items: readonly ConstraintItemModel[],
  groups: readonly ConditionGroupModel[],
  catalog: readonly ConditionAttribute[],
): FieldProblems<ConstraintRuleField> {
  const code = form.code.trim()
  return {
    code: (!code || /\s/.test(code)) && t('access.constraint_rules.warn_code'),
    name: !form.name.trim() && t('access.constraint_rules.warn_name'),
    expiresAt: form.effectiveAt != null && form.expiresAt != null && form.effectiveAt >= form.expiresAt && t('access.constraint_rules.warn_time_order'),
    items: itemsProblem(t, form.type, items),
    conditions: form.type === 'Condition' && conditionsProblem(t, groups, catalog),
  }
}

/** 处理方式的色调 */
export function actionTone(action: ConstraintViolationAction): ConstraintTone {
  switch (action) {
    case 'Deny':
    case 'RequireApproval':
      return 'danger'
    case 'Warning': return 'warning'
    default: return 'neutral'
  }
}

/** 列表行：规则项数是列也是导出字段（导出按行里的键取值），契约只给规则项本身，这里算进行里 */
export type ConstraintRuleListRow = ConstraintRuleRow & { itemCount: number }

/** 契约的规则 → 列表行，补上规则项数 */
export function toListRow(row: ConstraintRuleRow): ConstraintRuleListRow {
  return { ...row, itemCount: row.items.length }
}

/** 约束规则列表的筛选登记 */
const CONSTRAINT_RULE_QUERY: PageQueryMapping = {
  multiples: [
    'type',
    'targetType',
    'violationAction',
    'status',
  ],
}

/**
 * 约束规则的 SchemaPage 资源
 * 作用侧为当前租户或平台，缺省按求值顺序；关键字匹配编码、名称、说明与备注
 */
export function constraintRuleResource(): SchemaResource<ConstraintRuleListRow> {
  return {
    page: async (params: SchemaQueryParams) => {
      const result = await constraintRulesApi.list(toPageRequest(params, CONSTRAINT_RULE_QUERY))
      return toSchemaPageResult({
        ...result,
        items: result.items.map(toListRow),
      }, params)
    },
    // 规则项数在浏览器里算，导出中心不导
    export: exportCenter('constraint-rules.list', CONSTRAINT_RULE_QUERY, {
      columnPaths: { itemCount: null },
    }),
    remove: async id => throwOnFailed(await constraintRulesApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => constraintRulesApi.setStatus({
      id: String(id),
      status: enabled ? 'Active' : 'Disabled',
    }),
  }
}

// 枚举值是契约字面量，文案键静态写出以便 i18n 门禁核对

/** 约束类型的名称 */
export function typeLabel(t: Translate, type: ConstraintType): string {
  switch (type) {
    case 'Ssd': return t('access.constraint_rules.types.ssd')
    case 'Dsd': return t('access.constraint_rules.types.dsd')
    case 'MutualExclusion': return t('access.constraint_rules.types.mutual_exclusion')
    case 'Cardinality': return t('access.constraint_rules.types.cardinality')
    case 'Condition': return t('access.constraint_rules.types.condition')
  }
}

/** 约束类型的一句话说明：限制的是什么、至少几个规则项 */
export function typeHint(t: Translate, type: ConstraintType): string {
  switch (type) {
    case 'Ssd': return t('access.constraint_rules.hints.ssd')
    case 'Dsd': return t('access.constraint_rules.hints.dsd')
    case 'MutualExclusion': return t('access.constraint_rules.hints.mutual_exclusion')
    case 'Cardinality': return t('access.constraint_rules.hints.cardinality')
    case 'Condition': return t('access.constraint_rules.hints.condition')
  }
}

/** 目标类型的名称 */
export function targetTypeLabel(t: Translate, targetType: ConstraintTargetType): string {
  switch (targetType) {
    case 'Permission': return t('access.constraint_rules.target_types.permission')
    case 'User': return t('access.constraint_rules.target_types.user')
    default: return t('access.constraint_rules.target_types.role')
  }
}

/** 处理方式的名称 */
export function actionLabel(t: Translate, action: ConstraintViolationAction): string {
  switch (action) {
    case 'Warning': return t('access.constraint_rules.actions_kind.warning')
    case 'Log': return t('access.constraint_rules.actions_kind.log')
    case 'RequireApproval': return t('access.constraint_rules.actions_kind.require_approval')
    default: return t('access.constraint_rules.actions_kind.deny')
  }
}

/** 规则状态的名称 */
export function statusLabel(t: Translate, status: ConstraintRuleStatus): string {
  return status === 'Disabled'
    ? t('access.constraint_rules.statuses.disabled')
    : t('access.constraint_rules.statuses.active')
}
