import type { Router } from 'vue-router'
import type { Permissions, Session } from '~/stores/auth'
import type { AppContextApis } from '~/types'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { START_LOCATION } from 'vue-router'
import { SESSION_LOCK_CHANGED_EVENT } from '~/composables/session-lock'
import { dialog } from '~/composables/ui-service'
import { destroyAllSignalRConnections } from '~/composables/useSignalR'
import { FAVORITES_KEY, LOCK_STATE_KEY, LOGIN_PATH, TABS_LIST_KEY } from '~/constants'
import { configureRequest } from '~/request'
import { useAccessStore } from '~/stores/access'
import { useAppStore } from '~/stores/app'
import { registerAppContext } from '~/stores/app-context'
import { oauthChallengeUrl, takeIdentitySwitchedMarker, takeOAuthPending, useAuthStore } from '~/stores/auth'
import { useFavoritesStore } from '~/stores/favorites'
import { resetPreferenceBackendSync } from '~/stores/helpers'
import { relaunchApp } from '~/stores/relaunch'
import { useSplitViewStore } from '~/stores/split-view'
import { useTabbarStore } from '~/stores/tabbar'

// 切换上下文 / 身份后整页重建：测试里只核对它被调用
vi.mock('~/stores/relaunch', () => ({
  relaunchApp: vi.fn(),
}))
vi.mock('~/composables/useSignalR', () => ({
  destroyAllSignalRConnections: vi.fn(async () => {}),
}))
vi.mock('~/stores/helpers', async importOriginal => ({
  ...await importOriginal<typeof import('~/stores/helpers')>(),
  resetPreferenceBackendSync: vi.fn(),
}))

/** 本机收藏按账号分开存：某个账号的那份存在哪个键下 */
const favoritesOf = (userId: string) => `${FAVORITES_KEY}:${userId}`

const user = {
  id: 'u-1',
  userName: 'alice',
  displayName: 'Alice',
  email: null,
  phoneNumber: null,
  homeTenantId: 'acme',
  status: 'Active',
  lastLoginAt: null,
  createdAt: '2026-10-28T00:00:00Z',
  createdBy: null,
}

function session(accessToken: string, refreshToken: string) {
  return {
    accessToken,
    accessExpiresAt: '2026-10-28T02:00:00Z',
    refreshToken,
    refreshExpiresAt: '2026-11-04T00:00:00Z',
    sessionId: 's-1',
    tenantId: 'acme',
    mustChangePassword: false,
    user,
  }
}

function json(status: number, body: object, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType },
  })
}

