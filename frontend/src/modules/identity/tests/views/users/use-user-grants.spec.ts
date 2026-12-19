import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it } from 'vitest'
import { toGrantItems, useUserGrants } from '@/modules/identity/views/users/use-user-grants'
import { configureRequest } from '~/request'

function json(status: number, body: object, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType },
  })
}

/** 带状态的假后端：直接授权按请求增删；reject 里的权限码逐项被拒，down 里的步骤整个请求失败 */
function backend(initial: Record<string, 'Deny' | 'Grant'>, options: { reject?: Record<string, string>, down?: string } = {}) {
  const mine = new Map(Object.entries(initial))
  const calls: string[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      const verb = /user-grants:(revoke|grant|deny)/.exec(String(url))?.[1]
      if (verb) {
        calls.push(verb)
        if (options.down === verb)
          return json(403, { code: 'SECURITY_DENIED_002', status: 403, detail: '没有权限' }, 'application/problem+json')
        const { permissions } = JSON.parse(String(init!.body)) as { permissions: string[] }
        const passed = permissions.filter(code => !options.reject?.[code])
        for (const code of passed) {
          if (verb === 'revoke') {
            mine.delete(code)
          }
          else {
            mine.set(code, verb === 'grant'
              ? 'Grant'
              : 'Deny')
          }
        }
        return json(200, {
          succeeded: passed,
          failed: permissions.filter(code => options.reject?.[code]).map(permission => ({
            permission,
            code: options.reject![permission],
            message: `${options.reject![permission]} 的原因`,
          })),
        })
      }
      if (String(url).includes('/user-grants')) {
        return json(200, {
          grants: [...mine].map(([permission, action]) => ({ permission, action })),
        })
      }
      return json(200, { items: [] })
    }) as unknown as typeof fetch,
  })
  return calls
}

beforeEach(() => {
  setActivePinia(createPinia())
})

describe('user direct grants', () => {
  it('lists current codes outside the catalog so the transfer never drops them silently', () => {
    const items = toGrantItems([
      {
        code: 'a.b.read',
        displayName: 'Read',
        package: 'a',
        resource: 'b',
        resourceName: 'B',
        action: 'read',
        scope: 'Both',
        audited: false,
      },
    ], ['*', 'a.b.read'], 'Outside')
    expect(items.map(item => [
      item.basicId,
      item.groupCode,
      item.groupName,
      item.outside,
    ])).toEqual([
      ['a.b.read', 'a.b', 'B', false],
      ['*', 'Outside', 'Outside', true],
    ])
  })
})

describe('useUserGrants 的保存', () => {
  it('有一步逐项被拒：别的照常提交，抽屉里回到服务端的现状，原因与转审批的说明一起报', async () => {
    const calls = backend({ 'access.roles.read': 'Grant' }, {
      reject: { 'access.roles.grant': 'ACCESS_VALIDATION_005', 'access.roles.update': 'ACCESS_CONFLICT_019' },
    })
    const grants = useUserGrants(() => '目录外')
    await grants.start({ id: 'u-1' } as never)
    grants.transfer('Grant', ['access.roles.grant', 'access.roles.update'])
    grants.transfer('Deny', ['access.roles.delete'])

    await expect(grants.save()).rejects.toThrow('access.roles.grant: ACCESS_VALIDATION_005 的原因; access.roles.update: ACCESS_CONFLICT_019 的原因')
    expect(calls).toEqual(['revoke', 'grant', 'deny'])
    expect(grants.grantIds.value).toEqual([])
    expect(grants.denyIds.value).toEqual(['access.roles.delete'])
    expect(grants.dirty.value).toBe(false)
    expect(grants.loading.value).toBe(false)
  })

  it('后一步整个失败：已撤销的照样反映，已转审批的说明不丢', async () => {
    backend({ 'access.roles.read': 'Grant' }, {
      reject: { 'access.roles.update': 'ACCESS_CONFLICT_019' },
      down: 'deny',
    })
    const grants = useUserGrants(() => '目录外')
    await grants.start({ id: 'u-1' } as never)
    grants.transfer('Grant', ['access.roles.update'])
    grants.transfer('Deny', ['access.roles.delete'])

    await expect(grants.save()).rejects.toThrow('没有权限; access.roles.update: ACCESS_CONFLICT_019 的原因')
    expect(grants.grantIds.value).toEqual([])
    expect(grants.denyIds.value).toEqual([])
  })

  it('都成了：交回各类条数与转审批的说明', async () => {
    backend({ 'access.roles.read': 'Grant' }, {
      reject: { 'access.roles.update': 'ACCESS_CONFLICT_019' },
    })
    const grants = useUserGrants(() => '目录外')
    await grants.start({ id: 'u-1' } as never)
    grants.transfer('Grant', ['access.roles.update', 'access.roles.create'])
    grants.transfer('Deny', ['access.roles.delete'])

    await expect(grants.save()).resolves.toEqual({
      grant: 1,
      deny: 1,
      revoke: 1,
      submitted: ['access.roles.update: ACCESS_CONFLICT_019 的原因'],
    })
  })
})
