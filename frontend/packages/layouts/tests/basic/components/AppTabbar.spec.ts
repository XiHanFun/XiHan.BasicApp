/**
 * 标签栏右键菜单的「关闭左侧 / 右侧」：把正在看的页面也关掉时跳到右键的那个标签，没关到就留在原页
 */
import type { TabItem } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import AppTabbar from '~/layouts/basic/components/AppTabbar.vue'
import TabbarContextMenu from '~/layouts/basic/components/tabbar/TabbarContextMenu.vue'
import { i18n } from '~/locales'
import { useTabbarStore } from '~/stores'

function tab(path: string): TabItem {
  return {
    key: path,
    path,
    title: path,
    closable: true,
  } as TabItem
}

/** 挂上标签栏：标签 /a /b /c，正在看 current */
async function mountTabbar(current: string) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/:rest(.*)*',
        component: { template: '<div />' },
      },
    ],
  })
  await router.push(current)
  const tabbar = useTabbarStore()
  for (const path of ['/a', '/b', '/c'])
    tabbar.ensureTab(tab(path))
  tabbar.setActiveTab(current)
  const wrapper = mount(AppTabbar, {
    global: {
      plugins: [i18n, router],
    },
    attachTo: document.body,
  })
  await flushPromises()

  /** 右键某个标签，选一项 */
  async function choose(path: string, key: string): Promise<void> {
    const item = wrapper.findAll('[data-tab-item]').find(node => node.text().includes(path))!
    await item.trigger('contextmenu')
    wrapper.findComponent(TabbarContextMenu).vm.$emit('select', key)
    await flushPromises()
  }
  return { choose, router, tabbar, wrapper }
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.stubGlobal('ResizeObserver', class {
    observe() {}
    unobserve() {}
    disconnect() {}
  })
})

describe('右键菜单关闭一侧的标签', () => {
  it.each([
    [
      'closeLeft',
      '/a',
      '/c',
      ['/c'],
    ],
    [
      'closeRight',
      '/c',
      '/a',
      ['/a'],
    ],
  ] as const)('%s 把正在看的页面也关了：跳到右键的那个标签', async (key, current, target, left) => {
    const { choose, router, tabbar, wrapper } = await mountTabbar(current)
    await choose(target, key)

    expect(tabbar.tabs.map(item => item.path)).toEqual(left)
    expect(tabbar.activeTab).toBe(target)
    expect(router.currentRoute.value.fullPath).toBe(target)
    wrapper.unmount()
  })

  it('没关到正在看的页面：留在原页', async () => {
    const { choose, router, tabbar, wrapper } = await mountTabbar('/c')
    await choose('/b', 'closeLeft')

    expect(tabbar.tabs.map(item => item.path)).toEqual(['/b', '/c'])
    expect(router.currentRoute.value.fullPath).toBe('/c')
    wrapper.unmount()
  })

  it('正在看的页面本来就没有标签：不被带走', async () => {
    const { choose, router, wrapper } = await mountTabbar('/hidden')
    await choose('/b', 'closeLeft')

    expect(router.currentRoute.value.fullPath).toBe('/hidden')
    wrapper.unmount()
  })
})
