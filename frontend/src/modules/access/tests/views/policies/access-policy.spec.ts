import type { AccessPolicyDraft, ConditionGroupModel } from '@/modules/access/views/policies/access-policy'
import type { ConditionAttribute } from '@/modules/access/views/roles/permission-condition'
import { describe, expect, it } from 'vitest'
import { accessPolicyProblems, actionTone, codeFromTemplate, conditionRowGap, conditionsProblem, emptyRow, phaseOf, rateLimitProblems, templateText, toConditions, toGroups, usesPlaceholderNetwork } from '@/modules/access/views/policies/access-policy'

function attribute(name: string, kind: ConditionAttribute['kind'], isBeforeAuthentication: boolean, isFamily = false): ConditionAttribute {
  return {
    name,
    kind,
    isMultiValued: false,
    isFamily,
    aliases: [],
    operators: ['Equals', 'In', 'IsNull'],
    isBeforeAuthentication,
  }
}

const catalog = [
  attribute('environment.ip', 'IpAddress', true),
  attribute('subject.userName', 'String', false),
  attribute('resource.route.*', 'String', false, true),
]

function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

/** 只留报了问题的字段 */
function problemsOf(form: AccessPolicyDraft, groups: ConditionGroupModel[]) {
  return Object.fromEntries(Object.entries(accessPolicyProblems(t, form, groups, catalog)).filter(([, message]) => message))
}

