import { describe, expect, it } from 'vitest'
import { canRevoke, delegablePermissions, delegationName, delegationProblems, delegationsResource, delegationTarget, toCreateRequest, useDelegationEditor } from '@/modules/access/views/delegations/use-delegations'
import { configureRequest } from '~/request'
import { QueryOperator } from '~/types/contracts'

function json(status: number, body: object, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType },
  })
}

interface Call { method: string, url: string, body: unknown }

function record(respond: (call: Call) => Response): Call[] {
  const calls: Call[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      const call = {
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      }
      calls.push(call)
      return respond(call)
    }) as unknown as typeof fetch,
  })
  return calls
}

/** 当前界面语言的权限显示名（权限目录给的） */
const names = new Map([
  ['identity.users.read', '读取用户'],
])
const nameOf = (code: string) => names.get(code) ?? code

function delegation(extra: Record<string, unknown> = {}) {
  return {
    id: 'd-1',
    delegatorId: 'u-1',
    delegatorName: 'Alice (@alice)',
    delegateeId: 'u-2',
    delegateeName: 'Bob (@bob)',
    permission: null,
    roleId: 'r-1',
    roleName: 'Approver',
    effectiveAt: null,
    expiresAt: '2026-11-01T00:00:00Z',
    reason: null,
    status: 'Active',
    revokedAt: null,
    createdAt: '2026-10-29T00:00:00Z',
    ...extra,
  }
}

describe('delegationsResource', () => {
  it('状态多选合成 in，删除逐项失败即报错', async () => {
    const calls = record((call) => {
      if (call.method === 'DELETE') {
        return json(200, {
          succeeded: [],
          failed: [
            { id: 'd-9', code: 'ACCESS_NOTFOUND_006', message: 'ACCESS_NOTFOUND_006 的原因' },
          ],
        })
      }
      return json(200, {
        items: [
          delegation(),
        ],
        total: 1,
        page: { index: 1, size: 20 },
      })
    })
    const result = await delegationsResource(async () => {}).page!({
      page: 1,
      pageSize: 20,
      filters: { keyword: ' vac ' },
      conditionFilters: [
        {
          field: 'status',
          operator: QueryOperator.In,
          values: ['Active', 'Pending'],
        },
      ],
    })
    expect(calls[0]).toMatchObject({ method: 'POST', url: '/api/delegations:list' })
    expect(calls[0]!.body).toMatchObject({
      keyword: 'vac',
      filters: [
        { field: 'status', operator: 'in', value: 'Active,Pending' },
      ],
    })
    expect(result.items.map(r => r.id)).toEqual(['d-1'])
    await expect(delegationsResource(async () => {}).remove!('d-9')).rejects.toThrow('ACCESS_NOTFOUND_006 的原因')
  })
})

describe('委托的显示与请求', () => {
  it('委托对象取角色名或权限在当前界面语言的显示名（目录里没有的原样显示权限码）；只有待生效与生效中的能撤销', () => {
    expect(delegationTarget(delegation(), nameOf)).toBe('Approver')
    expect(delegationTarget(delegation({ permission: 'identity.users.read', roleId: null, roleName: null }), nameOf)).toBe('读取用户')
    expect(delegationTarget(delegation({ permission: 'custom.thing', roleId: null, roleName: null }), nameOf)).toBe('custom.thing')
    expect(delegationName(delegation() as never, nameOf)).toBe('Alice (@alice) → Bob (@bob) · Approver')
    expect(canRevoke({ status: 'Pending' })).toBe(true)
    expect(canRevoke({ status: 'Active' })).toBe(true)
    expect(canRevoke({ status: 'Expired' })).toBe(false)
    expect(canRevoke({ status: 'Revoked' })).toBe(false)
  })

  it('只带当前委托类型的对象，时间换成 ISO，空原因不传', () => {
    const at = Date.UTC(2026, 10, 1)
    const form = {
      delegatorId: 'u-1',
      delegateeId: 'u-2',
      targetKind: 'permission' as const,
      roleId: 'r-1',
      permission: 'identity.users.read',
      effectiveAt: null,
      expiresAt: at,
      reason: '  ',
    }
    expect(toCreateRequest(form)).toEqual({
      delegatorId: 'u-1',
      delegateeId: 'u-2',
      roleId: null,
      permission: 'identity.users.read',
      effectiveAt: null,
      expiresAt: '2026-11-01T00:00:00.000Z',
      reason: null,
    })
    expect(toCreateRequest({ ...form, targetKind: 'role', effectiveAt: at })).toMatchObject({ roleId: 'r-1', permission: null, effectiveAt: '2026-11-01T00:00:00.000Z' })
  })

  it('提交前查出全部问题：委托人、接收人、选中那种委托对象与到期时间要填', () => {
    const t = (key: string) => key
    const blank = {
      delegatorId: '',
      delegateeId: '',
      targetKind: 'role' as const,
      roleId: '',
      permission: '',
      effectiveAt: null,
      expiresAt: null,
      reason: '',
    }
    expect(delegationProblems(t, blank)).toEqual({
      delegatorId: 'access.delegations.msg_delegator_required',
      delegateeId: 'access.delegations.msg_delegatee_required',
      roleId: 'access.delegations.msg_role_required',
      permission: false,
      expiresAt: 'access.delegations.msg_expiration_required',
    })
    expect(delegationProblems(t, { ...blank, targetKind: 'permission' })).toMatchObject({
      roleId: false,
      permission: 'access.delegations.msg_permission_required',
    })
    const filled = {
      ...blank,
      delegatorId: 'u-1',
      delegateeId: 'u-2',
      roleId: 'r-1',
      expiresAt: Date.UTC(2026, 10, 1),
    }
    expect(Object.values(delegationProblems(t, filled)).filter(Boolean)).toEqual([])
  })
})

