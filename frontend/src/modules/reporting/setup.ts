/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { registerModuleLocales } from '~/locales'

/**
 * 登记本模块文案
 * 页面由后端菜单下发（BasicApp:Modules:Reporting:Enabled 关掉即不下发），登记无副作用；查看器与设计器首次用到时才加载
 */
export default function setup(): void {
  registerModuleLocales(import.meta.glob<{ default: Record<string, unknown> }>('./locales/*.ts'))
}
