/**
 * 横幅公告的轮播定时器：取到公告后开始轮，卸载后不再留着，取数途中卸载也一样
 */
import type { AppContextApis, AppUserInboxDisplayItem } from '~/types'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { useBannerNotices } from '~/layouts/basic/composables/use-banner-notices'
import { registerAppContext } from '~/stores'

function notice(basicId: string): AppUserInboxDisplayItem {
  return { basicId, title: basicId } as unknown as AppUserInboxDisplayItem
}

/** 挂一个只用到横幅公告的组件；公告由用例决定何时返回 */
function mountBanner() {
  let answer: (items: AppUserInboxDisplayItem[]) => void = () => {}
  registerAppContext({
    apis: {
      userInboxApi: {
        banner: () => new Promise<AppUserInboxDisplayItem[]>((resolve) => {
          answer = resolve
        }),
      },
    } as unknown as AppContextApis,
  } as never)
  let banner!: ReturnType<typeof useBannerNotices>
  const wrapper = mount({
    setup() {
      banner = useBannerNotices()
      return () => null
    },
  })
  return {
    answer: (items: AppUserInboxDisplayItem[]) => answer(items),
    banner,
    wrapper,
  }
}

beforeEach(() => {
  vi.useFakeTimers()
  setActivePinia(createPinia())
})

afterEach(() => {
  vi.useRealTimers()
})

describe('横幅公告的轮播', () => {
  it('取到公告后按间隔轮播，卸载即停', async () => {
    const { answer, banner, wrapper } = mountBanner()
    answer([
      notice('a'),
      notice('b'),
    ])
    await flushPromises()

    vi.advanceTimersByTime(5000)
    expect(banner.activeIndex.value).toBe(1)

    wrapper.unmount()
    expect(vi.getTimerCount()).toBe(0)
  })

  it('还没取到就卸载了：公告回来后不再开始轮播', async () => {
    const { answer, banner, wrapper } = mountBanner()
    wrapper.unmount()
    answer([
      notice('a'),
      notice('b'),
    ])
    await flushPromises()

    expect(vi.getTimerCount()).toBe(0)
    expect(banner.banners.value).toEqual([])
  })
})
