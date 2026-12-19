/**
 * ChatMessageThread.vue：会话内搜索
 *
 * 锁定：换了会话，上一个会话的关键字与结果都清掉；收起面板、清空关键字之后在途的结果不再填回来
 */
import type { ChatApiContract } from '@/modules/chat/types'
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { setChatApi } from '@/modules/chat/api-contract'
import ChatMessageThread from '@/modules/chat/components/ChatMessageThread.vue'
import { useChatStore } from '@/modules/chat/store'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

/** 消息区里用到的那部分状态 */
interface ThreadState {
  showSearch: boolean
  searchKeyword: string
  searchLoading: boolean
  searchResults: { messageId: string }[]
  searchHasMore: boolean
  runSearch: (loadMore?: boolean) => Promise<void>
  toggleSearch: () => void
}

beforeEach(() => {
  setActivePinia(createPinia())
})

/** 打开会话 c-1 的搜索；搜索请求扣着，放行才回 */
function setup() {
  let release!: () => void
  const gate = new Promise<void>((resolve) => {
    release = resolve
  })
  setChatApi({
    searchMessages: async () => {
      await gate
      return {
        items: [
          { messageId: 'm-1', conversationId: 'c-1' },
        ],
        hasMore: true,
      }
    },
  } as unknown as ChatApiContract)
  const store = useChatStore()
  store.activeConversationId = 'c-1'
  const wrapper = shallowMount(ChatMessageThread)
  const state = wrapper.vm as unknown as ThreadState
  state.toggleSearch()
  state.searchKeyword = '报表'
  return { wrapper, state, store, release }
}

describe('会话内搜索', () => {
  it('换了会话：上一个会话的关键字与结果清掉', async () => {
    const { wrapper, state, store, release } = setup()
    release()
    await state.runSearch()
    expect(state.searchResults).toHaveLength(1)

    store.activeConversationId = 'c-2'
    await flushPromises()
    expect(state).toMatchObject({ searchKeyword: '', searchResults: [], searchHasMore: false })
    wrapper.unmount()
  })

  it.each([
    [
      '换了会话',
      (_: ThreadState, store: ReturnType<typeof useChatStore>) => { store.activeConversationId = 'c-2' },
    ],
    [
      '收起了面板',
      (state: ThreadState) => state.toggleSearch(),
    ],
    [
      '清空关键字再搜',
      (state: ThreadState) => {
        state.searchKeyword = ''
        void state.runSearch()
      },
    ],
  ])('在途时%s：结果回来不再填进来', async (_, leave) => {
    const { wrapper, state, store, release } = setup()
    const searching = state.runSearch()
    leave(state, store)
    await flushPromises()
    expect(state.searchLoading).toBe(false)

    release()
    await searching
    expect(state).toMatchObject({ searchResults: [], searchHasMore: false, searchLoading: false })
    wrapper.unmount()
  })
})
