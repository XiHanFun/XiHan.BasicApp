/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { DesignerSettings } from '@xihan-ui/designer-shell'
import type { Ref } from 'vue'
import { ref } from 'vue'
import { useUserSettingSync } from '~/components/schema'

/** 此刻生效的设置里开发者模式开没开：宿主自己的 JSON 类命令照它显隐，与设计器自带的「编辑 JSON」同一口径 */
export { developerModeOf } from '@xihan-ui/designer-shell'

/**
 * 设计器的设置（主题、面板布局、工具栏、新手引导走过与否，以及各款自己那一页）按用户存进用户设置，换浏览器、换电脑都在
 *
 * 只存用户改过的条目；没改过的取宿主给的缺省，再一并赋给设计器的 settings。用户清空一项时回到宿主缺省
 * 用户那份取回之前 ready 为 false：宿主等它为 true 再挂设计器，设计器第一次铺好时就看得到存过的 help.tourDone
 * 设计器的设置里眼下没有密钥类条目（secret），以后宿主给了带 secret 条目的扩展，要在存之前滤掉
 */

/** 用户设置里放设计器设置的分区；与所在页面的列设置、搜索设置同一条记录 */
const SETTINGS_SECTION = 'designer'

type SettingValue = DesignerSettings[string]

/** 接设置的设计器元素 */
export interface DesignerSettingsTarget {
  settings: DesignerSettings | undefined
}

export interface DesignerSettingsSync {
  /** 用户存过的那份已取回（取不到也算），宿主据此挂设计器 */
  readonly ready: Readonly<Ref<boolean>>
  /** 设计器挂上后调用一次：按缺省与用户改过的条目赋上 settings */
  attach: (element: DesignerSettingsTarget) => void
  /** 接设计器的 settings-change 事件 */
  onSettingsChange: (event: Event) => void
}

/** 存过的那份是不是能用的设置对象 */
function isSettings(value: unknown): value is DesignerSettings {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

/**
 * 把设计器的设置接到用户设置上，调用时就开始取回用户存过的那份
 * @param pageCode 所在页面的设置键
 * @param defaults 宿主给的缺省，用户没改过的条目取它
 */
export function useDesignerSettings(pageCode: string, defaults: DesignerSettings = {}): DesignerSettingsSync {
  const sync = useUserSettingSync(pageCode)
  const ready = ref(false)
  let designer: DesignerSettingsTarget | null = null
  let changed: Record<string, SettingValue> = {}
  const removed = new Set<string>()

  /** 把缺省与用户改过的条目合起来赋给设计器；设计器还没挂上时先不动 */
  function apply(): void {
    if (designer) {
      designer.settings = {
        ...defaults,
        ...changed,
      }
    }
  }

  // 取回之前用户已经改过或清空的条目以那次操作为准
  void sync.hydrate<unknown>(SETTINGS_SECTION).then((stored) => {
    if (isSettings(stored)) {
      const kept = Object.fromEntries(Object.entries(stored).filter(([key]) => !removed.has(key)))
      changed = {
        ...kept,
        ...changed,
      }
    }
    ready.value = true
    apply()
  })

  /** 记住挂上的设计器并赋上设置 */
  function attach(element: DesignerSettingsTarget): void {
    designer = element
    apply()
  }

  /** 用户在设计器里改了或清空了一项：更新改动记录并保存 */
  function onSettingsChange(event: Event): void {
    const { key, value } = (event as CustomEvent<{ key: string, value: SettingValue | undefined }>).detail
    // 没有值即清空这一项：从改动里去掉并记住，设计器立刻换回宿主缺省
    if (value === undefined) {
      const { [key]: _, ...rest } = changed
      changed = rest
      removed.add(key)
      apply()
    }
    else {
      // 有值即改过：设计器自己已经生效，只需记下
      changed = { ...changed, [key]: value }
      removed.delete(key)
    }
    sync.save(SETTINGS_SECTION, changed)
  }

  return { ready, attach, onSettingsChange }
}
