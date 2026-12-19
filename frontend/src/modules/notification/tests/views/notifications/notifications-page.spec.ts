/**
 * 通知公告页：运营数据抽屉里的催办
 *
 * 锁定：催办前说的人数就是后端会推给的人数，要求确认的通知连读了没确认的一起算
 */
import { shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import NotificationsPage from '@/modules/notification/views/notifications/index.vue'
import { XPopconfirm } from '~/components'
import { useAuthStore } from '~/stores'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string, values?: { count?: number }) => (values?.count === undefined
      ? key
      : `${key}:${values.count}`),
    locale: { value: 'zh-CN' },
  }),
}))

/** 页面里用到的那部分状态 */
interface PageState {
  statsVisible: boolean
  statsRow: { id: string, title: string, broadcast: boolean }
  readStats: object
}

beforeEach(() => {
  setActivePinia(createPinia())
  useAuthStore().permissions = {
    permissions: ['notification.notifications.publish'],
    roles: [],
    menus: [],
    pages: [],
    isPlatform: false,
  } as never
})

describe('催办', () => {
  it.each([
    ['只要求阅读：说未读的人数', false, 'notification.notifications.stats_remind_confirm:3'],
    ['要求确认：读了没确认的也算在内', true, 'notification.notifications.stats_remind_confirm_pending:6'],
  ])('%s', async (_, needConfirm, text) => {
    const wrapper = shallowMount(NotificationsPage, {
      global: {
        renderStubDefaultSlot: true,
      },
    })
    const state = wrapper.vm as unknown as PageState
    state.statsVisible = true
    state.statsRow = { id: 'n-1', title: '停机公告', broadcast: false }
    state.readStats = {
      notificationId: 'n-1',
      recipientCount: 10,
      readCount: 7,
      unreadCount: 3,
      needConfirm,
      confirmedCount: 4,
      tenants: null,
    }
    await nextTick()
    const reminders = wrapper.findAllComponents(XPopconfirm).map(item => item.props('description'))
    expect(reminders).toContain(text)
    wrapper.unmount()
  })
})
