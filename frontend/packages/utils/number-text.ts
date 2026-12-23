/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

type Translate = (key: string, values?: Record<string, unknown>) => string

/** 十进制数的写法：可带正负号、小数与指数，不收千分位、十六进制与 Infinity */
const DECIMAL_PATTERN = /^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?$/i

/** 后端按 decimal 解析，绝对值到 2 的 96 次方为止 */
const DECIMAL_LIMIT = 2 ** 96

/** 文本能不能当数字存，与后端解析 decimal 同一口径；首尾空白不计 */
export function isDecimalText(text: string): boolean {
  const trimmed = text.trim()
  return DECIMAL_PATTERN.test(trimmed) && Math.abs(Number(trimmed)) <= DECIMAL_LIMIT
}

/**
 * 数字文本的问题：不是十进制数；空白即没填，不校验
 * @param t 翻译
 * @param text 输入框里的文本
 */
export function numberTextProblem(t: Translate, text: string): false | string {
  return text.trim() !== '' && !isDecimalText(text) && t('common.input_problems.number')
}
