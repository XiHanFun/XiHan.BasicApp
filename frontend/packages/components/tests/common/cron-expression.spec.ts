/**
 * CronExpression.vue：构建器与输入框同步
 *
 * 锁定：打开构建器改别的字段时，按名称写的星期区间与写成 7 的周日还是原来的意思；只打开不改不往外发
 */
import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it, vi } from 'vitest'
import CronExpression from '~/components/common/CronExpression.vue'
import { i18n } from '~/locales'

afterEach(() => {
  document.body.innerHTML = ''
})

/** 构建器里「包含秒」的开关，弹窗装好才有 */
function secondsSwitch(): Promise<HTMLElement> {
  return vi.waitFor(() => {
    const found = document.querySelector<HTMLElement>('[data-scope="switch"][data-part="control"], [role="switch"]')
    if (!found)
      throw new Error('构建器还没打开')
    return found
  })
}

describe('构建器', () => {
  it.each([
    ['0 0 9 * * MON-FRI', '0 9 * * 1-5'],
    ['0 0 9 * * 7', '0 9 * * 0'],
    ['0 30 8 * JAN-MAR ?', '30 8 * 1-3 ?'],
  ])('%s 关掉秒 → %s', async (value, expected) => {
    const wrapper = mount(CronExpression, {
      props: { value },
      attachTo: document.body,
      global: {
        plugins: [i18n],
      },
    })
    await wrapper.find('button').trigger('click')
    const toggle = await secondsSwitch()
    expect(wrapper.emitted('update:value')).toBeUndefined()

    toggle.click()
    await flushPromises()

    expect(wrapper.emitted('update:value')?.at(-1)).toEqual([expected])
    wrapper.unmount()
  })
})
