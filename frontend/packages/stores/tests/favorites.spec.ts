/**
 * 收藏夹 Store（favorites）单元测试
 * 职责边界：本地即时事实源（localStorage）+ 后端「尽力而为」跨端同步
 * 覆盖增删改查去重、拖拽排序边界、防抖落库、同步开关门控、
 * hydrate 的 in-flight 去重与失败静默、远端推送覆盖与脏数据过滤，本机那份按账号分开存
 * 后端 API 经 AppContext 注入替身，不发真实请求
 */
import type { AppContextApis, FavoriteItem } from '~/types'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { SYNCED_SETTING_WAIT } from '~/composables/useSyncedSetting'
import { FAVORITES_KEY, FAVORITES_SETTING_KEY, FAVORITES_SYNC_KEY, USER_SETTING_CLIENT_ID, UserSettingScene } from '~/constants'
import { useAppStore } from '~/stores/app'
import { registerAppContext } from '~/stores/app-context'
import { useAuthStore } from '~/stores/auth'
import { useFavoritesStore } from '~/stores/favorites'

interface SettingDto { scene: number, settingKey: string, settingValue?: null | string }

const getApi = vi.fn<(input: { scene: number, settingKey: string }) => Promise<SettingDto>>()
const saveApi = vi.fn<(input: { scene: number, settingKey: string, settingValue?: null | string }) => Promise<SettingDto>>()

function item(path: string, overrides?: Partial<FavoriteItem>): FavoriteItem {
  return {
    key: path,
    title: path,
    path,
    ...overrides,
  }
}

/** 当前登录的人；换人登录换成别的 id */
function signedInAs(userId: string): ReturnType<typeof useAuthStore>['session'] {
  return {
    accessToken: `a-${userId}`,
    refreshToken: `r-${userId}`,
    user: { id: userId },
  } as ReturnType<typeof useAuthStore>['session']
}

function readLocal(userId = 'u-1'): FavoriteItem[] | null {
  const raw = localStorage.getItem(`${FAVORITES_KEY}:${userId}`)
  return raw
    ? (JSON.parse(raw) as FavoriteItem[])
    : null
}

/** 每个用例都重建 pinia 并重新注册偏好（helpers 的偏好注册表是模块级的，必须刷新指向新 store 的 ref） */
function setupStores(): ReturnType<typeof useFavoritesStore> {
  setActivePinia(createPinia())
  useAppStore()
  return useFavoritesStore()
}

beforeEach(() => {
  // 这套用例测的是收藏同步开着时的行为，写明而不是依赖缺省值
  localStorage.setItem(FAVORITES_SYNC_KEY, 'true')
  localStorage.setItem('xihan.next.session', JSON.stringify(signedInAs('u-1')))
  getApi.mockReset()
  saveApi.mockReset()
  getApi.mockResolvedValue({ scene: 0, settingKey: FAVORITES_SETTING_KEY, settingValue: null })
  saveApi.mockResolvedValue({ scene: 0, settingKey: FAVORITES_SETTING_KEY })
  registerAppContext({
    apis: {
      userSettingApi: { get: getApi, save: saveApi },
    } as unknown as AppContextApis,
  })
})

afterEach(() => {
  vi.useRealTimers()
})

describe('初始状态与本地还原', () => {
  it('无本地缓存时收藏为空，count 为 0', () => {
    const store = setupStores()

    expect(store.favorites).toEqual([])
    expect(store.count).toBe(0)
  })

  it('store 初始化时从 localStorage 还原收藏列表', () => {
    localStorage.setItem(`${FAVORITES_KEY}:u-1`, JSON.stringify([
      item('/a'),
      item('/b'),
    ]))
    const store = setupStores()

    expect(store.favorites.map(x => x.path)).toEqual(['/a', '/b'])
    expect(store.count).toBe(2)
  })

  it('本地缓存是损坏 JSON 时降级为空列表，不抛异常', () => {
    localStorage.setItem(`${FAVORITES_KEY}:u-1`, '{损坏')
    const store = setupStores()

    expect(store.favorites).toEqual([])
  })
})