describe('auth store', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    vi.mocked(relaunchApp).mockClear()
    vi.mocked(resetPreferenceBackendSync).mockClear()
  })

  it('logs in anonymously, persists the session, follows the redirect and signs out', async () => {
    const calls: { url: string, authorization?: string }[] = []
    configureRequest({
      baseUrl: '',
      getToken: () => 'stale',
      fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
        calls.push({
          url: String(url),
          authorization: (init!.headers as Record<string, string>).Authorization,
        })
        if (String(url).endsWith('/api/auth:login')) {
          return json(200, {
            token: session('a-1', 'r-1'),
            twoFactor: null,
          })
        }
        return json(200, { sessionId: 's-1', revokedAt: '2026-10-28T01:00:00Z' })
      }) as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        currentRoute: {
          value: { path: '/' },
        },
      } as unknown as Router),
    })
    const store = useAuthStore()
    expect(store.isAuthenticated).toBe(false)

    expect(await store.login({ username: 'alice', password: 'Alice@12345', tenant: 'acme' }, '/settings/configs')).toBeNull()
    expect(replace).toHaveBeenCalledWith('/settings/configs')
    expect(store.isAuthenticated).toBe(true)
    expect(store.accessToken).toBe('a-1')
    expect(store.user?.displayName).toBe('Alice')
    expect(store.tenantId).toBe('acme')
    expect(calls[0]).toEqual({ url: '/api/auth:login', authorization: undefined })
    expect(JSON.parse(localStorage.getItem('xihan.next.session')!)).toMatchObject({ accessToken: 'a-1', refreshToken: 'r-1' })

    await store.logout()
    expect(calls[1]?.url).toBe('/api/auth:logout')
    expect(store.isAuthenticated).toBe(false)
    expect(localStorage.getItem('xihan.next.session')).toBeNull()
  })

  it('returns the two-factor challenge without a session, then finishes with the ticket and code', async () => {
    const bodies: { url: string, body: unknown }[] = []
    configureRequest({
      baseUrl: '',
      getToken: () => null,
      fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
        bodies.push({
          url: String(url),
          body: JSON.parse(String(init!.body)),
        })
        if (String(url).endsWith('/api/auth:login')) {
          return json(200, {
            token: null,
            twoFactor: {
              ticket: 't-1',
              methods: ['Totp'],
              method: 'Totp',
              codeSent: false,
              expiresAt: '2026-10-28T00:10:00Z',
            },
          })
        }
        return json(200, session('a-1', 'r-1'))
      }) as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        currentRoute: {
          value: { path: '/' },
        },
      } as unknown as Router),
    })
    const store = useAuthStore()

    const challenge = await store.login({
      username: ' alice ',
      password: 'Alice@12345',
      captchaId: 'c-1',
      captchaCode: '1234',
    })
    expect(challenge).toEqual({
      requiresTwoFactor: true,
      availableTwoFactorMethods: ['totp'],
      twoFactorMethod: 'totp',
      codeSent: false,
      twoFactorTicket: 't-1',
      token: null,
    })
    expect(bodies[0]?.body).toEqual({
      userName: 'alice',
      password: 'Alice@12345',
      tenant: null,
      captchaId: 'c-1',
      captchaCode: '1234',
    })
    expect(store.isAuthenticated).toBe(false)

    // 第二段：外部回跳地址一律落回首页
    expect(await store.login({
      username: 'alice',
      password: 'Alice@12345',
      twoFactorTicket: 't-1',
      twoFactorMethod: 'totp',
      twoFactorCode: '654321',
    }, '//evil.example')).toBeNull()
    expect(bodies[1]).toEqual({
      url: '/api/auth:verify-two-factor',
      body: {
        ticket: 't-1',
        method: 'Totp',
        code: '654321',
        rememberDevice: false,
      },
    })
    expect(store.accessToken).toBe('a-1')
    expect(replace).toHaveBeenCalledWith('/')
  })

  it('a ticket without a code asks the server to send the email or SMS code, then the code finishes the login', async () => {
    const calls: { url: string, body: unknown, auth: string | null }[] = []
    configureRequest({
      baseUrl: '',
      getToken: () => null,
      fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
        calls.push({
          url: String(url),
          body: JSON.parse(String(init!.body)),
          auth: new Headers(init!.headers).get('Authorization'),
        })
        return String(url).endsWith(':send-two-factor-code')
          ? json(200, { expiresInSeconds: 600 })
          : json(200, session('a-1', 'r-1'))
      }) as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        currentRoute: {
          value: { path: '/' },
        },
      } as unknown as Router),
    })
    const store = useAuthStore()

    // 登录页选好邮箱方式（或点重发）：只发码，回来的挑战标明方式与已发送，票据照旧
    expect(await store.login({
      username: 'alice',
      password: 'Alice@12345',
      twoFactorTicket: 't-1',
      twoFactorMethod: 'email',
    }))
      .toEqual({
        requiresTwoFactor: true,
        twoFactorMethod: 'email',
        codeSent: true,
        twoFactorTicket: 't-1',
        token: null,
      })
    expect(calls[0]).toEqual({
      url: '/api/auth:send-two-factor-code',
      body: { ticket: 't-1', method: 'Email' },
      auth: null,
    })
    expect(store.isAuthenticated).toBe(false)

    expect(await store.login({
      username: 'alice',
      password: 'Alice@12345',
      twoFactorTicket: 't-1',
      twoFactorMethod: 'phone',
      twoFactorCode: '246801',
    })).toBeNull()
    expect(calls[1]).toEqual({
      url: '/api/auth:verify-two-factor',
      body: {
        ticket: 't-1',
        method: 'Phone',
        code: '246801',
        rememberDevice: false,
      },
      auth: null,
    })
    expect(store.accessToken).toBe('a-1')
  })

  it('code login sends channel, trimmed target and tenant anonymously; a token lands like a password login, a two-factor challenge is kept for the login page', async () => {
    const bodies: { url: string, body: unknown, auth: string | null }[] = []
    let twoFactor = false
    configureRequest({
      baseUrl: '',
      getToken: () => null,
      fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
        bodies.push({
          url: String(url),
          body: JSON.parse(String(init!.body)),
          auth: new Headers(init!.headers).get('Authorization'),
        })
        return json(200, twoFactor
          ? {
              token: null,
              twoFactor: {
                ticket: 't-2',
                methods: ['Totp'],
                method: 'Totp',
                codeSent: false,
                expiresAt: '2026-10-28T00:10:00Z',
              },
            }
          : {
              token: session('a-2', 'r-2'),
              twoFactor: null,
            })
      }) as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        currentRoute: {
          value: { path: '/' },
        },
      } as unknown as Router),
    })
    const store = useAuthStore()

    await store.loginByEmailCode({ email: ' ann@example.com ', code: '135790', tenant: ' acme ' }, '/files/library')
    expect(bodies[0]).toEqual({
      url: '/api/auth:login-by-code',
      body: {
        channel: 'Email',
        target: 'ann@example.com',
        code: '135790',
        tenant: 'acme',
      },
      auth: null,
    })
    expect(store.accessToken).toBe('a-2')
    expect(replace).toHaveBeenLastCalledWith('/files/library')

    twoFactor = true
    await store.loginByPhoneCode({ phone: '13800000000', code: '246810' }, '/files/library')
    expect(bodies[1]?.body).toEqual({
      channel: 'Phone',
      target: '13800000000',
      code: '246810',
      tenant: null,
    })
    expect(replace).toHaveBeenLastCalledWith({
      path: '/auth/login',
      query: { redirect: '/files/library' },
    })
    expect(store.takePendingTwoFactor()).toMatchObject({
      requiresTwoFactor: true,
      twoFactorTicket: 't-2',
      availableTwoFactorMethods: ['totp'],
    })
    expect(store.takePendingTwoFactor()).toBeNull()
  })

  it('refreshes once for concurrent callers and rotates the refresh token', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const fetchMock = vi.fn(async (_url: RequestInfo | URL, init?: RequestInit) => {
      expect(JSON.parse(String(init!.body))).toEqual({ refreshToken: 'r-1' })
      expect((init!.headers as Record<string, string>).Authorization).toBeUndefined()
      return json(200, session('a-2', 'r-2'))
    })
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: fetchMock as unknown as typeof fetch,
    })
    const store = useAuthStore()
    expect(store.accessToken).toBe('a-1')

    const [first, second] = await Promise.all([
      store.refresh(),
      store.refresh(),
    ])
    expect(first).toBe('a-2')
    expect(second).toBe('a-2')
    expect(fetchMock).toHaveBeenCalledOnce()
    expect(store.session?.refreshToken).toBe('r-2')
  })

  it('clears the session when the refresh token is rejected', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: (async () => json(403, { code: 'IDENTITY_DENIED_001', status: 403, detail: 'revoked' }, 'application/problem+json')) as unknown as typeof fetch,
    })
    const store = useAuthStore()
    expect(await store.refresh()).toBeNull()
    expect(store.isAuthenticated).toBe(false)
    expect(localStorage.getItem('xihan.next.session')).toBeNull()
  })

  it('takes over a refresh another tab already finished instead of spending the retired token', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const fetchMock = vi.fn()
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: fetchMock as unknown as typeof fetch,
    })
    const store = useAuthStore()
    // 别的标签页已经换过（storage 事件还没到）
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-2', 'r-2')))

    expect(await store.refresh()).toBe('a-2')
    expect(fetchMock).not.toHaveBeenCalled()
    expect(store.session?.refreshToken).toBe('r-2')
    expect(relaunchApp).not.toHaveBeenCalled()
  })

  it('keeps the session the other tab won with when a concurrent refresh loses', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: (async () => {
        // 没有 Web Locks：另一个标签页抢先换成，这边拿到的是作废令牌的拒绝
        localStorage.setItem('xihan.next.session', JSON.stringify(session('a-3', 'r-3')))
        return json(403, { code: 'IDENTITY_DENIED_001', status: 403, detail: 'revoked' }, 'application/problem+json')
      }) as unknown as typeof fetch,
    })
    const store = useAuthStore()

    expect(await store.refresh()).toBe('a-3')
    expect(store.isAuthenticated).toBe(true)
    expect(JSON.parse(localStorage.getItem('xihan.next.session')!)).toMatchObject({ refreshToken: 'r-3' })
  })

  it('refreshes under a cross-tab Web Lock', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const request = vi.fn((_name: string, run: () => Promise<unknown>) => run())
    Object.defineProperty(navigator, 'locks', {
      value: { request },
      configurable: true,
    })
    try {
      configureRequest({
        baseUrl: '',
        getToken: () => 'a-1',
        fetch: (async () => json(200, session('a-2', 'r-2'))) as unknown as typeof fetch,
      })
      expect(await useAuthStore().refresh()).toBe('a-2')
      expect(request).toHaveBeenCalledOnce()
      expect(request.mock.calls[0]?.[0]).toBe('xihan.next.session-refresh')
    }
    finally {
      Reflect.deleteProperty(navigator, 'locks')
    }
  })

  it('uses the token another tab delivered while this one waited for the lock, without rotating again', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    // 排队期间别的标签页换好了，storage 事件先到
    const request = vi.fn((_name: string, run: () => Promise<unknown>) => {
      localStorage.setItem('xihan.next.session', JSON.stringify(session('a-2', 'r-2')))
      window.dispatchEvent(new StorageEvent('storage', {
        key: 'xihan.next.session',
        storageArea: localStorage,
      }))
      return run()
    })
    Object.defineProperty(navigator, 'locks', {
      value: { request },
      configurable: true,
    })
    const fetchMock = vi.fn()
    try {
      configureRequest({
        baseUrl: '',
        getToken: () => 'a-1',
        fetch: fetchMock as unknown as typeof fetch,
      })
      const store = useAuthStore()
      expect(await store.refresh()).toBe('a-2')
      expect(fetchMock).not.toHaveBeenCalled()
      expect(store.session?.refreshToken).toBe('r-2')
    }
    finally {
      Reflect.deleteProperty(navigator, 'locks')
    }
  })

  it('follows sessions written by other tabs: adopts token changes, relaunches on a new context', () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const store = useAuthStore()
    const written = (value: object) => {
      localStorage.setItem('xihan.next.session', JSON.stringify(value))
      window.dispatchEvent(new StorageEvent('storage', { key: 'xihan.next.session', storageArea: localStorage }))
    }

    // 同一会话同一租户：只是续签，原样接过
    written(session('a-2', 'r-2'))
    expect(store.session?.refreshToken).toBe('r-2')
    expect(relaunchApp).not.toHaveBeenCalled()

    // 换了租户：整页重建
    written({
      ...session('a-3', 'r-3'),
      tenantId: 'globex',
    })
    expect(relaunchApp).toHaveBeenCalledOnce()

    // 激活角色等同一会话里的上下文变化靠广播
    window.dispatchEvent(new StorageEvent('storage', { key: 'xihan.next.session-context', storageArea: localStorage }))
    expect(relaunchApp).toHaveBeenCalledTimes(2)
  })

  it('goes to the login page when another tab signs out', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const fetchMock = vi.fn()
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: fetchMock as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        currentRoute: {
          value: { path: '/settings/configs' },
        },
      } as unknown as Router),
    })
    const store = useAuthStore()

    // 退出的广播先到，随后会话被删掉
    window.dispatchEvent(new StorageEvent('storage', { key: 'xihan.next.signed-out', storageArea: localStorage }))
    localStorage.removeItem('xihan.next.session')
    window.dispatchEvent(new StorageEvent('storage', { key: 'xihan.next.session', storageArea: localStorage }))
    expect(store.isAuthenticated).toBe(false)
    await vi.waitFor(() => expect(replace).toHaveBeenCalledWith(LOGIN_PATH))
    // 会话已由那个标签页吊销，这边不再调退出
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('patches profile fields onto the newest stored tokens', () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const store = useAuthStore()
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-2', 'r-2')))

    store.applyUser({
      ...user,
      displayName: 'Alice Liddell',
    } as Session['user'])
    expect(JSON.parse(localStorage.getItem('xihan.next.session')!)).toMatchObject({
      refreshToken: 'r-2',
      user: { displayName: 'Alice Liddell' },
    })
    expect(store.session?.refreshToken).toBe('r-2')

    // 存储里已是别的上下文：本标签页正要整页重建，不把旧会话写回去
    localStorage.setItem('xihan.next.session', JSON.stringify({
      ...session('a-3', 'r-3'),
      tenantId: 'globex',
    }))
    store.markPasswordChanged()
    expect(JSON.parse(localStorage.getItem('xihan.next.session')!)).toMatchObject({ refreshToken: 'r-3', tenantId: 'globex' })
  })

  it('ignores a malformed stored session', () => {
    localStorage.setItem('xihan.next.session', '{"accessToken":1}')
    expect(useAuthStore().isAuthenticated).toBe(false)
  })

  it('switchTenant stores the continued session (new tenant, same sid) and relaunches the app', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const switchTenant = vi.fn(async () => ({
      ...session('a-2', 'r-2'),
      tenantId: 'globex',
      tenantName: 'Globex',
    }))
    registerAppContext({
      apis: {
        tenantApi: {
          switchTenant,
          myAvailableTenants: vi.fn(),
        },
      } as unknown as AppContextApis,
    })
    const store = useAuthStore()

    await store.switchTenant('globex')
    expect(switchTenant).toHaveBeenCalledWith({ tenantId: 'globex' })
    expect(store.tenantId).toBe('globex')
    expect(store.session?.sessionId).toBe('s-1')
    expect(JSON.parse(localStorage.getItem('xihan.next.session')!)).toMatchObject({ accessToken: 'a-2', refreshToken: 'r-2', tenantId: 'globex' })
    expect(relaunchApp).toHaveBeenCalledOnce()
    // 广播给别的标签页，让它们跟着整页重建
    expect(localStorage.getItem('xihan.next.session-context')).not.toBeNull()
    // 切换上下文是同一个人：不留身份切换标记，重建后照常可用本地偏好播种，回写通道也不用关
    expect(takeIdentitySwitchedMarker()).toBe(false)
    expect(resetPreferenceBackendSync).not.toHaveBeenCalled()

    await store.switchTenant(null)
    expect(switchTenant).toHaveBeenLastCalledWith({ tenantId: null })
  })

  it('startImpersonation stores the target session and relaunches; the loading flag stays up until the reload', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const start = vi.fn(async () => ({
      ...session('a-9', 'r-9'),
      sessionId: 's-9',
      tenantId: 'acme',
      impersonatorUserName: 'alice',
      user: { ...user, id: 'u-2', userName: 'bob' },
    }))
    registerAppContext({
      apis: {
        impersonationApi: {
          start,
          stop: vi.fn(),
          tenants: vi.fn(),
          candidates: vi.fn(),
        },
      } as unknown as AppContextApis,
    })
    const store = useAuthStore()

    await store.startImpersonation({ targetUserId: 'u-2', tenantId: 'acme', reason: 'ticket 42' })
    expect(start).toHaveBeenCalledWith({ targetUserId: 'u-2', tenantId: 'acme', reason: 'ticket 42' })
    expect(store.session).toMatchObject({
      sessionId: 's-9',
      impersonatorUserName: 'alice',
      user: { userName: 'bob' },
    })
    expect(relaunchApp).toHaveBeenCalledOnce()
    expect(store.impersonationLoading).toBe(true)
    // 换了身份：重建后的偏好水合不拿本地那份给被模仿者播种；标记取一次即清
    expect(takeIdentitySwitchedMarker()).toBe(true)
    expect(takeIdentitySwitchedMarker()).toBe(false)
    // 偏好属于人：上一身份还没发出去的回写不带着新令牌写进新身份
    expect(resetPreferenceBackendSync).toHaveBeenCalledOnce()
    // 重建前的重复点击不再发请求
    await store.startImpersonation({ targetUserId: 'u-3' })
    expect(start).toHaveBeenCalledOnce()
  })

  it('stopImpersonation failure releases the loading flag, keeps the session and rethrows', async () => {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const stop = vi.fn(async () => {
      throw new Error('IDENTITY_VALIDATION_006')
    })
    registerAppContext({
      apis: {
        impersonationApi: {
          start: vi.fn(),
          stop,
          tenants: vi.fn(),
          candidates: vi.fn(),
        },
      } as unknown as AppContextApis,
    })
    const store = useAuthStore()

    await expect(store.stopImpersonation()).rejects.toThrow('IDENTITY_VALIDATION_006')
    expect(store.impersonationLoading).toBe(false)
    expect(store.accessToken).toBe('a-1')
    expect(relaunchApp).not.toHaveBeenCalled()
    expect(takeIdentitySwitchedMarker()).toBe(false)
  })
})

