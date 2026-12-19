/**
 * WorkflowUserPicker.vue：审批人选人的检索
 *
 * 锁定：检索候选与回显已选失败都提示；连着输入只认最后一次，先发的失败不提示
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import WorkflowUserPicker from '@/modules/workflow/components/WorkflowUserPicker.vue'
import { toast } from '~/composables'
import { workflowAssignees } from '~/contracts'

const SELECTED = '11111111-1111-1111-1111-111111111111'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

/** 组件里用到的那部分状态 */
interface PickerState {
  options: { value: string }[]
  loading: boolean
  onSearch: (keyword: string) => Promise<void>
}

function user(id: string) {
  return { id, userName: id, displayName: id }
}

function setup(value: string | null = null) {
  const wrapper = shallowMount(WorkflowUserPicker, {
    props: { value },
  })
  return { wrapper, state: wrapper.vm as unknown as PickerState }
}

describe('检索失败', () => {
  it('提示原因，加载中收起', async () => {
    const danger = vi.spyOn(toast, 'danger')
    const users = vi.spyOn(workflowAssignees, 'users').mockResolvedValue({ items: [] })
    const { wrapper, state } = setup()
    await flushPromises()
    users.mockRejectedValue(new Error('服务不可用'))

    await expect(state.onSearch('张')).resolves.toBeUndefined()
    expect(danger).toHaveBeenCalledExactlyOnceWith('服务不可用')
    expect(state.loading).toBe(false)
    wrapper.unmount()
  })

  it('回显已选的人取不到也提示', async () => {
    const danger = vi.spyOn(toast, 'danger')
    vi.spyOn(workflowAssignees, 'users').mockImplementation(async ({ ids }) => {
      if (ids)
        throw new Error('取不到用户')
      return { items: [] }
    })
    const { wrapper } = setup(SELECTED)
    await flushPromises()
    expect(danger).toHaveBeenCalledExactlyOnceWith('取不到用户')
    wrapper.unmount()
  })
})

describe('连着输入', () => {
  it.each(['ok', 'fail'] as const)('先发的后回来（%s）：候选还是后一次的，不提示', async (outcome) => {
    const danger = vi.spyOn(toast, 'danger')
    let finish!: () => void
    const gate = new Promise<void>((resolve) => {
      finish = resolve
    })
    vi.spyOn(workflowAssignees, 'users').mockImplementation(async ({ keyword }) => {
      if (keyword === '张') {
        await gate
        if (outcome === 'fail')
          throw new Error('超时')
      }
      return {
        items: keyword
          ? [
              user(keyword),
            ]
          : [],
      } as never
    })
    const { wrapper, state } = setup()
    await flushPromises()
    const first = state.onSearch('张')
    await state.onSearch('张三')

    finish()
    await first
    expect(state.options.map(option => option.value)).toEqual(['张三'])
    expect(state.loading).toBe(false)
    expect(danger).not.toHaveBeenCalled()
    wrapper.unmount()
  })
})
