/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ConditionAttribute, ConditionOperator } from '../roles/permission-condition'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { RequestOf, ResponseOf } from '~/contracts'
import { policies as policiesApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { conditionValueProblem } from '../roles/condition-value'
import { composeAttributeName, requiresValue, resolveAttribute } from '../roles/permission-condition'

export type AccessPolicyRow = ResponseOf<'policies.list'>['items'][number]
export type AccessPolicyTemplate = ResponseOf<'policies.templates'>['items'][number]
export type AccessPolicyTrialResult = ResponseOf<'policies.trial'>
export type AccessPolicyAction = AccessPolicyRow['action']
export type AccessPolicyRateLimit = NonNullable<AccessPolicyRow['rateLimit']>
export type AccessPolicyRateLimitPartition = AccessPolicyRateLimit['partitionBy']
export type AccessPolicyStatus = AccessPolicyRow['status']
export type AccessPolicyPhase = AccessPolicyRow['phase']
export type AccessPolicyConditionInput = RequestOf<'policies.create'>['conditions'][number]

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 色调，与 XiHan.UI 标签一致 */
export type AccessPolicyTone = 'danger' | 'info' | 'neutral' | 'success' | 'warning'

export const ACCESS_POLICY_ACTIONS: readonly AccessPolicyAction[] = [
  'LogOnly',
  'Deny',
  'Allow',
  'RateLimit',
]
/** 限流的计数分区，顺序即下拉的顺序 */
export const ACCESS_POLICY_RATE_LIMIT_PARTITIONS: readonly AccessPolicyRateLimitPartition[] = ['Address', 'Principal', 'Credential']
/** 限流额度的上限，与后端校验一致 */
export const MAX_RATE_LIMIT_PERMITS = 1_000_000
export const MAX_RATE_LIMIT_PERIOD_SECONDS = 86_400
export const ACCESS_POLICY_STATUSES: readonly AccessPolicyStatus[] = ['Active', 'Disabled']
/** 访问策略只有认证前与认证后两种时机（登录时机随后一步加入） */
export const ACCESS_POLICY_PHASES: readonly AccessPolicyPhase[] = ['BeforeAuthentication', 'AfterAuthentication']

/** 模板里占位的办公网段（文档保留网段），启用拦截前要换成真实网段 */
export const OFFICE_NETWORK_PLACEHOLDER = '203.0.113.0/24'

/** 已保存或模板里的一条条件的最小形状 */
export interface PolicyConditionLike {
  groupNo: number
  attributeName: string
  operator: ConditionOperator
  isNegated: boolean
  value?: null | string
}

/** 编辑器里的一条条件：属性名拆成目录项与一族属性的后缀，取反用开关 */
export interface ConditionRowModel {
  /** 列表键 */
  key: number
  attribute: string
  familySuffix: string
  operator: ConditionOperator
  isNegated: boolean
  value: string
}

/** 编辑器里的一组条件：组内全部满足这组才满足 */
export interface ConditionGroupModel {
  key: number
  rows: ConditionRowModel[]
}

let nextKey = 1

/** 新的列表键 */
export function newKey() {
  return nextKey++
}

/** 空白条件 */
export function emptyRow(): ConditionRowModel {
  return {
    key: newKey(),
    attribute: '',
    familySuffix: '',
    operator: 'Equals',
    isNegated: false,
    value: '',
  }
}

/** 已保存的条件按组号转成编辑器的组（组内保持写入顺序） */
export function toGroups(conditions: readonly PolicyConditionLike[], catalog: readonly ConditionAttribute[]): ConditionGroupModel[] {
  const groups = new Map<number, ConditionRowModel[]>()
  for (const condition of conditions) {
    // 旧写法的属性名换成现在的；目录里已没有的保留原名，提交时会要求重选
    const resolved = resolveAttribute(catalog, condition.attributeName)
    const rows = groups.get(condition.groupNo) ?? []
    rows.push({
      key: newKey(),
      attribute: resolved.attribute?.name ?? condition.attributeName,
      familySuffix: resolved.familySuffix ?? '',
      operator: condition.operator,
      isNegated: condition.isNegated,
      value: condition.value ?? '',
    })
    groups.set(condition.groupNo, rows)
  }
  return [
    ...groups.entries(),
  ].sort(([left], [right]) => left - right).map(([, rows]) => ({
    key: newKey(),
    rows,
  }))
}

/** 编辑器的组转回条件：空组去掉，组号按顺序重排；判空类运算符不带值 */
export function toConditions(groups: readonly ConditionGroupModel[], catalog: readonly ConditionAttribute[]): AccessPolicyConditionInput[] {
  return groups
    .filter(group => group.rows.length > 0)
    .flatMap((group, index) => group.rows.map((row) => {
      const attribute = catalog.find(item => item.name === row.attribute)
      return {
        groupNo: index,
        attributeName: attribute
          ? composeAttributeName(attribute, row.familySuffix)
          : row.attribute,
        operator: row.operator,
        isNegated: row.isNegated,
        value: requiresValue(row.operator)
          ? row.value.trim()
          : null,
        description: null,
      }
    }))
}

/** 一条条件第一处没填好的地方：没选属性、没填一族属性的名称、没填条件值或条件值写得不对 */
export type ConditionRowGap = 'attribute' | 'family_suffix' | 'value' | 'value_invalid'

/** 按属性、一族属性的名称、条件值的顺序找第一处没填好的；都填好为 null */
export function conditionRowGap(row: ConditionRowModel, catalog: readonly ConditionAttribute[]): ConditionRowGap | null {
  const attribute = catalog.find(item => item.name === row.attribute)
  if (!attribute)
    return 'attribute'
  if (attribute.isFamily && !row.familySuffix.trim())
    return 'family_suffix'
  if (requiresValue(row.operator) && !row.value.trim())
    return 'value'
  return conditionValueProblem(key => key, attribute.kind, row.operator, row.value)
    ? 'value_invalid'
    : null
}

/**
 * 条件编辑的问题（提交前校验）：一条条件都没有，或第一条没填好的条件；都填好为 false
 * 没填好的各条在编辑器里按 conditionRowGap 标出
 */
export function conditionsProblem(t: Translate, groups: readonly ConditionGroupModel[], catalog: readonly ConditionAttribute[]): false | string {
  const rows = groups.flatMap(group => group.rows)
  if (rows.length === 0)
    return t('access.policies.editor.warn_conditions_required')
  for (const [index, row] of rows.entries()) {
    switch (conditionRowGap(row, catalog)) {
      case 'attribute': return t('access.policies.editor.warn_attribute_required', { index: index + 1 })
      case 'family_suffix': return t('access.policies.editor.warn_family_suffix_required', { index: index + 1 })
      case 'value': return t('access.policies.editor.warn_value_required', { index: index + 1 })
      case 'value_invalid': return t('access.policies.editor.warn_value_invalid', { index: index + 1 })
    }
  }
  return false
}

/** 策略表单里提交前校验的部分：时间是日期选择器的毫秒时间戳 */
export interface AccessPolicyDraft {
  code: string
  name: string
  effectiveAt: null | number
  expiresAt: null | number
}

/** 提交前要校验的字段：条件按整块报 */
export type AccessPolicyField = 'code' | 'conditions' | 'expiresAt' | 'name'

/** 策略表单的全部问题，字段名 → 文案；生效与失效的先后挂在失效时间上 */
export function accessPolicyProblems(t: Translate, form: AccessPolicyDraft, groups: readonly ConditionGroupModel[], catalog: readonly ConditionAttribute[]): FieldProblems<AccessPolicyField> {
  return {
    code: codeProblem(t, form.code.trim()),
    name: !form.name.trim() && t('access.policies.warn_name_required'),
    expiresAt: form.effectiveAt != null && form.expiresAt != null && form.effectiveAt >= form.expiresAt && t('access.policies.warn_time_order'),
    conditions: conditionsProblem(t, groups, catalog),
  }
}

/** 策略编码的问题：没填或带空白；没问题为 false */
function codeProblem(t: Translate, code: string): false | string {
  if (!code)
    return t('access.policies.warn_code_required')
  return /\s/.test(code) && t('access.policies.warn_code_whitespace')
}

/** 限流额度表单：次数与周期要填（上下限由输入框限定） */
export function rateLimitProblems(t: Translate, form: { permits: null | number, periodSeconds: null | number }): FieldProblems<'periodSeconds' | 'permits'> {
  return {
    permits: form.permits == null && t('common.messages.field_required', {
      field: t('access.policies.rate_limit.permits'),
    }),
    periodSeconds: form.periodSeconds == null && t('common.messages.field_required', {
      field: t('access.policies.rate_limit.period'),
    }),
  }
}

/** 策略的生效时机（与后端一致）：平台策略只用认证前属性即认证前，其余认证后 */
export function phaseOf(groups: readonly ConditionGroupModel[], catalog: readonly ConditionAttribute[], platform: boolean): AccessPolicyPhase {
  if (!platform)
    return 'AfterAuthentication'
  const attributes = groups.flatMap(group => group.rows).map(row => catalog.find(item => item.name === row.attribute))
  // 还没选属性的条件不算数
  return attributes.every(attribute => attribute?.isBeforeAuthentication ?? true)
    ? 'BeforeAuthentication'
    : 'AfterAuthentication'
}

/** 条件里是否还留着占位的办公网段 */
export function usesPlaceholderNetwork(conditions: readonly { value?: null | string }[]): boolean {
  return conditions.some(condition => condition.value?.includes(OFFICE_NETWORK_PLACEHOLDER) ?? false)
}

/** 从模板新建时的编码：去掉 preset. 前缀，免得与平台种子写入的策略同名 */
export function codeFromTemplate(code: string): string {
  return code.replace(/^preset\./, '')
}

/** 动作的色调 */
export function actionTone(action: AccessPolicyAction): AccessPolicyTone {
  switch (action) {
    case 'Deny': return 'danger'
    case 'Allow': return 'success'
    case 'RateLimit': return 'warning'
    default: return 'neutral'
  }
}

/**
 * 访问策略的 SchemaPage 资源
 * 作用侧为当前租户或平台，缺省按求值顺序；关键字匹配编码、名称与说明
 */
export function accessPolicyResource(): SchemaResource<AccessPolicyRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await policiesApi.list(toPageRequest(params, {
        multiples: ['action', 'status'],
      })),
      params,
    ),
    remove: async id => throwOnFailed(await policiesApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => policiesApi.setStatus({
      id: String(id),
      status: enabled ? 'Active' : 'Disabled',
    }),
  }
}

