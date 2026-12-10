/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/** 演示件的语气色 */
export type DemoTone = 'brand' | 'danger' | 'info' | 'success' | 'warning'

/** 代码里的一段：种类（关键字、类型、字符串、函数、数字、注释，空串即普通）与文字 */
export type CodeToken = readonly ['' | 'com' | 'fn' | 'kw' | 'num' | 'str' | 'type', string]

/** 一行代码 */
export type CodeLine = readonly CodeToken[]
