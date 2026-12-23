/**
 * 个人中心「账号安全」里的登录 IP 白名单（ProfileLoginIps.vue）：
 * 名单取到了才出现，取不到只提示、不给编辑；当前 IP 不在名单里才有「加入」；
 * 写错的报在输入框下方、不发请求，保存后换上后端规整过的名单，被拒提示后端文案；后端没在核对时说明
 */
import type { AppContextApis } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { toast } from '~/composables'
import { i18n } from '~/locales'
import { ApiError } from '~/request'
import { registerAppContext } from '~/stores'
import ProfileLoginIps from '~/views/_core/profile/ProfileLoginIps.vue'

const apis = {
  getLoginIpAllowListApi: vi.fn(),
  saveLoginIpAllowListApi: vi.fn(),
}

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
  for (const fn of Object.values(apis))
    fn.mockReset()
  registerAppContext({ apis: apis as unknown as AppContextApis })
})

const mounted: Array<{ unmount: () => void }> = []

afterEach(() => {
  for (const wrapper of mounted.splice(0))
    wrapper.unmount()
  vi.restoreAllMocks()
})

async function render() {
  const wrapper = mount(ProfileLoginIps, {
    global: {
      plugins: [i18n],
    },
    attachTo: document.body,
  })
  mounted.push(wrapper)
  await flushPromises()
  const button = (label: string) => wrapper.findAll('button').find(b => b.text() === label)
  return {
    wrapper,
    button,
    area: () => wrapper.find('textarea'),
  }
}

describe('登录 IP 白名单', () => {
  it('一键加入当前 IP，保存后换上后端规整过的名单', async () => {
    const success = vi.spyOn(toast, 'success')
    apis.getLoginIpAllowListApi.mockResolvedValue({
      ipAllowList: ['10.0.1.0/24'],
      currentIp: '10.0.0.1',
      enabled: true,
    })
    apis.saveLoginIpAllowListApi.mockResolvedValue({
      ipAllowList: ['10.0.1.0/24', '10.0.0.1'],
      currentIp: '10.0.0.1',
      enabled: true,
    })
    const { wrapper, button, area } = await render()
    expect(wrapper.text()).toContain('当前 IP：10.0.0.1')
    expect(area().element.value).toBe('10.0.1.0/24')
    expect(wrapper.text()).not.toContain('系统暂时关闭了登录 IP 核对')

    await button('加入当前 IP')!.trigger('click')
    expect(area().element.value).toBe('10.0.1.0/24\n10.0.0.1')
    // 已经在名单里就不再给按钮
    expect(button('加入当前 IP')).toBeUndefined()

    await button('保存')!.trigger('click')
    await flushPromises()
    expect(apis.saveLoginIpAllowListApi).toHaveBeenCalledWith(['10.0.1.0/24', '10.0.0.1'])
    expect(success).toHaveBeenCalledWith('登录 IP 白名单已保存')
  })

  it('写错的报在输入框下方、不发请求；被拒提示后端文案，输入留着', async () => {
    const danger = vi.spyOn(toast, 'danger')
    apis.getLoginIpAllowListApi.mockResolvedValue({ ipAllowList: [], currentIp: '10.0.0.1', enabled: true })
    const { wrapper, button, area } = await render()
    await area().setValue('10.0.0.300')
    await button('保存')!.trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('第 1 条 10.0.0.300 不是合法的 IP 或 CIDR 网段')
    expect(apis.saveLoginIpAllowListApi).not.toHaveBeenCalled()

    apis.saveLoginIpAllowListApi.mockRejectedValue(new ApiError(400, { code: 'IDENTITY_VALIDATION_034', detail: '名单里要包含你当前的 IP 10.0.0.1' }))
    await area().setValue('10.0.1.0/24')
    await button('保存')!.trigger('click')
    await flushPromises()
    expect(danger).toHaveBeenCalledWith('名单里要包含你当前的 IP 10.0.0.1')
    expect(area().element.value).toBe('10.0.1.0/24')
  })

  it('后端没在核对时说明；取不到名单时提示且不给编辑', async () => {
    apis.getLoginIpAllowListApi.mockResolvedValue({ ipAllowList: [], currentIp: null, enabled: false })
    const off = await render()
    expect(off.wrapper.text()).toContain('系统暂时关闭了登录 IP 核对')
    expect(off.wrapper.text()).toContain('当前 IP：未能识别')
    expect(off.button('加入当前 IP')).toBeUndefined()

    const danger = vi.spyOn(toast, 'danger')
    apis.getLoginIpAllowListApi.mockRejectedValue(new Error('服务不可用'))
    const failed = await render()
    expect(danger).toHaveBeenCalledWith('服务不可用')
    expect(failed.wrapper.find('textarea').exists()).toBe(false)
  })
})
