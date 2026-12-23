import { beforeEach, describe, expect, it, vi } from 'vitest'
import { COMMON_FIELD_PREFIX, fieldRuleProblems, fieldSecurityResource, fieldTitleKey, flattenDepartments, messageKeys, toDefinition, useFieldRuleEditor } from '@/modules/access/views/field-security/use-field-security'
import { fieldSecurity, users as usersApi } from '~/contracts'
import { QueryOperator } from '~/types/contracts'

const users = {
  code: 'identity.users',
  titleKey: 'identity.users.title',
  fields: [
    {
      name: 'displayName',
      titleKey: 'identity.users.fields.display_name',
      isText: true,
      isNullable: false,
    },
    {
      name: 'email',
      titleKey: 'identity.users.fields.email',
      isText: true,
      isNullable: true,
    },
    {
      name: 'lastLoginAt',
      titleKey: 'identity.users.fields.last_login_at',
      isText: false,
      isNullable: true,
    },
  ],
}

function form(overrides: Partial<Parameters<typeof toDefinition>[0]> = {}): Parameters<typeof toDefinition>[0] {
  return {
    targetKind: 'Role',
    targetId: 'r-1',
    entity: 'identity.users',
    field: 'email',
    strategy: 'Hidden',
    keepHead: 3,
    keepTail: 4,
    replacement: ' [secret] ',
    isEditable: true,
    status: 'Active',
    remark: '  ',
    ...overrides,
  }
}

describe('field security definition', () => {
  it('only sends the parameters the strategy uses, and a plain rule is always read-only', () => {
    expect(toDefinition(form())).toMatchObject({
      keepHead: null,
      keepTail: null,
      replacement: null,
      isEditable: true,
      remark: null,
    })
    expect(toDefinition(form({ strategy: 'PartialMask' }))).toMatchObject({ keepHead: 3, keepTail: 4, replacement: null })
    expect(toDefinition(form({ strategy: 'Redact' }))).toMatchObject({ keepHead: null, replacement: '[secret]' })
    expect(toDefinition(form({ strategy: 'None' })).isEditable).toBe(false)
  })

  it('提交前查出全部问题：目标、实体、字段要选，部分脱敏不能前后都不保留，替换文字要填显示文字', () => {
    const t = (key: string) => key
    /** 只留报了问题的字段 */
    const problemsOf = (value: Parameters<typeof toDefinition>[0]) => Object.fromEntries(Object.entries(fieldRuleProblems(t, value)).filter(([, message]) => message))
    expect(problemsOf(form())).toEqual({})
    expect(problemsOf(form({ targetId: '', entity: '', field: '' }))).toEqual({
      targetId: 'access.field_security.msg_target_required',
      entity: 'access.field_security.msg_entity_required',
      field: 'access.field_security.msg_field_required',
    })
    expect(problemsOf(form({ strategy: 'PartialMask', keepHead: 0, keepTail: 0 }))).toEqual({ keepTail: 'access.field_security.msg_keep_zero' })
    expect(problemsOf(form({ strategy: 'PartialMask', keepHead: 0, keepTail: 2 }))).toEqual({})
    expect(problemsOf(form({ strategy: 'Redact', replacement: '  ' }))).toEqual({ replacement: 'access.field_security.msg_replacement_required' })
    // 不是替换文字时显示文字不用填
    expect(problemsOf(form({ replacement: '' }))).toEqual({})
  })

  it('lists active departments with their path, keeping the children of a disabled one', () => {
    const node = (id: string, name: string, status: 'Active' | 'Disabled', children: unknown[] = []) => ({
      department: { id, name, status },
      memberCount: 0,
      children,
    })
    const options = flattenDepartments([
      node('hq', 'HQ', 'Active', [
        node('old', 'Old', 'Disabled', [
          node('rd', 'R&D', 'Active'),
        ]),
      ]),
    ] as never)
    expect(options).toEqual([
      { value: 'hq', label: 'HQ', description: 'HQ' },
      { value: 'rd', label: 'R&D', description: 'HQ / Old / R&D' },
    ])
  })
})

describe('field rule editor', () => {
  it('offers only the strategies the field supports and falls back when the field changes', () => {
    const editor = useFieldRuleEditor(code => (code === users.code
      ? users
      : undefined), () => false)
    editor.changeEntity('identity.users')
    editor.changeField('displayName')
    expect(editor.strategyAllowed('Hidden')).toBe(false)
    expect(editor.form.strategy).toBe('None')
    expect(editor.form.isEditable).toBe(false)
    editor.changeStrategy('Hash')
    editor.changeField('lastLoginAt')
    expect(editor.form.strategy).toBe('Hidden')
    expect(editor.strategyAllowed('FullMask')).toBe(false)
    editor.changeEntity('identity.users')
    expect(editor.form.field).toBe('lastLoginAt')
  })

  it('searches user targets on the caller side only, never support members', async () => {
    const list = vi.spyOn(usersApi, 'list').mockResolvedValue({
      items: [],
      total: 0,
      page: { index: 1, size: 50 },
    })
    const platform = useFieldRuleEditor(() => undefined, () => true)
    platform.form.targetKind = 'User'
    await platform.searchTargets('fin')
    const tenant = useFieldRuleEditor(() => undefined, () => false)
    tenant.form.targetKind = 'User'
    await tenant.searchTargets('fin')
    expect(list.mock.calls.map(call => call[0].filters)).toEqual([
      [
        { field: 'homeTenantId', operator: 'eq', value: 'platform' },
        { field: 'isSupportMember', operator: 'eq', value: 'false' },
      ],
      [
        { field: 'isSupportMember', operator: 'eq', value: 'false' },
      ],
    ])
    list.mockRestore()
  })
})

