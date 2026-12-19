/**
 * 图标选择器列图标：装过一次的图标集来回切不再等，没装上的（断网、分包加载失败）下次打开再试
 */
import { flushPromises, mount } from '@vue/test-utils'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { i18n } from '~/locales'

const { loadIconNames } = vi.hoisted(() => ({
  loadIconNames: vi.fn<(prefix: string) => Promise<string[]>>(),
}))

vi.mock('~/iconify/offline', async importOriginal => ({
  ...await importOriginal<typeof import('~/iconify/offline')>(),
  loadIconNames,
}))

const { default: IconPicker } = await import('~/iconify/IconPicker.vue')

/** 点开弹窗，等内容挂上 */
async function openPicker(wrapper: ReturnType<typeof mountPicker>): Promise<void> {
  await wrapper.find('.icon-picker-trigger').trigger('click')
  await vi.waitFor(() => expect(closeTrigger()).not.toBeNull())
  await flushPromises()
}

/** 关掉弹窗再点开 */
async function reopen(wrapper: ReturnType<typeof mountPicker>): Promise<void> {
  closeTrigger()!.click()
  await flushPromises()
  await openPicker(wrapper)
}

function closeTrigger(): HTMLElement | null {
  return document.body.querySelector<HTMLElement>('[data-scope="dialog"][data-part="close-trigger"]')
}

/** 弹窗里列出来的图标 */
function listed(): string[] {
  return [
    ...document.body.querySelectorAll('.icon-picker-cell'),
  ].map(cell => cell.getAttribute('aria-label') ?? '')
}

function mountPicker() {
  return mount(IconPicker, {
    global: {
      plugins: [i18n],
    },
    attachTo: document.body,
  })
}

beforeEach(() => {
  loadIconNames.mockReset()
})

describe('列出图标集的图标', () => {
  it('这次没装上：不当成空图标集记住，重新打开再取一次', async () => {
    loadIconNames.mockResolvedValue([])
    const wrapper = mountPicker()
    await openPicker(wrapper)
    expect(listed()).toEqual([])

    // 网络恢复
    loadIconNames.mockResolvedValue(['house', 'search'])
    await reopen(wrapper)
    expect(listed()).toEqual(['lucide:house', 'lucide:search'])
    wrapper.unmount()
  })

  it('装上了：重新打开直接用列好的，不再取', async () => {
    loadIconNames.mockResolvedValue(['house'])
    const wrapper = mountPicker()
    await openPicker(wrapper)
    await reopen(wrapper)

    expect(listed()).toEqual(['lucide:house'])
    expect(loadIconNames).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })
})
