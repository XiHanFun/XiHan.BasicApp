/**
 * 标签总览的键盘操作：焦点在搜索框或卡片上都只响应一次，方向键一次挪一格、回车跳到眼前那一张；
 * 关闭卡片：页面拦下离开时标签留着
 */
import type { TabItem } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import { createMemoryHistory, createRouter } from 'vue-router'
import AppTabOverview from '~/layouts/basic/components/AppTabOverview.vue'
import { i18n } from '~/locales'
import { useLayoutBridgeStore, useTabbarStore } from '~/stores'

function tab(path: string): TabItem {
  return {
    key: path,
    path,
    title: path,
    closable: true,
  } as TabItem
}

/** 打开总览：四个标签，当前停在第一个 */
async function openOverview() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/:rest(.*)*',
        component: { template: '<div />' },
      },
    ],
  })
  await router.push('/a')
  const tabbar = useTabbarStore()
  for (const path of ['/b', '/c', '/d', '/a'])
    tabbar.ensureTab(tab(path))
  tabbar.moveTab('/a', '/b')
  const wrapper = mount(AppTabOverview, {
    global: {
      plugins: [i18n, router],
    },
    attachTo: document.body,
  })
  const push = vi.spyOn(router, 'push')
  useLayoutBridgeStore().requestOpenTabOverview()
  await flushPromises()
  return { push, router, tabbar, wrapper }
}

/** 在某个元素上按一个键 */
async function press(target: Element, key: string): Promise<void> {
  target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }))
  await flushPromises()
}

function cards(): HTMLElement[] {
  return [
    ...document.body.querySelectorAll<HTMLElement>('[data-overview-card]'),
  ]
}

/** 键盘选中的是第几张 */
function focusedIndex(): number {
  return cards().findIndex(card => card.classList.contains('is-focused'))
}

beforeEach(() => {
  setActivePinia(createPinia())
  // jsdom 没有 scrollIntoView
  Element.prototype.scrollIntoView = vi.fn()
})

describe('标签总览的键盘操作', () => {
  it('搜索框里按方向键：一次挪一格', async () => {
    const { wrapper } = await openOverview()
    const input = document.body.querySelector('.tab-ov__input')!
    expect(focusedIndex()).toBe(0)

    await press(input, 'ArrowRight')
    expect(focusedIndex()).toBe(1)
    await press(input, 'ArrowRight')
    expect(focusedIndex()).toBe(2)
    await press(input, 'ArrowLeft')
    expect(focusedIndex()).toBe(1)
    wrapper.unmount()
  })

  it('搜索框里按回车：跳到选中的那一张，只跳一次', async () => {
    const { push, wrapper } = await openOverview()
    const input = document.body.querySelector('.tab-ov__input')!
    await press(input, 'ArrowRight')
    await press(input, 'Enter')

    expect(push.mock.calls).toEqual([
      ['/b'],
    ])
    wrapper.unmount()
  })

  it('用 Tab 停到别的卡片上按回车：跳到焦点所在的那一张', async () => {
    const { push, router, wrapper } = await openOverview()
    // 方向键选中的是第二张，焦点在第四张上
    await press(document.body.querySelector('.tab-ov__input')!, 'ArrowRight')
    await press(cards()[3]!, 'Enter')

    expect(push.mock.calls).toEqual([
      ['/d'],
    ])
    expect(router.currentRoute.value.fullPath).toBe('/d')
    wrapper.unmount()
  })

  it.each(['.tab-ov-card__close-btn', '.tab-ov__close-btn'])('焦点在关闭钮上按回车（%s）：交给那个钮，不跳转', async (selector) => {
    const { push, wrapper } = await openOverview()
    const event = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true })
    document.body.querySelector(selector)!.dispatchEvent(event)
    await flushPromises()

    expect(push).not.toHaveBeenCalled()
    // 没有拦下缺省行为，浏览器才会接着点下那个钮
    expect(event.defaultPrevented).toBe(false)
    wrapper.unmount()
  })
})

describe('标签总览里关掉一张卡片', () => {
  /** 点第一张卡片（正在看的那一页）的关闭钮 */
  async function closeCurrent(): Promise<void> {
    cards()[0]!.querySelector<HTMLElement>('.tab-ov-card__close-btn')!.click()
    await flushPromises()
  }

  it('正在看的页面放行：标签关掉，跳到接替它的那一页', async () => {
    const { router, tabbar, wrapper } = await openOverview()
    await closeCurrent()

    expect(tabbar.tabKeys).toEqual(['/b', '/c', '/d'])
    expect(router.currentRoute.value.fullPath).toBe('/b')
    wrapper.unmount()
  })

  it('正在看的页面要留下：标签也留着', async () => {
    const { router, tabbar, wrapper } = await openOverview()
    router.beforeEach(() => false)
    await closeCurrent()

    expect(tabbar.tabKeys).toEqual(['/a', '/b', '/c', '/d'])
    expect(router.currentRoute.value.fullPath).toBe('/a')
    wrapper.unmount()
  })

  it('页面拦下离开时总览已经收起，不盖住它弹的确认框', async () => {
    const { router, wrapper } = await openOverview()
    let covered: boolean | undefined
    router.beforeEach(async () => {
      await nextTick()
      covered = cards().length > 0
      return false
    })
    await closeCurrent()

    expect(covered).toBe(false)
    wrapper.unmount()
  })

  it('关别的标签不用离开页面：总览还开着，可以接着关', async () => {
    const { tabbar, wrapper } = await openOverview()
    cards()[1]!.querySelector<HTMLElement>('.tab-ov-card__close-btn')!.click()
    await flushPromises()

    expect(tabbar.tabKeys).toEqual(['/a', '/c', '/d'])
    expect(cards()).toHaveLength(3)
    wrapper.unmount()
  })
})
