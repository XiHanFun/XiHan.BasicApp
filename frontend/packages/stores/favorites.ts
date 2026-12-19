/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { FavoriteItem } from '~/types'
import { defineStore } from 'pinia'
import { computed, ref, watch } from 'vue'
import { settingSyncIsland, settingSyncRemoteApplied } from '~/composables/useSettingSyncIsland'
import { bindSyncedSetting } from '~/composables/useSyncedSetting'
import { FAVORITES_KEY, FAVORITES_SETTING_KEY, USER_SETTING_CLIENT_ID, UserSettingScene } from '~/constants'
import { i18n } from '~/locales'
import { useAppContext } from '~/stores/app-context'
import { useAuthStore } from '~/stores/auth'
import { isFavoritesSyncEnabled } from '~/stores/helpers'
import { SetupStoreId } from '~/stores/store-ids'
import { LocalStorage } from '~/utils'

/**
 * 收藏夹状态：收藏常用菜单，支持增删、排序，跨端同步
 *
 * 设计与「表格设置 / 搜索设置」一致，拉取、推送与回写走 bindSyncedSetting：
 * - 交互即时写本地，后端「尽力而为」防抖落库，端点未就绪 / 离线时静默回退本地；
 * - 开着同步时以后端那份为准：ready 之前界面不摆收藏（本地那份可能是别的设备改动之前的旧值），超时先按本地摆；
 *   后端那份与其它设备推来的都写回本地
 * - 本机那份按账号分开存：同一台电脑上换人登录，各看各的
 */

/** 后端载荷归一成收藏列表；认不出返回 null */
function parseFavorites(value: unknown): FavoriteItem[] | null {
  if (!Array.isArray(value)) {
    return null
  }
  return value
    .filter((x): x is FavoriteItem => Boolean(x) && typeof (x as FavoriteItem).path === 'string')
    .map(x => ({
      key: x.path,
      title: x.title,
      path: x.path,
      icon: x.icon,
    }))
}

/** 某个账号的收藏在本机存在哪个键下 */
function favoritesKeyOf(userId: string): string {
  return `${FAVORITES_KEY}:${userId}`
}

/**
 * 读某个账号存在本机的收藏，没有即空
 * 键里不带账号的那份没记是谁的，归先登录的人：他自己名下还没有就挪过去，认领一次即删，后面登录的人看不到
 */
function readLocal(userId: string): FavoriteItem[] {
  const own = LocalStorage.get<FavoriteItem[]>(favoritesKeyOf(userId))
  const unclaimed = LocalStorage.get<FavoriteItem[]>(FAVORITES_KEY)
  LocalStorage.remove(FAVORITES_KEY)
  if (own || !unclaimed) {
    return own ?? []
  }
  LocalStorage.set(favoritesKeyOf(userId), unclaimed)
  return unclaimed
}

