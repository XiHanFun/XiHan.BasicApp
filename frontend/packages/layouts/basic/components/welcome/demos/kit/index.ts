/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ComputedRef } from 'vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'

export type { CodeLine, CodeToken, DemoTone } from './types'
export { default as WelcomeDemoCard } from './WelcomeDemoCard.vue'
export { default as WelcomeDemoChip } from './WelcomeDemoChip.vue'
export { default as WelcomeDemoCode } from './WelcomeDemoCode.vue'
export { default as WelcomeDemoScene } from './WelcomeDemoScene.vue'
export { default as WelcomeDemoSwap } from './WelcomeDemoSwap.vue'

/**
 * 章节演示底部那一排的名字：取这一屏演示的章节条目的标题，与左侧要点同一份文案
 * @param chapter 章的标识（framework、ui、designers、app）
 * @param keys 条目的标识
 */
export function useDemoSteps(chapter: string, keys: readonly string[]): ComputedRef<string[]> {
  const { t } = useI18n()
  return computed(() => keys.map(key => t(`welcome.chapters.${chapter}.items.${key}.title`)))
}
