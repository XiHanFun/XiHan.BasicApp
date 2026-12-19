/**
 * 个人中心里的复制：开发者凭证、OAuth 应用、Webhook 密钥、恢复码与认证器密钥
 * 复制成才说已复制；浏览器不许写剪贴板时提示手动选中复制，不能报成功——这些密钥多半只显示这一次
 */
import type { Component } from 'vue'
import type { AppContextApis, UserProfile } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { dialog, toast } from '~/composables'
import { i18n } from '~/locales'
import { registerAppContext } from '~/stores'
import ProfileTabDeveloper from '~/views/_core/profile/ProfileTabDeveloper.vue'
import ProfileTabOAuth from '~/views/_core/profile/ProfileTabOAuth.vue'
import ProfileTabSecurity from '~/views/_core/profile/ProfileTabSecurity.vue'
import ProfileTabWebhooks from '~/views/_core/profile/ProfileTabWebhooks.vue'

const copied = vi.hoisted(() => ({ ok: true, texts: [] as string[] }))

vi.mock('~/utils', async importOriginal => ({
  ...await importOriginal<typeof import('~/utils')>(),
  copyToClipboard: async (text: string) => {
    copied.texts.push(text)
    return copied.ok
  },
}))

const profile: UserProfile = {
  userId: 'u-1',
  userName: 'alice',
  nickName: 'Alice',
  email: 'alice@example.com',
  gender: 0,
  isSystemAccount: false,
  twoFactorEnabled: true,
  twoFactorMethod: 0,
  emailVerified: true,
  phoneVerified: false,
  canChangeUserName: true,
  isLocked: false,
  failedLoginAttempts: 0,
  recoveryCodesRemaining: 0,
}

const apis = {
  getApiCredentialsApi: async () => [
    {
      basicId: 'c-1',
      credentialName: 'CI',
      appKey: 'ak-1',
      status: 'Enabled',
      createdTime: '2026-11-01T00:00:00Z',
    },
  ],
  getApiCallSettingsApi: async () => ({
    signAlgorithm: 'HmacSHA256',
    ipWhitelist: [],
    algorithms: ['HmacSHA256'],
  }),
  getMyOAuthAppsApi: async () => [
    {
      basicId: 'o-1',
      clientId: 'client-1',
      appName: '报表',
      clientType: 'Public',
      grantTypes: 'authorization_code',
      status: 'Enabled',
      createdTime: '2026-11-01T00:00:00Z',
    },
  ],
  getOAuthConsentsApi: async () => [],
  getMyWebhookSubscriptionsApi: async () => [
    {
      id: 'w-1',
      name: '订单系统',
      url: 'https://partner.example.com/hooks',
      eventTypes: [],
      status: 'Enabled',
      failureThreshold: 10,
      consecutiveFailures: 0,
      createdTime: '2026-11-01T00:00:00Z',
    },
  ],
  getWebhookEventTypesApi: async () => [],
  resetMyWebhookSubscriptionSecretApi: async () => ({ id: 'w-1', secret: 'whsec-1' }),
  getLoginConfigApi: async () => ({ loginMethods: [], passwordPolicy: null }),
  generateRecoveryCodesApi: async () => ({
    codes: ['AAAAA-11111', 'BBBBB-22222'],
  }),
  setup2FAApi: async () => ({ sharedKey: 'KEY-1', authenticatorUri: 'otpauth://totp/x' }),
}

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
  copied.texts = []
  registerAppContext({ apis: apis as unknown as AppContextApis })
  // 确认框直接当作点了确定
  vi.spyOn(dialog, 'confirm').mockImplementation((async (options: { onOk?: () => unknown }) => {
    await options.onOk?.()
    return true
  }) as unknown as typeof dialog.confirm)
})

/** 挂上页签，按顺序点开到要复制的那一步，最后一个即复制钮（按无障碍名或文字找） */
async function copyFrom(page: Component, steps: string[]) {
  const wrapper = mount(page, {
    props: page === ProfileTabSecurity
      ? { profile }
      : {},
    global: {
      plugins: [i18n],
    },
  })
  await flushPromises()
  const success = vi.spyOn(toast, 'success').mockReturnValue('ok')
  const danger = vi.spyOn(toast, 'danger').mockReturnValue('bad')
  for (const step of steps) {
    success.mockClear()
    const button = wrapper.findAll('button, [role="switch"]').find(item => item.attributes('aria-label') === step || item.text() === step)
    if (!button)
      throw new Error(`没找到「${step}」`)
    await button.trigger('click')
    await flushPromises()
  }
  return { success, danger }
}

describe.each([
  {
    name: '开发者凭证的 AppKey',
    page: ProfileTabDeveloper,
    steps: ['复制'],
    text: 'ak-1',
  },
  {
    name: 'OAuth 应用的 Client ID',
    page: ProfileTabOAuth,
    steps: ['复制'],
    text: 'client-1',
  },
  {
    name: '重置后的 Webhook 签名密钥',
    page: ProfileTabWebhooks,
    steps: ['重置密钥', '复制'],
    text: 'whsec-1',
  },
  {
    name: '恢复码',
    page: ProfileTabSecurity,
    steps: ['生成恢复码', '全部复制'],
    text: 'AAAAA-11111\nBBBBB-22222',
  },
  {
    name: '认证器密钥',
    page: ProfileTabSecurity,
    steps: ['Authenticator App (TOTP)', '复制密钥'],
    text: 'KEY-1',
  },
])('$name', ({ page, steps, text }) => {
  it('复制成了才提示已复制', async () => {
    copied.ok = true
    const { success, danger } = await copyFrom(page, steps)

    expect(copied.texts).toEqual([text])
    expect(success).toHaveBeenCalledWith('已复制')
    expect(danger).not.toHaveBeenCalled()
  })

  it('没复制成：提示手动选中复制，不说已复制', async () => {
    copied.ok = false
    const { success, danger } = await copyFrom(page, steps)

    expect(copied.texts).toEqual([text])
    expect(success).not.toHaveBeenCalled()
    expect(danger).toHaveBeenCalledWith('复制失败，请手动选中复制')
  })
})
