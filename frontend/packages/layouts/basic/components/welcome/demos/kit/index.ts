/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ComputedRef } from 'vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'

export { default as DemoCard } from './DemoCard.vue'
export { default as DemoChip } from './DemoChip.vue'
export { default as DemoCode } from './DemoCode.vue'
export { default as DemoScene } from './DemoScene.vue'
export { default as DemoSwap } from './DemoSwap.vue'
export type { CodeLine, CodeToken, DemoTone } from './types'

/**
 * 章节演示底部那一排的名字：取这一屏演示的章节条目的标题，与左侧要点同一份文案
 * @param chapter 章的标识（framework、ui、designers、app）
 * @param keys 条目的标识
 */
export function useDemoSteps(chapter: string, keys: readonly string[]): ComputedRef<string[]> {
  const { t } = useI18n()
  return computed(() => keys.map(key => t(`welcome.chapters.${chapter}.items.${key}.title`)))
}
