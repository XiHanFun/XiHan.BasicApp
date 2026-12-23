import { describe, expect, it } from 'vitest'
import { describeCondition, operatorLabel } from '@/modules/access/views/roles/condition-labels'
import { composeAttributeName, conditionProblems, conditionsOf, groupConditions, nextGroupNumber, requiresValue, resolveAttribute, toGrantConditionTargets, valueHintKey } from '@/modules/access/views/roles/permission-condition'

function condition(id: string, permission: string, action: 'Deny' | 'Grant', groupNo: number) {
  return {
    id,
    permission,
    action,
    groupNo,
    attributeName: 'subject.userName',
    operator: 'Equals' as const,
    isNegated: false,
    value: 'dana',
    description: null,
    status: 'Active' as const,
    createdAt: '2026-10-29T00:00:00Z',
  }
}

const result = {
  subjectKind: 'Role' as const,
  subjectId: 'r-1',
  bindings: [
    {
      permission: 'identity.users.update',
      action: 'Grant' as const,
      effectiveAt: null,
      expiresAt: null,
    },
    {
      permission: 'identity.users.read',
      action: 'Deny' as const,
      effectiveAt: null,
      expiresAt: null,
    },
    {
      permission: 'identity.users.read',
      action: 'Grant' as const,
      effectiveAt: null,
      expiresAt: null,
    },
  ],
  conditions: [
    condition('c-1', 'identity.users.read', 'Grant', 0),
    condition('c-2', 'identity.users.read', 'Grant', 2),
    condition('c-3', 'identity.users.read', 'Deny', 0),
  ],
}

/** 当前界面语言的权限显示名（权限目录给的） */
const names = new Map([
  ['identity.users.read', '读取用户'],
])
const nameOf = (code: string) => names.get(code) ?? code

const catalog = [
  {
    name: 'subject.roleCodes',
    kind: 'String' as const,
    aliases: ['subject.role'],
    isFamily: false,
  },
  {
    name: 'resource.route.*',
    kind: 'String' as const,
    aliases: [],
    isFamily: true,
  },
  {
    name: 'environment.hour',
    kind: 'Number' as const,
    aliases: [],
    isFamily: false,
  },
]

describe('授权条件的条目', () => {
  it('按权限码排、同码先授予后拒绝，带上每条绑定的子句数与显示名', () => {
    const targets = toGrantConditionTargets(result, nameOf)
    expect(targets.map(t => [t.permission, t.action, t.conditionCount])).toEqual([
      ['identity.users.read', 'Grant', 2],
      ['identity.users.read', 'Deny', 1],
      ['identity.users.update', 'Grant', 0],
    ])
    expect(targets.map(t => t.permissionName)).toEqual(['读取用户', '读取用户', 'identity.users.update'])
    expect(conditionsOf(result, targets[1]!).map(c => c.id)).toEqual(['c-3'])
  })

  it('子句按组号分组；新组号接在最大的后面', () => {
    const conditions = conditionsOf(result, toGrantConditionTargets(result, nameOf)[0]!)
    expect(groupConditions(conditions).map(g => [g.group, g.items.length])).toEqual([
      [0, 1],
      [2, 1],
    ])
    expect(nextGroupNumber(conditions)).toBe(3)
    expect(nextGroupNumber([])).toBe(0)
  })
})

