/**
 * 报表取数回调（data-provider.ts 的 createReportDataSource）的单元测试
 *
 * 锁定：同一数据集、同一组参数（不论先后）只取一次，并发的相同请求共用一次调用；clear() 之后重新取；
 * 失败不缓存；等着的调用方都放弃了才取消请求本身，只有一方放弃时别人照样拿到结果
 */
import type { DatasetRequest } from '@xihan-report/core'
import type { ReportDatasetQuery } from '~/reporting'
import { describe, expect, it, vi } from 'vitest'
import { createReportDataSource } from '~/reporting'

function request(dataset: string, parameters: DatasetRequest['parameters'] = {}): DatasetRequest {
  return {
    dataset,
    parameters,
    filter: null,
    sort: [],
    limit: null,
    query: null,
  } as unknown as DatasetRequest
}

function deferred<T>() {
  let resolve!: (value: T) => void
  let reject!: (reason: unknown) => void
  const promise = new Promise<T>((ok, fail) => {
    resolve = ok
    reject = fail
  })
  return { promise, resolve, reject }
}

function rows(value: number) {
  return {
    rows: [
      { value },
    ],
    total: 1,
  }
}

describe('createReportDataSource', () => {
  it('同一数据集与参数只取一次，参数先后不影响命中；按数据集编码与参数调后端', async () => {
    const query = vi.fn<ReportDatasetQuery>(async () => rows(1))
    const { provider } = createReportDataSource(query)
    const signal = new AbortController().signal

    const first = await provider(request('identity.users', { a: 1, b: 2 }), { signal } as never)
    const second = await provider(request('identity.users', { b: 2, a: 1 }), { signal } as never)

    expect(query).toHaveBeenCalledTimes(1)
    expect(query.mock.calls[0]?.[0]).toEqual({
      datasetCode: 'identity.users',
      parameters: { a: 1, b: 2 },
    })
    expect(first).toEqual({
      kind: 'rows',
      rows: [
        { value: 1 },
      ],
    })
    expect(second).toEqual(first)
  })

  it('参数或数据集不同时各取各的', async () => {
    const query = vi.fn<ReportDatasetQuery>(async () => rows(1))
    const { provider } = createReportDataSource(query)
    const signal = new AbortController().signal

    await provider(request('identity.users', { a: 1 }), { signal } as never)
    await provider(request('identity.users', { a: 2 }), { signal } as never)
    await provider(request('auditing.login-logs', { a: 1 }), { signal } as never)

    expect(query).toHaveBeenCalledTimes(3)
  })

  it('并发的相同请求共用一次调用', async () => {
    const pending = deferred<ReturnType<typeof rows>>()
    const query = vi.fn<ReportDatasetQuery>(() => pending.promise)
    const { provider } = createReportDataSource(query)
    const signal = new AbortController().signal

    const a = provider(request('identity.users'), { signal } as never)
    const b = provider(request('identity.users'), { signal } as never)
    pending.resolve(rows(7))

    await expect(a).resolves.toEqual({
      kind: 'rows',
      rows: [
        { value: 7 },
      ],
    })
    await expect(b).resolves.toEqual({
      kind: 'rows',
      rows: [
        { value: 7 },
      ],
    })
    expect(query).toHaveBeenCalledTimes(1)
  })

  it('clear() 之后重新取', async () => {
    const query = vi.fn<ReportDatasetQuery>(async () => rows(1))
    const source = createReportDataSource(query)
    const signal = new AbortController().signal

    await source.provider(request('identity.users'), { signal } as never)
    source.clear()
    await source.provider(request('identity.users'), { signal } as never)

    expect(query).toHaveBeenCalledTimes(2)
  })

  it('失败不缓存：下一次重新取', async () => {
    const query = vi.fn<ReportDatasetQuery>()
      .mockRejectedValueOnce(new Error('denied'))
      .mockResolvedValueOnce(rows(2))
    const { provider } = createReportDataSource(query)
    const signal = new AbortController().signal

    await expect(provider(request('identity.users'), { signal } as never)).rejects.toThrow('denied')
    await expect(provider(request('identity.users'), { signal } as never)).resolves.toEqual({
      kind: 'rows',
      rows: [
        { value: 2 },
      ],
    })
    expect(query).toHaveBeenCalledTimes(2)
  })

  it('只有一方放弃时请求照常进行，另一方拿到结果', async () => {
    const pending = deferred<ReturnType<typeof rows>>()
    let callSignal: AbortSignal | undefined
    const query = vi.fn<ReportDatasetQuery>((_request, signal) => {
      callSignal = signal
      return pending.promise
    })
    const { provider } = createReportDataSource(query)
    const leaving = new AbortController()
    const staying = new AbortController()

    const left = provider(request('identity.users'), { signal: leaving.signal } as never)
    const kept = provider(request('identity.users'), { signal: staying.signal } as never)
    leaving.abort()
    pending.resolve(rows(3))

    await expect(left).rejects.toBeDefined()
    await expect(kept).resolves.toEqual({
      kind: 'rows',
      rows: [
        { value: 3 },
      ],
    })
    expect(callSignal?.aborted).toBe(false)
  })

  it('等着的都放弃了即取消请求，且不缓存', async () => {
    const pending = deferred<ReturnType<typeof rows>>()
    let callSignal: AbortSignal | undefined
    const query = vi.fn<ReportDatasetQuery>((_request, signal) => {
      callSignal = signal
      return pending.promise
    })
    const { provider } = createReportDataSource(query)
    const caller = new AbortController()

    const result = provider(request('identity.users'), { signal: caller.signal } as never)
    caller.abort()

    await expect(result).rejects.toBeDefined()
    expect(callSignal?.aborted).toBe(true)

    query.mockResolvedValueOnce(rows(4))
    await expect(provider(request('identity.users'), { signal: new AbortController().signal } as never))
      .resolves
      .toEqual({
        kind: 'rows',
        rows: [
          { value: 4 },
        ],
      })
    expect(query).toHaveBeenCalledTimes(2)
  })

  it('调用方的 signal 已经取消时直接拒绝', async () => {
    const query = vi.fn<ReportDatasetQuery>(async () => rows(1))
    const { provider } = createReportDataSource(query)
    const caller = new AbortController()
    caller.abort()

    await expect(provider(request('identity.users'), { signal: caller.signal } as never)).rejects.toBeDefined()
  })
})
