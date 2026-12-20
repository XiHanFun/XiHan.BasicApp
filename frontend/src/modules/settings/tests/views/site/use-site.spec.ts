import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { useSiteSettings } from '@/modules/settings/views/site/use-site'
import { configureRequest, uploadForm } from '~/request'

// 上传走 XMLHttpRequest，jsdom 里发不出去：只换掉这一个函数
vi.mock('~/request', async importOriginal => ({
  ...await importOriginal<typeof import('~/request')>(),
  uploadForm: vi.fn(),
}))

interface Call { method: string, url: string, body: unknown }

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

const tenantSide = {
  isPlatform: false,
  own: profile({
    name: 'Contoso',
    logo: { id: 'l-1', url: '/api/site/assets/l-1' },
  }),
  inherited: profile({ name: 'Acme Cloud', copyrightOwner: 'Acme' }),
}

/** 记下请求；站点设置的接口都回 current() 当时给的那份 */
function record(current: () => typeof tenantSide = () => tenantSide): Call[] {
  const calls: Call[] = []
  configureRequest({
    baseUrl: '',
    getToken: () => 't',
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      const call = {
        method: init?.method ?? 'GET',
        url: String(url),
        body: init?.body
          ? JSON.parse(String(init.body))
          : undefined,
      }
      calls.push(call)
      const body = call.url.startsWith('/api/site:resolve')
        ? { profile: current().own, tenantId: null, demoReadOnly: false }
        : current()
      return new Response(JSON.stringify(body), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as typeof fetch,
  })
  return calls
}

beforeEach(() => {
  setActivePinia(createPinia())
})

describe('站点设置页', () => {
  it('租户侧：自己的值进表单，没设的字段用沿用的平台值做占位', async () => {
    record()
    const editor = useSiteSettings()
    await editor.load()
    expect(editor.form.name).toBe('Contoso')
    expect(editor.form.copyrightOwner).toBe('')
    expect(editor.inherited('copyrightOwner')).toBe('Acme')
  })

  it('保存整体覆盖：空串发 null，图片原样带回现在的，存好后刷新壳层的站点设置', async () => {
    const calls = record()
    const editor = useSiteSettings()
    await editor.load()
    editor.form.subtitle = '  Hello  '
    editor.form.name = ''
    await editor.save()
    expect(calls.map(c => `${c.method} ${c.url.split('?')[0]}`)).toEqual(['GET /api/site', 'PUT /api/site', 'GET /api/site:resolve'])
    expect(calls[1]!.body).toEqual({
      name: null,
      subtitle: 'Hello',
      description: null,
      copyrightOwner: null,
      copyrightUrl: null,
      copyrightSince: null,
      icp: null,
      icpUrl: null,
      logo: 'l-1',
      favicon: null,
    })
  })

  it('去掉一张图片只改这一张，文字按上次保存的交回', async () => {
    const calls = record()
    const editor = useSiteSettings()
    await editor.load()
    editor.form.name = '还没保存的改动'
    await editor.remove('logo')
    expect(calls[1]).toMatchObject({ method: 'PUT', url: '/api/site' })
    expect(calls[1]!.body).toMatchObject({ name: 'Contoso', logo: null })
  })

  it('传图、去掉图片只换图片：表单里没保存的文字留着', async () => {
    let current = tenantSide
    const calls = record(() => current)
    const editor = useSiteSettings()
    await editor.load()
    editor.form.name = '还没保存的改动'
    current = {
      ...tenantSide,
      own: {
        ...tenantSide.own,
        favicon: { id: 'f-1', url: '/api/site/assets/f-1' } as never,
      },
    }
    vi.mocked(uploadForm).mockResolvedValue(current)
    await editor.upload('favicon', new File(['x'], 'icon.png', { type: 'image/png' }))
    expect(editor.settings.value?.own.favicon?.id).toBe('f-1')
    expect(editor.form.name).toBe('还没保存的改动')

    await editor.remove('logo')
    expect(editor.form.name).toBe('还没保存的改动')
    // 再保存：文字交没保存的改动，图片带回刚换上的
    await editor.save()
    expect(calls.filter(call => call.method === 'PUT').at(-1)?.body).toMatchObject({ name: '还没保存的改动', favicon: 'f-1' })
  })

  it('保存被后端拒绝时带着后端文案抛出，由页面提示；表单里填的不丢', async () => {
    record()
    const editor = useSiteSettings()
    await editor.load()
    configureRequest({
      baseUrl: '',
      getToken: () => 't',
      fetch: (async () => new Response(JSON.stringify({
        code: 'KERNEL_VALIDATION_000',
        status: 400,
        detail: '链接须是 http 或 https',
        traceId: 'x',
        errors: {
          copyrightUrl: ['bad link'],
        },
      }), {
        status: 400,
        headers: { 'Content-Type': 'application/problem+json' },
      })) as typeof fetch,
    })
    editor.form.copyrightUrl = 'ftp://example.com'
    await expect(editor.save()).rejects.toThrow('链接须是 http 或 https')
    expect(editor.saving.value).toBe(false)
    expect(editor.form.copyrightUrl).toBe('ftp://example.com')
  })
})
