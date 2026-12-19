/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { WidgetDef } from '.'
import type { WidgetEntry } from './widget-data'
import { computed, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { workbench as workbenchApi } from '~/contracts'
import { runtimeWidget, WIDGET_MAP } from '.'
import { isRuntimeWidget } from './widget-data'

/**
 * 看板上能单独占一块的运行期小组件
 * 数值形态并进「今日统计」，不单独占一块；与内置小组件重键的不认（内置的优先）
 */
export function boardRuntimeWidgets(entries: readonly WidgetEntry[]): WidgetDef[] {
  return entries
    .filter(entry => isRuntimeWidget(entry) && entry.kind !== 'Metric' && !(entry.key in WIDGET_MAP))
    .map(runtimeWidget)
}

/**
 * 调用方看得到的运行期小组件：进看板时取一次 workbench.widgets，换语言时重取（标题随区域）
 * 取不到时没有运行期小组件，内置小组件照常可用
 */
export function useRuntimeWidgets() {
  const { locale } = useI18n()
  const list = shallowRef<WidgetDef[]>([])
  const loaded = ref(false)

  /** 取一次运行期小组件的清单 */
  async function load() {
    try {
      list.value = boardRuntimeWidgets((await workbenchApi.widgets({})).items)
    }
    catch (error) {
      list.value = []
      console.error('[workbench] 运行期小组件取不到，看板只摆内置小组件', error)
    }
    finally {
      // 成败都算取过了：看板据此决定布局里认不出的小组件是留着还是滤掉
      loaded.value = true
    }
  }

  watch(locale, () => void load(), { immediate: true })
  const map = computed<Record<string, WidgetDef>>(() => Object.fromEntries(list.value.map(widget => [widget.key, widget])))
  return { list, map, loaded }
}
