/**
 * 标签栏的关闭：把正在看的页面也关掉时跳到接替它的标签，没关到就留在原页；
 * 页面拦下离开（有没保存的内容）时标签一个都不关
 */
import type { TabItem } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { createMemoryHistory, createRouter, onBeforeRouteLeave, RouterView } from 'vue-router'
import { HOME_PATH } from '~/constants'
import AppTabbar from '~/layouts/basic/components/AppTabbar.vue'
import TabbarContextMenu from '~/layouts/basic/components/tabbar/TabbarContextMenu.vue'
import { i18n } from '~/locales'
import { useSplitViewStore, useTabbarStore } from '~/stores'

function tab(path: string): TabItem {
  return {
    key: path,
    path,
    title: path,
    closable: true,
  } as TabItem
}

/** 离开正在看的页面时问一句，返回 false 就是留下 */
const leave = vi.fn(() => true)

const Page = defineComponent({
  setup() {
    onBeforeRouteLeave(() => leave())
    return () => h('div')
  },
})

/** 挂上标签栏与内容区：标签 /a /b /c，正在看 current */
async function mountTabbar(current: string) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      ...['/a', '/b', '/c'].map(path => ({ path, name: path, component: Page })),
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
  const wrapper = mount(() => [
    h(AppTabbar),
    h(RouterView),
  ], {
    global: {
      plugins: [i18n, router],
    },
    attachTo: document.body,
  })
  await flushPromises()

  const itemOf = (path: string) => wrapper.findAll('[data-tab-item]').find(node => node.text().includes(path))!

  /** 右键某个标签，选一项 */
  async function choose(path: string, key: string): Promise<void> {
    await itemOf(path).trigger('contextmenu')
    wrapper.findComponent(TabbarContextMenu).vm.$emit('select', key)
    await flushPromises()
  }
  /** 点标签上的关闭钮 */
  async function clickClose(path: string): Promise<void> {
    await itemOf(path).find('button').trigger('click')
    await flushPromises()
  }
  /** 中键点标签 */
  async function middleClick(path: string): Promise<void> {
    await itemOf(path).trigger('auxclick', { button: 1 })
    await flushPromises()
  }
  const paths = () => tabbar.tabs.map(item => item.path)
  return {
    choose,
    clickClose,
    middleClick,
    paths,
    router,
    tabbar,
    wrapper,
  }
}

type Mounted = Awaited<ReturnType<typeof mountTabbar>>

beforeEach(() => {
  setActivePinia(createPinia())
  leave.mockReset().mockReturnValue(true)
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

/** 关掉正在看的 /b 的各种办法，以及没人拦时该剩下哪些标签、停在哪一页 */
const CLOSINGS: [string, (page: Mounted) => Promise<void>, string[], string][] = [
  [
    '点关闭钮',
    page => page.clickClose('/b'),
    ['/a', '/c'],
    '/a',
  ],
  [
    '中键',
    page => page.middleClick('/b'),
    ['/a', '/c'],
    '/a',
  ],
  [
    '菜单「关闭」',
    page => page.choose('/b', 'close'),
    ['/a', '/c'],
    '/a',
  ],
  [
    '菜单「关闭左侧」',
    page => page.choose('/c', 'closeLeft'),
    ['/c'],
    '/c',
  ],
  [
    '菜单「关闭右侧」',
    page => page.choose('/a', 'closeRight'),
    ['/a'],
    '/a',
  ],
  [
    '菜单「关闭其他」',
    page => page.choose('/c', 'closeOthers'),
    ['/c'],
    '/c',
  ],
  [
    '菜单「关闭全部」',
    page => page.choose('/b', 'closeAll'),
    [],
    HOME_PATH,
  ],
]

describe('关掉正在看的页面', () => {
  it.each(CLOSINGS)('%s：页面放行，跳到接替它的标签，只问一次', async (_name, close, left, target) => {
    const page = await mountTabbar('/b')
    await close(page)

    expect(leave).toHaveBeenCalledTimes(1)
    expect(page.paths()).toEqual(left)
    expect(page.router.currentRoute.value.fullPath).toBe(target)
    page.wrapper.unmount()
  })

  it.each(CLOSINGS)('%s：页面要留下，标签一个都不关', async (_name, close) => {
    leave.mockReturnValue(false)
    const page = await mountTabbar('/b')
    await close(page)

    expect(leave).toHaveBeenCalledTimes(1)
    expect(page.paths()).toEqual(['/a', '/b', '/c'])
    expect(page.router.currentRoute.value.fullPath).toBe('/b')
    page.wrapper.unmount()
  })

  it('接替的页面打不开：留在原页，标签也留着', async () => {
    const page = await mountTabbar('/b')
    page.router.addRoute({
      path: '/a',
      name: '/a',
      component: () => Promise.reject(new Error('chunk missing')),
    })
    page.router.onError(() => {})
    await page.clickClose('/b')

    expect(page.paths()).toEqual(['/a', '/b', '/c'])
    expect(page.router.currentRoute.value.fullPath).toBe('/b')
    page.wrapper.unmount()
  })
})

describe('关掉别的标签', () => {
  it('不惊动正在看的页面', async () => {
    leave.mockReturnValue(false)
    const page = await mountTabbar('/b')
    await page.clickClose('/a')
    await page.choose('/b', 'closeOthers')

    expect(leave).not.toHaveBeenCalled()
    expect(page.paths()).toEqual(['/b'])
    page.wrapper.unmount()
  })

  it('页面要留下时，分屏也不收起', async () => {
    leave.mockReturnValue(false)
    const page = await mountTabbar('/b')
    const split = useSplitViewStore()
    split.open('/b', '/c')
    await flushPromises()
    await page.clickClose('/b')
    expect(split.active).toBe(true)

    leave.mockReturnValue(true)
    await page.clickClose('/b')
    expect(split.active).toBe(false)
    expect(page.paths()).toEqual(['/a', '/c'])
    page.wrapper.unmount()
  })
})
