/**
 * 正文路由出口的页面缓存：每个标签各有一份，关掉或刷新一个标签只作废它自己的那份
 */
import type { TabItem } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, onUnmounted, ref } from 'vue'
import { createMemoryHistory, createRouter } from 'vue-router'
import LayoutContentRenderer from '~/layouts/basic/core/LayoutContentRenderer.vue'
import { useTabbarStore } from '~/stores'

const unmounted = vi.fn()

/** 点一下加一的页面，数字就是它有没有被重建的凭据 */
const CounterPage = defineComponent({
  name: 'CounterPage',
  setup() {
    const count = ref(0)
    onUnmounted(unmounted)
    return () => h('button', {
      onClick: () => count.value++,
    }, String(count.value))
  },
})

function tab(path: string, keepAlive = true): TabItem {
  return {
    key: path,
    path,
    title: path,
    closable: true,
    keepAlive,
  }
}

/** 挂上正文出口，停在 path；地址变化时像守卫那样登记标签 */
async function mountRenderer(path: string, keepAlive = true) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/counter', name: 'CounterPage', component: CounterPage },
      {
        path: '/other',
        name: 'Other',
        component: {
          render: () => h('p', '别的页面'),
        },
      },
    ],
  })
  const tabbar = useTabbarStore()
  router.beforeEach((to) => {
    if (to.path === '/counter')
      tabbar.ensureTab(tab(to.fullPath, keepAlive))
  })
  await router.push(path)
  const wrapper = mount(LayoutContentRenderer, {
    props: { transitionName: 'fade' },
    global: {
      plugins: [router],
    },
  })
  await flushPromises()

  /** 跳到一个地址，等页面换好 */
  async function go(target: string): Promise<void> {
    await router.push(target)
    await flushPromises()
  }
  /** 把当前页的数字点到 times */
  async function click(times: number): Promise<void> {
    for (let i = 0; i < times; i++)
      await wrapper.find('button').trigger('click')
  }
  return { click, go, tabbar, wrapper }
}

beforeEach(() => {
  setActivePinia(createPinia())
  sessionStorage.clear()
  unmounted.mockReset()
})

describe('同一路由开着两个标签', () => {
  it('切走再切回：两个标签各留各的内容', async () => {
    const { click, go, wrapper } = await mountRenderer('/counter?id=1')
    await click(3)
    await go('/counter?id=2')
    await click(1)

    await go('/counter?id=1')
    expect(wrapper.text()).toBe('3')
    await go('/counter?id=2')
    expect(wrapper.text()).toBe('1')
    wrapper.unmount()
  })

  it('关掉其中一个再打开：是新的一份，另一个不受影响', async () => {
    const { click, go, tabbar, wrapper } = await mountRenderer('/counter?id=1')
    await click(3)
    await go('/counter?id=2')
    await click(1)

    tabbar.removeTab('/counter?id=1')
    await flushPromises()
    expect(unmounted).toHaveBeenCalledTimes(1)

    await go('/counter?id=1')
    expect(wrapper.text()).toBe('0')
    await go('/counter?id=2')
    expect(wrapper.text()).toBe('1')
    wrapper.unmount()
  })

  it('地址里带逗号也认得出是哪一份', async () => {
    const { click, go, wrapper } = await mountRenderer('/counter?ids=1,2')
    await click(2)
    await go('/other')
    await go('/counter?ids=1,2')

    expect(wrapper.text()).toBe('2')
    wrapper.unmount()
  })
})

describe('刷新标签', () => {
  it('重建当前页，旧的那份随即卸载，不留在缓存里', async () => {
    const { click, tabbar, wrapper } = await mountRenderer('/counter')
    await click(2)

    tabbar.refreshTab('/counter')
    await flushPromises()

    expect(wrapper.text()).toBe('0')
    expect(unmounted).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })
})

describe('没开缓存的页面', () => {
  it('切走就卸载，再回来是新的', async () => {
    const { click, go, wrapper } = await mountRenderer('/counter', false)
    await click(2)
    await go('/other')
    expect(unmounted).toHaveBeenCalledTimes(1)

    await go('/counter')
    expect(wrapper.text()).toBe('0')
    wrapper.unmount()
  })
})