describe('属性与运算符', () => {
  it('属性按精确名、别名、族前缀找；族的完整名是前缀加填写的名字', () => {
    expect(resolveAttribute(catalog, 'SUBJECT.ROLECODES')).toMatchObject({ attribute: catalog[0], isAlias: false })
    expect(resolveAttribute(catalog, 'subject.role')).toMatchObject({ attribute: catalog[0], isAlias: true })
    expect(resolveAttribute(catalog, 'resource.route.id')).toMatchObject({ attribute: catalog[1], familySuffix: 'id' })
    expect(resolveAttribute(catalog, 'subject.shoeSize').attribute).toBeNull()
    expect(composeAttributeName(catalog[1]!, ' id ')).toBe('resource.route.id')
    expect(composeAttributeName(catalog[0]!, 'ignored')).toBe('subject.roleCodes')
  })

  it('判空不要值；提示按种类与运算符选', () => {
    expect(requiresValue('IsNull')).toBe(false)
    expect(requiresValue('In')).toBe(true)
    expect(valueHintKey('IpAddress', 'In')).toBe('hint_ip_list')
    expect(valueHintKey('TimeOfDay', 'Between')).toBe('hint_time_range')
    expect(valueHintKey('String', 'IsNotNull')).toBe('hint_no_value')
    expect(valueHintKey('IpAddress', 'Equals')).toBe('hint_ip')
    // 控件本身就说清了怎么填的不给提示
    expect(valueHintKey('Number', 'GreaterThan')).toBeNull()
    expect(valueHintKey('Boolean', 'Equals')).toBeNull()
  })

  it('提交前查出全部问题：属性要选，一族属性要填名称，判空以外要填条件值', () => {
    const t = (key: string) => key
    expect(conditionProblems(t, {
      attribute: '',
      familySuffix: '',
      operator: 'Equals',
      value: '',
    }, catalog)).toEqual({
      attribute: 'access.conditions.msg_pick_attribute',
      familySuffix: false,
      value: 'access.conditions.msg_value_required',
    })
    expect(conditionProblems(t, {
      attribute: 'resource.route.*',
      familySuffix: ' ',
      operator: 'IsNull',
      value: '',
    }, catalog)).toEqual({
      attribute: false,
      familySuffix: 'access.conditions.msg_family_name',
      value: false,
    })
    expect(Object.values(conditionProblems(t, {
      attribute: 'subject.roleCodes',
      familySuffix: '',
      operator: 'In',
      value: 'admin',
    }, catalog)).filter(Boolean)).toEqual([])
    // 填了的还要对得上值种类
    expect(conditionProblems(t, {
      attribute: 'environment.hour',
      familySuffix: '',
      operator: 'Between',
      value: '18,9',
    }, catalog)).toEqual({
      attribute: false,
      familySuffix: false,
      value: 'access.conditions.value_problems.range_reversed',
    })
  })

  it('一行文字：属性、取反与运算符、值；判空不带值', () => {
    const t = (key: string) => key
    expect(operatorLabel(t, 'NotIn')).toBe('access.conditions.operators.not_in')
    expect(describeCondition(t, {
      attributeName: 'environment.ip',
      operator: 'In',
      isNegated: true,
      value: '10.0.0.0/8',
    }))
      .toBe('access.conditions.attributes.environment_ip access.conditions.negated_prefixaccess.conditions.operators.in 10.0.0.0/8')
    expect(describeCondition(t, {
      attributeName: 'custom.thing',
      operator: 'IsNull',
      isNegated: false,
      value: 'x',
    })).toBe('custom.thing access.conditions.operators.is_null')
  })
})

describe('试算与盘点的展示', () => {
  it('结果排成块：有用户本身的拒绝才列，再逐条路径；CSV 带 BOM 并转义', async () => {
    const { inventoryToCsv, trialBlocks } = await import('@/modules/access/views/roles/condition-trial')
    const set = {
      subjectKind: 'Role' as const,
      subjectId: 'r-1',
      subjectName: 'Viewer',
      binding: 'identity.users.read',
      action: 'Grant' as const,
      applies: true,
      outcome: 'Matched' as const,
      groups: [],
      errors: [],
    }
    const base = {
      verdict: 'Granted' as const,
      userId: 'u-1',
      userName: 'dana',
      permission: 'identity.users.read',
      ip: null,
      time: '2026-10-29T00:00:00Z',
      timeZone: 'Asia/Shanghai',
    }
    const blocks = trialBlocks({
      ...base,
      denies: [],
      paths: [
        {
          source: 'role',
          roleId: 'r-1',
          roleName: 'Viewer',
          hasUnconditionalGrant: false,
          grantSets: [set],
          denySets: [],
          holds: true,
        },
      ],
    })
    expect(blocks.map(b => [b.key, b.holds, b.sets.length])).toEqual([
      ['role-r-1', true, 1],
    ])
    const withDenies = trialBlocks({
      ...base,
      denies: [
        { ...set, action: 'Deny' },
      ],
      paths: [],
    })
    expect(withDenies.map(b => [b.source, b.holds])).toEqual([
      ['denies', null],
    ])

    const csv = inventoryToCsv([], ['a', 'b,c'], () => [])
    expect(csv).toBe('\uFEFFa,"b,c"')
  })

  it('\u8BD5\u7B97\u524D\u7528\u6237\u4E0E\u6743\u9650\u7801\u90FD\u8981\u9009\uFF0C\u6CA1\u9009\u7684\u5404\u62A5\u4E00\u6761', async () => {
    const { conditionTrialProblems } = await import('@/modules/access/views/roles/condition-trial')
    const t = (key: string, values?: Record<string, unknown>) => values
      ? `${key}:${String(values.field)}`
      : key
    expect(conditionTrialProblems(t, { userId: null, permission: null, ip: '10.0.0' })).toEqual({
      ip: 'access.conditions.value_problems.ip',
      userId: 'common.messages.field_required:access.conditions.label_user',
      permission: 'common.messages.field_required:access.conditions.label_permission',
    })
    expect(conditionTrialProblems(t, { userId: 'u-1', permission: 'identity.users.read', ip: '' })).toEqual({
      ip: false,
      userId: false,
      permission: false,
    })
  })
})
