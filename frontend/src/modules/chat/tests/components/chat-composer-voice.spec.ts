/**
 * ChatComposer.vue 的语音面板：按住说话、松手发送
 *
 * 锁定：录满 60 秒自己停了，松手时那段照样发出去；等麦克风授权时松手就不录也不提示；
 * 没按着的松手与滑出不算，按一次只发一条
 */
import type { Mock } from 'vitest'
import type { Ref } from 'vue'
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, ref } from 'vue'
import { setChatApi } from '@/modules/chat/api-contract'
import ChatComposer from '@/modules/chat/components/ChatComposer.vue'
import { useChatStore } from '@/modules/chat/store'
import { toast } from '~/composables'
import { useUserStore } from '~/stores'

/** 录音替身：什么时候在录、停下拿到什么都由用例定 */
interface FakeRecorder {
  supported: Ref<boolean>
  recording: Ref<boolean>
  starting: Ref<boolean>
  elapsed: Ref<number>
  start: Mock<() => Promise<void>>
  stop: Mock<() => Promise<{ file: File, durationSeconds: number }>>
  cancel: Mock<() => void>
}
const recorder = vi.hoisted(() => ({ current: null as unknown as FakeRecorder }))

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))
vi.mock('@/modules/chat/composables/useVoiceRecorder', () => ({
  useVoiceRecorder: () => recorder.current,
}))

/** 输入框替身：进语音面板时会让它失焦 */
const XInput = defineComponent({
  name: 'XInput',
  setup(_, { expose }) {
    expose({
      el: null,
      focus: () => {},
      blur: () => {},
    })
    return () => null
  },
})

const clip = {
  file: new File(['voice'], 'voice.webm'),
  durationSeconds: 60,
}

beforeEach(() => {
  setActivePinia(createPinia())
  // 能发言才有语音面板
  vi.spyOn(useUserStore(), 'hasPermission').mockReturnValue(true)
  recorder.current = {
    supported: ref(true),
    recording: ref(false),
    starting: ref(false),
    elapsed: ref(0),
    start: vi.fn(async () => {
      recorder.current.recording.value = true
    }),
    stop: vi.fn(async () => {
      recorder.current.recording.value = false
      return clip
    }),
    cancel: vi.fn(() => {
      recorder.current.recording.value = false
      recorder.current.starting.value = false
    }),
  }
})

/** 打开语音面板，返回说话钮与记下发送的间谍 */
async function openPanel() {
  setChatApi({
    uploadAttachment: async () => ({ fileId: 'f-1', fileName: 'voice.webm', fileSize: 5 }),
  } as never)
  const send = vi.spyOn(useChatStore(), 'sendMessage').mockResolvedValue(undefined as never)
  const wrapper = shallowMount(ChatComposer, {
    props: { conversationId: 'c-1' },
    global: {
      stubs: { XInput },
    },
  });
  (wrapper.vm as unknown as { enterVoiceMode: () => void }).enterVoiceMode()
  await flushPromises()
  return {
    wrapper,
    orb: wrapper.find('.chat-voice-orb'),
    send,
  }
}

describe('按住说话', () => {
  it('松手即发，抬起后跟着的滑出不再发一次', async () => {
    const { wrapper, orb, send } = await openPanel()
    await orb.trigger('pointerdown')
    await orb.trigger('pointerup')
    await orb.trigger('pointerleave')
    await flushPromises()

    expect(recorder.current.stop).toHaveBeenCalledTimes(1)
    expect(send).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({
      messageType: 'Voice',
      attachments: [
        expect.objectContaining({ fileId: 'f-1', durationSeconds: 60 }),
      ],
    }))
    wrapper.unmount()
  })

  it('录满自动停之后才松手：那段照样发出去', async () => {
    const { wrapper, orb, send } = await openPanel()
    await orb.trigger('pointerdown')
    // 到上限录音自己停了，手还按着
    recorder.current.recording.value = false
    await orb.trigger('pointerup')
    await flushPromises()

    expect(send).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })

  it('等麦克风授权时松手：放弃这一次，不提示说得太短', async () => {
    const { wrapper, orb, send } = await openPanel()
    recorder.current.start.mockImplementation(async () => {
      recorder.current.starting.value = true
    })
    const warning = vi.spyOn(toast, 'warning')
    await orb.trigger('pointerdown')
    await orb.trigger('pointerleave')
    await flushPromises()

    expect(recorder.current.cancel).toHaveBeenCalledTimes(1)
    expect(recorder.current.stop).not.toHaveBeenCalled()
    expect(warning).not.toHaveBeenCalled()
    expect(send).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  it('没按着时指针划过不处理', async () => {
    const { wrapper, orb, send } = await openPanel()
    await orb.trigger('pointerleave')
    await flushPromises()

    expect(recorder.current.stop).not.toHaveBeenCalled()
    expect(send).not.toHaveBeenCalled()
    wrapper.unmount()
  })
})
