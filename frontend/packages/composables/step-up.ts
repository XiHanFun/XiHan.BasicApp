/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ShallowRef } from 'vue'
import type { ApiError } from '~/request'
import { shallowRef } from 'vue'

/**
 * 二次验证的请求与结果
 *
 * 敏感操作回 SECURITY_DENIED_007 时请求层的 onStepUpRequired 钩子调 `requestStepUp`，壳层的验证框读 `useStepUpPrompt` 弹出，
 * 验证通过或取消后经 `settleStepUp` 交回：通过给换发的访问令牌（请求层以它重放原调用），取消给 null（原调用以那个错误结束）
 * 同一时刻只有一个验证框，并发的请求拿到同一个结果
 */

/** 一次二次验证的要求 */
export interface StepUpPrompt {
  /** 要求多少秒内验证过（取自错误详情）；没有为 null */
  maxAge: null | number
}

const current = shallowRef<null | StepUpPrompt>(null)
let settle: ((token: null | string) => void) | null = null
let pending: null | Promise<null | string> = null

/** 当前要显示的验证框；没有为 null */
export function useStepUpPrompt(): Readonly<ShallowRef<null | StepUpPrompt>> {
  return current
}

/** 拉起验证框，等用户验证通过（新访问令牌）或取消（null） */
export function requestStepUp(error: ApiError): Promise<null | string> {
  // 已经有验证框开着就共用它的结果，不再弹第二个
  pending ??= new Promise<null | string>((resolve) => {
    settle = resolve
    const maxAge = error.details?.maxAge
    current.value = {
      maxAge: typeof maxAge === 'number'
        ? maxAge
        : null,
    }
  }).finally(() => {
    // 有了结果就清空，下一次被要求时重新弹框
    pending = null
  })
  return pending
}

/** 验证框交回结果：通过给新访问令牌，取消给 null */
export function settleStepUp(token: null | string): void {
  const done = settle
  settle = null
  current.value = null
  done?.(token)
}