describe('新增、移除与切换', () => {
  it('新增成功返回 true，并把 key 强制对齐 path', () => {
    const store = setupStores()

    const added = store.add({ key: '与path不一致', title: '标题', path: '/a' })

    expect(added).toBe(true)
    expect(store.favorites[0]?.key).toBe('/a')
  })

  it('重复 path 新增返回 false 且列表不增长', () => {
    const store = setupStores()
    store.add(item('/a'))

    const added = store.add(item('/a', { title: '另一个标题' }))

    expect(added).toBe(false)
    expect(store.count).toBe(1)
    expect(store.favorites[0]?.title).toBe('/a')
  })

  it('path 为空串时拒绝新增', () => {
    const store = setupStores()

    expect(store.add({ key: '', title: 't', path: '' })).toBe(false)
    expect(store.count).toBe(0)
  })

  it('has 按 path 精确判定，不做前缀匹配', () => {
    const store = setupStores()
    store.add(item('/system/user'))

    expect(store.has('/system/user')).toBe(true)
    expect(store.has('/system')).toBe(false)
    expect(store.has('')).toBe(false)
  })

  it('remove 不存在的 path 时不改列表', () => {
    const store = setupStores()
    store.add(item('/a'))
    const before = store.favorites

    store.remove('/nope')

    expect(store.favorites).toBe(before)
  })

  it('remove 命中时按 path 移除', () => {
    const store = setupStores()
    store.add(item('/a'))
    store.add(item('/b'))

    store.remove('/a')

    expect(store.favorites.map(x => x.path)).toEqual(['/b'])
  })

  it('toggle 未收藏 → 收藏，返回 true', () => {
    const store = setupStores()

    expect(store.toggle(item('/a'))).toBe(true)
    expect(store.has('/a')).toBe(true)
  })

  it('toggle 已收藏 → 取消收藏，返回 false', () => {
    const store = setupStores()
    store.add(item('/a'))

    expect(store.toggle(item('/a'))).toBe(false)
    expect(store.has('/a')).toBe(false)
  })

  it('toggle 一个 path 为空的项返回 false（add 拒绝，也没有可移除的）', () => {
    const store = setupStores()

    expect(store.toggle({ key: '', title: 't', path: '' })).toBe(false)
  })

  it('clear 清空全部收藏；已经为空时不做任何事', () => {
    const store = setupStores()
    store.add(item('/a'))

    store.clear()
    const emptied = store.favorites
    store.clear()

    expect(store.favorites).toBe(emptied)
    expect(store.count).toBe(0)
  })

  it('中文与 emoji 路径按原样存取', () => {
    const store = setupStores()

    store.add(item('/系统/用户🚀'))

    expect(store.has('/系统/用户🚀')).toBe(true)
  })
})

describe('拖拽排序 move 的下标边界', () => {
  it('把末位移到首位', () => {
    const store = setupStores()
    store.add(item('/a'))
    store.add(item('/b'))
    store.add(item('/c'))

    store.move(2, 0)

    expect(store.favorites.map(x => x.path)).toEqual(['/c', '/a', '/b'])
  })

  it('把首位移到末位', () => {
    const store = setupStores()
    store.add(item('/a'))
    store.add(item('/b'))
    store.add(item('/c'))

    store.move(0, 2)

    expect(store.favorites.map(x => x.path)).toEqual(['/b', '/c', '/a'])
  })

  it('负数下标、越界下标、同下标一律不动', () => {
    const store = setupStores()
    store.add(item('/a'))
    store.add(item('/b'))
    const before = store.favorites

    store.move(-1, 0)
    store.move(0, -1)
    store.move(2, 0)
    store.move(0, 2)
    store.move(1, 1)

    expect(store.favorites).toBe(before)
  })

  it('空列表上的 move 不抛异常', () => {
    const store = setupStores()

    expect(() => store.move(0, 0)).not.toThrow()
    expect(store.favorites).toEqual([])
  })
})

