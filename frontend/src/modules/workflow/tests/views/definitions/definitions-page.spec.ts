/**
 * 流程定义页（definitions/index.vue）的详情抽屉、打开设计器、设计器保存与发起实例
 *
 * 锁定：连着打开两条详情、连着点两行的设计与编辑都只认最后一次；存进去的就是设计器里眼前这份才关掉设计器，请求途中又改过的留着接着改
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import DefinitionsPage from '@/modules/workflow/views/definitions/index.vue'
import { toast } from '~/composables'
import { workflowDefinitions, workflowInstances } from '~/contracts'

vi.mock('vue-router', () => ({
  useRouter: () => ({
    push: vi.fn(),
  }),
}))
vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string, params?: object) => params
      ? `${key}${JSON.stringify(params)}`
      : key,
    locale: { value: 'zh-CN' },
  }),
}))

/** 页面里用到的那部分状态 */
interface PageState {
  detailData: { id: string } | null
  detailLoading: boolean
  editVisible: boolean
  workflowDesignerRef: unknown
  handleDetail: (row: object) => Promise<void>
  editTargetId: string | null
  metadataVisible: boolean
  openDesign: (row: object) => Promise<void>
  openDesigner: (detail: object) => void
  openMetadata: (row: object) => Promise<void>
  handleDesignerSave: (json: string) => Promise<void>
  startForm: { name: string, version: number, displayName: string, correlationId: string, variables: string }
  startVisible: boolean
  handleStart: () => Promise<void>
}

function setup() {
  const wrapper = shallowMount(DefinitionsPage)
  return { wrapper, state: wrapper.vm as unknown as PageState }
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.spyOn(workflowDefinitions, 'businessTypes').mockResolvedValue({ items: [] })
})

