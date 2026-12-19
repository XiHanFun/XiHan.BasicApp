/**
 * WorkflowDesigner.vue：设计器的保存
 *
 * 锁定：当场判出来的错误拦下保存，后端上次发布给的问题不拦；
 * 存进去的就是眼前这份才让设计器记为已保存，请求途中又改过的照旧算未保存
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import { SERVER_DIAGNOSTIC_CODE } from '@/modules/workflow/views/definitions/designer/workflow-rules'
import WorkflowDesigner from '@/modules/workflow/views/definitions/designer/WorkflowDesigner.vue'
import { toast } from '~/composables'
import { workflowAssignees, workflowDefinitions } from '~/contracts'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
    locale: { value: 'zh-CN' },
  }),
}))
vi.mock('~/designers/flow-designer', () => ({
  ensureFlowDesigner: () => {},
  FLOW_SETTING_KEYS: {},
}))
vi.mock('~/designers/settings', () => ({
  useDesignerSettings: () => ({
    ready: ref(false),
    attach: () => {},
    onSettingsChange: () => {},
  }),
}))
// 序列化不是这里要测的，内容原样出来即可
vi.mock('@/modules/workflow/views/definitions/designer/definition-codec', () => ({
  openDefinition: (json: string) => JSON.parse(json),
  serializeDefinition: (document: object) => JSON.stringify(document),
}))

/** 设计器里要用到的那部分 */
interface DesignerState {
  designerRef: unknown
  markSaved: (json: string) => boolean
  handleSave: () => void
}

/** 打开设计器，画布由替身顶着：schema 是眼前的内容，issues 是它校验出来的问题 */
async function setup(issues: { code: string, severity: string }[] = []) {
  const wrapper = shallowMount(WorkflowDesigner, {
    props: { initialJson: '{}' },
  })
  await flushPromises()
  const state = wrapper.vm as unknown as DesignerState
  const designer = {
    schema: {} as object,
    validate: () => issues,
    markSaved: vi.fn(),
  }
  state.designerRef = designer
  await flushPromises()
  designer.schema = {
    nodes: ['第一版'],
  }
  return { wrapper, state, designer }
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.spyOn(workflowDefinitions, 'businessTypes').mockResolvedValue({ items: [] })
  vi.spyOn(workflowDefinitions, 'activityTypes').mockResolvedValue({ items: [] })
  for (const name of ['roles', 'positions', 'departments'] as const)
    vi.spyOn(workflowAssignees, name).mockResolvedValue({ items: [] } as never)
})

describe('拦下保存的问题', () => {
  it('当场判出来的错误：拦下，提示有几个', async () => {
    const warning = vi.spyOn(toast, 'warning')
    const { wrapper, state } = await setup([
      { code: 'workflow.assignee-incomplete', severity: 'error' },
      { code: 'workflow.business-terminate', severity: 'warning' },
    ])
    state.handleSave()
    expect(wrapper.emitted('save')).toBeUndefined()
    expect(warning).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })

  it('只剩后端上次发布给的问题：照样能存', async () => {
    const { wrapper, state } = await setup([
      { code: SERVER_DIAGNOSTIC_CODE, severity: 'error' },
    ])
    state.handleSave()
    expect(wrapper.emitted('save')).toEqual([
      ['{"nodes":["第一版"]}'],
    ])
    wrapper.unmount()
  })
})

describe('记为已保存', () => {
  it('存进去的就是眼前这份才算', async () => {
    const { wrapper, state, designer } = await setup()
    expect(state.markSaved('{"nodes":["第一版"]}')).toBe(true)
    expect(designer.markSaved).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })

  it('请求途中又改过的照旧算未保存', async () => {
    const { wrapper, state, designer } = await setup()
    designer.schema = {
      nodes: ['第二版'],
    }
    expect(state.markSaved('{"nodes":["第一版"]}')).toBe(false)
    expect(designer.markSaved).not.toHaveBeenCalled()
    wrapper.unmount()
  })
})
