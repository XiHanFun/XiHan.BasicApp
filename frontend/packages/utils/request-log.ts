/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { FrontendRequestLog } from '~/types'
import { readonly, ref } from 'vue'

const MAX_REQUEST_LOG_COUNT = 300
const requestLogs = ref<FrontendRequestLog[]>([])

/** 记一条请求日志，新的在前，超出上限丢掉最早的 */
export function appendRequestLog(log: FrontendRequestLog) {
  requestLogs.value = [log, ...requestLogs.value].slice(0, MAX_REQUEST_LOG_COUNT)
}

/** 按请求号更新一条日志，找不到就不动 */
export function updateRequestLog(requestId: string, patch: Partial<FrontendRequestLog>) {
  requestLogs.value = requestLogs.value.map(log =>
    log.requestId === requestId
      ? {
          ...log,
          ...patch,
        }
      : log,
  )
}

/** 清空请求日志 */
export function clearRequestLogs() {
  requestLogs.value = []
}

/** 只读的请求日志列表 */
export function useRequestLogs() {
  return readonly(requestLogs)
}
