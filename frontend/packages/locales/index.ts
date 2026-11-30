/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { App } from 'vue'
import { createI18n } from 'vue-i18n'

/** 与后端一致的 10 种内置区域，文案齐全；默认 en-US */
export const LOCALES = [
  'en-US',
  'zh-CN',
  'zh-TW',
  'ja-JP',
  'ko-KR',
  'de-DE',
  'es-ES',
  'fr-FR',
  'pt-BR',
  'ru-RU',
] as const
export type BuiltInLocale = (typeof LOCALES)[number]
/** 区域：内置的，或二开登记的附加语言 */
export type Locale = string
export const DEFAULT_LOCALE: BuiltInLocale = 'en-US'

type Messages = Record<string, unknown>
type Loader = () => Promise<{ default: Messages }>

/** 一种附加语言 */
export interface AdditionalLanguage {
  /** 区域（如 `hi-IN`），不能与内置区域重名 */
  code: string
  /** 语言自己的名字，切换器里显示 */
  name: string
  /** 文案加载器（壳层与各能力包的，可以只翻一部分） */
  loaders: Loader[]
}

// 壳层文案按区域懒加载；各能力包的文案由 registerModuleLocales 以同样的方式登记
const shellLoaders = import.meta.glob<{ default: Messages }>('./langs/*.ts')
const moduleLoaders = new Map<string, Loader[]>()
const additional = new Map<string, AdditionalLanguage>()
const loaded = new Set<string>()

const LOCALE_CODE = /^[a-z]{2,3}-[A-Z]{2}$/

/** 文案缺失时的回调：键与缺它的区域 */
export type MissingTextHandler = (key: string, locale: string) => void

const missingHandlers: MissingTextHandler[] = []

export const i18n = createI18n({
  legacy: false,
  locale: DEFAULT_LOCALE,
  fallbackLocale: DEFAULT_LOCALE,
  messages: {},
  // 运行期才有的文案（插件的）缺了时交给登记的来源补载；返回空即照常回落。设了它 vue-i18n 不再自己提示缺键，开发时照样提示
  missing: (locale, key) => {
    if (import.meta.env.DEV)
      console.warn(`[intlify] Not found '${key}' key in '${locale}' locale messages.`)
    for (const handler of missingHandlers)
      handler(key, locale)
    return undefined
  },
})

/**
 * 登记文案缺失时的回调（插件模块据此补载插件的前端文案）
 * 在渲染里调用：回调里只能发起异步的补载，文案并进来之后组件随之重渲染
 */
export function onMissingText(handler: MissingTextHandler): void {
  missingHandlers.push(handler)
}

function isBuiltIn(value: string): value is BuiltInLocale {
  return LOCALES.includes(value as BuiltInLocale)
}

export function isLocale(value: string | null | undefined): value is Locale {
  return !!value && (isBuiltIn(value) || additional.has(value))
}

/** 登记能力包的文案加载器（`import.meta.glob('./locales/*.ts')` 的结果） */
export function registerModuleLocales(loaders: Record<string, Loader>): void {
  for (const [path, loader] of Object.entries(loaders)) {
    const locale = path.match(/([a-z]{2}-[A-Z]{2})\.ts$/)?.[1]
    if (!locale)
      continue
    const list = moduleLoaders.get(locale) ?? []
    list.push(loader)
    moduleLoaders.set(locale, list)
  }
}

/**
 * 登记一种附加语言
 * 二开放在 `src/languages/<区域>/` 里，启动时由应用登记；只翻一部分也行，缺的键回落 en-US
 */
export function registerLanguage(language: AdditionalLanguage): void {
  if (!LOCALE_CODE.test(language.code))
    throw new Error(`Invalid language code '${language.code}': use the form 'hi-IN'.`)
  if (isBuiltIn(language.code) || additional.has(language.code))
    throw new Error(`Language '${language.code}' is already registered.`)
  additional.set(language.code, language)
}

/** 登记过的附加语言（区域与它自己的名字） */
export function additionalLanguages(): ReadonlyArray<{ code: string, name: string }> {
  return [
    ...additional.values(),
  ].map(({ code, name }) => ({ code, name }))
}

/** 可选的区域：内置的在前，附加语言随后 */
export function availableLocales(): string[] {
  return [
    ...LOCALES,
    ...additional.keys(),
  ]
}

async function load(locale: Locale): Promise<void> {
  if (loaded.has(locale))
    return
  const loaders = additional.get(locale)?.loaders ?? [
    shellLoaders[`./langs/${locale}.ts`],
    ...(moduleLoaders.get(locale) ?? []),
  ].filter(loader => !!loader)
  const parts = await Promise.all(loaders.map(loader => loader()))
  for (const part of parts)
    i18n.global.mergeLocaleMessage(locale, part.default)
  loaded.add(locale)
}

/** 装载并切换区域：壳层与各能力包的文案一次合并进同一实例；附加语言先装上 en-US，缺的键回落到它 */
export async function setLocale(locale: Locale): Promise<void> {
  if (additional.has(locale))
    await load(DEFAULT_LOCALE)
  await load(locale)
  i18n.global.locale.value = locale
  document.documentElement.lang = locale
}

export function setupI18n(app: App): void {
  app.use(i18n)
}

/** 组件树外取文案（store、命令式服务、路由守卫） */
export const { t: $t } = i18n.global
