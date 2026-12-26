/**
 * 标签栏 Store（tabbar）单元测试
 * 职责边界：标签的增（去重合并）、菜单固定标签的放入与降级、删（固定页不可关）、批量关闭（其它/左侧/右侧/全部）、
 * 拖拽排序、固定切换、刷新种子，以及 tabbarPersist 开关对 SessionStorage 落地的门控
 */
import type { TabItem } from '~/types'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it } from 'vitest'
import { HOME_PATH, TABS_LIST_KEY } from '~/constants'
import { useAppStore } from '~/stores/app'
import { useTabbarStore } from '~/stores/tabbar'

function tab(path: string, overrides?: Partial<TabItem>): TabItem {
  return {
    key: path,
    title: path,
    path,
    closable: true,
    ...overrides,
  }
}

/** 菜单设为固定标签的页面 */
function affix(path: string, overrides?: Partial<TabItem>): TabItem {
  return tab(path, {
    affix: true,
    pinned: true,
    closable: false,
    ...overrides,
  })
}

/** 菜单装好、工作台固定在最前的标签栏 */
function storeWithDashboard() {
  const store = useTabbarStore()
  store.syncAffixTabs([
    affix('/dashboard'),
  ])
  return store
}

function readPersisted(): TabItem[] | null {
  const raw = sessionStorage.getItem(TABS_LIST_KEY)
  return raw
    ? (JSON.parse(raw) as TabItem[])
    : null
}

beforeEach(() => {
  sessionStorage.removeItem(TABS_LIST_KEY)
  setActivePinia(createPinia())
})

describe('$reset（退出登录）', () => {
  it('一个标签都不留：菜单固定的、手动固定的与持久化的那份都清掉', () => {
    const store = storeWithDashboard()
    useAppStore().tabbarPersist = true
    store.ensureTab(tab('/ai/providers'))
    store.ensureTab(tab('/files/library', { keepAlive: true }))
    store.togglePin('/ai/providers')
    expect(readPersisted()).toHaveLength(3)

    store.$reset()

    expect(store.tabs).toEqual([])
    expect(store.activeTab).toBe(HOME_PATH)
    expect(store.cachedPageNames).toEqual([])
    expect(readPersisted()).toBeNull()
  })
})

describe('初始标签与会话恢复', () => {
  it('无会话缓存时标签栏是空的，固定标签等菜单装好再放', () => {
    const store = useTabbarStore()

    expect(store.tabs).toEqual([])
    expect(store.activeTab).toBe(HOME_PATH)
  })

  it('会话缓存存在时以缓存为准（刷新保留已开标签）', () => {
    sessionStorage.setItem(TABS_LIST_KEY, JSON.stringify([
      tab('/a'),
      tab('/b'),
    ]))
    setActivePinia(createPinia())

    const store = useTabbarStore()

    expect(store.tabKeys).toEqual(['/a', '/b'])
  })

  it('会话缓存是损坏 JSON 时当作没有缓存，不抛异常', () => {
    sessionStorage.setItem(TABS_LIST_KEY, '{坏数据')
    setActivePinia(createPinia())

    const store = useTabbarStore()

    expect(store.tabs).toEqual([])
  })
})

describe('ensureTab：新增与去重合并', () => {
  it('新 key 追加到末尾并成为当前标签', () => {
    const store = storeWithDashboard()

    store.ensureTab(tab('/a'))

    expect(store.tabKeys).toEqual(['/dashboard', '/a'])
    expect(store.activeTab).toBe('/a')
  })

  it('同 key 重复打开不新增，只激活已有标签', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))

    store.ensureTab(tab('/a'))

    expect(store.tabKeys).toEqual(['/a', '/b'])
    expect(store.activeTab).toBe('/a')
  })

  it('重复 ensureTab 会补齐会话缓存里缺的 keepAlive', () => {
    sessionStorage.setItem(TABS_LIST_KEY, JSON.stringify([
      {
        key: '/a',
        title: '/a',
        path: '/a',
        closable: true,
      },
    ]))
    setActivePinia(createPinia())
    const store = useTabbarStore()

    store.ensureTab(tab('/a', { keepAlive: true }))

    expect(store.tabs[0]?.keepAlive).toBe(true)
  })

  it('重复 ensureTab 不带 keepAlive 时按这一次的来，不留上一次的', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a', { keepAlive: true }))

    store.ensureTab(tab('/a'))

    expect(store.tabs[0]?.keepAlive).toBeUndefined()
  })

  it('带 meta 的重复 ensureTab 才会合并 meta 并刷新标题', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a', {
      title: '旧标题',
      meta: { icon: 'old', keep: 1 },
    }))

    store.ensureTab(tab('/a', {
      title: '新标题',
      meta: { icon: 'new' },
    }))

    expect(store.tabs[0]?.title).toBe('新标题')
    expect(store.tabs[0]?.meta).toEqual({ icon: 'new', keep: 1 })
  })

  it('不带 meta 的重复 ensureTab 不会改动标题', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a', { title: '旧标题' }))

    store.ensureTab(tab('/a', { title: '新标题' }))

    expect(store.tabs[0]?.title).toBe('旧标题')
  })
})

