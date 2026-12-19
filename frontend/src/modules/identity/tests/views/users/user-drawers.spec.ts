/**
 * 用户的四个抽屉（直接授权、数据范围、分配角色、所属部门）连着打开两个人
 *
 * 锁定：只认最后一次打开的那个人，前一个人的慢响应与失败都不写进来，加载态也不替它收起
 */
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it } from 'vitest'
import { useUserDataScope } from '@/modules/identity/views/users/use-user-data-scope'
import { useUserDepartments } from '@/modules/identity/views/users/use-user-departments'
import { useUserGrants } from '@/modules/identity/views/users/use-user-grants'
import { useUserRoles } from '@/modules/identity/views/users/use-user-roles'
import { configureRequest } from '~/request'

function json(status: number, body: object): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

const user = (id: string) => ({ id, userName: id, displayName: id }) as never

/** 各个接口的回应：内容里带着用户 ID，看得出是谁的 */
function reply(url: string, id: string): Response {
  if (url.includes('/user-grants')) {
    return json(200, {
      grants: [
        { permission: `of.${id}`, action: 'Grant' },
      ],
    })
  }
  if (url.includes('/user-data-scopes')) {
    return json(200, {
      userId: id,
      dataScope: 'Custom',
      departments: [
        { departmentId: `dept-of-${id}`, includeChildren: false },
      ],
      dimensions: [],
    })
  }
  if (url.includes('by-user')) {
    return json(200, {
      items: [
        {
          id: `role-of-${id}`,
          code: id,
          name: id,
          status: 'Active',
        },
      ],
    })
  }
  if (url.includes('/memberships')) {
    return json(200, {
      items: [
        { id: `membership-of-${id}`, departmentId: 'd-1' },
      ],
      total: 1,
      page: { index: 1, size: 100 },
    })
  }
  return json(200, {
    items: [],
    total: 0,
    page: { index: 1, size: 100 },
  })
}

/** 用户 u-1 的请求扣着，放行时按给的结果回；别的人立即回 */
function holdFirst() {
  let release!: (outcome: 'fail' | 'ok') => void
  const gate = new Promise<'fail' | 'ok'>((resolve) => {
    release = resolve
  })
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      const id = /u-\d/.exec(url + String(init?.body ?? ''))?.[0] ?? ''
      if (id === 'u-1' && await gate === 'fail')
        return new Response('{}', { status: 500 })
      return reply(url, id)
    }) as unknown as typeof fetch,
  })
  return release
}

beforeEach(() => {
  setActivePinia(createPinia())
})

const drawers = {
  直接授权: () => {
    const grants = useUserGrants(() => '目录外')
    return {
      start: (id: string) => grants.start(user(id)),
      loading: grants.loading,
      error: () => grants.error.value,
      shown: () => grants.grantIds.value,
      expected: ['of.u-2'],
    }
  },
  数据范围: () => {
    const scope = useUserDataScope()
    return {
      start: (id: string) => scope.start(user(id)),
      loading: scope.loading,
      error: () => scope.error.value,
      shown: () => scope.draft.value.departments.map(item => item.departmentId),
      expected: ['dept-of-u-2'],
    }
  },
  分配角色: () => {
    const roles = useUserRoles()
    return {
      start: (id: string) => roles.start(user(id)),
      loading: roles.loading,
      error: () => null,
      shown: () => roles.draft.value,
      expected: ['role-of-u-2'],
    }
  },
  所属部门: () => {
    const departments = useUserDepartments()
    return {
      start: (id: string) => departments.start(user(id), { departments: false, positions: false }),
      loading: departments.loading,
      error: () => null,
      shown: () => departments.memberships.value.map(item => item.id),
      expected: ['membership-of-u-2'],
    }
  },
}

describe.each(Object.entries(drawers))('%s抽屉', (_, create) => {
  it.each(['ok', 'fail'] as const)('先点的人后回来（%s）也不覆盖，不报他的错', async (outcome) => {
    const release = holdFirst()
    const drawer = create()
    const first = drawer.start('u-1')
    await drawer.start('u-2')
    expect(drawer.shown()).toEqual(drawer.expected)

    release(outcome)
    await expect(first).resolves.toBeUndefined()
    expect(drawer.shown()).toEqual(drawer.expected)
    expect(drawer.error()).toBeNull()
    expect(drawer.loading.value).toBe(false)
  })
})