describe('持久化：本地即时、后端防抖', () => {
  it('新增后立刻写入 localStorage（不等防抖）', () => {
    vi.useFakeTimers()
    const store = setupStores()

    store.add(item('/a'))

    expect(readLocal()?.map(x => x.path)).toEqual(['/a'])
    expect(saveApi).not.toHaveBeenCalled()
  })

  it('600ms 防抖后才上行后端，且只发一次（多次变更合并）', async () => {
    vi.useFakeTimers()
    const store = setupStores()

    store.add(item('/a'))
    store.add(item('/b'))
    store.add(item('/c'))
    await vi.advanceTimersByTimeAsync(600)

    expect(saveApi).toHaveBeenCalledTimes(1)
    const payload = saveApi.mock.calls[0]?.[0]
    expect(payload).toMatchObject({
      scene: UserSettingScene.Preference,
      settingKey: FAVORITES_SETTING_KEY,
      clientId: USER_SETTING_CLIENT_ID,
    })
    expect(JSON.parse(String(payload?.settingValue)).map((x: FavoriteItem) => x.path)).toEqual(['/a', '/b', '/c'])
  })

  it('防抖未到期就不会发出请求', async () => {
    vi.useFakeTimers()
    const store = setupStores()

    store.add(item('/a'))
    await vi.advanceTimersByTimeAsync(599)

    expect(saveApi).not.toHaveBeenCalled()
  })

  it('上行失败不抛出、不阻塞交互，本地数据照常保留', async () => {
    vi.useFakeTimers()
    saveApi.mockRejectedValue(new Error('网络断了'))
    const store = setupStores()

    store.add(item('/a'))
    await vi.advanceTimersByTimeAsync(600)

    expect(store.has('/a')).toBe(true)
    expect(readLocal()?.map(x => x.path)).toEqual(['/a'])
  })

  it('关闭收藏夹同步后仍写本地，但不再上行后端', async () => {
    vi.useFakeTimers()
    setActivePinia(createPinia())
    useAppStore().setFavoritesSyncEnabled(false)
    const store = useFavoritesStore()

    store.add(item('/a'))
    await vi.advanceTimersByTimeAsync(1000)

    expect(readLocal()?.map(x => x.path)).toEqual(['/a'])
    expect(saveApi).not.toHaveBeenCalled()
  })
})

