import type { GrantablePermission, SubAccountDetail } from '@/modules/access/views/sub-accounts/use-sub-accounts'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { passwordProblems, subAccountProblems, subAccountsResource, toPermissionTree, useSubAccountEditor, useSubAccountPassword } from '@/modules/access/views/sub-accounts/use-sub-accounts'
import { subAccounts } from '~/contracts'
import { QueryOperator } from '~/types/contracts'

vi.mock('~/contracts', async importOriginal => ({
  ...await importOriginal<typeof import('~/contracts')>(),
  subAccounts: {
    list: vi.fn(),
    get: vi.fn(),
    grantablePermissions: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    resetPassword: vi.fn(),
  },
}))

const api = vi.mocked(subAccounts)

/** 文案换成键与参数，断言只看用了哪一条 */
function t(key: string, values?: Record<string, unknown>) {
  return `${key}${values
    ? JSON.stringify(values)
    : ''}`
}

/** 一个能勾的权限 */
function permission(code: string): GrantablePermission {
  const [pkg, resource, action] = code.split('.') as [string, string, string]
  return {
    code,
    displayName: `name:${code}`,
    package: pkg,
    resource,
    resourceName: `res:${resource}`,
    action,
    external: true,
  } as GrantablePermission
}

const account: SubAccountDetail['account'] = {
  id: 'u-1',
  userName: 'bob',
  displayName: 'Bob',
  status: 'Active',
  twoFactorEnabled: false,
  loginIpAllowList: ['10.0.0.1', '10.0.1.0/24'],
  remark: null,
  lastLoginAt: null,
  createdAt: '2026-01-01T00:00:00Z',
}

beforeEach(() => {
  api.grantablePermissions.mockResolvedValue({
    items: [
      permission('crm.orders.read'),
      permission('crm.orders.refund'),
      permission('crm.reports.read'),
    ],
  })
})

afterEach(() => vi.resetAllMocks())

describe('toPermissionTree', () => {
  it('按资源分组；角色带来的与管理员禁止的置灰并注明原因', () => {
    expect(toPermissionTree(
      [
        permission('crm.orders.read'),
        permission('crm.reports.read'),
        permission('crm.orders.refund'),
      ],
      ['crm.orders.refund'],
      ['crm.reports.read'],
    )).toEqual([
      {
        value: 'group:crm.orders',
        label: 'res:orders',
        children: [
          { value: 'crm.orders.read', label: 'name:crm.orders.read' },
          {
            value: 'crm.orders.refund',
            label: 'name:crm.orders.refund',
            disabled: true,
            mark: 'inherited',
          },
        ],
      },
      {
        value: 'group:crm.reports',
        label: 'res:reports',
        children: [
          {
            value: 'crm.reports.read',
            label: 'name:crm.reports.read',
            disabled: true,
            mark: 'denied',
          },
        ],
      },
    ])
  })
})

describe('子账号的表单', () => {
  const blank = {
    userName: '',
    displayName: ' ',
    password: '',
    permissions: [],
    loginIpAllowList: '',
    remark: '',
  }

  it('新建要填用户名、姓名与初始密码；编辑只查姓名；白名单逐条核对', () => {
    expect(subAccountProblems(t, blank, false)).toMatchObject({
      userName: 'common.messages.field_required{"field":"access.sub_accounts.fields.user_name"}',
      displayName: 'common.messages.field_required{"field":"access.sub_accounts.fields.display_name"}',
      password: 'common.messages.field_required{"field":"access.sub_accounts.fields.password"}',
    })
    expect(subAccountProblems(t, { ...blank, userName: 'Bob' }, false).userName).toBe('page.auth.username_rule')
    expect(subAccountProblems(t, { ...blank, displayName: 'Bob' }, true)).toEqual({
      userName: false,
      displayName: false,
      password: false,
      loginIpAllowList: null,
    })
    expect(subAccountProblems(t, { ...blank, loginIpAllowList: '10.0.0.1\noffice' }, true).loginIpAllowList).toContain('"index":2')
  })

  it('重置密码要填新密码', () => {
    expect(passwordProblems(t, { newPassword: '' }).newPassword).toBe('common.messages.field_required{"field":"access.sub_accounts.fields.new_password"}')
    expect(passwordProblems(t, { newPassword: 'x' }).newPassword).toBe(false)
  })
})

