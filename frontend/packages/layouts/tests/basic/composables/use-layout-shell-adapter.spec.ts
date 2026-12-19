/**
 * 命令面板的「折叠 / 展开侧栏」：手机宽度开合抽屉，其余宽度收成图标条或展开，各种宽度下都看得到变化
 */
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { nextTick } from 'vue'
import { createMemoryHistory, createRouter } from 'vue-router'
import { useLayoutShellAdapter } from '~/layouts/basic/composables/use-layout-shell-adapter'
import { useAppStore, useLayoutBridgeStore } from '~/stores'

const originalWidth = window.innerWidth

/** 按视口宽度挂一个壳层适配 */
async function mountShell(width: number) {
  window.innerWidth = width
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/:rest(.*)*',
        component: { template: '<div />' },
      },
    ],
  })
  await router.push('/')
  let shell!: ReturnType<typeof useLayoutShellAdapter>
  const wrapper = mount({
    setup() {
      shell = useLayoutShellAdapter()
      return () => null
    },
  }, {
    global: {
      plugins: [router],
    },
  })
  return { shell, wrapper }
}

beforeEach(() => {
  localStorage.clear()
  setActivePinia(createPinia())
})

afterEach(() => {
  window.innerWidth = originalWidth
})

describe('命令面板切换侧栏', () => {
  it('手机宽度：开合抽屉，不改收起偏好', async () => {
    const { shell, wrapper } = await mountShell(600)
    const collapsed = useAppStore().sidebarCollapsed
    expect(shell.showSider.value).toBe(false)

    useLayoutBridgeStore().requestSidebarToggle()
    await nextTick()
    expect(shell.showSider.value).toBe(true)

    useLayoutBridgeStore().requestSidebarToggle()
    await nextTick()
    expect(shell.showSider.value).toBe(false)
    expect(useAppStore().sidebarCollapsed).toBe(collapsed)
    wrapper.unmount()
  })

  // 768 起就是桌面布局，侧栏不再是抽屉：960 以下也得收得起来
  it.each([768, 959, 1280])('宽度 %i：收成图标条并记进偏好，再点一次展开', async (width) => {
    const { shell, wrapper } = await mountShell(width)
    expect(shell.showSider.value).toBe(true)
    expect(shell.sidebarCollapse.value).toBe(false)

    useLayoutBridgeStore().requestSidebarToggle()
    await nextTick()
    expect(shell.sidebarCollapse.value).toBe(true)
    expect(useAppStore().sidebarCollapsed).toBe(true)
    expect(shell.showSider.value).toBe(true)

    useLayoutBridgeStore().requestSidebarToggle()
    await nextTick()
    expect(shell.sidebarCollapse.value).toBe(false)
    expect(useAppStore().sidebarCollapsed).toBe(false)
    wrapper.unmount()
  })
})