describe('hydrate：从后端拉取覆盖本地', () => {
  it('远端返回数组时覆盖内存与本地，并只保留 key/title/path/icon 四个字段', async () => {
    getApi.mockResolvedValue({
      scene: 0,
      settingKey: FAVORITES_SETTING_KEY,
      settingValue: JSON.stringify([
        {
          key: '乱写',
          title: 'T',
          path: '/remote',
          icon: 'i',
          多余字段: 1,
        },
      ]),
    })
    const store = setupStores()
    store.add(item('/local'))

    await store.hydrate()

    expect(store.favorites).toEqual([
      {
        key: '/remote',
        title: 'T',
        path: '/remote',
        icon: 'i',
      },
    ])
    expect(readLocal()).toEqual([
      {
        key: '/remote',
        title: 'T',
        path: '/remote',
        icon: 'i',
      },
    ])
  })

  it('远端数组里 path 非字符串的脏数据被过滤掉', async () => {
    getApi.mockResolvedValue({
      scene: 0,
      settingKey: FAVORITES_SETTING_KEY,
      settingValue: JSON.stringify([
        null,
        { title: 'no-path' },
        { path: 123 },
        { path: '/ok', title: 'OK' },
      ]),
    })
    const store = setupStores()

    await store.hydrate()

    expect(store.favorites.map(x => x.path)).toEqual(['/ok'])
  })

  it('远端返回非数组（对象）时保留本地，不清空收藏', async () => {
    getApi.mockResolvedValue({ scene: 0, settingKey: FAVORITES_SETTING_KEY, settingValue: '{"a":1}' })
    const store = setupStores()
    store.add(item('/local'))

    await store.hydrate()

    expect(store.favorites.map(x => x.path)).toEqual(['/local'])
  })

  it('远端 settingValue 为空时保留本地', async () => {
    getApi.mockResolvedValue({ scene: 0, settingKey: FAVORITES_SETTING_KEY, settingValue: null })
    const store = setupStores()
    store.add(item('/local'))

    await store.hydrate()

    expect(store.favorites.map(x => x.path)).toEqual(['/local'])
  })

  it('远端返回损坏 JSON 时静默保留本地，不抛异常', async () => {
    getApi.mockResolvedValue({ scene: 0, settingKey: FAVORITES_SETTING_KEY, settingValue: '{坏' })
    const store = setupStores()
    store.add(item('/local'))

    await expect(store.hydrate()).resolves.toBeUndefined()
    expect(store.favorites.map(x => x.path)).toEqual(['/local'])
  })

  it('请求失败时静默保留本地', async () => {
    getApi.mockRejectedValue(new Error('503'))
    const store = setupStores()
    store.add(item('/local'))

    await expect(store.hydrate()).resolves.toBeUndefined()
    expect(store.favorites.map(x => x.path)).toEqual(['/local'])
  })

  it('并发调用共享同一次请求（in-flight 去重）', async () => {
    const store = setupStores()

    await Promise.all([
      store.hydrate(),
      store.hydrate(),
      store.hydrate(),
    ])

    expect(getApi).toHaveBeenCalledTimes(1)
  })

  it('上一次完成后再次 hydrate 会重新拉取（切换用户需重新水合）', async () => {
    const store = setupStores()

    await store.hydrate()
    await store.hydrate()

    expect(getApi).toHaveBeenCalledTimes(2)
  })

  it('关闭收藏夹同步时 hydrate 直接返回，不请求后端', async () => {
    setActivePinia(createPinia())
    useAppStore().setFavoritesSyncEnabled(false)
    const store = useFavoritesStore()

    await store.hydrate()

    expect(getApi).not.toHaveBeenCalled()
  })
})

describe('applyRemote：其它设备推来的变更', () => {
  it('推送数组时直接覆盖内存与本地', () => {
    const store = setupStores()
    store.add(item('/local'))

    store.applyRemote(JSON.stringify([
      { path: '/pushed', title: 'P' },
    ]))

    expect(store.favorites).toEqual([
      {
        key: '/pushed',
        title: 'P',
        path: '/pushed',
        icon: undefined,
      },
    ])
    expect(readLocal()?.map(x => x.path)).toEqual(['/pushed'])
  })

  it('推送空数组会清空收藏（远端确实清空了）', () => {
    const store = setupStores()
    store.add(item('/local'))

    store.applyRemote('[]')

    expect(store.favorites).toEqual([])
  })

  it('settingValue 为空 / undefined 时忽略推送', () => {
    const store = setupStores()
    store.add(item('/local'))

    store.applyRemote(undefined)
    store.applyRemote(null)
    store.applyRemote('')

    expect(store.favorites.map(x => x.path)).toEqual(['/local'])
  })

  it('推送内容不是 JSON 时忽略，不抛异常', () => {
    const store = setupStores()
    store.add(item('/local'))

    expect(() => store.applyRemote('{坏数据')).not.toThrow()
    expect(store.favorites.map(x => x.path)).toEqual(['/local'])
  })

  it('推送内容是非数组 JSON 时忽略', () => {
    const store = setupStores()
    store.add(item('/local'))

    store.applyRemote('{"a":1}')

    expect(store.favorites.map(x => x.path)).toEqual(['/local'])
  })

  it('应用远端不会回环上行后端', async () => {
    vi.useFakeTimers()
    const store = setupStores()

    store.applyRemote(JSON.stringify([
      { path: '/pushed', title: 'P' },
    ]))
    await vi.advanceTimersByTimeAsync(1000)

    expect(saveApi).not.toHaveBeenCalled()
  })

  it('关闭收藏夹同步时忽略远端推送', () => {
    setActivePinia(createPinia())
    useAppStore().setFavoritesSyncEnabled(false)
    const store = useFavoritesStore()
    store.add(item('/local'))

    store.applyRemote(JSON.stringify([
      { path: '/pushed', title: 'P' },
    ]))

    expect(store.favorites.map(x => x.path)).toEqual(['/local'])
  })
})

