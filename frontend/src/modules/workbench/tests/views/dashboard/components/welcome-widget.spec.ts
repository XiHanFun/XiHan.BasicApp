/**
 * 欢迎小组件：问候里的名称取站点设置的系统名，换了就跟着变
 */
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it } from 'vitest'
import { nextTick } from 'vue'
import WelcomeWidget from '@/modules/workbench/views/dashboard/components/WelcomeWidget.vue'
import { i18n } from '~/locales'
import { DEFAULT_SITE_NAME, useSiteStore } from '~/stores'

beforeEach(() => {
  setActivePinia(createPinia())
  i18n.global.locale.value = 'zh-CN'
})

describe('欢迎小组件', () => {
  it('问候取系统名，没设时用缺省的，设了随之更新', async () => {
    const wrapper = mount(WelcomeWidget, {
      global: {
        plugins: [i18n],
      },
    })
    expect(wrapper.find('h3').text()).toBe(`欢迎使用 ${DEFAULT_SITE_NAME}`)

    useSiteStore().profile = { name: 'Contoso 门户' } as never
    await nextTick()
    expect(wrapper.find('h3').text()).toBe('欢迎使用 Contoso 门户')
  })
})
