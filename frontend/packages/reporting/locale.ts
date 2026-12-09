/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表的语言包跟随应用语言：查看器、设计器与它们用到的 UI 元素、设计器零件同一份
 */
import type { XhConfig } from '@xihan-ui/web-components'
import { reportDeDE, reportEnUS, reportEsES, reportFrFR, reportJaJP, reportKoKR, reportPtBR, reportRuRU, reportZhCN, reportZhTW } from '@xihan-report/runtime/locale'
import { registerXhElementsLocale } from '~/designers'

/** 语言标签 → 报表的语言包 */
const REPORT_LOCALES: Readonly<Record<string, XhConfig>> = {
  'de-DE': reportDeDE,
  'en-US': reportEnUS,
  'es-ES': reportEsES,
  'fr-FR': reportFrFR,
  'ja-JP': reportJaJP,
  'ko-KR': reportKoKR,
  'pt-BR': reportPtBR,
  'ru-RU': reportRuRU,
  'zh-CN': reportZhCN,
  'zh-TW': reportZhTW,
}

/** 报表的语言包；没有这种语言时为 undefined（元素缺省英文） */
function reportLocale(locale: string): XhConfig | undefined {
  return REPORT_LOCALES[locale]
}

/** 登记报表的语言包；可重复调用 */
export function registerReportLocale(): void {
  registerXhElementsLocale(reportLocale)
}
