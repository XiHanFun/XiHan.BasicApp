/**
 * NumberingAllocationDrawer.vue：打开与搜索各取一次
 *
 * 锁定：换规则时清空关键词不算搜索，只取一次；输入停下一会儿才按关键词取
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import NumberingAllocationDrawer from '@/modules/settings/views/numbering-rules/components/NumberingAllocationDrawer.vue'
import { XInput } from '~/components'
import { numberingRules } from '~/contracts'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

beforeEach(() => {
  vi.useFakeTimers()
})

afterEach(() => {
  vi.useRealTimers()
})

describe('发号记录抽屉', () => {
  it('搜过之后换一条规则：关键词清空，只按新规则取一次', async () => {
    const allocations = vi.spyOn(numberingRules, 'allocations').mockResolvedValue({ items: [], total: 0 } as never)
    const wrapper = shallowMount(NumberingAllocationDrawer, {
      props: { show: false, rule: null },
      global: {
        renderStubDefaultSlot: true,
      },
    })
    await wrapper.setProps({
      show: true,
      rule: { id: 'r-1', code: 'order' } as never,
    })
    await flushPromises()
    expect(allocations).toHaveBeenCalledTimes(1)

    // 连着输入：停下来才取一次
    const input = wrapper.findComponent(XInput)
    input.vm.$emit('update:value', 'a')
    await vi.advanceTimersByTimeAsync(100)
    input.vm.$emit('update:value', 'ab')
    await vi.advanceTimersByTimeAsync(1000)
    expect(allocations).toHaveBeenCalledTimes(2)
    expect(allocations).toHaveBeenLastCalledWith(expect.objectContaining({ id: 'r-1', keyword: 'ab' }))

    await wrapper.setProps({
      rule: { id: 'r-2', code: 'invoice' } as never,
    })
    await vi.advanceTimersByTimeAsync(1000)
    expect(input.props('value')).toBe('')
    expect(allocations).toHaveBeenCalledTimes(3)
    expect(allocations).toHaveBeenLastCalledWith(expect.objectContaining({ id: 'r-2', keyword: null }))
    wrapper.unmount()
  })
})
