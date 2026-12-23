/**
 * 个人中心「账号安全」（ProfileTabSecurity.vue）：
 * 两步验证的验证码没输满时「启用」不可点，输满即提交；
 * 停用 / 注销账号在弹窗里凭当前密码确认：没填挂在字段下方、不发请求，被拒提示后端文案并留在弹窗，成功提示并收起，随后清掉本机属于这个账号的东西
 */
import type { AppContextApis, UserProfile } from '~/types'
import { DOMWrapper, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { toast } from '~/composables'
import { i18n } from '~/locales'
import { ApiError } from '~/request'
import { registerAppContext, useAuthStore } from '~/stores'
import ProfileTabSecurity from '~/views/_core/profile/ProfileTabSecurity.vue'

const apis = {
  getLoginConfigApi: vi.fn(),
  getPasskeysApi: vi.fn(),
  getLoginIpAllowListApi: vi.fn(),
  send2FASetupCodeApi: vi.fn(),
  enable2FAApi: vi.fn(),
  deactivateAccountApi: vi.fn(),
  deleteAccountApi: vi.fn(),
}

const profile: UserProfile = {
  userId: 'u-1',
  userName: 'alice',
  nickName: 'Alice',
  email: 'alice@example.com',
  gender: 0,
  isSystemAccount: false,
  twoFactorEnabled: false,
  twoFactorMethod: 0,
  emailVerified: true,
  phoneVerified: false,
  canChangeUserName: true,
  isLocked: false,
  failedLoginAttempts: 0,
  recoveryCodesRemaining: 0,
}

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
  for (const fn of Object.values(apis))
    fn.mockReset()
  apis.getLoginConfigApi.mockResolvedValue({ loginMethods: [], passwordPolicy: null })
  apis.getLoginIpAllowListApi.mockResolvedValue({ ipAllowList: [], currentIp: null, enabled: true })
  registerAppContext({ apis: apis as unknown as AppContextApis })
})

const mounted: Array<{ unmount: () => void }> = []

afterEach(() => {
  for (const wrapper of mounted.splice(0))
    wrapper.unmount()
  vi.useRealTimers()
  vi.restoreAllMocks()
})

async function render() {
  const wrapper = mount(ProfileTabSecurity, {
    props: { profile },
    global: {
      plugins: [i18n],
    },
    attachTo: document.body,
  })
  mounted.push(wrapper)
  await flushPromises()
  return wrapper
}

type Wrapper = Awaited<ReturnType<typeof render>>

function buttonIn(root: Pick<DOMWrapper<Element>, 'findAll'>, label: string) {
  return root.findAll('button').find(item => item.text() === label)!
}

/** 开着的那张对话框（传送到 body 下）；没开时为 null */
function openDialog() {
  const content = document.body.querySelector('[data-scope="dialog"][data-part="content"]')
  return content
    ? new DOMWrapper(content)
    : null
}

/** 字段下方显示的错误：出错的控件经 aria-describedby 指向错误文案；没出错为 null */
function errorOf(control: DOMWrapper<Element>) {
  if (control.attributes('aria-invalid') !== 'true')
    return null
  const ids = (control.attributes('aria-describedby') ?? '').split(' ')
  return ids.map(id => document.getElementById(id)?.textContent?.trim()).find(Boolean) ?? null
}

/** 点开确认弹窗，等它挂出来：文件里头一次开对话框要多等几轮 */
async function openAccountDialog(wrapper: Wrapper, label: string) {
  await buttonIn(wrapper, label).trigger('click')
  await vi.waitFor(() => expect(openDialog()).not.toBeNull())
  return () => openDialog()!
}

describe('账号安全页签', () => {
  it('邮箱两步验证：发码后验证码没输满时「启用」不可点，输满即提交', async () => {
    vi.spyOn(toast, 'success').mockImplementation(() => '')
    apis.send2FASetupCodeApi.mockResolvedValue({ expiresInSeconds: 600 })
    apis.enable2FAApi.mockResolvedValue({})
    const wrapper = await render()

    await wrapper.find('[aria-label="邮箱验证码"]').trigger('click')
    await flushPromises()
    expect(apis.send2FASetupCodeApi).toHaveBeenCalledWith(2)
    expect(buttonIn(wrapper, '启用').attributes('disabled')).toBeDefined()

    const cells = wrapper.find('.pf-inline-form').findAll('input')
    for (const [index, digit] of [...'123456'].entries())
      await cells[index]!.setValue(digit)
    await flushPromises()
    expect(apis.enable2FAApi).toHaveBeenCalledWith(2, '123456')
    expect(wrapper.emitted('updated')).toHaveLength(1)
  })

  it('停用账号：没填密码挂在字段下方、不发请求，填上即消失；被拒提示后端文案并留在弹窗，成功提示并收起', async () => {
    vi.useFakeTimers({
      toFake: ['setTimeout'],
    })
    const success = vi.spyOn(toast, 'success').mockImplementation(() => '')
    const danger = vi.spyOn(toast, 'danger').mockImplementation(() => '')
    const leave = vi.spyOn(useAuthStore(), 'leaveAccount').mockResolvedValue()
    const wrapper = await render()

    const modal = await openAccountDialog(wrapper, '停用')
    const password = () => modal().find('input[type="password"]')
    expect(modal().text()).toContain('停用账号')
    expect(errorOf(password())).toBeNull()
    await buttonIn(modal(), '确认停用').trigger('click')
    await flushPromises()
    expect(errorOf(password())).toBe('请输入密码')
    expect(apis.deactivateAccountApi).not.toHaveBeenCalled()

    await password().setValue('Pass@123456')
    expect(errorOf(password())).toBeNull()

    apis.deactivateAccountApi.mockRejectedValueOnce(new ApiError(400, { code: 'IDENTITY_VALIDATION_001', detail: '密码不正确。' }))
    await buttonIn(modal(), '确认停用').trigger('click')
    await flushPromises()
    expect(apis.deactivateAccountApi).toHaveBeenCalledWith('Pass@123456')
    expect(danger).toHaveBeenCalledWith('密码不正确。')
    expect(openDialog()).not.toBeNull()

    apis.deactivateAccountApi.mockResolvedValue({})
    await buttonIn(modal(), '确认停用').trigger('click')
    await flushPromises()
    expect(success).toHaveBeenCalledWith('账号已停用，即将退出登录')
    expect(openDialog()).toBeNull()

    // 留一会儿让人看到提示，再退出
    expect(leave).not.toHaveBeenCalled()
    vi.advanceTimersByTime(1500)
    expect(leave).toHaveBeenCalledOnce()
  })

  it('注销账号：同一张弹窗换成注销的标题与按钮，凭密码交给注销接口', async () => {
    vi.useFakeTimers({
      toFake: ['setTimeout'],
    })
    const success = vi.spyOn(toast, 'success').mockImplementation(() => '')
    apis.deleteAccountApi.mockResolvedValue({})
    const wrapper = await render()

    const modal = await openAccountDialog(wrapper, '注销')
    expect(modal().text()).toContain('注销账号')
    await modal().find('input[type="password"]').setValue('Pass@123456')
    await buttonIn(modal(), '确认注销').trigger('click')
    await flushPromises()
    expect(apis.deleteAccountApi).toHaveBeenCalledWith('Pass@123456')
    expect(apis.deactivateAccountApi).not.toHaveBeenCalled()
    expect(success).toHaveBeenCalledWith('账号已注销，即将退出')
  })
})