describe('详情抽屉', () => {
  it.each(['ok', 'fail'] as const)('先点的流程后回来（%s）也不覆盖，不报它的错', async (outcome) => {
    const danger = vi.spyOn(toast, 'danger')
    let finish!: () => void
    const gate = new Promise<void>((resolve) => {
      finish = resolve
    })
    vi.spyOn(workflowDefinitions, 'get').mockImplementation(async ({ id }) => {
      if (id === 'd-1') {
        await gate
        if (outcome === 'fail')
          throw new Error('超时')
      }
      return { id } as never
    })
    const { wrapper, state } = setup()
    const first = state.handleDetail({ id: 'd-1' })
    const second = state.handleDetail({ id: 'd-2' })
    await second
    expect(state.detailData?.id).toBe('d-2')
    expect(state.detailLoading).toBe(false)

    finish()
    await first
    expect(state.detailData?.id).toBe('d-2')
    expect(danger).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  it('后点的还没回来时，先点的回来不收起加载中', async () => {
    const gates: Record<string, () => void> = {}
    vi.spyOn(workflowDefinitions, 'get').mockImplementation(async ({ id }) => {
      await new Promise<void>((resolve) => {
        gates[id] = resolve
      })
      return { id } as never
    })
    const { wrapper, state } = setup()
    const first = state.handleDetail({ id: 'd-1' })
    const second = state.handleDetail({ id: 'd-2' })

    gates['d-1']!()
    await first
    expect(state.detailLoading).toBe(true)
    expect(state.detailData).toBeNull()

    gates['d-2']!()
    await second
    expect(state.detailData?.id).toBe('d-2')
    wrapper.unmount()
  })
})

describe('先取定义再打开', () => {
  it.each(['ok', 'fail'] as const)('点了设计又点别的行：先点的后回来（%s）不换掉设计器里的流程，也不另开弹窗', async (outcome) => {
    const danger = vi.spyOn(toast, 'danger')
    let finish!: () => void
    const gate = new Promise<void>((resolve) => {
      finish = resolve
    })
    vi.spyOn(workflowDefinitions, 'get').mockImplementation(async ({ id }) => {
      if (id !== 'd-2') {
        await gate
        if (outcome === 'fail')
          throw new Error('超时')
      }
      return { id, document: '{}' } as never
    })
    const { wrapper, state } = setup()
    const stale = [
      state.openDesign({ id: 'd-1' }),
      state.openMetadata({ id: 'd-3' }),
    ]
    await state.openDesign({ id: 'd-2' })
    expect(state.editTargetId).toBe('d-2')

    finish()
    await Promise.all(stale)
    expect(state.editTargetId).toBe('d-2')
    expect(state.metadataVisible).toBe(false)
    expect(danger).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  it('取不到：提示原因，不打开', async () => {
    const danger = vi.spyOn(toast, 'danger')
    vi.spyOn(workflowDefinitions, 'get').mockRejectedValue(new Error('服务不可用'))
    const { wrapper, state } = setup()
    await state.openDesign({ id: 'd-1' })
    expect(danger).toHaveBeenCalledExactlyOnceWith('服务不可用')
    expect(state.editVisible).toBe(false)
    wrapper.unmount()
  })
})

describe('设计器保存', () => {
  it('存进去的就是眼前这份：关掉设计器', async () => {
    const update = vi.spyOn(workflowDefinitions, 'update').mockResolvedValue({} as never)
    const { wrapper, state } = setup()
    state.openDesigner({ id: 'd-1', document: '{}' })
    state.workflowDesignerRef = {
      markSaved: () => true,
    }

    await state.handleDesignerSave('{"nodes":[]}')
    await flushPromises()
    expect(update).toHaveBeenCalledWith({ id: 'd-1', document: '{"nodes":[]}' })
    expect(state.editVisible).toBe(false)
    wrapper.unmount()
  })

  it('请求途中又改过：设计器留着，没存进去的修改不丢', async () => {
    vi.spyOn(workflowDefinitions, 'update').mockResolvedValue({} as never)
    const success = vi.spyOn(toast, 'success')
    const { wrapper, state } = setup()
    state.openDesigner({ id: 'd-1', document: '{}' })
    const markSaved = vi.fn(() => false)
    state.workflowDesignerRef = { markSaved }

    await state.handleDesignerSave('{"nodes":[]}')
    await flushPromises()
    expect(markSaved).toHaveBeenCalledWith('{"nodes":[]}')
    expect(success).toHaveBeenCalledTimes(1)
    expect(state.editVisible).toBe(true)
    wrapper.unmount()
  })
})

describe('发起实例', () => {
  /** 打开发起弹窗并发起，后端返回 instance */
  async function start(instance: object) {
    const success = vi.spyOn(toast, 'success').mockClear()
    const warning = vi.spyOn(toast, 'warning').mockClear()
    vi.spyOn(workflowInstances, 'start').mockResolvedValue(instance as never)
    const { wrapper, state } = setup()
    state.startForm = {
      name: 'leave',
      version: 1,
      displayName: '',
      correlationId: '',
      variables: '{}',
    }
    state.startVisible = true
    await state.handleStart()
    return { state, success, warning, wrapper }
  }

  it('正常发起：提示成功并收起弹窗', async () => {
    const { state, success, warning, wrapper } = await start({ id: 'i-1', status: 'Running', faultMessage: null })
    expect(success).toHaveBeenCalledWith('workflow.definitions.msg_started')
    expect(warning).not.toHaveBeenCalled()
    expect(state.startVisible).toBe(false)
    wrapper.unmount()
  })

  it('实例建好了却马上出错：说出原因、不报成功，也收起弹窗免得再发起一个', async () => {
    const { state, success, warning, wrapper } = await start({ id: 'i-1', status: 'Faulted', faultMessage: '找不到审批人' })
    expect(success).not.toHaveBeenCalled()
    expect(warning).toHaveBeenCalledWith('workflow.definitions.warn_start_faulted{"message":"找不到审批人"}')
    expect(state.startVisible).toBe(false)
    wrapper.unmount()
  })
})
