/**
 * 角色的四个抽屉（权限分配、成员、数据范围、详情）连着打开两个角色
 *
 * 锁定：只认最后一次打开的那个角色，前一个的慢响应、失败与保存后的重读都不写进来，加载态也不替它收起
 */
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it } from 'vitest'
import { useRoleDataScopeEditor, useRoleDetail, useRoleMemberEditor, useRolePermissionEditor } from '@/modules/access/views/roles/use-roles'
import { configureRequest } from '~/request'

function json(status: number, body: object): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

function role(id: string) {
  return {
    id,
    ownerTenantId: 'acme',
    code: id,
    name: id,
    description: null,
    order: 0,
    isBuiltIn: false,
    status: 'Active',
    dataScope: 'SelfOnly',
    createdAt: '2026-10-28T00:00:00Z',
  } as never
}

/** 某个角色名下的各个接口：内容里带着角色 ID，看得出是谁的 */
function reply(url: string): Response {
  const id = /\/roles\/([^:/]+)/.exec(url)?.[1] ?? ''
  if (url.endsWith(':members')) {
    return json(200, {
      items: [
        {
          userId: `member-of-${id}`,
          userName: id,
          displayName: id,
          status: 'Active',
          assignedAt: '2026-10-28T00:00:00Z',
        },
      ],
      total: 1,
    })
  }
  if (url.endsWith(':hierarchy')) {
    return json(200, {
      roleId: id,
      ancestors: [],
      descendants: [],
      inherited: [],
    })
  }
  if (url.endsWith(':grant') || url.endsWith(':assign')) {
    return json(200, {
      succeeded: ['x'],
      failed: [],
    })
  }
  if (id) {
    return json(200, {
      role: role(id),
      permissions: [`of.${id}`],
      memberCount: 0,
      customDepartments: [],
      rules: [],
      dimensions: [],
    })
  }
  return json(200, { items: [], total: 0 })
}

/** 角色 r-1 的请求扣着，放行时按给的结果回；别的角色立即回 */
function holdFirst() {
  const held: (() => void)[] = []
  let failure = false
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (input: RequestInfo | URL) => {
      const url = String(input)
      if (url.includes('/roles/r-1')) {
        await new Promise<void>(resolve => held.push(resolve))
        if (failure)
          return new Response('{}', { status: 500 })
      }
      return reply(url)
    }) as unknown as typeof fetch,
  })
  return (outcome: 'fail' | 'ok' = 'ok') => {
    failure = outcome === 'fail'
    held.splice(0).forEach(resolve => resolve())
  }
}

beforeEach(() => {
  setActivePinia(createPinia())
})

const drawers = {
  权限分配: () => {
    const editor = useRolePermissionEditor()
    return {
      start: (id: string) => editor.start(role(id)),
      loading: editor.loading,
      shown: () => editor.grantIds.value,
      expected: ['of.r-2'],
    }
  },
  成员: () => {
    const editor = useRoleMemberEditor(() => false)
    return {
      start: (id: string) => editor.start(role(id), false),
      loading: editor.loading,
      shown: () => editor.draft.value,
      expected: ['member-of-r-2'],
    }
  },
  数据范围: () => {
    const editor = useRoleDataScopeEditor()
    return {
      start: (id: string) => editor.start(role(id), false),
      loading: editor.loading,
      shown: () => editor.detail.value?.role.id,
      expected: 'r-2',
    }
  },
  详情: () => {
    const view = useRoleDetail()
    return {
      start: (id: string) => view.start(role(id), false),
      loading: view.loading,
      shown: () => view.detail.value?.role.id,
      expected: 'r-2',
    }
  },
}

describe.each(Object.entries(drawers))('%s抽屉', (_, create) => {
  it.each(['ok', 'fail'] as const)('先点的角色后回来（%s）也不覆盖，不报它的错', async (outcome) => {
    const release = holdFirst()
    const drawer = create()
    const first = drawer.start('r-1')
    await drawer.start('r-2')
    expect(drawer.shown()).toEqual(drawer.expected)

    release(outcome)
    await expect(first).resolves.toBeUndefined()
    expect(drawer.shown()).toEqual(drawer.expected)
    expect(drawer.loading.value).toBe(false)
  })
})

describe('保存途中换了角色', () => {
  it('权限分配：保存照常完成，重读到的现状不写进后打开的角色', async () => {
    const release = holdFirst()
    const editor = useRolePermissionEditor()
    const opened = editor.start(role('r-1'))
    release()
    await opened
    editor.transfer('Grant', ['of.r-1', 'identity.users.read'])
    const saving = editor.save()

    await editor.start(role('r-2'))
    // 授予与随后的重读各扣一次，来一个放一个
    const timer = setInterval(release, 1)
    await expect(saving).resolves.toMatchObject({ added: 1 })
    clearInterval(timer)

    expect(editor.grantIds.value).toEqual(['of.r-2'])
    expect(editor.dirty.value).toBe(false)
  })

  it('成员：保存照常完成，重读到的成员不写进后打开的角色', async () => {
    const release = holdFirst()
    const editor = useRoleMemberEditor(() => false)
    const opened = editor.start(role('r-1'), false)
    release()
    await opened
    editor.draft.value = ['member-of-r-1', 'u-9']
    const saving = editor.save()

    await editor.start(role('r-2'), false)
    const timer = setInterval(release, 1)
    await expect(saving).resolves.toMatchObject({ added: 1 })
    clearInterval(timer)

    expect(editor.draft.value).toEqual(['member-of-r-2'])
  })
})