export const useFavoritesStore = defineStore(SetupStoreId.Favorites, () => {
  const auth = useAuthStore()
  /** 内存里这份收藏是谁的；还没人登录过为 null */
  let owner: null | string = auth.user?.id ?? null
  const favorites = ref<FavoriteItem[]>(owner
    ? readLocal(owner)
    : [])
  /**
   * 收藏能否摆出来：关着同步立即为真；开着同步等后端那份回来（超时也先置真）
   * 只升不降：会话里再次水合（布局重新挂载、进仪表盘）时后台刷新，已摆出的收藏不缩回去
   */
  const ready = ref(!isFavoritesSyncEnabled())
  let inflight: Promise<void> | null = null
  let saveTimer: ReturnType<typeof setTimeout> | null = null
  /** 第几份收藏：换人或清掉一次加一，之前发出的拉取回来时据此认出已经作废 */
  let generation = 0

  const count = computed(() => favorites.value.length)

  /** 这个路径收藏过没有 */
  function has(path: string): boolean {
    return favorites.value.some(item => item.path === path)
  }

  /** 写进本机当前账号名下；还没人登录过就没有归属，不写 */
  function writeLocal(list: FavoriteItem[]): void {
    if (owner) {
      LocalStorage.set(favoritesKeyOf(owner), list)
    }
  }

  /** 持久化：立即写本地 + 防抖落库（失败静默，不阻塞交互） */
  function persist(): void {
    writeLocal(favorites.value)
    // 未开启收藏夹同步：仅本地存储，不上行后端
    if (!isFavoritesSyncEnabled()) {
      return
    }
    if (saveTimer) {
      clearTimeout(saveTimer)
    }
    saveTimer = setTimeout(() => {
      const settingValue = JSON.stringify(favorites.value)
      const task = settingSyncIsland('favorites:save', i18n.global.t('island.sync.name.favorites'))
      void useAppContext()
        .apis
        .userSettingApi
        .save({
          scene: UserSettingScene.Preference,
          settingKey: FAVORITES_SETTING_KEY,
          settingValue,
          clientId: USER_SETTING_CLIENT_ID,
        })
        .then(() => task.success())
        .catch(() => task.error())
    }, 600)
  }

  /** 新增收藏；已存在则忽略。返回是否真正新增 */
  function add(item: FavoriteItem): boolean {
    if (!item.path || has(item.path)) {
      return false
    }
    favorites.value = [
      ...favorites.value,
      { ...item, key: item.path },
    ]
    persist()
    return true
  }

  /** 移除收藏 */
  function remove(path: string): void {
    const next = favorites.value.filter(item => item.path !== path)
    // 本来就没收藏，不必再存一次
    if (next.length === favorites.value.length) {
      return
    }
    favorites.value = next
    persist()
  }

  /** 切换收藏状态。返回切换后是否为「已收藏」 */
  function toggle(item: FavoriteItem): boolean {
    if (has(item.path)) {
      remove(item.path)
      return false
    }
    return add(item)
  }

  /** 拖拽排序：把 fromIndex 项移动到 toIndex 位置 */
  function move(fromIndex: number, toIndex: number): void {
    // 下标越界或原地不动，不处理
    if (
      fromIndex < 0
      || toIndex < 0
      || fromIndex >= favorites.value.length
      || toIndex >= favorites.value.length
      || fromIndex === toIndex
    ) {
      return
    }
    // 先取出来，再插到目标位置
    const next = [...favorites.value]
    const [moved] = next.splice(fromIndex, 1)
    if (!moved) {
      return
    }
    next.splice(toIndex, 0, moved)
    favorites.value = next
    persist()
  }

  /** 清空收藏 */
  function clear(): void {
    if (!favorites.value.length) {
      return
    }
    favorites.value = []
    persist()
  }

  /** 拉取后端收藏；失败或无记录 resolve undefined，保留本地 */
  async function loadRemote(): Promise<FavoriteItem[] | undefined> {
    const task = settingSyncIsland('favorites:hydrate', i18n.global.t('island.sync.name.favorites'))
    try {
      const dto = await useAppContext().apis.userSettingApi.get({ scene: UserSettingScene.Preference, settingKey: FAVORITES_SETTING_KEY })
      const list = parseFavorites(dto?.settingValue
        ? JSON.parse(dto.settingValue)
        : null)
      task.success()
      return list ?? undefined
    }
    catch {
      // 拉取失败或内容坏了：收起提示，保留本地那份
      task.dismiss()
      return undefined
    }
  }

  /**
   * 从后端拉取并覆盖本地，在途去重，布局重新挂载（如切换用户）时可重新水合
   * 尽力而为：端点未就绪、离线或无记录时静默保留本地
   */
  function hydrate(): Promise<void> {
    if (inflight) {
      return inflight
    }
    const current = generation
    const binding = bindSyncedSetting<FavoriteItem[]>(
      { enabled: isFavoritesSyncEnabled, load: loadRemote },
      {
        // 空数组也是用户存下的（收藏全删了），同样采用；拉取期间退出过就是上一个人的，不采用
        accept: (value): value is FavoriteItem[] => current === generation && Array.isArray(value),
        apply: (list) => {
          favorites.value = list
        },
        writeLocal,
      },
      {
        onReady: () => {
          if (current === generation) {
            ready.value = true
          }
        },
      },
    )
    inflight = binding.settled.finally(() => {
      // 复位后去重标记归新的那次拉取，作废的这次不碰
      if (current === generation) {
        inflight = null
      }
    })
    return inflight
  }

  /**
   * 应用其它设备推来的收藏夹变更，直接覆盖内存与本地、不回环上行
   * 推送是 SignalR UserSettingChanged，scene=Preference / settingKey=favorites
   */
  function applyRemote(settingValue?: null | string): void {
    if (!settingValue || !isFavoritesSyncEnabled()) {
      return
    }
    let list: FavoriteItem[] | null
    try {
      list = parseFavorites(JSON.parse(settingValue))
    }
    catch {
      // 内容坏了就忽略这次推送
      return
    }
    if (!list) {
      return
    }
    favorites.value = list
    writeLocal(list)
    settingSyncRemoteApplied('favorites:remote', i18n.global.t('island.sync.name.favorites'))
  }

  /**
   * 换上另一份收藏，在途的拉取作废
   * 没到点的保存也作废，免得带着下一个人的令牌写进他的账号
   */
  function replaceWith(list: FavoriteItem[]): void {
    generation += 1
    if (saveTimer) {
      clearTimeout(saveTimer)
      saveTimer = null
    }
    inflight = null
    favorites.value = list
    ready.value = !isFavoritesSyncEnabled()
  }

  /** 清掉某个账号存在本机的收藏；内存里正是他的那份就一起清 */
  function forget(userId: string): void {
    LocalStorage.remove(favoritesKeyOf(userId))
    if (owner === userId) {
      replaceWith([])
    }
  }

  // 换了人登录就换上他的那份；会话没了（退出、过期）时不动，同一个人再登录接着用
  watch(() => auth.user?.id, (userId) => {
    if (userId && userId !== owner) {
      owner = userId
      replaceWith(readLocal(userId))
    }
  }, { flush: 'sync' })

  return {
    favorites,
    ready,
    count,
    has,
    add,
    remove,
    toggle,
    move,
    clear,
    hydrate,
    applyRemote,
    forget,
  }
})