describe('syncAffixTabs：菜单装好后放进固定标签', () => {
  it('按菜单顺序排在最前，没访问过也在，当前标签不变，并落地会话缓存', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))

    store.syncAffixTabs([
      affix('/dashboard', {
        title: 'workbench.dashboard.title',
        meta: { icon: 'lucide:layout-dashboard' },
      }),
      affix('/inbox'),
    ])

    expect(store.tabKeys).toEqual(['/dashboard', '/inbox', '/a'])
    expect(store.tabs[0]).toMatchObject({
      title: 'workbench.dashboard.title',
      affix: true,
      pinned: true,
      closable: false,
      meta: { icon: 'lucide:layout-dashboard' },
    })
    expect(store.activeTab).toBe('/a')
    expect(readPersisted()?.map(t => t.key)).toEqual(['/dashboard', '/inbox', '/a'])
  })

  it('已打开的同一页面并进来：移到最前、换上菜单的标题并变成固定', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/dashboard', { title: '旧标题' }))

    store.syncAffixTabs([
      affix('/dashboard', { title: 'workbench.dashboard.title', meta: {} }),
    ])

    expect(store.tabKeys).toEqual(['/dashboard', '/a'])
    expect(store.tabs[0]).toMatchObject({
      title: 'workbench.dashboard.title',
      affix: true,
      pinned: true,
      closable: false,
    })
  })

  it('菜单不再固定的标签降成普通标签：可关闭，也能手动固定', () => {
    sessionStorage.setItem(TABS_LIST_KEY, JSON.stringify([
      affix('/dashboard'),
      tab('/a'),
    ]))
    setActivePinia(createPinia())
    const store = useTabbarStore()

    store.syncAffixTabs([])

    expect(store.tabs[0]).toMatchObject({
      key: '/dashboard',
      affix: false,
      pinned: false,
      closable: true,
    })
    store.togglePin('/dashboard')
    expect(store.tabs[0]).toMatchObject({ pinned: true, closable: false })
  })
})

describe('cachedPageNames 派生（KeepAlive include）', () => {
  it('收开了缓存的标签，包含非当前标签', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a', { keepAlive: true }))
    store.ensureTab(tab('/b', { keepAlive: true }))

    expect(store.cachedPageNames).toEqual([
      store.pageNameOf('/a'),
      store.pageNameOf('/b'),
    ])
    expect(store.activeTab).toBe('/b')
  })

  it('没开缓存的标签不进名单', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a', { keepAlive: false }))
    store.ensureTab(tab('/b'))

    expect(store.cachedPageNames).toEqual([])
  })

  it('同一路由的两个标签各有一个名字，关掉其中一个只移除它的', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a?id=1', { keepAlive: true }))
    store.ensureTab(tab('/a?id=2', { keepAlive: true }))

    store.removeTab('/a?id=1')

    expect(store.cachedPageNames).toEqual([
      store.pageNameOf('/a?id=2'),
    ])
    expect(store.pageNameOf('/a?id=1')).not.toBe(store.pageNameOf('/a?id=2'))
  })

  it('重建标签后名字随之更换，换下来的不再留在名单里', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a', { keepAlive: true }))
    const before = store.pageNameOf('/a')

    store.refreshTab('/a')

    expect(store.cachedPageNames).toEqual([
      store.pageNameOf('/a'),
    ])
    expect(store.cachedPageNames).not.toContain(before)
  })

  it('名字里没有逗号：KeepAlive 会把名单按逗号拆开', () => {
    const store = useTabbarStore()

    expect(store.pageNameOf('/a?ids=1,2')).not.toContain(',')
  })
})

