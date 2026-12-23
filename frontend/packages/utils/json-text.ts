/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

type Translate = (key: string, values?: Record<string, unknown>) => string

/** JSON 最外层要求的形状：不限、对象或数组 */
export type JsonShape = 'any' | 'array' | 'object'

/**
 * JSON 文本的问题：先看是不是合法 JSON，再看最外层是不是要的那一种；空白即没填，不校验
 * @param t 翻译
 * @param text 输入框里的文本
 * @param shape 最外层要求的形状，缺省不限
 */
export function jsonTextProblem(t: Translate, text: string, shape: JsonShape = 'any'): false | string {
  if (text.trim() === '')
    return false
  let parsed: unknown
  try {
    parsed = JSON.parse(text)
  }
  catch {
    return t('common.input_problems.json')
  }
  if (shape === 'array')
    return !Array.isArray(parsed) && t('common.input_problems.json_array')
  // null 与数组的 typeof 也是 object，要另外排除
  const isObject = typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)
  return shape === 'object' && !isObject && t('common.input_problems.json_object')
}
