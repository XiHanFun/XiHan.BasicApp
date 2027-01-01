/**
 * 登录页（login.vue）与第三方登录的衔接：
 * 回调换票据时账号开了双因素，store 记下挑战、带着回跳地址回到登录页，登录页直接从验证阶段接着走（第二段凭挑战票据）；
 * 第二步里账号被锁定或票据失效即退回账号密码阶段；
 * 第三方登录按钮带上「租户」一栏与回跳地址整页跳去发起；登录配置还在取时不能提交，取不到时弹带「重试」的常驻提示（不占表单）、账号密码照常可提交
 */
import type { Router } from 'vue-router'
import type { AppContextApis } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import { toast } from '~/composables'
import { LOGIN_PATH } from '~/constants'
import { i18n } from '~/locales'
import { ApiError, configureRequest } from '~/request'
import { registerAppContext, useAuthStore, useSiteStore } from '~/stores'
import LoginPage from '~/views/_core/authentication/login.vue'

const getLoginConfigApi = vi.fn()
const getCaptchaApi = vi.fn()

/** attachTo：要看焦点时挂进文档 */
async function open(path: string, attachTo?: HTMLElement) {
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
  registerAppContext({
    apis: { getLoginConfigApi, getCaptchaApi } as unknown as AppContextApis,
  })
  const wrapper = mount(LoginPage, {
    attachTo,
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
  localStorage.clear()
  sessionStorage.clear()
  i18n.global.locale.value = 'zh-CN'
  getLoginConfigApi.mockReset()
  getCaptchaApi.mockReset()
  getCaptchaApi.mockResolvedValue({ captchaId: 'c-1', image: 'data:image/svg+xml,%3Csvg%2F%3E', expiresInSeconds: 120 })
  getLoginConfigApi.mockResolvedValue({
    loginMethods: ['password'],
    oAuthProviders: [
      { name: 'github', displayName: 'GitHub', type: 'github' },
    ],
    captchaEnabled: false,
    registrationEnabled: false,
  })
})

describe('登录页与第三方登录', () => {
  it('第三方登录带回的双因素挑战：直接进验证阶段，第二段凭挑战票据、回跳地址与「记住这台设备」提交', async () => {
    configureRequest({
      baseUrl: '',
      getToken: () => null,
      fetch: (async () => new Response(JSON.stringify({
        token: null,
        twoFactor: {
          ticket: 't-1',
          methods: ['Totp'],
          method: 'Totp',
          codeSent: false,
          expiresAt: '2026-10-28T00:10:00Z',
          rememberDeviceDays: 30,
        },
      }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })) as unknown as typeof fetch,
    })
    const replace = vi.fn(async () => {})
    registerAppContext({
      getRouter: () => Promise.resolve({ replace } as unknown as Router),
    })
    const store = useAuthStore()
    await store.handleOAuthCallback('x-1', '/settings/configs')
    expect(replace).toHaveBeenCalledWith({
      path: LOGIN_PATH,
      query: { redirect: '/settings/configs' },
    })

    const login = vi.spyOn(store, 'login').mockResolvedValue(null)
    const wrapper = await open(`${LOGIN_PATH}?redirect=/settings/configs`)
    expect(wrapper.text()).toContain(t('page.auth.two_factor_title'))
    expect(wrapper.text()).toContain('记住这台设备，30 天内免两步验证')
    const verify = wrapper.findAll('button').find(button => button.text() === t('page.auth.two_factor_verify'))
    await verify!.trigger('click')
    expect(login).toHaveBeenLastCalledWith(expect.objectContaining({ twoFactorTicket: 't-1', twoFactorMethod: 'totp', rememberDevice: false }), '/settings/configs')

    await wrapper.find('[role="checkbox"]').trigger('click')
    await verify!.trigger('click')
    expect(login).toHaveBeenLastCalledWith(expect.objectContaining({ rememberDevice: true }), '/settings/configs')
  })

  it('没有挑战时停在账号密码阶段；第三方按钮带上租户一栏与回跳地址发起', async () => {
    const wrapper = await open(`${LOGIN_PATH}?redirect=/settings/configs`)
    expect(wrapper.text()).not.toContain(t('page.auth.two_factor_title'))
    const start = vi.spyOn(useAuthStore(), 'startOAuthLogin').mockImplementation(() => {})
    await wrapper.find('input[autocomplete="organization"]').setValue('acme')
    const github = wrapper.findAll('button').find(button => button.text() === 'GitHub')
    await github!.trigger('click')
    expect(start).toHaveBeenCalledWith({ name: 'github', displayName: 'GitHub', type: 'github' }, { tenant: 'acme', redirect: '/settings/configs' })
  })

  it('按访问的域名找到了租户（站点设置）即预填进租户一栏，仍可改', async () => {
    setActivePinia(createPinia())
    useSiteStore().apply({
      profile: {
        name: 'Contoso',
        subtitle: null,
        description: null,
        logo: null,
        favicon: null,
        copyrightOwner: null,
        copyrightUrl: null,
        copyrightSince: null,
        icp: null,
        icpUrl: null,
      },
      tenantId: 'contoso',
      demoReadOnly: false,
    })
    const wrapper = await open(LOGIN_PATH)
    const tenant = wrapper.find<HTMLInputElement>('input[autocomplete="organization"]')
    expect(tenant.element.value).toBe('contoso')
    await tenant.setValue('fabrikam')
    expect(tenant.element.value).toBe('fabrikam')
  })
})

describe('两步验证重发验证码', () => {
  /** 第三方登录带着邮箱挑战回到登录页：码已发过一次，停在输入阶段，先敲两位 */
  async function openWithResidue() {
    const store = useAuthStore()
    vi.spyOn(store, 'takePendingTwoFactor').mockReturnValue({
      requiresTwoFactor: true,
      availableTwoFactorMethods: ['email'],
      twoFactorMethod: 'email',
      codeSent: true,
      twoFactorTicket: 't-1',
      token: null,
    })
    const login = vi.spyOn(store, 'login')
    const wrapper = await open(LOGIN_PATH)
    const cells = () => wrapper.findAll<HTMLInputElement>('[data-scope="pin-input"][data-part="input"]')
    await cells()[0]!.setValue('1')
    await cells()[1]!.setValue('2')
    const typed = () => cells().map(cell => cell.element.value).join('')
    expect(typed()).toBe('12')
    const resend = wrapper.findAll('button').find(button => button.text() === t('page.auth.two_factor_resend'))!
    return { login, resend, typed }
  }

  it('格子里有没输完的码：照样请服务端重发，不拿残码去验；发出后清空旧码', async () => {
    const { login, resend, typed } = await openWithResidue()
    const success = vi.spyOn(toast, 'success').mockReturnValue('sent')
    login.mockResolvedValue({
      requiresTwoFactor: true,
      twoFactorMethod: 'email',
      codeSent: true,
      twoFactorTicket: 't-1',
      token: null,
    })

    await resend.trigger('click')
    await flushPromises()

    expect(login).toHaveBeenCalledTimes(1)
    expect(login.mock.calls[0]![0]).toMatchObject({ twoFactorTicket: 't-1', twoFactorMethod: 'email' })
    expect(login.mock.calls[0]![0].twoFactorCode).toBeUndefined()
    expect(success).toHaveBeenCalledWith(t('page.auth.code_resent'))
    expect(typed()).toBe('')
  })

  it('重发没成：上一次的码还有效，已输入的留着', async () => {
    const { login, resend, typed } = await openWithResidue()
    const danger = vi.spyOn(toast, 'danger').mockReturnValue('failed')
    login.mockRejectedValue(new ApiError(429, { code: 'IDENTITY_VALIDATION_020', detail: '发送过于频繁' }))

    await resend.trigger('click')
    await flushPromises()

    expect(danger).toHaveBeenCalledWith('发送过于频繁')
    expect(typed()).toBe('12')
  })
})

describe('第二步不能再继续时退回账号密码', () => {
  /** 第三方登录带着挑战回到登录页，停在第二步；登录配置开着图形验证码 */
  async function openSecondStep(methods: string[]) {
    getLoginConfigApi.mockResolvedValue({
      loginMethods: ['password'],
      oAuthProviders: [],
      captchaEnabled: true,
      registrationEnabled: false,
    })
    const store = useAuthStore()
    vi.spyOn(store, 'takePendingTwoFactor').mockReturnValue({
      requiresTwoFactor: true,
      availableTwoFactorMethods: methods,
      twoFactorTicket: 't-1',
      token: null,
    })
    const login = vi.spyOn(store, 'login')
    const danger = vi.spyOn(toast, 'danger').mockReturnValue('failed')
    const wrapper = await open(LOGIN_PATH)
    const press = async (key: string) => {
      await wrapper.findAll('button').find(button => button.text() === t(key))!.trigger('click')
      await flushPromises()
    }
    const atCredentials = () => wrapper.find('input[autocomplete="current-password"]').exists()
    expect(atCredentials()).toBe(false)
    getCaptchaApi.mockClear()
    return {
      atCredentials,
      danger,
      login,
      press,
      wrapper,
    }
  }

  it.each([
    ['账号被锁定', 'IDENTITY_DENIED_004', '登录失败次数过多，请在 900 秒后再试。'],
    ['票据已失效', 'IDENTITY_DENIED_008', '两步验证已失效，请重新登录。'],
  ])('输码时%s：说明原因、退回第一步并换新图形码，再提交不带旧票据', async (_, code, detail) => {
    const { atCredentials, danger, login, press, wrapper } = await openSecondStep(['totp'])
    login.mockRejectedValueOnce(new ApiError(403, { code, detail }))
    await press('page.auth.two_factor_verify')

    expect(danger).toHaveBeenCalledTimes(1)
    expect(danger).toHaveBeenCalledWith(detail)
    expect(atCredentials()).toBe(true)
    expect(getCaptchaApi).toHaveBeenCalledTimes(1)

    login.mockResolvedValueOnce(null)
    await wrapper.find('input[autocomplete="username"]').setValue('admin')
    await wrapper.find('input[autocomplete="current-password"]').setValue('Passw0rd!')
    const cells = wrapper.findAll<HTMLInputElement>('[data-scope="pin-input"][data-part="input"]')
    for (const cell of cells)
      await cell.setValue('1')
    await wrapper.find('form').trigger('submit')
    await flushPromises()
    expect(login).toHaveBeenLastCalledWith(expect.objectContaining({
      username: 'admin',
      captchaId: 'c-1',
      twoFactorTicket: undefined,
      twoFactorCode: undefined,
      twoFactorMethod: undefined,
    }), undefined)
  })

  it('选方式发码时账号被锁定：同样退回第一步', async () => {
    const { atCredentials, danger, login, press } = await openSecondStep(['email', 'totp'])
    login.mockRejectedValueOnce(new ApiError(403, { code: 'IDENTITY_DENIED_004', detail: '登录失败次数过多，请在 900 秒后再试。' }))
    await press('page.auth.two_factor_continue')
    expect(danger).toHaveBeenCalledWith('登录失败次数过多，请在 900 秒后再试。')
    expect(atCredentials()).toBe(true)
  })

  it('只是码输错：留在第二步，可以接着输', async () => {
    const { atCredentials, login, press } = await openSecondStep(['totp'])
    login.mockRejectedValueOnce(new ApiError(403, { code: 'IDENTITY_DENIED_009', detail: '双因素验证码无效或已过期。' }))
    await press('page.auth.two_factor_verify')
    expect(atCredentials()).toBe(false)
    expect(getCaptchaApi).not.toHaveBeenCalled()
  })
})

describe('找回密码与注册入口', () => {
  async function mountWithAuthRoutes() {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        {
          path: LOGIN_PATH,
          component: {
            render: () => null,
          },
        },
        {
          path: '/auth/forget-password',
          name: 'ForgetPassword',
          component: {
            render: () => null,
          },
        },
        {
          path: '/auth/register',
          name: 'Register',
          component: {
            render: () => null,
          },
        },
      ],
    })
    await router.push({
      path: LOGIN_PATH,
      query: { redirect: '/workflow/approvals' },
    })
    registerAppContext({
      apis: { getLoginConfigApi, getCaptchaApi } as unknown as AppContextApis,
    })
    const wrapper = mount(LoginPage, {
      global: {
        plugins: [i18n, router],
      },
    })
    await flushPromises()
    return Object.assign(wrapper, { router })
  }

  it('去找回密码：登录后要去的地址带过去', async () => {
    const wrapper = await mountWithAuthRoutes()
    await wrapper.findAll('button').find(button => button.text().includes(t('page.login.forgot_password')))!.trigger('click')
    await flushPromises()
    expect(wrapper.router.currentRoute.value).toMatchObject({
      path: '/auth/forget-password',
      query: { redirect: '/workflow/approvals' },
    })
  })

  it('找回密码总在；注册入口只在登录配置开放注册时出现', async () => {
    const closed = await mountWithAuthRoutes()
    expect(closed.text()).toContain(t('page.login.forgot_password'))
    expect(closed.text()).not.toContain(t('page.auth.no_account'))

    getLoginConfigApi.mockResolvedValue({
      loginMethods: ['password'],
      oAuthProviders: [],
      captchaEnabled: false,
      registrationEnabled: true,
    })
    const open = await mountWithAuthRoutes()
    expect(open.text()).toContain(t('page.auth.no_account'))
    expect(open.text()).toContain(t('page.login.register'))
  })
})

