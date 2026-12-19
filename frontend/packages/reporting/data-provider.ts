/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表的取数回调
 * 职责：把查看器、设计器算出的取数请求交给后端 report-datasets.query，按调用方的身份、权限、租户与数据范围取明细行；
 * 筛选、排序、分组与聚合由报表核心在浏览器里算，所以同一数据集、同一组参数只取一次，联动与卡片筛选变了不再取
 */
import type { DatasetData, ParameterValues } from '@xihan-report/core'
import type { ReportDataProvider } from '@xihan-report/runtime'
import type { RequestOf, ResponseOf } from '~/contracts'
import { reportDatasets } from '~/contracts'

type QueryRequest = RequestOf<'report-datasets.query'>
type QueryResponse = ResponseOf<'report-datasets.query'>

/** 取一个数据集的明细行；signal 由缓存管：等着它的调用方都放弃了才取消 */
export type ReportDatasetQuery = (request: QueryRequest, signal: AbortSignal) => Promise<QueryResponse>

/** 带缓存的取数回调 */
export interface ReportDataSource {
  /** 交给查看器或设计器的 dataProvider */
  readonly provider: ReportDataProvider
  /** 丢掉已取的数据：定时刷新与手动刷新前调用，之后的请求重新取 */
  clear: () => void
}

interface Entry {
  promise: Promise<QueryResponse>
  controller: AbortController
  waiting: number
}

/** 参数按名字排序后写成键：同一组取值不论先后都命中同一份 */
function keyOf(dataset: string, parameters: ParameterValues): string {
  const sorted = Object.keys(parameters).sort().map(name => [name, parameters[name]])
  return JSON.stringify([dataset, sorted])
}

/** 取消的原因：调用方给了就用它的，没给用标准的 AbortError */
function abortError(signal: AbortSignal): unknown {
  return signal.reason ?? new DOMException('Report data request was aborted.', 'AbortError')
}

/** 等一份共用的取数，自己的 signal 取消时先退出；最后一个等的人退出时取消请求本身 */
function wait(entry: Entry, signal: AbortSignal, release: () => void): Promise<QueryResponse> {
  if (signal.aborted)
    return Promise.reject(abortError(signal))
  entry.waiting += 1
  return new Promise<QueryResponse>((resolve, reject) => {
    let settled = false
    // 监听经它撤下：结果先到时不再等调用方的取消
    const listening = new AbortController()
    /** 退出等待；取到、失败或取消都走这里，只算一次 */
    const leave = (): void => {
      if (settled)
        return
      settled = true
      listening.abort()
      entry.waiting -= 1
    }
    /** 调用方取消：自己先退出，再没别人等就连请求一起取消并从缓存拿掉 */
    const onAbort = (): void => {
      leave()
      if (entry.waiting === 0) {
        entry.controller.abort(abortError(signal))
        release()
      }
      reject(abortError(signal))
    }
    signal.addEventListener('abort', onAbort, { once: true, signal: listening.signal })
    entry.promise.then(
      (value) => {
        leave()
        resolve(value)
      },
      (error: unknown) => {
        leave()
        reject(error)
      },
    )
  })
}

/**
 * 建一个带缓存的取数回调：按数据集与参数缓存明细行，并发的相同请求共用一次调用，失败与取消不缓存
 * @param query 取数调用；缺省调后端 report-datasets.query
 */
export function createReportDataSource(query?: ReportDatasetQuery): ReportDataSource {
  const call: ReportDatasetQuery = query ?? ((request, signal) => reportDatasets.query(request, { signal }))
  let entries = new Map<string, Entry>()

  /** 取一个数据集的明细行：缓存里有就一起等，没有才发请求 */
  const provider: ReportDataProvider = async (request, { signal }): Promise<DatasetData> => {
    const key = keyOf(request.dataset, request.parameters)
    // clear() 会换一张新表；记住当前这张，收尾只动它
    const owner = entries
    let entry = owner.get(key)
    if (!entry) {
      const controller = new AbortController()
      const created: Entry = {
        controller,
        waiting: 0,
        promise: call({
          datasetCode: request.dataset,
          parameters: { ...request.parameters } as QueryRequest['parameters'],
        }, controller.signal),
      }
      // 失败不留在缓存里，下次重新取
      created.promise.catch(() => {
        if (owner.get(key) === created)
          owner.delete(key)
      })
      owner.set(key, created)
      entry = created
    }
    const current = entry
    // 等结果；没人再等而取消的请求也从缓存里拿掉
    const response = await wait(current, signal, () => {
      if (owner.get(key) === current)
        owner.delete(key)
    })
    return { kind: 'rows', rows: response.rows }
  }

  return {
    provider,
    clear: () => {
      entries = new Map()
    },
  }
}