describe('subAccountsResource', () => {
  it('状态按多选筛', async () => {
    api.list.mockResolvedValue({
      items: [],
      total: 0,
      page: { index: 1, size: 20 },
    } as never)
    await subAccountsResource().page!({
      page: 1,
      pageSize: 20,
      filters: {
        status: ['Active', 'Locked'],
      },
      conditionFilters: [
        {
          field: 'status',
          operator: QueryOperator.In,
          values: ['Active', 'Locked'],
        },
      ],
    })
    expect(api.list.mock.calls[0]![0].filters).toEqual([
      { field: 'status', operator: 'in', value: 'Active,Locked' },
    ])
  })
})

describe('useSubAccountEditor', () => {
  it('新建：预填随机密码、目录全部展开；提交规整各字段，交回密码并关掉弹窗', async () => {
    const editor = useSubAccountEditor()
    await editor.start(null)
    expect(editor.open.value).toBe(true)
    expect(editor.isEdit.value).toBe(false)
    expect(editor.form.password).toHaveLength(12)
    expect(editor.expanded.value).toEqual(['group:crm.orders', 'group:crm.reports'])
    expect(api.get).not.toHaveBeenCalled()

    const password = editor.form.password
    Object.assign(editor.form, {
      userName: ' bob ',
      displayName: ' Bob ',
      permissions: ['crm.orders.read'],
      loginIpAllowList: '10.0.0.1, 10.0.0.1',
      remark: ' ',
    })
    api.create.mockResolvedValue({ ...account })
    expect(await editor.submit()).toEqual({ displayName: 'Bob', password })
    expect(api.create).toHaveBeenCalledWith({
      userName: 'bob',
      password,
      displayName: 'Bob',
      permissions: ['crm.orders.read'],
      loginIpAllowList: ['10.0.0.1'],
      remark: null,
    })
    expect(editor.open.value).toBe(false)
  })

  it('编辑：角色带来的勾着但不提交，白名单一行一条', async () => {
    api.get.mockResolvedValue({
      account: { ...account },
      permissions: ['crm.orders.read'],
      inheritedPermissions: ['crm.orders.refund'],
      deniedPermissions: ['crm.reports.read'],
    })
    const editor = useSubAccountEditor()
    await editor.start('u-1')
    expect(editor.isEdit.value).toBe(true)
    expect(editor.form).toMatchObject({
      userName: 'bob',
      password: '',
      permissions: ['crm.orders.read', 'crm.orders.refund'],
      loginIpAllowList: '10.0.0.1\n10.0.1.0/24',
    })

    api.update.mockResolvedValue({ ...account })
    expect(await editor.submit()).toBeNull()
    expect(api.update).toHaveBeenCalledWith({
      id: 'u-1',
      displayName: 'Bob',
      permissions: ['crm.orders.read'],
      loginIpAllowList: ['10.0.0.1', '10.0.1.0/24'],
      remark: null,
    })
  })

  it('取不到现有权限就不打开；连着点了两行，只认后一行', async () => {
    const editor = useSubAccountEditor()
    api.get.mockRejectedValueOnce(new Error('offline'))
    await expect(editor.start('u-1')).rejects.toThrow('offline')
    expect(editor.open.value).toBe(false)

    let release!: (value: unknown) => void
    api.get.mockReturnValueOnce(new Promise((resolve) => {
      release = resolve
    }) as never)
    const detail = {
      account: { ...account },
      permissions: [],
      inheritedPermissions: [],
      deniedPermissions: [],
    }
    api.get.mockResolvedValueOnce({
      ...detail,
      account: { ...account, id: 'u-2', userName: 'carol' },
    })
    const slow = editor.start('u-1')
    await editor.start('u-2')
    release(detail)
    await slow
    expect(editor.form.userName).toBe('carol')
  })

  it('保存被拒时弹窗留着', async () => {
    const editor = useSubAccountEditor()
    await editor.start(null)
    api.create.mockRejectedValue(new Error('taken'))
    await expect(editor.submit()).rejects.toThrow('taken')
    expect(editor.open.value).toBe(true)
    expect(editor.submitting.value).toBe(false)
  })
})

describe('useSubAccountPassword', () => {
  it('预填随机密码，成功后交回密码并关掉弹窗', async () => {
    const reset = useSubAccountPassword()
    expect(await reset.submit()).toBeNull()
    reset.start({ ...account, loginIpAllowList: [], permissionCount: 0 })
    const password = reset.form.newPassword
    expect(password).toHaveLength(12)
    api.resetPassword.mockResolvedValue({ ...account })
    expect(await reset.submit()).toEqual({ displayName: 'Bob', password })
    expect(api.resetPassword).toHaveBeenCalledWith({ id: 'u-1', newPassword: password })
    expect(reset.open.value).toBe(false)
  })
})