describe('刷新令牌后的权限与菜单', () => {
  /** 一份权限：每个权限码配一个同名的菜单页 */
  function granted(...codes: string[]): Permissions {
    return {
      permissions: codes,
      roles: [],
      menus: codes.map(code => ({
        code,
        kind: 'Page',
        route: `/${code}`,
        component: `${code}/index`,
        titleKey: code,
        children: [],
      })),
      pages: [],
      isPlatform: false,
    } as unknown as Permissions
  }

  /** 拦在半路的响应：由用例决定何时回来 */
  function deferred(): { promise: Promise<Response>, resolve: (response: Response) => void } {
    let resolve!: (response: Response) => void
    const promise = new Promise<Response>((done) => {
      resolve = done
    })
    return { promise, resolve }
  }

  const rejected = (status: number, code: string) => json(status, { code, status, detail: code }, 'application/problem+json')

  /**
   * 已登录、权限已装载的 store，请求层按应用入口接好未认证钩子
   * 记下每次取权限带的令牌与换令牌的次数
   */
  function signedIn(respond: { refresh: () => Response, permissions: () => Promise<Response> | Response }) {
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    const store = useAuthStore()
    store.permissions = granted('jobs.read', 'jobs.create')
    const bearers: (string | undefined)[] = []
    const refreshes = vi.fn()
    configureRequest({
      baseUrl: '',
      getToken: () => store.accessToken,
      hooks: {
        onUnauthenticated: () => store.refresh(),
      },
      fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
        if (String(url).endsWith('/api/auth:refresh')) {
          refreshes()
          return respond.refresh()
        }
        expect(String(url)).toBe('/api/auth:permissions')
        bearers.push((init!.headers as Record<string, string>).Authorization)
        return respond.permissions()
      }) as unknown as typeof fetch,
    })
    return { store, bearers, refreshes }
  }

  const menuCodes = () => useAuthStore().menus.map(node => node.code)

  let consoleError: ReturnType<typeof vi.spyOn>

  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    sessionStorage.clear()
    consoleError = vi.spyOn(console, 'error').mockImplementation(() => {})
  })

  afterEach(() => {
    consoleError.mockRestore()
  })

  it('取到之前沿用手里这份，取到后换成最新的；菜单路由留到下次导航由守卫重装', async () => {
    const pending = deferred()
    const { store, bearers } = signedIn({
      refresh: () => json(200, session('a-2', 'r-2')),
      permissions: () => pending.promise,
    })
    const access = useAccessStore()
    expect(access.isRoutesLoaded).toBe(true)

    expect(await store.refresh()).toBe('a-2')
    // 新的还没回来：菜单与按钮都在
    expect(menuCodes()).toEqual(['jobs.read', 'jobs.create'])
    expect(store.can('jobs.create')).toBe(true)
    // 重取带的是新令牌
    expect(bearers).toEqual(['Bearer a-2'])

    pending.resolve(json(200, granted('jobs.read', 'jobs.export')))
    await vi.waitFor(() => expect(menuCodes()).toEqual(['jobs.read', 'jobs.export']))
    expect(store.can('jobs.create')).toBe(false)
    expect(store.can('jobs.export')).toBe(true)

    // 这里只换了数据，新菜单的路由还没装：守卫下次导航照常装载，装完才算好
    expect(access.isRoutesLoaded).toBe(false)
    configureRequest({
      baseUrl: '',
      getToken: () => store.accessToken,
      fetch: (async () => json(200, granted('jobs.read'))) as unknown as typeof fetch,
    })
    await store.loadPermissions()
    expect(access.isRoutesLoaded).toBe(true)
    expect(menuCodes()).toEqual(['jobs.read'])
  })

  it('还没装载过权限时不抢着取，留给路由守卫', async () => {
    const { store, bearers } = signedIn({
      refresh: () => json(200, session('a-2', 'r-2')),
      permissions: () => json(200, granted('jobs.read')),
    })
    store.permissions = null

    expect(await store.refresh()).toBe('a-2')
    expect(bearers).toEqual([])
    expect(store.permissions).toBeNull()
  })

  it('重取失败：沿用手里这份并报出错误，下次导航再取', async () => {
    const { store } = signedIn({
      refresh: () => json(200, session('a-2', 'r-2')),
      permissions: () => rejected(500, 'KERNEL_UNEXPECTED_000'),
    })

    await store.refresh()
    await vi.waitFor(() => expect(consoleError).toHaveBeenCalledOnce())
    expect(menuCodes()).toEqual(['jobs.read', 'jobs.create'])
    expect(store.can('jobs.create')).toBe(true)
    expect(useAccessStore().isRoutesLoaded).toBe(false)
  })

  it('权限接口一直回 401：重取只多换一次令牌就停，不循环', async () => {
    let round = 1
    const { store, bearers, refreshes } = signedIn({
      refresh: () => {
        round += 1
        return json(200, session(`a-${round}`, `r-${round}`))
      },
      permissions: () => rejected(401, 'SECURITY_DENIED_001'),
    })

    await store.refresh()
    await vi.waitFor(() => expect(consoleError).toHaveBeenCalledOnce())
    expect(refreshes).toHaveBeenCalledTimes(2)
    expect(bearers).toEqual(['Bearer a-2', 'Bearer a-3'])
    expect(menuCodes()).toEqual(['jobs.read', 'jobs.create'])
  })

  it('换回来的是别的租户：旧权限当场清掉，换成新上下文的', async () => {
    const pending = deferred()
    const { store } = signedIn({
      refresh: () => json(200, {
        ...session('a-2', 'r-2'),
        tenantId: 'globex',
      }),
      permissions: () => pending.promise,
    })

    await store.refresh()
    expect(store.permissions).toBeNull()
    expect(menuCodes()).toEqual([])

    pending.resolve(json(200, granted('reports.read')))
    await vi.waitFor(() => expect(menuCodes()).toEqual(['reports.read']))
  })

  it('等重取时会话换成了别人：晚到的那份丢掉，不给下一个人看', async () => {
    const pending = deferred()
    const { store } = signedIn({
      refresh: () => json(200, session('a-2', 'r-2')),
      permissions: () => pending.promise,
    })
    await store.refresh()

    // 上一个人的会话没了，另一个人登录进来
    store.clear()
    expect(store.permissions).toBeNull()
    store.session = {
      ...session('b-1', 'rb-1'),
      sessionId: 's-2',
      user: { ...user, id: 'u-2' },
    } as Session
    pending.resolve(json(200, granted('jobs.read')))
    // 等响应走完整条链路再看，确认没有写进来
    await new Promise(resolve => setTimeout(resolve, 0))
    await new Promise(resolve => setTimeout(resolve, 0))
    expect(store.permissions).toBeNull()
  })

  it('刷新令牌也换不回：会话与权限一起清掉，回到未登录', async () => {
    const { store, bearers } = signedIn({
      refresh: () => rejected(403, 'IDENTITY_DENIED_001'),
      permissions: () => json(200, granted('jobs.read')),
    })

    expect(await store.refresh()).toBeNull()
    expect(store.isAuthenticated).toBe(false)
    expect(store.permissions).toBeNull()
    expect(menuCodes()).toEqual([])
    expect(bearers).toEqual([])
  })
})