describe('ready：开着同步以后端那份为准', () => {
  it('拉取回来之前不就绪（界面不摆本地那份旧收藏），回来后就绪', async () => {
    let resolve: (dto: SettingDto) => void = () => {}
    getApi.mockImplementation(() => new Promise((done) => {
      resolve = done
    }))
    const store = setupStores()
    const pending = store.hydrate()
    expect(store.ready).toBe(false)

    resolve({ scene: 0, settingKey: FAVORITES_SETTING_KEY, settingValue: null })
    await pending

    expect(store.ready).toBe(true)
  })

  it('关着同步：一开始就就绪，本地就是事实源', () => {
    setActivePinia(createPinia())
    useAppStore().setFavoritesSyncEnabled(false)
    const store = useFavoritesStore()

    expect(store.ready).toBe(true)
  })

  it('就绪只升不降：会话里再次水合（进仪表盘、布局重挂）时后台刷新，已摆出的收藏不缩回去', async () => {
    const store = setupStores()
    await store.hydrate()
    getApi.mockImplementation(() => new Promise(() => {}))

    void store.hydrate()

    expect(store.ready).toBe(true)
  })

  it('远端是空数组：照样采用（另一台设备把收藏全删了）', async () => {
    getApi.mockResolvedValue({ scene: 0, settingKey: FAVORITES_SETTING_KEY, settingValue: '[]' })
    const store = setupStores()
    store.add(item('/stale'))

    await store.hydrate()

    expect(store.favorites).toEqual([])
    expect(readLocal()).toEqual([])
  })

  it('迟迟不回：等满上限先就绪，按本地摆出来', async () => {
    vi.useFakeTimers()
    getApi.mockImplementation(() => new Promise(() => {}))
    const store = setupStores()
    void store.hydrate()

    vi.advanceTimersByTime(SYNCED_SETTING_WAIT)

    expect(store.ready).toBe(true)
  })
})

describe('关着同步：本机那份按账号分开存', () => {
  beforeEach(() => {
    localStorage.setItem(FAVORITES_SYNC_KEY, 'false')
  })

  it('换人登录各看各的，原来的人回来收藏还在', () => {
    const store = setupStores()
    const auth = useAuthStore()
    store.add(item('/mine'))

    // 会话没了不动；换了人登录，看不到上一个人的
    auth.session = null
    auth.session = signedInAs('u-2')
    expect(store.favorites).toEqual([])
    store.add(item('/theirs'))

    auth.session = null
    auth.session = signedInAs('u-1')
    expect(store.favorites.map(x => x.path)).toEqual(['/mine'])
    expect(readLocal('u-2')?.map(x => x.path)).toEqual(['/theirs'])
    expect(saveApi).not.toHaveBeenCalled()
  })

  it('没记是谁的那份归先登录的人，只认领一次，后面登录的人看不到', () => {
    localStorage.setItem(FAVORITES_KEY, JSON.stringify([
      item('/old'),
    ]))
    const store = setupStores()
    expect(store.favorites.map(x => x.path)).toEqual(['/old'])
    expect(readLocal()?.map(x => x.path)).toEqual(['/old'])
    expect(localStorage.getItem(FAVORITES_KEY)).toBeNull()

    useAuthStore().session = signedInAs('u-2')
    expect(store.favorites).toEqual([])
    expect(readLocal('u-2')).toBeNull()
  })

  it('停在登录页时没有归属：登录后再读这个人的，没登录时不写本机', () => {
    localStorage.setItem(`${FAVORITES_KEY}:u-1`, JSON.stringify([
      item('/mine'),
    ]))
    localStorage.removeItem('xihan.next.session')
    const store = setupStores()
    expect(store.favorites).toEqual([])

    useAuthStore().session = signedInAs('u-1')
    expect(store.favorites.map(x => x.path)).toEqual(['/mine'])
  })
})