describe('field security resource', () => {
  beforeEach(() => {
    vi.restoreAllMocks()
  })

  it('sends multi-select searches as in filters and toggles status by a whole update', async () => {
    const list = vi.spyOn(fieldSecurity, 'list').mockResolvedValue({
      items: [],
      total: 0,
      page: { index: 1, size: 20 },
    })
    await fieldSecurityResource().page!({
      page: 1,
      pageSize: 20,
      filters: { keyword: 'mail' },
      conditionFilters: [
        {
          field: 'strategy',
          operator: QueryOperator.In,
          values: ['Hidden', 'Hash'],
        },
      ],
    })
    expect(list.mock.calls[0]![0]).toMatchObject({
      keyword: 'mail',
      filters: [
        { field: 'strategy', operator: 'in', value: 'Hidden,Hash' },
      ],
    })

    const row = {
      id: 'f-1',
      targetKind: 'User',
      targetId: 'u-1',
      targetName: 'Finn',
      entity: 'identity.users',
      field: 'email',
      strategy: 'FullMask',
      keepHead: null,
      keepTail: null,
      replacement: null,
      isEditable: false,
      status: 'Active',
      remark: 'r',
      createdAt: '2026-10-29T00:00:00Z',
    } as const
    vi.spyOn(fieldSecurity, 'get').mockResolvedValue(row)
    const update = vi.spyOn(fieldSecurity, 'update').mockResolvedValue({ ...row, status: 'Disabled' })
    await fieldSecurityResource().updateStatus!('f-1', false)
    expect(update.mock.calls[0]![0]).toEqual({
      id: 'f-1',
      targetKind: 'User',
      targetId: 'u-1',
      entity: 'identity.users',
      field: 'email',
      strategy: 'FullMask',
      keepHead: null,
      keepTail: null,
      replacement: null,
      isEditable: false,
      status: 'Disabled',
      remark: 'r',
    })
  })
})

describe('字段显示名的兜底查找', () => {
  const keys = messageKeys({
    notification: {
      bot_configs: {
        columns: { config_code: '配置编码' },
        detail: { webhook_url: '地址' },
        col_is_default: '缺省',
      },
    },
    auditing: {
      common: { trace_id: '链路追踪 ID' },
      login_logs: { event: '事件' },
      exception_logs: { source: '异常源' },
    },
    access: {
      field_security: {
        common_fields: { created_at: '创建时间' },
      },
    },
    preference: {
      layout: { name: '别处的名称' },
    },
    broken: { count: 3 },
  })

  it('消息树拍平成键，只要文本叶子', () => {
    expect(keys).toEqual([
      'notification.bot_configs.columns.config_code',
      'notification.bot_configs.detail.webhook_url',
      'notification.bot_configs.col_is_default',
      'auditing.common.trace_id',
      'auditing.login_logs.event',
      'auditing.exception_logs.source',
      'access.field_security.common_fields.created_at',
      'preference.layout.name',
    ])
  })

  it('登记的键优先，再找实体所在页面里末段同名（或 col_ / detail_ / form_ 前缀）的键，再查通用词表，都没有为空', () => {
    expect(fieldTitleKey({ titleKey: 'notification.bot_configs.columns.config_code', name: 'code' }, 'notification.bot_configs.title', keys)).toBe('notification.bot_configs.columns.config_code')
    expect(fieldTitleKey({ titleKey: 'notification.bot_configs.columns.webhook_url', name: 'webhookUrl' }, 'notification.bot_configs.title', keys)).toBe('notification.bot_configs.detail.webhook_url')
    expect(fieldTitleKey({ titleKey: 'notification.bot_configs.columns.is_default', name: 'isDefault' }, 'notification.bot_configs.title', keys)).toBe('notification.bot_configs.col_is_default')
    expect(fieldTitleKey({ titleKey: 'notification.bot_configs.columns.created_at', name: 'createdAt' }, 'notification.bot_configs.title', keys)).toBe(`${COMMON_FIELD_PREFIX}created_at`)
    // 别的页面的同名键不借（语义未必一样），没有即显示字段名
    expect(fieldTitleKey({ titleKey: 'notification.bot_configs.columns.name', name: 'name' }, 'notification.bot_configs.title', keys)).toBeNull()
  })

  it('字段登记在几个页面共用的前缀下时，按实体认页面', () => {
    expect(fieldTitleKey({ titleKey: 'auditing.common.trace_id', name: 'traceId' }, 'auditing.login_logs.title', keys)).toBe('auditing.common.trace_id')
    expect(fieldTitleKey({ titleKey: 'auditing.common.event', name: 'event' }, 'auditing.login_logs.title', keys)).toBe('auditing.login_logs.event')
    // 异常日志页的「异常源」不借给登录日志
    expect(fieldTitleKey({ titleKey: 'auditing.common.source', name: 'source' }, 'auditing.login_logs.title', keys)).toBeNull()
  })
})
