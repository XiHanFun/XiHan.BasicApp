import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { configureRequest } from '~/request'
import { isDemoReadOnly, setDemoReadOnly } from '~/stores/helpers'
import { DEFAULT_SITE_LOGO, DEFAULT_SITE_NAME, useSiteStore } from '~/stores/site'

interface Call { method: string, url: string }

function respond(body: object): Call[] {
  const calls: Call[] = []
  configureRequest({
    baseUrl: 'https://api.example.test',
    getToken: () => null,
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      calls.push({
        method: init?.method ?? 'GET',
        url: String(url),
      })
      return new Response(JSON.stringify(body), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as typeof fetch,
  })
  return calls
}

function profile(extra: Record<string, unknown> = {}) {
  return {
    name: null,
    subtitle: null,
    description: null,
    logo: null,
    favicon: null,
    copyrightOwner: null,
    copyrightUrl: null,
    copyrightSince: null,
    icp: null,
    icpUrl: null,
    ...extra,
  }
}

beforeEach(() => {
  setActivePinia(createPinia())
  document.head.querySelectorAll('link[rel~="icon"]').forEach(link => link.remove())
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllEnvs()
})

describe('站点设置', () => {
  it('没取到之前用缺省的名称与图标', () => {
    const site = useSiteStore()
    expect([
      site.name,
      site.logo,
      site.favicon,
      site.tenantId,
    ]).toEqual([
      DEFAULT_SITE_NAME,
      DEFAULT_SITE_LOGO,
      DEFAULT_SITE_LOGO,
      null,
    ])
  })

  it('缺省的名称与图标取 .env 的 VITE_APP_TITLE、VITE_APP_LOGO', async () => {
    vi.resetModules()
    vi.stubEnv('VITE_APP_TITLE', 'Contoso Portal')
    vi.stubEnv('VITE_APP_LOGO', '/contoso.svg')
    const mod = await import('~/stores/site')

    expect([mod.DEFAULT_SITE_NAME, mod.DEFAULT_SITE_LOGO]).toEqual(['Contoso Portal', '/contoso.svg'])

    vi.resetModules()
  })

  it.each([
    [
      '站点设置里有',
      'One console',
      'Contoso slogan',
      'One console',
    ],
    [
      '站点设置里没有',
      null,
      'Contoso slogan',
      'Contoso slogan',
    ],
    ['两处都没有', null, '', null],
  ])('登录页的标语与说明，%s', async (_case, own, fallback, expected) => {
    vi.resetModules()
    vi.stubEnv('VITE_APP_SUBTITLE', fallback)
    vi.stubEnv('VITE_APP_DESCRIPTION', fallback)
    const site = (await import('~/stores/site')).useSiteStore()
    // 还没取到站点设置时就用缺省的
    expect([site.subtitle, site.description]).toEqual([fallback || null, fallback || null])

    site.apply({
      profile: profile({ subtitle: own, description: own }),
      tenantId: null,
      demoReadOnly: false,
    })
    expect([site.subtitle, site.description]).toEqual([expected, expected])

    vi.resetModules()
  })

  it.each([
    [
      '域名绑了租户',
      'contoso',
      'fabrikam',
      'contoso',
    ],
    [
      '域名没绑租户',
      null,
      'fabrikam',
      'fabrikam',
    ],
    ['两处都没有', null, '', ''],
  ])('填进租户框的初值，%s', async (_case, bound, fallback, expected) => {
    vi.resetModules()
    vi.stubEnv('VITE_APP_TENANT', fallback)
    const site = (await import('~/stores/site')).useSiteStore()
    // 还没取到站点设置时就用缺省的
    expect(site.loginTenant).toBe(fallback)

    site.apply({
      profile: profile(),
      tenantId: bound,
      demoReadOnly: false,
    })
    expect([site.tenantId, site.loginTenant]).toEqual([bound, expected])

    vi.resetModules()
  })

  it('按当前主机名取，图片地址按接口源补全，浏览器图标随之换上', async () => {
    const calls = respond({
      profile: profile({
        name: 'Contoso Portal',
        subtitle: 'One console',
        logo: { id: 'l-1', url: '/api/site/assets/l-1' },
        copyrightOwner: 'Contoso',
        icp: 'ICP-1',
      }),
      tenantId: 'contoso',
      demoReadOnly: false,
    })
    const site = useSiteStore()
    await site.load()

    expect(calls).toEqual([
      { method: 'GET', url: `https://api.example.test/api/site:resolve?host=${encodeURIComponent(window.location.host)}` },
    ])
    expect([site.name, site.subtitle, site.tenantId]).toEqual(['Contoso Portal', 'One console', 'contoso'])
    expect(site.logo).toBe('https://api.example.test/api/site/assets/l-1')
    // 没传浏览器图标即用 Logo
    expect(site.favicon).toBe(site.logo)
    expect(site.copyright).toEqual({
      owner: 'Contoso',
      url: null,
      years: String(new Date().getFullYear()),
      icp: 'ICP-1',
      icpUrl: null,
    })
    expect(document.head.querySelector<HTMLLinkElement>('link[rel~="icon"]')?.href).toBe('https://api.example.test/api/site/assets/l-1')
  })

  it.each([
    ['没设起始年份', null, '2026'],
    ['起始年份就是今年', '2026', '2026'],
    ['起始年份在往年', '2016', '2016-2026'],
  ])('版权年份：%s', (_case, since, years) => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date(2026, 5, 1))
    const site = useSiteStore()
    site.apply({
      profile: profile({ copyrightOwner: 'Contoso', copyrightSince: since }),
      tenantId: null,
      demoReadOnly: false,
    })

    expect(site.copyright.years).toBe(years)
  })

  it('系统名为空即回到缺省的名称，换了侧再取会替换掉上一份', () => {
    const site = useSiteStore()
    site.apply({
      profile: profile({
        name: 'A',
        favicon: { id: 'f-1', url: 'https://cdn.example.test/f.ico' },
      }),
      tenantId: 'a',
      demoReadOnly: false,
    })
    expect([site.name, site.favicon]).toEqual(['A', 'https://cdn.example.test/f.ico'])

    site.apply({
      profile: profile(),
      tenantId: null,
      demoReadOnly: false,
    })
    expect([site.name, site.logo, site.tenantId]).toEqual([DEFAULT_SITE_NAME, DEFAULT_SITE_LOGO, null])
    expect(document.head.querySelector<HTMLLinkElement>('link[rel~="icon"]')?.getAttribute('href')).toBe(DEFAULT_SITE_LOGO)
  })

  it('只读演示环境：记下标识，并让用户设置只存本机', () => {
    const site = useSiteStore()
    site.apply({
      profile: profile(),
      tenantId: null,
      demoReadOnly: true,
    })
    expect([
      site.demoReadOnly,
      isDemoReadOnly(),
    ]).toEqual([true, true])

    site.apply({
      profile: profile(),
      tenantId: null,
      demoReadOnly: false,
    })
    expect([
      site.demoReadOnly,
      isDemoReadOnly(),
    ]).toEqual([false, false])
    setDemoReadOnly(false)
  })
})