describe('模仿登录换身份时的收藏夹', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    sessionStorage.clear()
    // 同步开关由偏好注册表读，建一个新的让它指到这次的 store
    useAppStore()
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    registerAppContext({
      apis: {
        impersonationApi: {
          start: vi.fn(async () => ({
            ...session('b-1', 'r-2'),
            sessionId: 's-2',
            user: {
              ...user,
              id: 'u-2',
            },
          })),
        },
      } as unknown as AppContextApis,
    })
    useFavoritesStore().add({ key: '/ai/providers', title: 'x', path: '/ai/providers' })
  })

  it('开着收藏夹同步：本机那份随身份一起换掉，不会存进对方的账号', async () => {
    expect(localStorage.getItem(favoritesOf('u-1'))).not.toBeNull()

    await useAuthStore().startImpersonation({ targetUserId: 'u-2', reason: 'r' })

    expect(localStorage.getItem(favoritesOf('u-1'))).toBeNull()
  })

  it('关着收藏夹同步：本机那份是唯一的副本，留在自己名下，模仿的身份看不到', async () => {
    useAppStore().setFavoritesSyncEnabled(false)

    await useAuthStore().startImpersonation({ targetUserId: 'u-2', reason: 'r' })

    expect(localStorage.getItem(favoritesOf('u-1'))).not.toBeNull()
    expect(useFavoritesStore().favorites).toEqual([])
  })
})

