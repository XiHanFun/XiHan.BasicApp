/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { PermissionNameOf } from '../permissions/permission-names'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { conditionValueProblem, conditionValueShape } from './condition-value'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type PermissionConditionsResult = ResponseOf<'permission-conditions.list'>
export type PermissionConditionItem = PermissionConditionsResult['conditions'][number]
export type ConditionBinding = PermissionConditionsResult['bindings'][number]
export type ConditionAttribute = ResponseOf<'permission-conditions.attributes'>['items'][number]
export type ConditionOperator = ConditionAttribute['operators'][number]
export type ConditionValueKind = ConditionAttribute['kind']
export type ConditionSubjectKind = PermissionConditionsResult['subjectKind']
export type ConditionAction = ConditionBinding['action']

/** 全部运算符（还没选属性时列出；选了属性只列它可用的） */
export const CONDITION_OPERATORS: readonly ConditionOperator[] = [
  'Equals',
  'NotEquals',
  'GreaterThan',
  'GreaterThanOrEquals',
  'LessThan',
  'LessThanOrEquals',
  'Contains',
  'NotContains',
  'In',
  'NotIn',
  'Between',
  'StartsWith',
  'EndsWith',
  'IsNull',
  'IsNotNull',
]

/** 一条可配置条件的授权：主体在一个权限码上的授予或拒绝 */
export interface GrantConditionTarget {
  /** 列表键 */
  key: string
  subjectKind: ConditionSubjectKind
  subjectId: string
  permission: string
  permissionName: string
  action: ConditionAction
  conditionCount: number
}

/** 主体的绑定转成条件抽屉的条目（按权限码排，同码先授予后拒绝） */
export function toGrantConditionTargets(result: PermissionConditionsResult, nameOf: PermissionNameOf): GrantConditionTarget[] {
  // 先数出每条绑定上有几条子句：同一权限码的授予与拒绝分开算
  const counts = new Map<string, number>()
  for (const condition of result.conditions) {
    const key = `${condition.permission}:${condition.action}`
    counts.set(key, (counts.get(key) ?? 0) + 1)
  }
  return result.bindings
    .map(binding => ({
      key: `${binding.permission}:${binding.action}`,
      subjectKind: result.subjectKind,
      subjectId: result.subjectId,
      permission: binding.permission,
      permissionName: nameOf(binding.permission),
      action: binding.action,
      conditionCount: counts.get(`${binding.permission}:${binding.action}`) ?? 0,
    }))
    // Grant 的字母序在 Deny 之后，动作倒着排才是先授予后拒绝
    .sort((left, right) => left.permission.localeCompare(right.permission) || left.action.localeCompare(right.action) * -1)
}

/** 一条绑定上的子句 */
export function conditionsOf(result: PermissionConditionsResult | null, target: GrantConditionTarget): PermissionConditionItem[] {
  return (result?.conditions ?? []).filter(condition => condition.permission === target.permission && condition.action === target.action)
}

/** 条件按分组排好：组内且、组间或 */
export function groupConditions(conditions: readonly PermissionConditionItem[]) {
  const groups = new Map<number, PermissionConditionItem[]>()
  for (const condition of conditions) {
    const items = groups.get(condition.groupNo) ?? []
    items.push(condition)
    groups.set(condition.groupNo, items)
  }
  // 按组号从小到大排
  return [
    ...groups.entries(),
  ]
    .sort(([left], [right]) => left - right)
    .map(([group, items]) => ({ group, items }))
}

/** 新建条件组时用的下一个组号 */
export function nextGroupNumber(conditions: readonly PermissionConditionItem[]) {
  return conditions.length === 0
    ? 0
    : Math.max(...conditions.map(condition => condition.groupNo)) + 1
}

/** 条件属性目录项的最小形状：权限条件与访问策略的目录项都满足 */
export type ConditionAttributeLike = Pick<ConditionAttribute, 'aliases' | 'isFamily' | 'name'>

/** 按属性名找目录项：精确名、旧名别名、一族属性 */
export function resolveAttribute<T extends ConditionAttributeLike>(catalog: readonly T[], name: string): { attribute: T | null, isAlias: boolean, familySuffix: string | null } {
  const target = name.trim().toLowerCase()
  // 先按完整名找，一族属性只登记了前缀，不参与
  const exact = catalog.find(item => !item.isFamily && item.name.toLowerCase() === target)
  if (exact)
    return { attribute: exact, isAlias: false, familySuffix: null }

  // 再按别名找：已有条件里可能还是别名写法，标出来让界面提示
  const aliased = catalog.find(item => item.aliases.some(alias => alias.toLowerCase() === target))
  if (aliased)
    return { attribute: aliased, isAlias: true, familySuffix: null }

  // 最后按一族属性的前缀找（登记名末位是通配符，去掉再比），前缀后面还得有名字才算
  const family = catalog.find(item => item.isFamily && target.startsWith(item.name.slice(0, -1).toLowerCase()) && target.length > item.name.length - 1)
  if (family) {
    return {
      attribute: family,
      isAlias: false,
      familySuffix: name.trim().slice(family.name.length - 1),
    }
  }

  // 没登记的属性
  return { attribute: null, isAlias: false, familySuffix: null }
}

/** 一族属性的完整名：前缀加上填写的名字 */
export function composeAttributeName(attribute: ConditionAttributeLike, familySuffix: null | string | undefined) {
  return attribute.isFamily
    ? `${attribute.name.slice(0, -1)}${(familySuffix ?? '').trim()}`
    : attribute.name
}

/** 空值判断的运算符不看条件值 */
export function requiresValue(operator: ConditionOperator) {
  return conditionValueShape(operator) !== 'none'
}

/** 一条授权条件表单里提交前校验的部分 */
export interface ConditionDraft {
  attribute: string
  familySuffix: string
  operator: ConditionOperator
  value: string
}

/** 授权条件表单的全部问题，字段名 → 文案：属性要选，一族属性要填名称，判空以外的运算符要填条件值且写法对得上值种类 */
export function conditionProblems(t: Translate, form: ConditionDraft, catalog: readonly Pick<ConditionAttribute, 'isFamily' | 'kind' | 'name'>[]): FieldProblems<'attribute' | 'familySuffix' | 'value'> {
  const attribute = catalog.find(item => item.name === form.attribute)
  return {
    attribute: !attribute && t('access.conditions.msg_pick_attribute'),
    familySuffix: !!attribute?.isFamily && !form.familySuffix.trim() && t('access.conditions.msg_family_name'),
    value: requiresValue(form.operator) && !form.value.trim()
      ? t('access.conditions.msg_value_required')
      : !!attribute && conditionValueProblem(t, attribute.kind, form.operator, form.value),
  }
}

/** 条件值的书写提示（语言包键的末段）；控件本身就说清了怎么填的（数字、布尔、时刻、日期）没有提示，为 null */
export function valueHintKey(kind: ConditionValueKind, operator: ConditionOperator) {
  // 运算符决定写一个值、一段区间还是一串，先看运算符；剩下的单值再按值的种类提示
  switch (conditionValueShape(operator)) {
    case 'none': return 'hint_no_value'
    case 'range': return kind === 'TimeOfDay'
      ? 'hint_time_range'
      : 'hint_range'
    case 'list': return kind === 'IpAddress'
      ? 'hint_ip_list'
      : 'hint_list'
  }
  switch (kind) {
    case 'DateTime': return 'hint_datetime'
    case 'IpAddress': return 'hint_ip'
    case 'String': return 'hint_text'
    default: return null
  }
}