describe('固定与关闭', () => {
  it('togglePin 固定后标签变为不可关闭', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))

    store.togglePin('/a')

    expect(store.tabs[0]?.pinned).toBe(true)
    expect(store.tabs[0]?.closable).toBe(false)
  })

  it('再次 togglePin 取消固定并恢复可关闭', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.togglePin('/a')

    store.togglePin('/a')

    expect(store.tabs[0]?.pinned).toBe(false)
    expect(store.tabs[0]?.closable).toBe(true)
  })

  it('菜单固定的标签不允许取消固定', () => {
    const store = storeWithDashboard()

    store.togglePin('/dashboard')

    expect(store.tabs[0]?.pinned).toBe(true)
    expect(store.tabs[0]?.closable).toBe(false)
  })

  it('togglePin 传不存在的 key 静默返回', () => {
    const store = useTabbarStore()

    expect(() => store.togglePin('/nope')).not.toThrow()
    expect(store.tabs).toEqual([])
  })

  it('removeTab 拒绝关闭 closable=false 的标签', () => {
    const store = storeWithDashboard()

    store.removeTab('/dashboard')

    expect(store.tabKeys).toEqual(['/dashboard'])
  })

  it('removeTab 传不存在的 key 静默返回', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))

    store.removeTab('/nope')

    expect(store.tabKeys).toEqual(['/a'])
  })

  it('关闭当前标签后激活其左邻标签', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))

    store.removeTab('/b')

    expect(store.activeTab).toBe('/a')
  })

  it('关闭非当前标签不改变当前激活项', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))

    store.removeTab('/a')

    expect(store.activeTab).toBe('/b')
  })

  it('关闭首个可关闭标签且它是当前项时，激活序号 0 的标签', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))
    store.setActiveTab('/a')

    store.removeTab('/a')

    expect(store.activeTab).toBe('/dashboard')
  })

  it('关掉最后一个标签后 activeTab 回落到 HOME_PATH', () => {
    sessionStorage.setItem(TABS_LIST_KEY, JSON.stringify([
      tab('/only'),
    ]))
    setActivePinia(createPinia())
    const store = useTabbarStore()
    store.setActiveTab('/only')

    store.removeTab('/only')

    expect(store.tabs).toEqual([])
    expect(store.activeTab).toBe(HOME_PATH)
  })
})

describe('批量关闭', () => {
  it('closeOthers 保留目标标签与全部不可关闭标签，并激活目标', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))
    store.ensureTab(tab('/c'))

    store.closeOthers('/b')

    expect(store.tabKeys).toEqual(['/dashboard', '/b'])
    expect(store.activeTab).toBe('/b')
  })

  it('closeOthers 传不存在的 key 会关掉所有可关闭标签，并把它设为当前项', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))

    store.closeOthers('/nope')

    expect(store.tabKeys).toEqual(['/dashboard'])
    expect(store.activeTab).toBe('/nope')
  })

  it('closeLeft 只关左侧可关闭标签，目标及右侧保留', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))
    store.ensureTab(tab('/c'))

    store.closeLeft('/b')

    expect(store.tabKeys).toEqual(['/dashboard', '/b', '/c'])
  })

  it('closeLeft 不改变当前激活标签（关左侧不切页）', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))
    store.setActiveTab('/b')

    store.closeLeft('/b')

    expect(store.activeTab).toBe('/b')
  })

  // 回归锚点（缺陷 34）：closeLeft/closeRight 曾只做 filter 不碰 activeTab，
  // 关掉的正好是当前标签时留下悬空激活值——标签栏没有高亮项，内容区还停在已关闭的页
  it('closeLeft 关掉了当前标签时 activeTab 收敛到目标标签', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))
    store.setActiveTab('/a')

    store.closeLeft('/b')

    expect(store.tabKeys).toEqual(['/dashboard', '/b'])
    expect(store.activeTab).toBe('/b')
  })

  // 回归锚点（缺陷 34）：与 removeTab / closeOthers / closeAll 的兜底口径对齐
  it('closeRight 关掉了当前标签时 activeTab 收敛到目标标签', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))

    store.closeRight('/a')

    expect(store.tabKeys).toEqual(['/dashboard', '/a'])
    expect(store.activeTab).toBe('/a')
  })

  it('closeLeft 传不存在的 key 时不做任何事', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))

    store.closeLeft('/nope')

    expect(store.tabKeys).toEqual(['/a'])
  })

  it('closeRight 只关右侧可关闭标签，目标及左侧保留', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))
    store.ensureTab(tab('/c'))

    store.closeRight('/b')

    expect(store.tabKeys).toEqual(['/dashboard', '/a', '/b'])
  })

  it('closeRight 不会误伤右侧的固定标签', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/pinned'))
    store.togglePin('/pinned')

    store.closeRight('/a')

    expect(store.tabKeys).toEqual(['/a', '/pinned'])
  })

  it('closeRight 传不存在的 key 时不做任何事', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))

    store.closeRight('/nope')

    expect(store.tabKeys).toEqual(['/a'])
  })

  it('closeAll 只留不可关闭标签并激活第一个', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))

    store.closeAll()

    expect(store.tabKeys).toEqual(['/dashboard'])
    expect(store.activeTab).toBe('/dashboard')
  })

  it('closeAll 在没有任何固定标签时 activeTab 回落到 HOME_PATH', () => {
    sessionStorage.setItem(TABS_LIST_KEY, JSON.stringify([
      tab('/a'),
      tab('/b'),
    ]))
    setActivePinia(createPinia())
    const store = useTabbarStore()

    store.closeAll()

    expect(store.tabs).toEqual([])
    expect(store.activeTab).toBe(HOME_PATH)
  })
})