describe('退出登录的本地清理', () => {
  let replace: ReturnType<typeof vi.fn>
  let order: string[]

  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    sessionStorage.clear()
    order = []
    vi.mocked(resetPreferenceBackendSync).mockClear()
    vi.mocked(destroyAllSignalRConnections).mockClear()
    vi.mocked(destroyAllSignalRConnections).mockImplementation(async () => {
      order.push('hub')
    })
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: (async () => {
        order.push('api')
        return json(200, { sessionId: 's-1', revokedAt: '2026-10-28T01:00:00Z' })
      }) as unknown as typeof fetch,
    })
    replace = vi.fn(async () => {
      order.push('route')
    })
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        currentRoute: {
          value: { path: '/ai/providers' },
        },
      } as unknown as Router),
    })
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
  })

  it('先断开实时连接再吊销会话，最后回登录页；标签栏清空（固定的也不留）', async () => {
    const tabbar = useTabbarStore()
    tabbar.ensureTab({
      key: '/ai/providers',
      title: 'x',
      path: '/ai/providers',
      closable: true,
    })
    tabbar.togglePin('/ai/providers')
    const store = useAuthStore()

    await store.logout()

    expect(order).toEqual(['hub', 'api', 'route'])
    expect(replace).toHaveBeenCalledWith(LOGIN_PATH)
    expect(store.isAuthenticated).toBe(false)
    expect(store.permissions).toBeNull()
    expect(tabbar.tabs).toEqual([])
    expect(sessionStorage.getItem(TABS_LIST_KEY)).toBeNull()
  })

  it('分屏、会话级存储、锁屏标记与偏好回写通道一起清掉，遮罩当场收到变更', async () => {
    const split = useSplitViewStore()
    split.open('/ai/providers', '/ai/prompts')
    sessionStorage.setItem('xihan.next.oauth-pending', '{}')
    sessionStorage.setItem('any-other-key', '1')
    localStorage.setItem(LOCK_STATE_KEY, '1')
    const lockChanged = vi.fn()
    window.addEventListener(SESSION_LOCK_CHANGED_EVENT, lockChanged)

    await useAuthStore().logout()
    window.removeEventListener(SESSION_LOCK_CHANGED_EVENT, lockChanged)

    expect(split.active).toBe(false)
    expect(sessionStorage.length).toBe(0)
    expect(localStorage.getItem(LOCK_STATE_KEY)).toBeNull()
    expect(lockChanged).toHaveBeenCalledOnce()
    expect(resetPreferenceBackendSync).toHaveBeenCalledOnce()
  })

  it('收藏夹一起清掉：下一个登录的人看不到上一个人的收藏', async () => {
    const favorites = useFavoritesStore()
    favorites.add({ key: '/ai/providers', title: 'x', path: '/ai/providers' })
    expect(localStorage.getItem(favoritesOf('u-1'))).not.toBeNull()

    await useAuthStore().logout()

    expect(favorites.favorites).toEqual([])
    expect(localStorage.getItem(favoritesOf('u-1'))).toBeNull()
  })

  it('关着收藏夹同步：本机那份是唯一的副本，退出后再登录还在', async () => {
    useAppStore().setFavoritesSyncEnabled(false)
    const favorites = useFavoritesStore()
    favorites.add({ key: '/ai/providers', title: 'x', path: '/ai/providers' })

    await useAuthStore().logout()

    expect(favorites.favorites.map(item => item.path)).toEqual(['/ai/providers'])
    expect(localStorage.getItem(favoritesOf('u-1'))).not.toBeNull()
  })

  it('停用或注销自己的账号：会话已作废不再请求吊销，标签页清空；关着同步的本机收藏也一起清，别的标签页收到退出', async () => {
    useAppStore().setFavoritesSyncEnabled(false)
    const favorites = useFavoritesStore()
    favorites.add({ key: '/ai/providers', title: 'x', path: '/ai/providers' })
    const tabbar = useTabbarStore()
    tabbar.ensureTab({
      key: '/ai/providers',
      title: 'x',
      path: '/ai/providers',
      closable: true,
    })
    const store = useAuthStore()

    await store.leaveAccount()

    expect(order).toEqual(['hub', 'route'])
    expect(store.isAuthenticated).toBe(false)
    expect(tabbar.tabs).toEqual([])
    expect(localStorage.getItem(favoritesOf('u-1'))).toBeNull()
    expect(localStorage.getItem('xihan.next.signed-out')).not.toBeNull()
    // 服务端推来的下线提示随整页重建收起
    expect(relaunchApp).toHaveBeenCalledOnce()
  })

  it('模仿之后权限没装载成就退出：身份切换标记留给下一次水合，不拿上一身份的偏好播种', async () => {
    sessionStorage.setItem('xihan.next.identity-switched', '1')

    await useAuthStore().logout()

    expect(takeIdentitySwitchedMarker()).toBe(true)
  })

  it('会话已经没了（刷新失败之后从锁屏退出）：不调接口，本地照样清', async () => {
    localStorage.removeItem('xihan.next.session')
    localStorage.setItem(LOCK_STATE_KEY, '1')
    const tabbar = useTabbarStore()
    tabbar.ensureTab({
      key: '/ai/providers',
      title: 'x',
      path: '/ai/providers',
      closable: true,
    })

    await useAuthStore().logout()

    expect(order).toEqual(['hub', 'route'])
    expect(tabbar.tabs).toEqual([])
    expect(localStorage.getItem(LOCK_STATE_KEY)).toBeNull()
  })

  it('断开实时连接或吊销失败都不挡退出', async () => {
    vi.mocked(destroyAllSignalRConnections).mockRejectedValueOnce(new Error('hub down'))
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: (async () => json(500, { code: 'X' })) as unknown as typeof fetch,
    })
    const store = useAuthStore()

    await store.logout()

    expect(store.isAuthenticated).toBe(false)
    expect(replace).toHaveBeenCalledWith(LOGIN_PATH)
  })

  it('已经在登录页不再跳；路由走不通时整页跳到登录页', async () => {
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        currentRoute: {
          value: { path: LOGIN_PATH },
        },
      } as unknown as Router),
    })
    await useAuthStore().logout()
    expect(replace).not.toHaveBeenCalled()

    const descriptor = Object.getOwnPropertyDescriptor(window, 'location')
    const assign = vi.fn()
    Object.defineProperty(window, 'location', {
      configurable: true,
      writable: true,
      value: { assign },
    })
    const failing = vi.fn(async () => {
      throw new Error('navigation failed')
    })
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace: failing,
        currentRoute: {
          value: { path: '/' },
        },
      } as unknown as Router),
    })
    await useAuthStore().logout()
    if (descriptor)
      Object.defineProperty(window, 'location', descriptor)
    expect(assign).toHaveBeenCalledOnce()
    expect(String(assign.mock.calls[0]![0])).toContain(LOGIN_PATH)
  })
})

