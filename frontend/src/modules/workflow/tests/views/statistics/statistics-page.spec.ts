/**
 * 审批效率统计页（statistics/index.vue）的取数
 *
 * 锁定：连着换范围或流程只认最后一次，先发的慢响应与失败都不写进来
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import StatisticsPage from '@/modules/workflow/views/statistics/index.vue'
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
  definitionName: string | null
  stats: { summary: { started: number } } | null
  loading: boolean
}

beforeEach(() => {
  setActivePinia(createPinia())
})

describe('换筛选', () => {
  it.each(['ok', 'fail'] as const)('先发的后回来（%s）也不覆盖眼前的筛选', async (outcome) => {
    const danger = vi.spyOn(toast, 'danger')
    let finish!: () => void
    const gate = new Promise<void>((resolve) => {
      finish = resolve
    })
    vi.spyOn(workflowInstances, 'statistics').mockImplementation(async ({ definitionName }) => {
      // 没选流程的那次是进页面时发的，扣着最后才回
      if (!definitionName) {
        await gate
        if (outcome === 'fail')
          throw new Error('超时')
      }
      return {
        summary: {
          started: definitionName
            ? 2
            : 1,
        },
        nodes: [],
        approvers: [],
      } as never
    })
    const wrapper = shallowMount(StatisticsPage)
    const state = wrapper.vm as unknown as PageState
    state.definitionName = 'leave'
    await flushPromises()
    expect(state.stats?.summary.started).toBe(2)
    expect(state.loading).toBe(false)

    finish()
    await flushPromises()
    expect(state.stats?.summary.started).toBe(2)
    expect(danger).not.toHaveBeenCalled()
    wrapper.unmount()
  })
})
