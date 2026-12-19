/**
 * useTabs / useRefresh 标签页组合式单元测试
 * 职责：锁定刷新种子的递增，以及用掉一次性参数后带参标签并入目标标签
 *
 * vue-router 用可控替身注入，不启真实路由
 */
import type { TabItem } from '~/types'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reactive } from 'vue'
import { HOME_PATH } from '~/constants'

const routeStub = reactive<{ path: string, fullPath: string, query: Record<string, string>, hash: string }>({
  path: HOME_PATH,
  fullPath: HOME_PATH,
  query: {},
  hash: '',
})
const replaceSpy = vi.fn()

vi.mock('vue-router', () => ({
  useRoute: () => routeStub,
  useRouter: () => ({ replace: replaceSpy }),
}))

const { useTabs } = await import('~/hooks/useTabs')
const { useRefresh } = await import('~/hooks/useRefresh')
const { useTabbarStore } = await import('~/stores')

function tab(path: string, closable: boolean): TabItem {
  return {
    key: path,
    path,
    title: path,
    closable,
  }
}

/** 首页固定不可关闭，其余三个可关闭；当前停在 /b */
function seedTabs(): ReturnType<typeof useTabbarStore> {
  const store = useTabbarStore()
  store.tabs = [
    tab(HOME_PATH, false),
    tab('/a', true),
    tab('/b', true),
    tab('/c', true),
  ]
  routeStub.path = '/b'
  routeStub.fullPath = '/b'
  return store
}

beforeEach(() => {
  setActivePinia(createPinia())
  routeStub.path = HOME_PATH
  routeStub.fullPath = HOME_PATH
  routeStub.query = {}
  routeStub.hash = ''
  replaceSpy.mockReset()
})

afterEach(() => {
  vi.restoreAllMocks()
})

describe('useRefresh 刷新当前页', () => {
  it('刷新使当前路径的种子递增，其它路径不受影响', () => {
    const store = seedTabs()

    useRefresh().refresh()

    expect(store.getRefreshSeed('/b')).toBe(1)
    expect(store.getRefreshSeed('/c')).toBe(0)
  })

  it('连续刷新逐次递增，保证组件每次都被重建', () => {
    const store = seedTabs()
    const { refresh } = useRefresh()

    refresh()
    refresh()
    refresh()

    expect(store.getRefreshSeed('/b')).toBe(3)
  })

  it('切换路由后刷新记在新路径上', () => {
    const store = seedTabs()
    const { refresh } = useRefresh()

    refresh()
    routeStub.path = '/c'
    routeStub.fullPath = '/c'
    refresh()

    expect(store.getRefreshSeed('/b')).toBe(1)
    expect(store.getRefreshSeed('/c')).toBe(1)
  })

  it('地址带参数：种子记在完整地址上（标签与内容区都按它认），只重建这一页', () => {
    const store = seedTabs()
    routeStub.path = '/approval/center'
    routeStub.fullPath = '/approval/center?tab=done'

    useRefresh().refresh()

    expect(store.getRefreshSeed('/approval/center?tab=done')).toBe(1)
    expect(store.getRefreshSeed('/approval/center')).toBe(0)
  })
})

describe('useTabs.consumeQuery 用掉一次性参数', () => {
  it('去掉参数换地址，带参数的标签并入目标标签', async () => {
    const store = useTabbarStore()
    store.tabs = [
      tab(HOME_PATH, false),
      tab('/approval/center?instanceId=1&tab=done&keep=x', true),
    ]
    Object.assign(routeStub, {
      path: '/approval/center',
      fullPath: '/approval/center?instanceId=1&tab=done&keep=x',
      query: { instanceId: '1', tab: 'done', keep: 'x' },
      hash: '',
    })
    // 替身模拟路由守卫：换地址后为新地址补上标签
    replaceSpy.mockImplementation(async () => {
      routeStub.fullPath = '/approval/center?keep=x'
      store.tabs.push(tab('/approval/center?keep=x', true))
    })

    await useTabs().consumeQuery(['instanceId', 'tab'])

    expect(replaceSpy).toHaveBeenCalledWith({
      path: '/approval/center',
      query: { keep: 'x' },
      hash: '',
    })
    expect(store.tabs.map(item => item.path)).toEqual([HOME_PATH, '/approval/center?keep=x'])
  })

  it('地址没变（参数本就不在）时不动标签', async () => {
    const store = useTabbarStore()
    store.tabs = [
      tab(HOME_PATH, false),
      tab('/approval/center', true),
    ]
    Object.assign(routeStub, {
      path: '/approval/center',
      fullPath: '/approval/center',
      query: {},
      hash: '',
    })
    replaceSpy.mockResolvedValue(undefined)

    await useTabs().consumeQuery(['instanceId'])

    expect(store.tabs.map(item => item.path)).toEqual([HOME_PATH, '/approval/center'])
  })
})
