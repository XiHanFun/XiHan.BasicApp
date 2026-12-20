/**
 * 强制阅读公告的放行
 *
 * 标记失败时保留该条让用户重试；只读演示环境里后端一律拒绝写入，这次会话里算读过，访客不会被遮罩拦住
 */
import type { AppContextApis, AppUserInboxDisplayItem } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, describe, expect, it, vi } from 'vitest'
import NotificationGate from '~/layouts/basic/components/NotificationGate.vue'
import { i18n } from '~/locales'
import { ApiError, ErrorCodes } from '~/request'
import { registerAppContext, useWelcomeStore } from '~/stores'

function mandatoryItem(): AppUserInboxDisplayItem {
  return {
    basicId: 'd-1',
    notificationId: 'n-1',
    title: '安全规范更新',
    content: '请阅读',
    contentFormat: 'Text',
    priority: 'High',
    isMandatory: true,
    isBanner: false,
    isPopup: false,
  } as unknown as AppUserInboxDisplayItem
}

async function mountGate(markRead: () => Promise<unknown>) {
  setActivePinia(createPinia())
  registerAppContext({
    apis: {
      userInboxApi: {
        popup: async () => [],
        mandatoryUnread: async () => [
          mandatoryItem(),
        ],
        markRead,
        markPopupShown: async () => undefined,
      },
    } as unknown as AppContextApis,
  })
  // 欢迎层判完、没打开：公告才会出现
  useWelcomeStore().checked = true
  const wrapper = mount(NotificationGate, {
    global: {
      plugins: [i18n],
    },
    attachTo: document.body,
  })
  await flushPromises()
  return wrapper
}

function readButton(): HTMLButtonElement | undefined {
  const label = i18n.global.t('header.notification.gate.mandatory_read')
  return [
    ...document.body.querySelectorAll('button'),
  ].find(button => button.textContent?.includes(label))
}

afterEach(() => {
  document.body.innerHTML = ''
})

describe('notificationGate 强制阅读', () => {
  it('标记失败保留该条，用户可以重试', async () => {
    const markRead = vi.fn(async () => {
      throw new ApiError(503, { code: 'KERNEL_UNAVAILABLE_001' })
    })
    const wrapper = await mountGate(markRead)
    readButton()!.click()
    await flushPromises()

    expect(markRead).toHaveBeenCalledOnce()
    expect(readButton()).toBeDefined()
    wrapper.unmount()
  })

  it('只读演示环境拒绝写入时这次会话里算读过，遮罩放行', async () => {
    const markRead = vi.fn(async () => {
      throw new ApiError(403, { code: ErrorCodes.demoReadOnly })
    })
    const wrapper = await mountGate(markRead)
    expect(readButton()).toBeDefined()
    readButton()!.click()
    await flushPromises()

    expect(markRead).toHaveBeenCalledOnce()
    expect(readButton()).toBeUndefined()
    wrapper.unmount()
  })
})
