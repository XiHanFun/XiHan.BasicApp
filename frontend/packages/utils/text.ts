/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 选填的文本提交前去掉首尾空白，没填或全是空白即 null
 * 后端的可选字段以 null 表示没填，不收空串
 */
export function blankToNull(value: null | string | undefined): null | string {
  return value?.trim() || null
}

/** 空值显示成短横，其余转成文字；0 与 false 不算空 */
export function orDash(value: unknown): string {
  return value === null || value === undefined || value === ''
    ? '-'
    : String(value)
}

/**
 * 给用户看的失败原因，不带错误码与类型前缀
 * 后端返回的错误（ApiError）message 就是本地化好的说明；没有可说的为空串，调用方用 `||` 接兜底文案
 */
export function errorText(error: unknown): string {
  if (typeof error !== 'object' || error === null)
    return String(error ?? '')
  // 对象只认 message：直接转文字会显示成 [object Object]
  const { message } = error as { message?: unknown }
  return typeof message === 'string'
    ? message
    : ''
}