describe('访问策略的条件编辑', () => {
  it('已保存的条件按组号分组，转回时空组去掉、组号重排、判空不带值、一族属性拼回全名', () => {
    const groups = toGroups([
      {
        groupNo: 3,
        attributeName: 'subject.userName',
        operator: 'Equals',
        isNegated: true,
        value: 'dana',
      },
      {
        groupNo: 1,
        attributeName: 'environment.ip',
        operator: 'In',
        isNegated: false,
        value: '10.0.0.0/8',
      },
      {
        groupNo: 1,
        attributeName: 'resource.route.id',
        operator: 'IsNull',
        isNegated: false,
        value: null,
      },
    ], catalog)
    expect(groups.map(g => g.rows.map(r => [r.attribute, r.familySuffix]))).toEqual([
      [
        ['environment.ip', ''],
        ['resource.route.*', 'id'],
      ],
      [
        ['subject.userName', ''],
      ],
    ])
    const withEmpty = [
      ...groups,
      { key: 999, rows: [] },
    ]
    expect(toConditions(withEmpty, catalog)).toEqual([
      {
        groupNo: 0,
        attributeName: 'environment.ip',
        operator: 'In',
        isNegated: false,
        value: '10.0.0.0/8',
        description: null,
      },
      {
        groupNo: 0,
        attributeName: 'resource.route.id',
        operator: 'IsNull',
        isNegated: false,
        value: null,
        description: null,
      },
      {
        groupNo: 1,
        attributeName: 'subject.userName',
        operator: 'Equals',
        isNegated: true,
        value: 'dana',
        description: null,
      },
    ])
  })

  it('标出每条条件没填完的地方，报第一条没填完的', () => {
    expect(conditionsProblem(t, [], catalog)).toBe('access.policies.editor.warn_conditions_required')
    const filled = {
      ...emptyRow(),
      attribute: 'subject.userName',
      value: 'dana',
    }
    const row = emptyRow()
    const groups = [
      {
        key: 1,
        rows: [filled, row],
      },
    ]
    expect(conditionRowGap(filled, catalog)).toBeNull()
    expect(conditionRowGap(row, catalog)).toBe('attribute')
    expect(conditionsProblem(t, groups, catalog)).toBe('access.policies.editor.warn_attribute_required{"index":2}')
    row.attribute = 'resource.route.*'
    expect(conditionRowGap(row, catalog)).toBe('family_suffix')
    expect(conditionsProblem(t, groups, catalog)).toBe('access.policies.editor.warn_family_suffix_required{"index":2}')
    row.familySuffix = 'id'
    expect(conditionRowGap(row, catalog)).toBe('value')
    expect(conditionsProblem(t, groups, catalog)).toBe('access.policies.editor.warn_value_required{"index":2}')
    row.attribute = 'environment.ip'
    row.value = '10.0.0'
    expect(conditionRowGap(row, catalog)).toBe('value_invalid')
    expect(conditionsProblem(t, groups, catalog)).toBe('access.policies.editor.warn_value_invalid{"index":2}')
    row.operator = 'IsNull'
    expect(conditionRowGap(row, catalog)).toBeNull()
    expect(conditionsProblem(t, groups, catalog)).toBe(false)
  })

  it('策略表单提交前查出全部问题：编码为空或含空白、名称为空、生效不早于失效、条件没填完', () => {
    const conditions = [
      {
        key: 1,
        rows: [
          {
            ...emptyRow(),
            attribute: 'environment.ip',
            operator: 'In' as const,
            value: '10.0.0.0/8',
          },
        ],
      },
    ]
    const draft: AccessPolicyDraft = {
      code: 'office',
      name: '办公网',
      effectiveAt: null,
      expiresAt: null,
    }
    expect(problemsOf(draft, conditions)).toEqual({})
    expect(problemsOf({ ...draft, code: ' ' }, conditions)).toEqual({ code: 'access.policies.warn_code_required' })
    expect(problemsOf({ ...draft, code: 'office net' }, conditions)).toEqual({ code: 'access.policies.warn_code_whitespace' })
    expect(problemsOf({ ...draft, effectiveAt: 2, expiresAt: 2 }, conditions)).toEqual({ expiresAt: 'access.policies.warn_time_order' })
    expect(problemsOf({ ...draft, effectiveAt: 1, expiresAt: 2 }, conditions)).toEqual({})
    expect(problemsOf({ ...draft, code: '', name: '' }, [])).toEqual({
      code: 'access.policies.warn_code_required',
      name: 'access.policies.warn_name_required',
      conditions: 'access.policies.editor.warn_conditions_required',
    })
  })

  it('限流额度的次数与周期要填', () => {
    expect(rateLimitProblems(t, { permits: 100, periodSeconds: 60 })).toEqual({ permits: false, periodSeconds: false })
    expect(rateLimitProblems(t, { permits: null, periodSeconds: null })).toEqual({
      permits: 'common.messages.field_required{"field":"access.policies.rate_limit.permits"}',
      periodSeconds: 'common.messages.field_required{"field":"access.policies.rate_limit.period"}',
    })
  })

  it('时机：平台策略只用认证前属性即认证前，租户策略一律认证后', () => {
    const ipOnly = toGroups([
      {
        groupNo: 0,
        attributeName: 'environment.ip',
        operator: 'In',
        isNegated: false,
        value: '10.0.0.0/8',
      },
    ], catalog)
    const withUser = toGroups([
      {
        groupNo: 0,
        attributeName: 'subject.userName',
        operator: 'Equals',
        isNegated: false,
        value: 'dana',
      },
    ], catalog)
    expect(phaseOf(ipOnly, catalog, true)).toBe('BeforeAuthentication')
    expect(phaseOf(withUser, catalog, true)).toBe('AfterAuthentication')
    expect(phaseOf(ipOnly, catalog, false)).toBe('AfterAuthentication')
  })
})

describe('访问策略的展示', () => {
  it('模板：编码去掉 preset. 前缀，名称按界面语言，认不出的模板用原文', () => {
    expect(codeFromTemplate('preset.ip-blacklist')).toBe('ip-blacklist')
    expect(templateText(key => key, { code: 'preset.off-hours', name: 'Off-hours access', description: 'x' }).name).toBe('access.policies.templates.off_hours.name')
    expect(templateText(key => key, { code: 'custom', name: 'Custom', description: 'Kept' })).toEqual({ name: 'Custom', description: 'Kept' })
  })

  it('占位网段提示与动作色调', () => {
    expect(usesPlaceholderNetwork([
      { value: '203.0.113.0/24,10.0.0.0/8' },
    ])).toBe(true)
    expect(usesPlaceholderNetwork([
      { value: null },
      { value: '10.0.0.0/8' },
    ])).toBe(false)
    expect([
      actionTone('Deny'),
      actionTone('Allow'),
      actionTone('LogOnly'),
    ]).toEqual(['danger', 'success', 'neutral'])
  })
})
