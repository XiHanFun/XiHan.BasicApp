/**
 * 访问策略页（policies/index.vue）的限流额度弹窗
 *
 * 锁定：点保存真的把额度交给后端。表单提交在组件库里走一圈，处理函数接错了只在点下去时才报错
 */
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import PoliciesPage from '@/modules/access/views/policies/index.vue'
import XEditModal from '~/components/common/XEditModal.vue'
import { policies } from '~/contracts'
import { i18n } from '~/locales'

/** 列表引擎不在这里验，只留下发行操作的入口与页面放在里面的弹窗 */
const SchemaPageStub = defineComponent({
  name: 'SchemaPage',
  props: {
    schema: { type: Object, required: true },
  },
  emits: ['action'],
  setup(_, { slots, expose }) {
    expose({
      reload: vi.fn(),
    })
    return () => h('div', slots.default?.())
  },
})

/** 从行操作打开限流额度弹窗 */
async function openRateLimit(row: object) {
  const wrapper = mount(PoliciesPage, {
    attachTo: document.body,
    global: {
      plugins: [i18n],
      stubs: { SchemaPage: SchemaPageStub },
    },
  })
  wrapper.findComponent(SchemaPageStub).vm.$emit('action', { key: 'set-rate-limit', row })
  // 弹窗打开后晚一拍才挂上内容
  const form = await vi.waitUntil(() => document.querySelector<HTMLFormElement>('[data-testid="policy-rate-limit-form"]'))
  return { wrapper, form }
}

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
})

afterEach(() => {
  vi.restoreAllMocks()
  document.body.innerHTML = ''
})

describe('限流额度弹窗', () => {
  it('提交表单把额度与限流动作一起交给后端，成功后关闭', async () => {
    const setAction = vi.spyOn(policies, 'setAction').mockResolvedValue({} as never)
    const { wrapper, form } = await openRateLimit({
      id: 'p-1',
      name: '爬虫与脚本访问',
      rateLimit: { permits: 20, periodSeconds: 60, partitionBy: 'Address' },
    })

    form.requestSubmit()
    await flushPromises()

    expect(setAction).toHaveBeenCalledExactlyOnceWith({
      id: 'p-1',
      action: 'RateLimit',
      rateLimit: { permits: 20, periodSeconds: 60, partitionBy: 'Address' },
    })
    const modal = wrapper.findAllComponents(XEditModal).find(item => item.props('title')?.includes('爬虫与脚本访问'))
    expect(modal?.props('show')).toBe(false)
    wrapper.unmount()
  })
})
