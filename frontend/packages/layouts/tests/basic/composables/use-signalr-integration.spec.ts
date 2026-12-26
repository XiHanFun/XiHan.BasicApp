/**
 * useSignalRIntegration 的用户设置推送与强制下线
 * 锁定：其它设备改了页面设置（scene=Page）推过来，按页面码与分区分发给已打开的页面；本端自己的回显忽略；
 * 被强制下线弹窗说明原因，确认后按登录失效回登录页，不走注销（标签页留给本人）；下线的是别的会话不管；
 * 会话先被别的标签页清掉、推送后到的，只说明一次
 */
import type { Router } from 'vue-router'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { subscribeRemotePageSetting } from '~/components/schema'
import { dialog } from '~/composables'
import { LOGIN_PATH, USER_SETTING_CLIENT_ID } from '~/constants'
import { RealtimeMethods } from '~/contracts'
import { useAppStore, useAuthStore } from '~/stores'
import { registerAppContext } from '~/stores/app-context'

const handlers = new Map<string, (payload: unknown) => void>()

const replace = vi.fn(async () => {})

/** 会话 s-1 的登录态，令牌的 sid 声明同它一致 */
const SESSION = {
  accessToken: `x.${btoa(JSON.stringify({ sid: 's-1' }))}.x`,
  accessExpiresAt: '2026-10-28T02:00:00Z',
  refreshToken: 'r-1',
  refreshExpiresAt: '2026-11-04T00:00:00Z',
  sessionId: 's-1',
  tenantId: 'acme',
  mustChangePassword: false,
  user: { id: 'u-1', userName: 'alice' },
}

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))
vi.mock('~/composables', async importOriginal => ({
  ...await importOriginal<typeof import('~/composables')>(),
  useSignalR: () => ({
    connected: ref(true),
    on: (method: string, handler: (payload: unknown) => void) => handlers.set(method, handler),
    start: () => Promise.resolve(),
    stop: () => {},
    destroy: () => Promise.resolve(),
  }),
}))

registerAppContext({
  getRouter: () => Promise.resolve({
    replace,
    currentRoute: {
      value: { path: '/ai/providers', fullPath: '/ai/providers?page=2' },
    },
  } as unknown as Router),
  apis: {
    userSettingApi: {
      get: () => Promise.resolve({ scene: 1, settingKey: '' }),
      save: () => Promise.resolve({ scene: 1, settingKey: '' }),
    },
  } as never,
})

async function mountIntegration() {
  vi.stubEnv('VITE_REALTIME_HUB', '/hubs/notification')
  const { useSignalRIntegration } = await import('~/layouts/basic/composables/use-signalr-integration')
  mount(defineComponent({
    setup() {
      useSignalRIntegration()
      return () => h('div')
    },
  }))
  await nextTick()
  const handler = handlers.get(RealtimeMethods.UserSettingChanged)
  expect(handler).toBeTypeOf('function')
  return handler!
}

beforeEach(() => {
  handlers.clear()
  replace.mockClear()
  localStorage.setItem('xihan.next.session', JSON.stringify(SESSION))
  setActivePinia(createPinia())
  useAppStore().tableSyncEnabled = true
})

describe('强制下线', () => {
  it('弹窗说明原因，确认后按登录失效回登录页，不走注销', async () => {
    await mountIntegration()
    let confirm!: () => void
    const info = vi.spyOn(dialog, 'info').mockReturnValue(new Promise((resolve) => {
      confirm = resolve
    }))
    const logout = vi.spyOn(useAuthStore(), 'logout').mockResolvedValue()

    handlers.get(RealtimeMethods.ForceLogout)!({
      reason: '管理员下线',
      targetSessionIds: ['s-1'],
    })
    expect(info).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ content: '管理员下线' }))
    expect(useAuthStore().isAuthenticated).toBe(false)
    expect(replace).not.toHaveBeenCalled()

    confirm()
    await vi.waitFor(() => expect(replace).toHaveBeenCalledWith({
      path: LOGIN_PATH,
      query: { redirect: '/ai/providers?page=2' },
    }))
    expect(logout).not.toHaveBeenCalled()
  })

  it('下线的是别的会话：不弹说明，会话照旧', async () => {
    await mountIntegration()
    const info = vi.spyOn(dialog, 'info').mockResolvedValue()

    handlers.get(RealtimeMethods.ForceLogout)!({
      reason: null,
      targetSessionIds: ['s-2'],
    })

    expect(info).not.toHaveBeenCalled()
    expect(useAuthStore().isAuthenticated).toBe(true)
  })

  it('会话先被别的标签页清掉，自己的推送后到：说明只弹一次', async () => {
    await mountIntegration()
    const info = vi.spyOn(dialog, 'info').mockReturnValue(new Promise(() => {}))
    localStorage.removeItem('xihan.next.session')
    window.dispatchEvent(new StorageEvent('storage', { key: 'xihan.next.session', storageArea: localStorage }))
    expect(info).toHaveBeenCalledOnce()

    handlers.get(RealtimeMethods.ForceLogout)!({
      reason: null,
      targetSessionIds: ['s-1'],
    })

    expect(info).toHaveBeenCalledOnce()
  })
})

describe('页面设置推送', () => {
  it('其它设备保存的列设置分发给这一页的 table 分区', async () => {
    const push = await mountIntegration()
    const received: unknown[] = []
    const unsubscribe = subscribeRemotePageSetting('identity:users', 'table', value => received.push(value))

    push({
      scene: 'Page',
      settingKey: 'identity:users',
      settingValue: JSON.stringify({
        table: {
          hidden: ['email'],
        },
      }),
      sourceClientId: 'other-tab',
    })
    unsubscribe()

    expect(received).toStrictEqual([
      {
        hidden: ['email'],
      },
    ])
  })

  it('本端自己保存的回显不再应用', async () => {
    const push = await mountIntegration()
    const received: unknown[] = []
    const unsubscribe = subscribeRemotePageSetting('identity:roles', 'table', value => received.push(value))

    push({
      scene: 'Page',
      settingKey: 'identity:roles',
      settingValue: JSON.stringify({
        table: {
          hidden: ['code'],
        },
      }),
      sourceClientId: USER_SETTING_CLIENT_ID,
    })
    unsubscribe()

    expect(received).toStrictEqual([])
  })
})