describe('第三方登录与绑定', () => {
  let locationDescriptor: PropertyDescriptor | undefined
  let assign: ReturnType<typeof vi.fn>

  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    sessionStorage.clear()
    configureRequest({ baseUrl: '' })
    // 发起是整页跳转：换掉 window.location，只记下跳去的地址
    locationDescriptor = Object.getOwnPropertyDescriptor(window, 'location')
    assign = vi.fn()
    Object.defineProperty(window, 'location', {
      configurable: true,
      writable: true,
      value: { assign },
    })
  })

  afterEach(() => {
    if (locationDescriptor)
      Object.defineProperty(window, 'location', locationDescriptor)
  })

  it('登录整页跳到 challenge 端点，带上注册地租户；回跳地址随发起记录带回来，记录取一次即清', () => {
    useAuthStore().startOAuthLogin({ name: 'GitHub', displayName: 'GitHub', type: 'github' }, { tenant: ' acme ', redirect: '/oauth/authorize?client_id=c' })
    expect(assign).toHaveBeenCalledWith('/api/oauth/GitHub/challenge?mode=login&tenant=acme')
    expect(takeOAuthPending()).toMatchObject({ mode: 'login', provider: 'github', redirect: '/oauth/authorize?client_id=c' })
    expect(takeOAuthPending()).toBeNull()
  })

  it('平台账号（租户留空）不带 tenant；名称按路径段编码，接口源取请求层的 baseUrl', () => {
    useAuthStore().startOAuthLogin({ name: 'corp sso', displayName: 'SSO', type: 'wecom' }, { tenant: '  ' })
    expect(assign).toHaveBeenCalledWith('/api/oauth/corp%20sso/challenge?mode=login')
    configureRequest({ baseUrl: 'https://api.example' })
    expect(oauthChallengeUrl('github')).toBe('https://api.example/api/oauth/github/challenge?mode=login')
  })

  it('绑定先领本人的绑定意图，整页跳去后端给的地址（接口源取请求层的 baseUrl），发起记录标明用途；领不到即不跳、不留记录', async () => {
    const beginOAuthBindApi = vi.fn().mockResolvedValue('/api/oauth/wecom/challenge?mode=bind&intent=i-1')
    registerAppContext({
      apis: { beginOAuthBindApi } as unknown as AppContextApis,
    })
    configureRequest({ baseUrl: 'https://api.example' })
    await useAuthStore().startOAuthBind('WeCom')
    expect(beginOAuthBindApi).toHaveBeenCalledWith('WeCom')
    expect(assign).toHaveBeenCalledWith('https://api.example/api/oauth/wecom/challenge?mode=bind&intent=i-1')
    expect(takeOAuthPending()).toMatchObject({ mode: 'bind', provider: 'wecom' })

    assign.mockClear()
    beginOAuthBindApi.mockRejectedValue(new Error('denied'))
    await expect(useAuthStore().startOAuthBind('wecom')).rejects.toThrow('denied')
    expect(assign).not.toHaveBeenCalled()
    expect(takeOAuthPending()).toBeNull()
  })

  it('发起记录过期（超过后端 state 的 10 分钟）或被改坏即作废', () => {
    sessionStorage.setItem('xihan.next.oauth-pending', JSON.stringify({ mode: 'login', provider: 'github', startedAt: Date.now() - 11 * 60 * 1000 }))
    expect(takeOAuthPending()).toBeNull()
    sessionStorage.setItem('xihan.next.oauth-pending', JSON.stringify({
      mode: 'admin',
      provider: 'github',
      startedAt: Date.now(),
    }))
    expect(takeOAuthPending()).toBeNull()
    sessionStorage.setItem('xihan.next.oauth-pending', '{')
    expect(takeOAuthPending()).toBeNull()
  })

  it('回调票据经 auth.external-login 匿名换令牌，与密码登录同样存会话、跳回跳地址', async () => {
    const calls: { url: string, body: unknown, authorization?: string }[] = []
    configureRequest({
      baseUrl: '',
      getToken: () => 'stale',
      fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
        calls.push({
          url: String(url),
          body: JSON.parse(String(init!.body)),
          authorization: (init!.headers as Record<string, string>).Authorization,
        })
        return json(200, {
          token: session('a-1', 'r-1'),
          twoFactor: null,
        })
      }) as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({ replace } as unknown as Router),
    })
    const store = useAuthStore()

    await store.handleOAuthCallback('x-1', '/settings/configs')
    expect(calls).toEqual([
      {
        url: '/api/auth:external-login',
        body: { ticket: 'x-1' },
        authorization: undefined,
      },
    ])
    expect(store.accessToken).toBe('a-1')
    expect(replace).toHaveBeenCalledWith('/settings/configs')
    expect(store.loginLoading).toBe(false)
    expect(store.takePendingTwoFactor()).toBeNull()
  })

  it('账号开了双因素：不存会话，记下挑战带着回跳地址回登录页；登录页取走挑战后第二段照常凭票据验证', async () => {
    const bodies: { url: string, body: unknown }[] = []
    configureRequest({
      baseUrl: '',
      getToken: () => null,
      fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
        bodies.push({
          url: String(url),
          body: JSON.parse(String(init!.body)),
        })
        if (String(url).endsWith('/api/auth:external-login')) {
          return json(200, {
            token: null,
            twoFactor: {
              ticket: 't-1',
              methods: ['Totp'],
              method: 'Totp',
              codeSent: false,
              expiresAt: '2026-10-28T00:10:00Z',
              rememberDeviceDays: 30,
            },
          })
        }
        return json(200, session('a-1', 'r-1'))
      }) as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({ replace } as unknown as Router),
    })
    const store = useAuthStore()

    await store.handleOAuthCallback('x-1', '/oauth/authorize?client_id=c')
    expect(store.isAuthenticated).toBe(false)
    expect(store.loginLoading).toBe(false)
    expect(replace).toHaveBeenCalledWith({
      path: '/auth/login',
      query: { redirect: '/oauth/authorize?client_id=c' },
    })
    expect(store.takePendingTwoFactor()).toEqual({
      requiresTwoFactor: true,
      availableTwoFactorMethods: ['totp'],
      twoFactorMethod: 'totp',
      codeSent: false,
      twoFactorTicket: 't-1',
      rememberDeviceDays: 30,
      token: null,
    })
    expect(store.takePendingTwoFactor()).toBeNull()

    // 登录页的验证阶段走的就是密码登录的第二段，勾了「记住这台设备」即一并带上
    expect(await store.login({
      username: '',
      password: '',
      twoFactorTicket: 't-1',
      twoFactorMethod: 'totp',
      twoFactorCode: '654321',
      rememberDevice: true,
    }, '/oauth/authorize?client_id=c')).toBeNull()
    expect(bodies[1]).toEqual({
      url: '/api/auth:verify-two-factor',
      body: {
        ticket: 't-1',
        method: 'Totp',
        code: '654321',
        rememberDevice: true,
      },
    })
    expect(store.accessToken).toBe('a-1')
  })

  it('站外回跳地址不带回登录页；换票据失败原样抛给回调页并放开加载态', async () => {
    configureRequest({
      baseUrl: '',
      getToken: () => null,
      fetch: (async () => json(200, {
        token: null,
        twoFactor: {
          ticket: 't-1',
          methods: ['Totp'],
          method: 'Totp',
          codeSent: false,
          expiresAt: '2026-10-28T00:10:00Z',
        },
      })) as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({ replace } as unknown as Router),
    })
    const store = useAuthStore()
    await store.handleOAuthCallback('x-1', '//evil.example')
    expect(replace).toHaveBeenCalledWith({ path: '/auth/login', query: {} })

    configureRequest({
      baseUrl: '',
      getToken: () => null,
      fetch: (async () => json(403, { code: 'IDENTITY_DENIED_015', status: 403, detail: 'not bound' }, 'application/problem+json')) as unknown as typeof fetch,
    })
    await expect(store.handleOAuthCallback('x-2')).rejects.toMatchObject({ code: 'IDENTITY_DENIED_015', detail: 'not bound' })
    expect(store.loginLoading).toBe(false)
    expect(store.isAuthenticated).toBe(false)
  })
})

