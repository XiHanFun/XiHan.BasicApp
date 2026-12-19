/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { registerLanguage } from '~/locales'

type Messages = Record<string, unknown>

/**
 * 登记二开放在 `src/languages/<区域>/` 里的附加语言
 * 一种语言一个目录：`language.ts` 默认导出 `{ name }`（语言自己的名字）；`shell.ts` 是壳层文案，`<模块>.ts` 是这个能力包的文案，
 * 形状与 en-US 的同名文件一样，可以只翻一部分（缺的键回落 en-US，scripts/check-i18n.mjs 只核对没有多出来的键）
 * 后端同时要登记语言包并把区域写进 `XiHan:Localization:Locales`
 */
export function registerLanguages(
  metas: Record<string, { default: { name: string } }> = import.meta.glob<{ default: { name: string } }>('/src/languages/*/language.ts', { eager: true }),
  loaders: Record<string, () => Promise<{ default: Messages }>> = import.meta.glob<{ default: Messages }>(['/src/languages/*/*.ts', '!/src/languages/*/language.ts']),
): void {
  for (const [path, meta] of Object.entries(metas)) {
    // 目录名就是区域；同一目录下的其余文件都是这种语言的文案，只登记加载函数，用到时才取
    const folder = path.slice(0, -'language.ts'.length)
    const code = folder.split('/').at(-2)!
    registerLanguage({
      code,
      name: meta.default.name,
      loaders: Object.entries(loaders).filter(([file]) => file.startsWith(folder)).map(([, load]) => load),
    })
  }
}
