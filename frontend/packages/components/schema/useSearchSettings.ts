/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Ref } from 'vue'
import type { ListFieldSchema } from './types'
import { computed, onScopeDispose, ref, watch } from 'vue'
import { storage } from '~/utils'
import { insertByDefaultOrder } from './setting-order'
import { useUserSettingSync } from './useUserSettingSync'

/**
 * 单个搜索字段设置项
 */
export interface SearchFieldSetting {
  /** 字段键 */
  key: string
  /** 字段标题（展示用） */
  title: string
  /** 是否固定到常用搜索区（true=常驻常用区，false=收入高级条件） */
  pinned: boolean
  /** 是否在搜索面板中显示（false=完全隐藏，不出现在常用/高级区） */
  visible: boolean
}

/**
 * 持久化结构（localStorage）
 */
interface PersistedSearchSettings {
  /** 按顺序的字段设置 */
  fields: Array<{ key: string, pinned: boolean, visible?: boolean }>
}

const STORAGE_PREFIX = 'xh:search-settings:'

/**
 * 搜索字段设置状态机：固定（常用/高级）与拖拽排序，按 pageCode 持久化
 * fields 是 schema 里 searchable 或 advancedSearch 的字段，须已按权限过滤
 */
export function useSearchSettings(
  pageCode: string,
  fields: Ref<ListFieldSchema[]>,
) {
  const storageKey = `${STORAGE_PREFIX}${pageCode}`
  const sync = useUserSettingSync(pageCode)

  /** 由 schema 字段生成的默认设置（保持 schema order） */
  function buildDefault(): SearchFieldSetting[] {
    return fields.value.map(f => ({
      key: f.key,
      title: f.title,
      // searchable 显式为 true 才默认常驻；仅 advancedSearch 的默认收入高级区
      pinned: f.searchable === true,
      // 默认全部显示
      visible: true,
    }))
  }

  const settings = ref<SearchFieldSetting[]>(buildDefault())

  /** 字段对象索引（供派生取回完整 schema） */
  const fieldMap = computed(() => {
    const map = new Map<string, ListFieldSchema>()
    for (const f of fields.value) {
      map.set(f.key, f)
    }
    return map
  })

  /** 应用一份持久化设置（按 key 合并，丢弃已不存在的字段，新加的字段放到缺省位置） */
  function applyPersisted(persisted: PersistedSearchSettings) {
    const defaults = buildDefault()
    const defaultMap = new Map(defaults.map(s => [s.key, s]))
    const ordered: SearchFieldSetting[] = []
    for (const p of persisted.fields) {
      const def = defaultMap.get(p.key)
      if (def) {
        // visible 旧数据缺省视为 true（向后兼容）
        ordered.push({
          key: p.key,
          title: def.title,
          pinned: p.pinned,
          visible: p.visible ?? true,
        })
        // 同一个字段只收一次
        defaultMap.delete(p.key)
      }
    }
    settings.value = insertByDefaultOrder(ordered, defaults)
  }

  /** 从 localStorage 恢复 */
  function restore() {
    const persisted = storage.get<PersistedSearchSettings>(storageKey)
    // 没存过就用默认设置
    if (!persisted) {
      settings.value = buildDefault()
      return
    }
    applyPersisted(persisted)
  }

  /** 持久化当前设置（写本地 + 后端；仅由「保存」显式触发，避免每次调整都落库） */
  function save() {
    const data: PersistedSearchSettings = {
      fields: settings.value.map(s => ({ key: s.key, pinned: s.pinned, visible: s.visible })),
    }
    storage.set(storageKey, data)
    sync.save('search', data)
  }

  /** 常用搜索字段（可见 + pinned，按当前顺序，取回完整 schema） */
  const commonFields = computed<ListFieldSchema[]>(() =>
    settings.value
      .filter(s => s.visible && s.pinned)
      .map(s => fieldMap.value.get(s.key))
      .filter((f): f is ListFieldSchema => !!f),
  )

  /** 高级搜索字段（可见 + 未 pinned，按当前顺序） */
  const advancedFields = computed<ListFieldSchema[]>(() =>
    settings.value
      .filter(s => s.visible && !s.pinned)
      .map(s => fieldMap.value.get(s.key))
      .filter((f): f is ListFieldSchema => !!f),
  )

  /** 常驻显示，或收进高级区 */
  function togglePin(key: string, value: boolean) {
    const target = settings.value.find(s => s.key === key)
    if (target) {
      target.pinned = value
    }
  }

  /** 显示或隐藏一个搜索字段 */
  function toggleVisible(key: string, value: boolean) {
    const target = settings.value.find(s => s.key === key)
    if (target) {
      target.visible = value
    }
  }

  /** 把一个字段挪到新位置；越界不动 */
  function move(fromIndex: number, toIndex: number) {
    if (fromIndex < 0 || toIndex < 0 || fromIndex >= settings.value.length || toIndex >= settings.value.length) {
      return
    }
    const next = [...settings.value]
    const [moved] = next.splice(fromIndex, 1)
    if (moved) {
      next.splice(toIndex, 0, moved)
      settings.value = next
    }
  }

  /** 恢复成按 schema 生成的默认设置，保存之后才落库 */
  function resetDefault() {
    settings.value = buildDefault()
  }

  // 字段池变化（权限变更等）时重建并尝试恢复
  watch(fields, () => restore(), { immediate: false })

  restore()

  // 跨端同步：开着同步以后端那份为准（等它回来再渲染），其它设备推来时实时应用，二者都写回本地
  const remote = sync.bindSection<PersistedSearchSettings>('search', {
    accept: (value): value is PersistedSearchSettings => Array.isArray((value as PersistedSearchSettings | undefined)?.fields),
    apply: applyPersisted,
    writeLocal: value => storage.set(storageKey, value),
  })
  onScopeDispose(remote.dispose)

  return {
    /** 首屏能否渲染：开着同步时等后端那份回来 */
    ready: remote.ready,
    settings,
    commonFields,
    advancedFields,
    togglePin,
    toggleVisible,
    move,
    resetDefault,
    restore,
    save,
  }
}
