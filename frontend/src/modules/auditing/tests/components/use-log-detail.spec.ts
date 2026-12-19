/**
 * use-log-detail.ts：日志详情抽屉
 *
 * 锁定：先用列表行垫上，详情回来整份换掉；连点两行只认最后一次，前一次的结果与失败都不作数
 */
import { flushPromises } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import { useLogDetail } from '@/modules/auditing/components/use-log-detail'
import { toast } from '~/composables'

vi.mock('~/composables', () => ({
  toast: {
    danger: vi.fn(),
  },
}))

/** 每条详情由用例决定什么时候回来 */
function setup() {
  const pending = new Map<string, { resolve: (detail: object) => void, reject: (error: Error) => void }>()
  const detail = useLogDetail<{ id: string }>(id => new Promise<object>((resolve, reject) => {
    pending.set(id, { resolve, reject })
  }), () => '加载失败')
  return { detail, pending }
}

describe('useLogDetail', () => {
  it('先垫列表行，详情回来整份换掉', async () => {
    const { detail, pending } = setup()
    void detail.open({ id: 'a' })
    expect(detail.record.value).toEqual({ id: 'a' })
    expect(detail.loading.value).toBe(true)

    pending.get('a')!.resolve({ id: 'a', full: true })
    await flushPromises()
    expect(detail.record.value).toEqual({ id: 'a', full: true })
    expect(detail.loading.value).toBe(false)
  })

  it('连点两行：先点的后回来也不覆盖，加载态等后点的那条', async () => {
    const { detail, pending } = setup()
    void detail.open({ id: 'a' })
    void detail.open({ id: 'b' })

    pending.get('a')!.resolve({ id: 'a', full: true })
    await flushPromises()
    expect(detail.record.value).toEqual({ id: 'b' })
    expect(detail.loading.value).toBe(true)

    pending.get('b')!.resolve({ id: 'b', full: true })
    await flushPromises()
    expect(detail.record.value).toEqual({ id: 'b', full: true })
    expect(detail.loading.value).toBe(false)
  })

  it('作废的那次失败不提示，眼前这条失败才提示并留着列表行', async () => {
    const { detail, pending } = setup()
    void detail.open({ id: 'a' })
    void detail.open({ id: 'b' })

    pending.get('a')!.reject(new Error('a'))
    await flushPromises()
    expect(toast.danger).not.toHaveBeenCalled()

    pending.get('b')!.reject(new Error('b'))
    await flushPromises()
    expect(toast.danger).toHaveBeenCalledExactlyOnceWith('加载失败')
    expect(detail.record.value).toEqual({ id: 'b' })
  })
})