describe('拖拽排序 moveTab（按 path 定位）', () => {
  it('把后面的标签拖到前面', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))
    store.ensureTab(tab('/c'))

    store.moveTab('/c', '/a')

    expect(store.tabKeys).toEqual(['/c', '/a', '/b'])
  })

  it('把前面的标签拖到后面', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))
    store.ensureTab(tab('/c'))

    store.moveTab('/a', '/c')

    expect(store.tabKeys).toEqual(['/b', '/c', '/a'])
  })

  it('源与目标相同、任一为空串时都不动', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))
    const before = [...store.tabKeys]

    store.moveTab('/a', '/a')
    store.moveTab('', '/b')
    store.moveTab('/a', '')

    expect(store.tabKeys).toEqual(before)
  })

  it('源或目标 path 不存在时不动', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    const before = [...store.tabKeys]

    store.moveTab('/nope', '/a')
    store.moveTab('/a', '/nope')

    expect(store.tabKeys).toEqual(before)
  })
})

describe('刷新种子', () => {
  it('未刷新过的路径种子为 0', () => {
    const store = useTabbarStore()

    expect(store.getRefreshSeed('/a')).toBe(0)
  })

  it('每次 refreshTab 让对应路径种子自增，其它路径不受影响', () => {
    const store = useTabbarStore()

    store.refreshTab('/a')
    store.refreshTab('/a')

    expect(store.getRefreshSeed('/a')).toBe(2)
    expect(store.getRefreshSeed('/b')).toBe(0)
  })
})

describe('tabbarPersist 门控 SessionStorage 落地', () => {
  it('默认开启持久化：ensureTab 后会话缓存被写入', () => {
    const store = useTabbarStore()

    store.ensureTab(tab('/a'))

    expect(readPersisted()?.map(t => t.key)).toEqual(['/a'])
  })

  it('关闭 tabbarPersist 后各类变更都不再写会话缓存', () => {
    const appStore = useAppStore()
    appStore.setTabbarPersist(false)
    const store = useTabbarStore()

    store.syncAffixTabs([
      affix('/dashboard'),
    ])
    store.ensureTab(tab('/a'))
    store.togglePin('/a')
    store.removeTab('/a')
    store.closeAll()

    expect(sessionStorage.getItem(TABS_LIST_KEY)).toBeNull()
  })

  it('批量关闭同样受持久化开关控制，会话缓存与内存保持一致', () => {
    const store = storeWithDashboard()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))

    store.closeOthers('/a')

    expect(readPersisted()?.map(t => t.key)).toEqual(['/dashboard', '/a'])
  })

  it('moveTab 的新顺序会落地会话缓存', () => {
    const store = useTabbarStore()
    store.ensureTab(tab('/a'))
    store.ensureTab(tab('/b'))

    store.moveTab('/b', '/a')

    expect(readPersisted()?.map(t => t.key)).toEqual(['/b', '/a'])
  })
})