describe('useDelegationEditor', () => {
  it('打开即取用户、启用的非内置角色与权限目录；提交失败原样抛出、弹窗不关', async () => {
    const calls = record((call) => {
      if (call.url === '/api/users:list') {
        return json(200, {
          items: [
            {
              id: 'u-1',
              userName: 'alice',
              displayName: 'Alice',
              homeTenantId: 'platform',
              status: 'Active',
              createdAt: '2026-10-28T00:00:00Z',
              isExternalAccount: false,
            },
          ],
          total: 1,
          page: { index: 1, size: 50 },
        })
      }
      if (call.url === '/api/roles:list') {
        return json(200, {
          items: [
            {
              id: 'r-1',
              code: 'approver',
              name: 'Approver',
              isBuiltIn: false,
              status: 'Active',
            },
            {
              id: 'r-0',
              code: 'admin',
              name: 'Admin',
              isBuiltIn: true,
              status: 'Active',
            },
          ],
          total: 2,
          page: { index: 1, size: 500 },
        })
      }
      if (call.url === '/api/permissions') {
        return json(200, {
          items: [
            {
              code: 'identity.users.read',
              displayName: 'Read users',
              description: null,
              package: 'identity',
              resource: 'users',
              resourceName: 'Users',
              action: 'read',
              scope: 'Both',
              audited: false,
            },
          ],
        })
      }
      return json(400, {
        code: 'ACCESS_VALIDATION_030',
        status: 400,
        detail: 'not holding',
        traceId: 'x',
      }, 'application/problem+json')
    })
    const editor = useDelegationEditor(() => true)
    await editor.start()
    expect(editor.open.value).toBe(true)
    expect(editor.userOptions.value).toEqual([
      { value: 'u-1', label: 'Alice', description: '@alice' },
    ])
    // 平台侧只认平台账号；运维支持成员后端不认，都不进候选
    expect(calls.find(c => c.url === '/api/users:list')?.body).toMatchObject({
      filters: [
        { field: 'homeTenantId', operator: 'eq', value: 'platform' },
        { field: 'isSupportMember', operator: 'eq', value: 'false' },
      ],
    })
    expect(editor.roleOptions.value.map(o => o.value)).toEqual(['r-1'])
    expect(editor.permissionOptions.value).toEqual([
      { value: 'identity.users.read', label: 'Read users', description: 'identity.users.read' },
    ])
    expect(calls.find(c => c.url === '/api/roles:list')?.body).toMatchObject({
      filters: [
        { field: 'status', operator: 'eq', value: 'Active' },
      ],
    })

    Object.assign(editor.form, {
      delegatorId: 'u-1',
      delegateeId: 'u-2',
      roleId: 'r-1',
      expiresAt: Date.UTC(2026, 10, 1),
    })
    await expect(editor.submit()).rejects.toThrow('not holding')
    expect(calls.at(-1)).toMatchObject({ method: 'POST', url: '/api/delegations' })
    expect(editor.submitting.value).toBe(false)
    expect(editor.open.value).toBe(true)
  })

  /** 一个员工、一个外部账号；目录里只有 identity.users.read 对外开放 */
  function stubCandidates() {
    return record((call) => {
      if (call.url === '/api/users:list') {
        return json(200, {
          items: [
            {
              id: 'u-staff',
              userName: 'staff',
              displayName: 'Staff',
              homeTenantId: 'acme',
              status: 'Active',
              createdAt: '2026-10-28T00:00:00Z',
              isExternalAccount: false,
            },
            {
              id: 'u-ext',
              userName: 'partner',
              displayName: 'Partner',
              homeTenantId: 'acme',
              status: 'Active',
              createdAt: '2026-10-28T00:00:00Z',
              isExternalAccount: true,
            },
          ],
          total: 2,
          page: { index: 1, size: 50 },
        })
      }
      if (call.url === '/api/roles:list') {
        return json(200, {
          items: [],
          total: 0,
          page: { index: 1, size: 500 },
        })
      }
      return json(200, {
        items: [
          {
            code: 'identity.users.read',
            displayName: '读取用户',
            package: 'identity',
            resource: 'users',
            resourceName: '用户',
            action: 'read',
            scope: 'Both',
            audited: false,
            external: true,
          },
          {
            code: 'identity.users.update',
            displayName: '修改用户',
            package: 'identity',
            resource: 'users',
            resourceName: '用户',
            action: 'update',
            scope: 'Both',
            audited: false,
            external: false,
          },
          {
            code: 'identity.users.delete',
            displayName: '删除用户',
            package: 'identity',
            resource: 'users',
            resourceName: '用户',
            action: 'delete',
            scope: 'Both',
            audited: true,
          },
        ],
      })
    })
  }

  it('接收人是外部账号时只列对外开放的权限码，员工照旧列全部', async () => {
    stubCandidates()
    const editor = useDelegationEditor(() => false)
    await editor.start()
    expect(editor.permissionOptions.value.map(o => o.value)).toEqual(['identity.users.read', 'identity.users.update', 'identity.users.delete'])

    editor.setDelegatee('u-ext')
    expect(editor.delegateeExternal.value).toBe(true)
    expect(editor.permissionOptions.value).toEqual([
      { value: 'identity.users.read', label: '读取用户', description: 'identity.users.read' },
    ])

    editor.setDelegatee('u-staff')
    expect(editor.delegateeExternal.value).toBe(false)
    expect(editor.permissionOptions.value).toHaveLength(3)
  })

  it('换成外部账号时清掉不对外开放的已选码，对外开放的留着；候选换批后仍认得已选的外部账号', async () => {
    stubCandidates()
    const editor = useDelegationEditor(() => false)
    await editor.start()
    editor.setDelegatee('u-staff')
    editor.form.permission = 'identity.users.update'
    editor.setDelegatee('u-ext')
    expect(editor.form.permission).toBe('')

    editor.form.permission = 'identity.users.read'
    editor.setDelegatee('u-staff')
    editor.setDelegatee('u-ext')
    expect(editor.form.permission).toBe('identity.users.read')

    // 候选换了一批（检索别的人），已选的接收人仍按外部账号收窄
    editor.userOptions.value = []
    expect(editor.delegateeExternal.value).toBe(true)
    expect(editor.permissionOptions.value.map(o => o.value)).toEqual(['identity.users.read'])

    // 重新打开弹窗即忘掉上一次的检索
    await editor.start()
    expect(editor.form.delegateeId).toBe('')
    expect(editor.permissionOptions.value).toHaveLength(3)
  })
})

describe('delegablePermissions', () => {
  it('接收人是外部账号时去掉不对外开放的码，结果不带开放标记', () => {
    const catalog = [
      {
        value: 'a.b.read',
        label: 'Read',
        description: 'a.b.read',
        external: true,
      },
      {
        value: 'a.b.write',
        label: 'Write',
        description: 'a.b.write',
        external: false,
      },
    ]
    expect(delegablePermissions(catalog, false).map(o => o.value)).toEqual(['a.b.read', 'a.b.write'])
    expect(delegablePermissions(catalog, true)).toEqual([
      { value: 'a.b.read', label: 'Read', description: 'a.b.read' },
    ])
  })
})