// 枚举值与模板编码是契约字面量，文案键静态写出以便 i18n 门禁核对

/** 动作的名称 */
export function actionLabel(t: Translate, action: AccessPolicyAction): string {
  switch (action) {
    case 'Deny': return t('access.policies.actions_kind.deny')
    case 'Allow': return t('access.policies.actions_kind.allow')
    case 'RateLimit': return t('access.policies.actions_kind.rate_limit')
    default: return t('access.policies.actions_kind.log_only')
  }
}

/** 限流分区的名称：按谁分别计数 */
export function partitionLabel(t: Translate, partition: AccessPolicyRateLimitPartition): string {
  switch (partition) {
    case 'Principal': return t('access.policies.rate_limit.partitions.principal')
    case 'Credential': return t('access.policies.rate_limit.partitions.credential')
    default: return t('access.policies.rate_limit.partitions.address')
  }
}

/** 限流额度的一句话：次数、周期与分区 */
export function rateLimitText(t: Translate, limit: AccessPolicyRateLimit): string {
  return t('access.policies.rate_limit.summary', {
    permits: limit.permits,
    seconds: limit.periodSeconds,
    partition: partitionLabel(t, limit.partitionBy),
  })
}

/** 策略状态的名称 */
export function statusLabel(t: Translate, status: AccessPolicyStatus): string {
  return status === 'Disabled'
    ? t('access.policies.statuses.disabled')
    : t('access.policies.statuses.active')
}

