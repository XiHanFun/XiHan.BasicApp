/**
 * 顶栏的上下文切换要不要出现：只有一处可去就不出，平台账号的平台也算一处；
 * 结果回来之前不出，查询失败照常出；登录即被锁的等解锁后再查
 */
import type { AppContextApis, AppTenantSwitcherItem } from '~/types'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearLockState, markLockedFromServer, SESSION_LOCK_REASON_PASSWORD_CHANGE } from '~/composables/session-lock'
import { useContextSwitch } from '~/layouts/basic/composables/use-context-switch'
import { registerAppContext } from '~/stores'

/** 会话里的用户：在平台一侧还是租户一侧、能不能进平台，由用例决定 */
const user = vi.hoisted(() => ({
  info: null as null | { canAccessPlatform: boolean, isPlatform: boolean },
}))

vi.mock('~/stores', async importOriginal => ({
  ...await importOriginal<typeof import('~/stores')>(),
  useUserStore: () => ({
    get userInfo() {
      return user.info
    },
  }),
}))

const myAvailableTenants = vi.fn<() => Promise<AppTenantSwitcherItem[]>>()

function tenant(tenantId: string, isCurrent = false): AppTenantSwitcherItem {
  return {
    tenantId,
    tenantName: tenantId,
    isHome: false,
    memberType: 'Member',
    isOwner: false,
    isCurrent,
    joinedTime: '2026-01-02T12:00:00Z',
  }
}

/** 挂一个只用到这一件的组件；登记是逐字段合并的，没有控制中心要显式传空 */
function mountSwitch({ controlCenter }: { controlCenter?: string } = { controlCenter: '/control-center' }) {
  registerAppContext({
    apis: {
      tenantApi: { myAvailableTenants },
    } as unknown as AppContextApis,
    shellRoutes: { controlCenter },
  })
  let result!: ReturnType<typeof useContextSwitch>
  const wrapper = mount({
    setup() {
      result = useContextSwitch()
      return () => null
    },
  })
  return {
    shown: () => result.canSwitchContext.value,
    wrapper,
  }
}

// 监听锁定态的件逐条卸掉，不留到下一条
enableAutoUnmount(afterEach)

beforeEach(() => {
  setActivePinia(createPinia())
  localStorage.clear()
  myAvailableTenants.mockReset()
  user.info = { canAccessPlatform: false, isPlatform: false }
})

afterEach(() => {
  localStorage.clear()
})

describe('顶栏的上下文切换', () => {
  it.each([
    {
      name: '租户账号只有所在的租户',
      platform: false,
      atPlatform: false,
      tenants: [
        tenant('acme', true),
      ],
      shown: false,
    },
    {
      name: '租户账号还能进别的租户',
      platform: false,
      atPlatform: false,
      tenants: [
        tenant('acme', true),
        tenant('beta'),
      ],
      shown: true,
    },
    {
      name: '所在的租户不在列表里，剩下的一处仍去得了',
      platform: false,
      atPlatform: false,
      tenants: [
        tenant('beta'),
      ],
      shown: true,
    },
    {
      name: '平台账号在平台、没进任何租户',
      platform: true,
      atPlatform: true,
      tenants: [],
      shown: false,
    },
    {
      name: '平台账号在平台、进了一个租户',
      platform: true,
      atPlatform: true,
      tenants: [
        tenant('acme'),
      ],
      shown: true,
    },
    {
      name: '平台账号在它唯一的租户里，要能回平台',
      platform: true,
      atPlatform: false,
      tenants: [
        tenant('acme', true),
      ],
      shown: true,
    },
  ])('$name', async ({ platform, atPlatform, tenants, shown }) => {
    user.info = { canAccessPlatform: platform, isPlatform: atPlatform }
    myAvailableTenants.mockResolvedValue(tenants)
    const view = mountSwitch()
    // 结果回来之前一律不出，免得只有一处可去的人看到它闪一下
    expect(view.shown()).toBe(false)

    await flushPromises()
    expect(view.shown()).toBe(shown)
  })

  it('查询失败照常出现', async () => {
    myAvailableTenants.mockRejectedValue(new Error('network'))
    const view = mountSwitch()
    await flushPromises()

    expect(view.shown()).toBe(true)
  })

  it('应用没登记控制中心：不查也不出', async () => {
    const view = mountSwitch({})
    await flushPromises()

    expect(myAvailableTenants).not.toHaveBeenCalled()
    expect(view.shown()).toBe(false)
  })

  it('进来时会话锁着：先不查，解锁后查一次，再锁再解也不重查', async () => {
    markLockedFromServer(SESSION_LOCK_REASON_PASSWORD_CHANGE)
    myAvailableTenants.mockResolvedValue([
      tenant('acme', true),
      tenant('beta'),
    ])
    const view = mountSwitch()
    await flushPromises()
    expect(myAvailableTenants).not.toHaveBeenCalled()

    clearLockState()
    await flushPromises()
    expect(view.shown()).toBe(true)

    markLockedFromServer(SESSION_LOCK_REASON_PASSWORD_CHANGE)
    clearLockState()
    await flushPromises()
    expect(myAvailableTenants).toHaveBeenCalledTimes(1)
  })

  it('查询因会话被锁而失败：不当成失败亮出来，解锁后按结果定', async () => {
    myAvailableTenants.mockImplementationOnce(() => {
      markLockedFromServer(SESSION_LOCK_REASON_PASSWORD_CHANGE)
      return Promise.reject(new Error('locked'))
    })
    myAvailableTenants.mockResolvedValueOnce([
      tenant('acme', true),
    ])
    const view = mountSwitch()
    await flushPromises()
    expect(view.shown()).toBe(false)

    clearLockState()
    await flushPromises()
    expect(myAvailableTenants).toHaveBeenCalledTimes(2)
    expect(view.shown()).toBe(false)
  })

  it('卸载后不再听锁定态', async () => {
    markLockedFromServer(SESSION_LOCK_REASON_PASSWORD_CHANGE)
    const view = mountSwitch()
    view.wrapper.unmount()

    clearLockState()
    await flushPromises()
    expect(myAvailableTenants).not.toHaveBeenCalled()
  })
})
