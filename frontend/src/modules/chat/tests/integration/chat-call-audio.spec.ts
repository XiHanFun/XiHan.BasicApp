/**
 * ChatCallAudio.vue：通话声音从哪个设备出
 *
 * 锁定：选了扬声器就切过去，退回系统缺省时也切回去；从没选过的不去动它
 */
import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import ChatCallAudio from '@/modules/chat/integration/ChatCallAudio.vue'

const setSinkId = vi.fn()

// jsdom 没有选输出设备的能力，自己放一个替身
beforeEach(() => {
  setSinkId.mockReset().mockResolvedValue(undefined)
  Object.defineProperty(HTMLMediaElement.prototype, 'setSinkId', { configurable: true, value: setSinkId })
})

afterEach(() => {
  Reflect.deleteProperty(HTMLMediaElement.prototype, 'setSinkId')
})

describe('输出设备', () => {
  it('没选过扬声器：不切', async () => {
    const wrapper = mount(ChatCallAudio, {
      props: { stream: null, sinkId: null },
    })
    await flushPromises()
    expect(setSinkId).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  it('选了就切过去，退回系统缺省时切回去', async () => {
    const wrapper = mount(ChatCallAudio, {
      props: { stream: null, sinkId: 'spk-1' },
    })
    await flushPromises()
    await wrapper.setProps({ sinkId: null })
    await flushPromises()
    expect(setSinkId.mock.calls).toEqual([
      ['spk-1'],
      [''],
    ])
    wrapper.unmount()
  })

  it('换不到选的那个：报给上层', async () => {
    const failure = new Error('NotFoundError')
    setSinkId.mockRejectedValue(failure)
    const wrapper = mount(ChatCallAudio, {
      props: { stream: null, sinkId: 'gone' },
    })
    await flushPromises()
    expect(wrapper.emitted('sinkError')).toEqual([
      [failure],
    ])
    wrapper.unmount()
  })
})