/** 生效时机的名称 */
export function phaseLabel(t: Translate, phase: AccessPolicyPhase): string {
  switch (phase) {
    case 'BeforeAuthentication': return t('access.policies.phases.before_authentication')
    case 'Login': return t('access.policies.phases.login')
    case 'Authorization': return t('access.policies.phases.authorization')
    default: return t('access.policies.phases.after_authentication')
  }
}

/** 模板的名称与说明按界面语言显示；认不出的模板（后端新增）用后端给的原文 */
export function templateText(t: Translate, template: Pick<AccessPolicyTemplate, 'code' | 'description' | 'name'>): { name: string, description: string } {
  switch (template.code) {
    case 'preset.ip-blacklist': return {
      name: t('access.policies.templates.ip_blacklist.name'),
      description: t('access.policies.templates.ip_blacklist.description'),
    }
    case 'preset.admin-office-network': return {
      name: t('access.policies.templates.admin_office_network.name'),
      description: t('access.policies.templates.admin_office_network.description'),
    }
    case 'preset.sensitive-ops-network': return {
      name: t('access.policies.templates.sensitive_ops_network.name'),
      description: t('access.policies.templates.sensitive_ops_network.description'),
    }
    case 'preset.off-hours': return {
      name: t('access.policies.templates.off_hours.name'),
      description: t('access.policies.templates.off_hours.description'),
    }
    case 'preset.overseas': return {
      name: t('access.policies.templates.overseas.name'),
      description: t('access.policies.templates.overseas.description'),
    }
    case 'preset.block-scripts': return {
      name: t('access.policies.templates.block_scripts.name'),
      description: t('access.policies.templates.block_scripts.description'),
    }
    default: return { name: template.name, description: template.description }
  }
}
