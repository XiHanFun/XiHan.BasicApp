/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { DEFAULT_LOCALE, FALLBACK_LOCALE, LOCALE_KEY, LOCALE_OPTIONS, SUPPORTED_LOCALES } from '~/constants'
import { LocalStorage } from './storage'
import { orDash } from './text'

/** 繁体中文：台湾 / 香港 / 澳门地区码，或 zh-Hant 文字码 */
const TRADITIONAL_CHINESE = /^zh-(?:tw|hk|mo|hant)(?:-|$)/i

/** 一种语言的本名；没有的显示短横线，清单外的原样显示 */
export function localeLabel(locale: null | string | undefined): string {
  return LOCALE_OPTIONS.find(option => option.value === locale)?.label ?? orDash(locale)
}

/**
 * 按浏览器语言清单的偏好顺序比对出一个已上架语言
 * 逐项试：完全相符 → 中文分繁简 → 主语言相符
 * 全不支持退回 FALLBACK_LOCALE；清单为空（或拿不到 navigator）返回 null，由调用方定默认值
 * supported 缺省是内置区域，登记了附加语言时由调用方传可选区域（~/locales 的 availableLocales）
 */
export function resolveBrowserLocale(
  languages: readonly string[] | undefined = typeof navigator === 'undefined'
    ? undefined
    : navigator.languages,
  supported: readonly string[] = SUPPORTED_LOCALES,
): string | null {
  const candidates = (languages ?? []).map(lang => lang.trim()).filter(Boolean)
  if (candidates.length === 0) {
    return null
  }

  for (const lang of candidates) {
    const exact = supported.find(locale => locale.toLowerCase() === lang.toLowerCase())
    if (exact) {
      return exact
    }

    // 没有完全相符的：中文按繁简归到一种，其余看主语言
    const primary = lang.split('-')[0]!.toLowerCase()
    if (primary === 'zh') {
      return TRADITIONAL_CHINESE.test(lang)
        ? 'zh-TW'
        : 'zh-CN'
    }

    const samePrimary = supported.find(locale => locale.split('-')[0]!.toLowerCase() === primary)
    if (samePrimary) {
      return samePrimary
    }
  }

  return FALLBACK_LOCALE
}

/**
 * 初始界面语言：用户选过的 → 浏览器语言 → DEFAULT_LOCALE
 * 检测结果不写回本地存储，没选过时每次载入都跟随浏览器；登录后账号偏好再覆盖（见 hydratePreferencesFromBackend）
 */
export function resolveInitialLocale(supported: readonly string[] = SUPPORTED_LOCALES): string {
  return LocalStorage.get<string>(LOCALE_KEY) ?? resolveBrowserLocale(undefined, supported) ?? DEFAULT_LOCALE
}
