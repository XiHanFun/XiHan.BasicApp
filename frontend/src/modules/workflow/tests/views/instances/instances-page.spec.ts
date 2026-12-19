/**
 * 流程实例页（instances/index.vue）的行操作与详情抽屉
 *
 * 锁定：没结束的实例都能取消与终止，故障的也在内；连着打开两条详情只认最后一次
 */
import type { PageSchema } from '~/components'
import { shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import InstancesPage from '@/modules/workflow/views/instances/index.vue'
import { toast } from '~/composables'
import { workflowInstances } from '~/contracts'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

/** 页面里用到的那部分状态 */
interface PageState {
  schema: PageSchema
  detailData: { instance: { id: string } } | null
  detailLoading: boolean
  handleDetail: (row: object) => Promise<void>
}

function setup() {
  const wrapper = shallowMount(InstancesPage)
  return { wrapper, state: wrapper.vm as unknown as PageState }
}

beforeEach(() => {
  setActivePinia(createPinia())
})

describe('行操作', () => {
  it.each([
    ['Running', true],
    ['Suspended', true],
    ['Faulted', true],
    ['Completed', false],
    ['Canceled', false],
    ['Terminated', false],
  ])('%s 的实例能不能取消、终止与跳转：%s', (status, expected) => {
    const { wrapper, state } = setup()
    for (const key of ['cancel', 'terminate', 'jump']) {
      const action = state.schema.actions!.find(item => item.key === key)!
      expect((action.visible as (row: object) => boolean)({ status }), key).toBe(expected)
    }
    wrapper.unmount()
  })
})

describe('详情抽屉', () => {
  it.each(['ok', 'fail'] as const)('先点的实例后回来（%s）也不覆盖，不报它的错', async (outcome) => {
    const danger = vi.spyOn(toast, 'danger')
    let finish!: () => void
    const gate = new Promise<void>((resolve) => {
      finish = resolve
    })
    vi.spyOn(workflowInstances, 'get').mockImplementation(async ({ id }) => {
      if (id === 'i-1') {
        await gate
        if (outcome === 'fail')
          throw new Error('超时')
      }
      return {
        instance: { id },
        nodes: [],
        waits: [],
      } as never
    })
    const { wrapper, state } = setup()
    const first = state.handleDetail({ id: 'i-1' })
    await state.handleDetail({ id: 'i-2' })

    finish()
    await first
    expect(state.detailData?.instance.id).toBe('i-2')
    expect(state.detailLoading).toBe(false)
    expect(danger).not.toHaveBeenCalled()
    wrapper.unmount()
  })
})
