/**
 * 验证码登录两页（code-login.vue 手机、email-login.vue 邮箱）：
 * 发码、输满提交，登录后回到地址上的回跳页（站外地址不认）
 */
import type { Component } from 'vue'
import type { Router } from 'vue-router'
import type { AppContextApis } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import { toast } from '~/composables'
import { CODE_LOGIN_PATH, EMAIL_LOGIN_PATH } from '~/constants'
import { i18n } from '~/locales'
import { configureRequest } from '~/request'
import { registerAppContext, useSiteStore } from '~/stores'
import { DEFAULT_SITE_TENANT } from '~/stores/site'
import CodeLogin from '~/views/_core/authentication/code-login.vue'
import EmailLogin from '~/views/_core/authentication/email-login.vue'

const t = (key: string) => i18n.global.t(key)

const sendPhoneLoginCodeApi = vi.fn()
const sendEmailLoginCodeApi = vi.fn()
const replace = vi.fn()
/** 登录请求的地址与请求体 */
const calls: { url: string, body: unknown }[] = []

const TOKEN = {
  accessToken: 'a-1',
  accessExpiresAt: '2026-10-28T02:00:00Z',
  refreshToken: 'r-1',
  refreshExpiresAt: '2026-11-04T00:00:00Z',
  sessionId: 's-1',
  tenantId: null,
  mustChangePassword: false,
  user: { id: 'u-1', userName: 'alice', displayName: 'Alice' },
}

/** 在 path 上打开页面，填好账号与验证码后提交 */
async function signIn(page: Component, path: string, target: string) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/:p(.*)*',
        component: {
          render: () => null,
        },
      },
    ],
  })
  await router.push(path)
  const wrapper = mount(page, {
    global: {
      plugins: [i18n, router],
    },
  })
  await wrapper.findAll('input')[1]!.setValue(target)
  const cells = wrapper.findAll<HTMLInputElement>('[data-scope="pin-input"][data-part="input"]')
  for (const [index, digit] of [...'123456'].entries())
    await cells[index]!.setValue(digit)
  await wrapper.find('form').trigger('submit')
  await flushPromises()
  return wrapper
}

beforeEach(() => {
  setActivePinia(createPinia())
  localStorage.clear()
  sessionStorage.clear()
  i18n.global.locale.value = 'zh-CN'
  calls.length = 0
  replace.mockReset()
  sendPhoneLoginCodeApi.mockReset().mockResolvedValue({ expiresInSeconds: 300 })
  sendEmailLoginCodeApi.mockReset().mockResolvedValue({ expiresInSeconds: 300 })
  configureRequest({
    baseUrl: '',
    getToken: () => null,
    fetch: (async (url: RequestInfo | URL, init?: RequestInit) => {
      calls.push({
        url: String(url),
        body: JSON.parse(String(init!.body)),
      })
      return new Response(JSON.stringify({ token: TOKEN, twoFactor: null }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as unknown as typeof fetch,
  })
  registerAppContext({
    apis: { sendPhoneLoginCodeApi, sendEmailLoginCodeApi } as unknown as AppContextApis,
    getRouter: () => Promise.resolve({ replace } as unknown as Router),
  })
})

describe.each([
  {
    name: '手机验证码登录',
    page: CodeLogin,
    path: CODE_LOGIN_PATH,
    target: '13800000000',
    channel: 'Phone',
    send: sendPhoneLoginCodeApi,
  },
  {
    name: '邮箱验证码登录',
    page: EmailLogin,
    path: EMAIL_LOGIN_PATH,
    target: 'alice@example.com',
    channel: 'Email',
    send: sendEmailLoginCodeApi,
  },
])('$name', ({ page, path, target, channel, send }) => {
  it('登录后回到地址上的回跳页', async () => {
    await signIn(page, `${path}?redirect=/settings/configs`, target)

    expect(calls).toEqual([
      {
        url: '/api/auth:login-by-code',
        body: {
          channel,
          target,
          code: '123456',
          tenant: DEFAULT_SITE_TENANT || null,
        },
      },
    ])
    expect(replace).toHaveBeenCalledWith('/settings/configs')
  })

  it('域名绑定的租户预填进租户框，随登录带上', async () => {
    useSiteStore().tenantId = 'contoso'
    const wrapper = await signIn(page, path, target)

    expect(wrapper.find<HTMLInputElement>('input').element.value).toBe('contoso')
    expect(calls[0]!.body).toMatchObject({ tenant: 'contoso' })
  })

  it.each(['//evil.example', 'https://evil.example', ''])('回跳地址 %j 不是站内路径：回首页', async (redirect) => {
    await signIn(page, `${path}?redirect=${encodeURIComponent(redirect)}`, target)

    expect(replace).toHaveBeenCalledWith('/')
  })

  it('发码成功只提示并开始倒计时，验证码由本人输入', async () => {
    const success = vi.spyOn(toast, 'success').mockReturnValue('sent')
    const wrapper = await signIn(page, path, target)

    await wrapper.findAll('button').find(button => button.text() === t('page.auth.send_code'))!.trigger('click')
    await flushPromises()

    expect(send).toHaveBeenCalledWith(target, DEFAULT_SITE_TENANT || undefined)
    expect(success).toHaveBeenCalledWith(t('page.auth.code_sent'))
    expect(wrapper.findAll('button').some(button => button.text() === t('page.auth.send_code'))).toBe(false)
  })
})
