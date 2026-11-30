/**
 * 个人中心「Webhook 订阅」（ProfileTabWebhooks.vue）：
 * 卡片上的事件显示当前语言的名称，悬停看主题；可订阅的事件里已没有的主题（事件下线）照旧显示主题
 */
import type { AppContextApis, MyWebhookSubscriptionItem, WebhookEventTypeItem } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { i18n } from '~/locales'
import { registerAppContext } from '~/stores'
import ProfileTabWebhooks from '~/views/_core/profile/ProfileTabWebhooks.vue'

const apis = {
  getMyWebhookSubscriptionsApi: vi.fn(),
  getWebhookEventTypesApi: vi.fn(),
}

const subscription: MyWebhookSubscriptionItem = {
  id: 'sub-1',
  name: '订单系统',
  url: 'https://partner.example.com/hooks',
  eventTypes: ['basicapp.tenancy.tenant-created', 'basicapp.crm.retired', 'basicapp.identity.user-created'],
  status: 'Enabled',
  successText: null,
  failureThreshold: 10,
  consecutiveFailures: 0,
  autoDisabledTime: null,
  remark: null,
  createdTime: '2026-11-01T00:00:00Z',
}

const eventTypes: WebhookEventTypeItem[] = [
  { type: 'basicapp.identity.user-created', name: '用户已创建', description: 'A user was created.' },
  { type: 'basicapp.tenancy.tenant-created', name: '租户已开通', description: 'A tenant was provisioned.' },
]

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
  apis.getMyWebhookSubscriptionsApi.mockReset().mockResolvedValue([subscription])
  apis.getWebhookEventTypesApi.mockReset().mockResolvedValue(eventTypes)
  registerAppContext({ apis: apis as unknown as AppContextApis })
})

async function render() {
  const wrapper = mount(ProfileTabWebhooks, {
    global: {
      plugins: [i18n],
    },
  })
  await flushPromises()
  return wrapper
}

describe('我的 Webhook 订阅页签', () => {
  it('事件显示名称、按订阅里的顺序，主题逐行进悬停提示；下线的事件显示主题', async () => {
    const events = (await render()).find('.pf-webhook__events')
    expect(events.text()).toBe('租户已开通, basicapp.crm.retired, 用户已创建')
    expect(events.attributes('title')).toBe('basicapp.tenancy.tenant-created\nbasicapp.crm.retired\nbasicapp.identity.user-created')
  })

  it('可订阅的事件没取回时照旧显示主题、不带悬停提示', async () => {
    apis.getWebhookEventTypesApi.mockRejectedValue(new Error('offline'))
    const events = (await render()).find('.pf-webhook__events')
    expect(events.text()).toBe(subscription.eventTypes.join(', '))
    expect(events.attributes('title')).toBeUndefined()
  })
})
