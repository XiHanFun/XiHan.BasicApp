/**
 * 登录相关页面的外框（AuthLayout）：只读演示环境挂一条常驻提示，与取不到登录配置同一种，不占表单
 * 切换语言改写文案，离开登录相关页面撤下
 */
import type { AppContextApis } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import { toast } from '~/composables'
import { LOGIN_PATH } from '~/constants'
import { i18n } from '~/locales'
import { registerAppContext, setDemoReadOnly, useSiteStore } from '~/stores'
import AuthLayout from '~/views/_core/authentication/AuthLayout.vue'

const getLoginConfigApi = vi.fn()

async function open() {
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
  await router.push(LOGIN_PATH)
  registerAppContext({
    apis: { getLoginConfigApi } as unknown as AppContextApis,
  })
  const wrapper = mount(AuthLayout, {
    global: {
      plugins: [i18n, router],
    },
  })
  await flushPromises()
  return wrapper
}

const t = (key: string) => i18n.global.t(key)

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
  getLoginConfigApi.mockReset()
  getLoginConfigApi.mockResolvedValue({
    loginMethods: ['password'],
    oAuthProviders: [],
    captchaEnabled: false,
    registrationEnabled: false,
  })
})

afterEach(() => {
  i18n.global.locale.value = 'zh-CN'
  setDemoReadOnly(false)
})

describe('只读演示环境的提示', () => {
  it('挂常驻提示，切换语言改写文案，离开登录相关页面撤下', async () => {
    const warning = vi.spyOn(toast, 'warning').mockReturnValue('demo-notice')
    const update = vi.spyOn(toast, 'update').mockImplementation(() => {})
    const dismiss = vi.spyOn(toast, 'dismiss').mockImplementation(() => {})
    useSiteStore().apply({ profile: {}, tenantId: null, demoReadOnly: true })
    const wrapper = await open()
    expect(warning).toHaveBeenCalledTimes(1)
    expect(warning).toHaveBeenCalledWith(t('page.auth.demo_title'), expect.objectContaining({
      description: t('page.auth.demo_description'),
      duration: 0,
    }))

    i18n.global.locale.value = 'en-US'
    await flushPromises()
    expect(update).toHaveBeenCalledWith('demo-notice', {
      title: t('page.auth.demo_title'),
      description: t('page.auth.demo_description'),
    })

    wrapper.unmount()
    expect(dismiss).toHaveBeenCalledWith('demo-notice')
  })

  it('不是演示环境不出提示', async () => {
    const warning = vi.spyOn(toast, 'warning')
    useSiteStore().apply({ profile: {}, tenantId: null, demoReadOnly: false })
    await open()
    expect(warning).not.toHaveBeenCalled()
  })
})
