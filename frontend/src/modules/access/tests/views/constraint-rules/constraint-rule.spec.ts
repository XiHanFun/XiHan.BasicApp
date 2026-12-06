import type { ConstraintItemModel, ConstraintRuleDraft, ConstraintRuleItem } from '@/modules/access/views/constraint-rules/constraint-rule'
import type { ConditionGroupModel } from '@/modules/access/views/policies/access-policy'
import { describe, expect, it } from 'vitest'
import { actionsOf, actionTone, constraintRuleProblems, emptyItem, invalidItemKeys, itemsProblem, minItemsOf, partitionApprovals, targetTypesOf, toItemInputs, toItemModels, usesMaxAllowed } from '@/modules/access/views/constraint-rules/constraint-rule'
import { emptyRow } from '@/modules/access/views/policies/access-policy'

function t(key: string, values?: Record<string, unknown>) {
  return `${key}:${JSON.stringify(values ?? {})}`
}

/** 只留报了问题的字段 */
function problemsOf(form: ConstraintRuleDraft, items: ConstraintItemModel[], groups: ConditionGroupModel[] = []) {
  return Object.fromEntries(Object.entries(constraintRuleProblems(t, form, items, groups, [])).filter(([, message]) => message))
}

describe('约束规则的编辑', () => {
  it('约束类型决定可选的目标类型、最少规则项与是否用数量上限（与后端一致）', () => {
    expect(targetTypesOf('Ssd')).toEqual(['Role'])
    expect(targetTypesOf('Dsd')).toEqual(['Role'])
    expect(targetTypesOf('Condition')).toEqual(['Role'])
    expect(targetTypesOf('MutualExclusion')).toEqual(['Permission'])
    expect(targetTypesOf('Cardinality')).toEqual(['Role', 'User'])
    expect([
      minItemsOf('Ssd'),
      minItemsOf('Dsd'),
      minItemsOf('MutualExclusion'),
      minItemsOf('Cardinality'),
      minItemsOf('Condition'),
    ]).toEqual([2, 2, 2, 1, 1])
    expect(usesMaxAllowed('Cardinality')).toBe(true)
    expect(usesMaxAllowed('Condition')).toBe(false)
  })

  it('动态职责分离不能选需审批，其余类型四种处理方式都可选（与后端一致）', () => {
    expect(actionsOf('Dsd')).toEqual(['Deny', 'Warning', 'Log'])
    expect(actionsOf('Ssd')).toEqual([
      'Deny',
      'Warning',
      'Log',
      'RequireApproval',
    ])
  })

  it('批量结果里已转审批的项单独分出，不算失败', () => {
    const failed = [
      { id: 'u-1', code: 'ACCESS_CONFLICT_019', message: '已转为审批' },
      { id: 'u-2', code: 'ACCESS_CONFLICT_012', message: '违反约束规则' },
    ]
    expect(partitionApprovals(failed)).toEqual({
      submitted: [failed[0]],
      failed: [failed[1]],
    })
  })

  it('已保存的规则项转成编辑行再转回，备注留空写成 null', () => {
    const saved: ConstraintRuleItem[] = [
      {
        targetId: 'r1',
        targetName: '出纳',
        targetCode: 'cashier',
        groupNo: 0,
        remark: '财务',
      },
      {
        targetId: 'r2',
        targetName: null,
        targetCode: null,
        groupNo: 1,
        remark: null,
      },
    ]
    const models = toItemModels(saved)
    expect(new Set(models.map(m => m.key)).size).toBe(2)
    models[1]!.remark = '  '
    expect(toItemInputs(models)).toEqual([
      { targetId: 'r1', groupNo: 0, remark: '财务' },
      { targetId: 'r2', groupNo: 1, remark: null },
    ])
  })

  it('提交前查出规则项问题：太少、没选目标、目标重复，问题行按列表键标出', () => {
    const first = {
      ...emptyItem(),
      targetId: 'r1',
    }
    expect(itemsProblem(t, 'Ssd', [first])).toBe('access.constraint_rules.warn_items_too_few:{"min":2}')
    expect(itemsProblem(t, 'Cardinality', [first])).toBe(false)
    const blank = emptyItem()
    expect(itemsProblem(t, 'Ssd', [first, blank])).toBe('access.constraint_rules.warn_item_no_target:{"index":2}')
    const repeat = {
      ...emptyItem(1),
      targetId: 'r1',
    }
    expect(itemsProblem(t, 'Dsd', [first, repeat])).toBe('access.constraint_rules.warn_item_duplicate:{"index":2}')
    expect([
      ...invalidItemKeys([first, blank, repeat]),
    ]).toEqual([blank.key, repeat.key])
    expect(invalidItemKeys([
      first,
      {
        ...emptyItem(),
        targetId: 'r2',
      },
    ]).size).toBe(0)
  })

  it('提交前查出全部问题：编码为空或含空白、名称为空、生效不早于失效、规则项与条件', () => {
    const items = [
      {
        ...emptyItem(),
        targetId: 'r1',
      },
      {
        ...emptyItem(1),
        targetId: 'r2',
      },
    ]
    const draft: ConstraintRuleDraft = {
      code: 'sod',
      name: '出纳与会计',
      type: 'Ssd',
      effectiveAt: null,
      expiresAt: null,
    }
    expect(problemsOf(draft, items)).toEqual({})
    expect(problemsOf({ ...draft, code: 'so d' }, items)).toEqual({ code: 'access.constraint_rules.warn_code:{}' })
    expect(problemsOf({ ...draft, effectiveAt: 5, expiresAt: 1 }, items)).toEqual({ expiresAt: 'access.constraint_rules.warn_time_order:{}' })
    expect(problemsOf({ ...draft, code: '', name: ' ' }, items.slice(0, 1))).toEqual({
      code: 'access.constraint_rules.warn_code:{}',
      name: 'access.constraint_rules.warn_name:{}',
      items: 'access.constraint_rules.warn_items_too_few:{"min":2}',
    })
    // 条件只有条件类要填：没选属性的条件报在条件上
    const groups = [
      {
        key: 1,
        rows: [
          emptyRow(),
        ],
      },
    ]
    expect(problemsOf(draft, items, groups)).toEqual({})
    expect(problemsOf({ ...draft, type: 'Condition' }, items.slice(0, 1), groups)).toEqual({
      conditions: 'access.policies.editor.warn_attribute_required:{"index":1}',
    })
  })

  it('拒绝与需审批同为拦截色，警告为警示色，只记录为中性', () => {
    expect([
      actionTone('Deny'),
      actionTone('RequireApproval'),
      actionTone('Warning'),
      actionTone('Log'),
    ]).toEqual([
      'danger',
      'danger',
      'warning',
      'neutral',
    ])
  })
})