describe('会话过期或被强制下线：标签页留给本人，换人才清', () => {
  const TAB = {
    key: '/ai/providers',
    title: 'x',
    path: '/ai/providers',
    closable: true,
  }
  let replace: ReturnType<typeof vi.fn>
  let route: { path: string, fullPath: string, query: Record<string, string> }
  /** 「会话已失效」的说明：弹出后一直开着，closeNotice 才关 */
  const notice = vi.fn<typeof dialog.info>()
  let closeNotice: () => void

  /** 登录成功拿到的会话（新的会话 ID），缺省是同一个人 */
  function signedIn(userId = 'u-1') {
    return {
      ...session('n-1', 'nr-1'),
      sessionId: 's-2',
      user: {
        ...user,
        id: userId,
      },
    }
  }

  /** 用密码登录，后端回这份会话 */
  async function login(next: ReturnType<typeof signedIn>, redirect?: string): Promise<void> {
    configureRequest({
      baseUrl: '',
      getToken: () => null,
      fetch: (async () => json(200, { token: next, twoFactor: null })) as unknown as typeof fetch,
    })
    await useAuthStore().login({ username: 'x', password: 'y' }, redirect)
  }

  /** 别的标签页写了某个键 */
  function elsewhere(key: string): void {
    window.dispatchEvent(new StorageEvent('storage', { key, storageArea: localStorage }))
  }

  /** 别的标签页清掉了会话 */
  function lostElsewhere(): void {
    localStorage.removeItem('xihan.next.session')
    elsewhere('xihan.next.session')
  }

  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    sessionStorage.clear()
    vi.mocked(relaunchApp).mockClear()
    route = { path: '/ai/providers', fullPath: '/ai/providers?page=2', query: {} }
    notice.mockReset().mockImplementation(() => new Promise((resolve) => {
      closeNotice = resolve
    }))
    vi.spyOn(dialog, 'info').mockImplementation(notice)
    // 跳到登录页后当前路由跟着变
    replace = vi.fn(async (to: string | { path: string, query: { redirect: string } }) => {
      route = typeof to === 'string'
        ? { path: to, fullPath: to, query: {} }
        : { path: to.path, fullPath: to.path, query: to.query }
    })
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        get currentRoute() {
          return { value: route }
        },
      } as unknown as Router),
    })
    localStorage.setItem('xihan.next.session', JSON.stringify(session('a-1', 'r-1')))
    useAppStore()
    useTabbarStore().ensureTab(TAB)
    useSplitViewStore().open('/ai/providers', '/ai/prompts')
    useFavoritesStore().add({ key: '/ai/providers', title: 'x', path: '/ai/providers' })
  })

  it('回登录页带上当前地址；同一个人再登录，标签页、分屏与收藏都在，回到原来的页面', async () => {
    const store = useAuthStore()
    await store.expire()

    expect(store.isAuthenticated).toBe(false)
    expect(replace).toHaveBeenCalledWith({
      path: LOGIN_PATH,
      query: { redirect: '/ai/providers?page=2' },
    })
    expect(useTabbarStore().tabs).toHaveLength(1)

    await login(signedIn(), '/ai/providers?page=2')

    expect(useTabbarStore().tabs).toHaveLength(1)
    expect(useSplitViewStore().active).toBe(true)
    expect(useFavoritesStore().favorites).toHaveLength(1)
    expect(replace).toHaveBeenLastCalledWith('/ai/providers?page=2')
  })

  it('换了别人登录：上一个人的标签页、分屏与收藏按退出清掉，从首页开始，不去上一个人的页面', async () => {
    await useAuthStore().expire()

    await login(signedIn('u-2'), '/ai/providers?page=2')

    expect(useAuthStore().user?.id).toBe('u-2')
    expect(JSON.parse(localStorage.getItem('xihan.next.session')!)).toMatchObject({
      user: { id: 'u-2' },
    })
    expect(useTabbarStore().tabs).toEqual([])
    expect(sessionStorage.getItem(TABS_LIST_KEY)).toBeNull()
    expect(useSplitViewStore().active).toBe(false)
    expect(localStorage.getItem(favoritesOf('u-1'))).toBeNull()
    expect(useFavoritesStore().favorites).toEqual([])
    expect(replace).toHaveBeenLastCalledWith('/')
  })

  it('刷新令牌换不回会话：记得是谁的，停在登录页刷新过页面后换人登录照样清', async () => {
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: (async () => json(403, { code: 'IDENTITY_DENIED_001', status: 403, detail: 'revoked' }, 'application/problem+json')) as unknown as typeof fetch,
    })
    expect(await useAuthStore().refresh()).toBeNull()

    // 刷新页面：内存里的 store 全部重建，标签页从会话级存储还原
    setActivePinia(createPinia())
    useAppStore()
    expect(useTabbarStore().tabs).toHaveLength(1)
    await login(signedIn('u-2'))

    expect(useTabbarStore().tabs).toEqual([])
    expect(localStorage.getItem(favoritesOf('u-1'))).toBeNull()
  })

  it('主动退出之后再登录：没有上一个人的记录，照常去要去的页面', async () => {
    configureRequest({
      baseUrl: '',
      getToken: () => 'a-1',
      fetch: (async () => json(200, { sessionId: 's-1' })) as unknown as typeof fetch,
    })
    await useAuthStore().logout()
    expect(useTabbarStore().tabs).toEqual([])

    await login(signedIn('u-2'), '/settings/configs')

    expect(replace).toHaveBeenLastCalledWith('/settings/configs')
  })

  it('首次导航还没落定就失效：不抢着跳，由路由守卫带着真正要去的地址回登录页', async () => {
    registerAppContext({
      getRouter: () => Promise.resolve({
        replace,
        currentRoute: { value: START_LOCATION },
      } as unknown as Router),
    })

    await useAuthStore().expire()

    expect(useAuthStore().isAuthenticated).toBe(false)
    expect(replace).not.toHaveBeenCalled()
  })

  it('别的标签页先发现过期：本标签页留在原页说明原因，确认后回登录页，标签页留着；同一个人在那边登录，这边接过会话回到原来的页面', async () => {
    const store = useAuthStore()
    lostElsewhere()

    expect(store.isAuthenticated).toBe(false)
    expect(notice).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({
      title: '会话已失效',
      content: '登录状态已失效，请重新登录',
    }))
    expect(replace).not.toHaveBeenCalled()

    closeNotice()
    await vi.waitFor(() => expect(replace).toHaveBeenCalledWith({
      path: LOGIN_PATH,
      query: { redirect: '/ai/providers?page=2' },
    }))
    expect(useTabbarStore().tabs).toHaveLength(1)

    localStorage.setItem('xihan.next.session', JSON.stringify(signedIn()))
    elsewhere('xihan.next.session')

    await vi.waitFor(() => expect(replace).toHaveBeenLastCalledWith('/ai/providers?page=2'))
    expect(store.accessToken).toBe('n-1')
    expect(useTabbarStore().tabs).toHaveLength(1)
    expect(relaunchApp).not.toHaveBeenCalled()
  })

  it('被强制下线：会话当场清掉，说明收到的原因，确认后带着当前地址回登录页', async () => {
    const store = useAuthStore()
    store.forceOffline('管理员下线')

    expect(store.isAuthenticated).toBe(false)
    expect(localStorage.getItem('xihan.next.session')).toBeNull()
    expect(notice).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({
      title: '会话已失效',
      content: '管理员下线',
    }))
    expect(replace).not.toHaveBeenCalled()

    closeNotice()
    await vi.waitFor(() => expect(replace).toHaveBeenCalledWith({
      path: LOGIN_PATH,
      query: { redirect: '/ai/providers?page=2' },
    }))
    expect(useTabbarStore().tabs).toHaveLength(1)
  })

  it('下线推送没带原因：说明账号已在其他设备登录', () => {
    useAuthStore().forceOffline(null)

    expect(notice).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({
      content: '您的账号已在其他设备登录，当前会话已下线',
    }))
  })

  it('别的标签页先收到下线推送：本标签页说明同一个原因，自己的推送随后才到也只说明一次', () => {
    const first = useAuthStore()
    // 另一个标签页：同一份存储，各有各的 store
    setActivePinia(createPinia())
    const second = useAuthStore()

    first.forceOffline('管理员下线')
    expect(notice).toHaveBeenCalledOnce()
    elsewhere('xihan.next.session')

    expect(second.isAuthenticated).toBe(false)
    expect(notice).toHaveBeenCalledTimes(2)
    expect(notice).toHaveBeenLastCalledWith(expect.objectContaining({ content: '管理员下线' }))

    second.forceOffline('管理员下线')
    expect(notice).toHaveBeenCalledTimes(2)
  })

  it('上一个会话的下线原因不用到这一个会话上', () => {
    useAuthStore().forceOffline('管理员下线')

    localStorage.setItem('xihan.next.session', JSON.stringify(signedIn()))
    setActivePinia(createPinia())
    useAuthStore()
    lostElsewhere()

    expect(notice).toHaveBeenLastCalledWith(expect.objectContaining({ content: '登录状态已失效，请重新登录' }))
  })

  it('说明开着时同一个人已在别的标签页重新登录：确认只收起说明，不动新的会话', async () => {
    const store = useAuthStore()
    lostElsewhere()
    // 后台请求撞上未认证，说明还开着就先回了登录页
    await store.expire()
    localStorage.setItem('xihan.next.session', JSON.stringify(signedIn()))
    elsewhere('xihan.next.session')
    await vi.waitFor(() => expect(replace).toHaveBeenLastCalledWith('/ai/providers?page=2'))
    replace.mockClear()

    closeNotice()
    await new Promise(resolve => setTimeout(resolve))

    expect(store.accessToken).toBe('n-1')
    expect(localStorage.getItem('xihan.next.session')).not.toBeNull()
    expect(replace).not.toHaveBeenCalled()
  })

  it('别处主动退出：本标签页直接回登录页，不弹说明', async () => {
    useAuthStore()
    // 退出的广播先到，随后会话被删掉
    elsewhere('xihan.next.signed-out')
    lostElsewhere()

    await vi.waitFor(() => expect(replace).toHaveBeenCalledWith(LOGIN_PATH))
    expect(notice).not.toHaveBeenCalled()
    expect(relaunchApp).not.toHaveBeenCalled()
  })

  it('停用账号时下线推送先到、退出的广播后到：整页重建收起说明，不留在登录页上', async () => {
    useAuthStore().forceOffline(null)
    elsewhere('xihan.next.signed-out')

    await vi.waitFor(() => expect(relaunchApp).toHaveBeenCalledOnce())
    expect(replace).toHaveBeenCalledWith(LOGIN_PATH)
    expect(useTabbarStore().tabs).toEqual([])
  })

  it('过期后别人在另一个标签页登录：本标签页清掉上一个人的再整页重建，不动刚登录的会话', async () => {
    await useAuthStore().expire()

    localStorage.setItem('xihan.next.session', JSON.stringify(signedIn('u-2')))
    elsewhere('xihan.next.session')

    expect(relaunchApp).toHaveBeenCalledOnce()
    expect(useTabbarStore().tabs).toEqual([])
    expect(useSplitViewStore().active).toBe(false)
    expect(JSON.parse(localStorage.getItem('xihan.next.session')!)).toMatchObject({
      user: { id: 'u-2' },
    })
  })

  it('过期停在登录页时，别处主动退出：本标签页留着的也清掉', async () => {
    await useAuthStore().expire()

    elsewhere('xihan.next.signed-out')

    await vi.waitFor(() => expect(useTabbarStore().tabs).toEqual([]))
    // 退出过就没有上一个人了，再登录照常去要去的页面
    await login(signedIn('u-2'), '/settings/configs')
    expect(replace).toHaveBeenLastCalledWith('/settings/configs')
  })
})