describe('forget：退出登录时清掉这个人的收藏', () => {
  it('内存与本机缓存一起清，就绪回到等后端', async () => {
    const store = setupStores()
    store.add(item('/mine'))
    await store.hydrate()
    expect(store.ready).toBe(true)

    store.forget('u-1')

    expect(store.favorites).toEqual([])
    expect(readLocal()).toBeNull()
    expect(store.ready).toBe(false)
  })

  it('下一个登录的人没有收藏记录：看到的是空的，第一次收藏只存自己的', async () => {
    vi.useFakeTimers()
    const store = setupStores()
    store.add(item('/previous'))
    store.forget('u-1')
    useAuthStore().session = signedInAs('u-2')

    await store.hydrate()
    expect(store.favorites).toEqual([])
    store.add(item('/next'))
    await vi.advanceTimersByTimeAsync(600)

    expect(saveApi).toHaveBeenCalledTimes(1)
    expect(JSON.parse(String(saveApi.mock.calls[0]![0].settingValue)).map((x: FavoriteItem) => x.path)).toEqual(['/next'])
  })

  it('同一账号再登录：从后端取回自己的收藏', async () => {
    const store = setupStores()
    store.add(item('/mine'))
    store.forget('u-1')
    getApi.mockResolvedValue({
      scene: 0,
      settingKey: FAVORITES_SETTING_KEY,
      settingValue: JSON.stringify([
        { path: '/mine', title: 'M' },
      ]),
    })

    await store.hydrate()

    expect(store.favorites.map(x => x.path)).toEqual(['/mine'])
    expect(store.ready).toBe(true)
  })

  it('清别人的那份不碰内存里当前这个人的', () => {
    localStorage.setItem(`${FAVORITES_KEY}:u-2`, JSON.stringify([
      item('/theirs'),
    ]))
    const store = setupStores()
    store.add(item('/mine'))

    store.forget('u-2')

    expect(readLocal('u-2')).toBeNull()
    expect(store.favorites.map(x => x.path)).toEqual(['/mine'])
  })

  it('换了人登录，上一个人还没发出去的保存同样作废', async () => {
    vi.useFakeTimers()
    const store = setupStores()
    store.add(item('/mine'))

    useAuthStore().session = signedInAs('u-2')
    await vi.advanceTimersByTimeAsync(1000)

    expect(saveApi).not.toHaveBeenCalled()
  })

  it('还没发出去的保存作废，不带着下一个人的令牌写进他的账号', async () => {
    vi.useFakeTimers()
    const store = setupStores()
    store.add(item('/mine'))

    store.forget('u-1')
    await vi.advanceTimersByTimeAsync(1000)

    expect(saveApi).not.toHaveBeenCalled()
  })

  it('退出前发出的拉取迟到了也不采用；下一个人照样自己拉一次', async () => {
    let answer: (dto: SettingDto) => void = () => {}
    getApi.mockImplementationOnce(() => new Promise((done) => {
      answer = done
    }))
    const store = setupStores()
    const previous = store.hydrate()
    store.forget('u-1')
    useAuthStore().session = signedInAs('u-2')
    getApi.mockImplementationOnce(() => new Promise(() => {}))
    void store.hydrate()
    expect(getApi).toHaveBeenCalledTimes(2)

    answer({
      scene: 0,
      settingKey: FAVORITES_SETTING_KEY,
      settingValue: JSON.stringify([
        { path: '/previous', title: 'P' },
      ]),
    })
    await previous

    expect(store.favorites).toEqual([])
    expect(readLocal()).toBeNull()
    expect(readLocal('u-2')).toBeNull()
    // 这个人的那份还没回来，不能被上一次的结果提前摆出来
    expect(store.ready).toBe(false)
    // 上一次的收尾不放开去重：下一个人的拉取还在途
    void store.hydrate()
    expect(getApi).toHaveBeenCalledTimes(2)
  })
})
