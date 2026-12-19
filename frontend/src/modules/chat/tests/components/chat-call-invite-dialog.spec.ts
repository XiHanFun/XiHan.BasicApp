/**
 * ChatCallInviteDialog.vue：点名邀请时哪些人能点
 *
 * 锁定：不在线的不能新选；已经选中的随时能取消，选中之后掉线了也一样
 */
import { shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import ChatCallInviteDialog from '@/modules/chat/components/ChatCallInviteDialog.vue'
import { useChatStore } from '@/modules/chat/store'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

/** 对话框里用到的那部分状态 */
interface DialogState {
  members: { userId: string, userName: string }[]
  maxInvitees: null | number
  userIds: string[]
  collection: { value: string, disabled: boolean }[]
  handleValueChange: (next: string[]) => void
}

beforeEach(() => {
  setActivePinia(createPinia())
})

function setup(maxInvitees = 5) {
  const wrapper = shallowMount(ChatCallInviteDialog, {
    props: { conversationId: 'c-1', media: 'Voice' },
  })
  const state = wrapper.vm as unknown as DialogState
  state.maxInvitees = maxInvitees
  state.members = ['a', 'b', 'c'].map(userId => ({ userId, userName: userId }))
  return {
    wrapper,
    state,
    store: useChatStore(),
  }
}

/** 列表里点不了的人 */
function disabledOf(state: DialogState): string[] {
  return state.collection.filter(item => item.disabled).map(item => item.value)
}

describe('能不能点', () => {
  it('选中之后掉线的还能点，取消得了；没选中的不在线就点不了', () => {
    const { wrapper, state, store } = setup()
    store.notePresence([
      { userId: 'a', isOnline: true },
      { userId: 'b', isOnline: true },
    ])
    state.userIds = ['a']
    store.applyPresenceChanged({ userId: 'a', isOnline: false } as never)

    expect(disabledOf(state)).toEqual(['c'])
    state.handleValueChange([])
    expect(state.userIds).toEqual([])
    // 取消之后就和别的离线成员一样
    expect(disabledOf(state)).toEqual(['a', 'c'])
    wrapper.unmount()
  })

  it('选满之后只有已选中的还能点', () => {
    const { wrapper, state, store } = setup(1)
    store.notePresence([
      { userId: 'a', isOnline: true },
      { userId: 'b', isOnline: true },
    ])
    state.userIds = ['a']
    expect(disabledOf(state)).toEqual(['b', 'c'])
    wrapper.unmount()
  })
})