describe('登录配置取不到', () => {
  const READY = {
    loginMethods: ['password'],
    oAuthProviders: [],
    captchaEnabled: false,
    registrationEnabled: false,
  }

  const submitButton = (wrapper: Awaited<ReturnType<typeof open>>) =>
    wrapper.findAll('button').find(button => button.text() === t('page.login.login_btn'))!

  async function fillCredentials(wrapper: Awaited<ReturnType<typeof open>>) {
    await wrapper.find('input[autocomplete="username"]').setValue('admin')
    await wrapper.find('input[autocomplete="current-password"]').setValue('Passw0rd!')
  }

  it('还在取时提交钮禁用，回车也不提交', async () => {
    getLoginConfigApi.mockReturnValueOnce(new Promise(() => {}))
    const login = vi.spyOn(useAuthStore(), 'login').mockResolvedValue(null)
    const wrapper = await open(LOGIN_PATH)
    expect(submitButton(wrapper).attributes('disabled')).toBeDefined()
    await fillCredentials(wrapper)
    await wrapper.find('form').trigger('submit')
    await flushPromises()
    expect(login).not.toHaveBeenCalled()
  })

  it('弹带「重试」的常驻提示、不占表单；提交钮照常可用，重试取到后照常要验证码', async () => {
    const danger = vi.spyOn(toast, 'danger').mockReturnValue('config-notice')
    const dismiss = vi.spyOn(toast, 'dismiss')
    getLoginConfigApi.mockRejectedValueOnce(new Error('网络不可用'))
    const wrapper = await open(LOGIN_PATH)
    expect(danger).toHaveBeenCalledWith(t('page.auth.load_config_failed'), expect.objectContaining({
      description: '网络不可用',
      duration: 0,
      actionLabel: t('page.auth.load_config_retry'),
    }))
    const submit = () => submitButton(wrapper)
    expect(submit().attributes('disabled')).toBeUndefined()
    expect(getCaptchaApi).not.toHaveBeenCalled()

    getLoginConfigApi.mockResolvedValue({ ...READY, captchaEnabled: true })
    danger.mock.calls[0]![1]!.onAction!()
    await flushPromises()
    expect(submit().attributes('disabled')).toBeUndefined()
    expect(getCaptchaApi).toHaveBeenCalledTimes(1)
    expect(wrapper.find('img[src^="data:image/svg+xml"]').exists()).toBe(true)
    // 按了「重试」的那条已随按钮收起，不再另撤
    expect(dismiss).not.toHaveBeenCalled()
  })

  it('取不到时只凭账号密码提交；服务端要验证码就再取配置，取到即出验证码', async () => {
    vi.spyOn(toast, 'danger').mockReturnValue('config-notice')
    getLoginConfigApi.mockRejectedValueOnce(new Error('参数写错'))
    const login = vi.spyOn(useAuthStore(), 'login')
      .mockRejectedValueOnce(new ApiError(400, { code: 'IDENTITY_VALIDATION_007', detail: '验证码错误或已过期' }))
    const wrapper = await open(LOGIN_PATH)
    await fillCredentials(wrapper)
    getLoginConfigApi.mockResolvedValue({ ...READY, captchaEnabled: true })
    await wrapper.find('form').trigger('submit')
    await flushPromises()
    expect(login).toHaveBeenCalledWith(expect.objectContaining({
      username: 'admin',
      password: 'Passw0rd!',
      captchaId: undefined,
      captchaCode: undefined,
    }), undefined)
    expect(getLoginConfigApi).toHaveBeenCalledTimes(2)
    expect(getCaptchaApi).toHaveBeenCalledTimes(1)
    expect(wrapper.find('img[src^="data:image/svg+xml"]').exists()).toBe(true)
  })

  it('取不到时别的登录错误不再取配置', async () => {
    vi.spyOn(toast, 'danger').mockReturnValue('config-notice')
    getLoginConfigApi.mockRejectedValueOnce(new Error('参数写错'))
    vi.spyOn(useAuthStore(), 'login')
      .mockRejectedValueOnce(new ApiError(401, { code: 'IDENTITY_DENIED_001', detail: '用户名或密码错误' }))
    const wrapper = await open(LOGIN_PATH)
    await fillCredentials(wrapper)
    await wrapper.find('form').trigger('submit')
    await flushPromises()
    expect(getLoginConfigApi).toHaveBeenCalledTimes(1)
  })

  it('重试取到后焦点移到第一个输入框', async () => {
    const danger = vi.spyOn(toast, 'danger').mockReturnValue('config-notice')
    getLoginConfigApi.mockRejectedValueOnce(new Error('网络不可用'))
    const wrapper = await open(LOGIN_PATH, document.body.appendChild(document.createElement('div')))
    getLoginConfigApi.mockResolvedValueOnce(READY)
    danger.mock.calls[0]![1]!.onAction!()
    await flushPromises()
    expect(document.activeElement).toBe(wrapper.find('input').element)
    wrapper.unmount()
  })

  it('挂着提示时切换语言，提示改写成当前语言', async () => {
    vi.spyOn(toast, 'danger').mockReturnValue('config-notice')
    const update = vi.spyOn(toast, 'update').mockImplementation(() => {})
    getLoginConfigApi.mockRejectedValueOnce(new Error('网络不可用'))
    await open(LOGIN_PATH)

    i18n.global.locale.value = 'en-US'
    await flushPromises()
    expect(update).toHaveBeenCalledWith('config-notice', expect.objectContaining({
      title: t('page.auth.load_config_failed'),
      actionLabel: t('page.auth.load_config_retry'),
    }))
    i18n.global.locale.value = 'zh-CN'
  })

  it('重试仍取不到换一条新提示；离开登录页撤下还挂着的那条', async () => {
    const danger = vi.spyOn(toast, 'danger').mockReturnValueOnce('first').mockReturnValueOnce('second')
    const dismiss = vi.spyOn(toast, 'dismiss')
    getLoginConfigApi.mockRejectedValueOnce(new Error('网络不可用')).mockRejectedValueOnce(new Error('还是不通'))
    const wrapper = await open(LOGIN_PATH)
    danger.mock.calls[0]![1]!.onAction!()
    await flushPromises()
    expect(danger).toHaveBeenCalledTimes(2)
    expect(danger.mock.calls[1]![1]).toMatchObject({ description: '还是不通' })
    wrapper.unmount()
    expect(dismiss).toHaveBeenCalledTimes(1)
    expect(dismiss).toHaveBeenCalledWith('second')
  })
})
