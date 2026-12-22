import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { setLocale } from '~/locales'
import { runWithToast, toastLoadFailed } from '../action-toast'

const toast = vi.hoisted(() => ({
  success: vi.fn(),
  danger: vi.fn(),
}))
vi.mock('../ui-service', () => ({ toast }))

beforeAll(async () => {
  await setLocale('zh-CN')
})

beforeEach(() => {
  vi.clearAllMocks()
})

describe('runWithToast', () => {
  it('成功先提示再收尾', async () => {
    const done = vi.fn()
    await runWithToast('delete', async () => undefined, done)

    expect(toast.success).toHaveBeenCalledExactlyOnceWith('删除成功')
    expect(done).toHaveBeenCalledOnce()
    expect(toast.danger).not.toHaveBeenCalled()
  })

  it('返回 false 表示没有提交，不提示也不收尾', async () => {
    const done = vi.fn()
    await runWithToast('save', async () => false, done)

    expect(toast.success).not.toHaveBeenCalled()
    expect(toast.danger).not.toHaveBeenCalled()
    expect(done).not.toHaveBeenCalled()
  })

  it('失败提示原因且不收尾，没有原因就用这种操作的通用提示', async () => {
    const done = vi.fn()
    await runWithToast('status', () => Promise.reject(new Error('内建的不能停用')), done)
    await runWithToast('status', () => Promise.reject(Object.assign(new Error('无'), { message: '' })), done)

    const messages = toast.danger.mock.calls.map(([message]) => message as string)
    expect(messages[0]).toBe('内建的不能停用')
    expect(messages[1]).toBeTruthy()
    expect(messages[1]).not.toContain('common.')
    expect(done).not.toHaveBeenCalled()
  })
})

describe('toastLoadFailed', () => {
  it('有原因提示原因，没有就用通用的加载失败', () => {
    toastLoadFailed(new Error('没有权限'))
    toastLoadFailed(undefined)

    expect(toast.danger.mock.calls[0]?.[0]).toBe('没有权限')
    expect(toast.danger.mock.calls[1]?.[0]).not.toContain('common.')
  })
})
