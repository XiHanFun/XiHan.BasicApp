/**
 * ApprovalDetailDrawer.vue：审批详情抽屉的装载
 *
 * 锁定：换一条流程时，上一条填到一半的转办对象、加签与减签用户、意见都清掉；
 * 连着打开两条只认最后一次，慢响应回来不覆盖，办理的始终是眼前这一条
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import ApprovalDetailDrawer from '@/modules/workflow/views/approvals/ApprovalDetailDrawer.vue'
import { toast } from '~/composables'
import { approvals } from '~/contracts'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

/** 抽屉里用到的那部分状态 */
interface DrawerState {
  detail: { instanceId: string } | null
  loading: boolean
  mode: string
  comment: string
  transferTarget: null | string
  addSignUsers: string[]
  removeSignUsers: string[]
}

function approval(instanceId: string) {
  return {
    instanceId,
    business: null,
    task: null,
    timeline: [],
  } as never
}

function open(instanceId: string) {
  const wrapper = shallowMount(ApprovalDetailDrawer, {
    props: { open: true, instanceId, taskId: null },
  })
  return { wrapper, state: wrapper.vm as unknown as DrawerState }
}

describe('换一条流程', () => {
  it('填到一半的办理输入都清掉，上一条选的人不会带到这一条', async () => {
    vi.spyOn(approvals, 'get').mockImplementation(async ({ id }) => approval(id))
    const { wrapper, state } = open('i-1')
    await flushPromises()
    state.mode = 'transfer'
    state.comment = '意见'
    state.transferTarget = 'u-1'
    state.addSignUsers = ['u-2']
    state.removeSignUsers = ['u-3']

    await wrapper.setProps({ instanceId: 'i-2' })
    await flushPromises()

    expect(state).toMatchObject({
      mode: 'none',
      comment: '',
      transferTarget: null,
      addSignUsers: [],
      removeSignUsers: [],
    })
    expect(state.detail?.instanceId).toBe('i-2')
    wrapper.unmount()
  })

  it.each(['ok', 'fail'] as const)('先打开的后回来（%s）也不覆盖，抽屉不因它收起', async (outcome) => {
    const danger = vi.spyOn(toast, 'danger')
    let finish!: () => void
    const gate = new Promise<void>((resolve) => {
      finish = resolve
    })
    vi.spyOn(approvals, 'get').mockImplementation(async ({ id }) => {
      if (id === 'i-1') {
        await gate
        if (outcome === 'fail')
          throw new Error('超时')
      }
      return approval(id)
    })
    const { wrapper, state } = open('i-1')
    await wrapper.setProps({ instanceId: 'i-2' })
    await flushPromises()
    expect(state.detail?.instanceId).toBe('i-2')

    finish()
    await flushPromises()

    expect(state.detail?.instanceId).toBe('i-2')
    expect(state.loading).toBe(false)
    expect(wrapper.emitted('update:open')).toBeUndefined()
    expect(danger).not.toHaveBeenCalled()
    wrapper.unmount()
  })
})
