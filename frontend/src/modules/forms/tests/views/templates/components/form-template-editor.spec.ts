/**
 * FormTemplateEditor.vue：表单模板编辑器的保存
 *
 * 锁定：存进去的就是眼前这份才让设计器记为已保存；请求途中又改过的照旧算未保存
 */
import type { FormTemplateDetail } from '@/modules/forms/views/templates/components/form-template-model'
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import FormTemplateEditor from '@/modules/forms/views/templates/components/FormTemplateEditor.vue'
import { formTemplates } from '~/contracts'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
    locale: { value: 'zh-CN' },
  }),
}))
vi.mock('~/designers/form', () => ({
  parseFormDocument: () => ({ children: [] }),
}))
vi.mock('~/designers/form-designer', () => ({
  ensureFormDesigner: () => {},
}))
vi.mock('~/designers/settings', () => ({
  useDesignerSettings: () => ({
    ready: ref(false),
    attach: () => {},
    onSettingsChange: () => {},
  }),
}))

const detail = {
  id: 'form-1',
  templateCode: 'leave',
  templateName: '请假',
  draftSchema: '{}',
  publishedVersion: 0,
  concurrencyStamp: '1',
} as unknown as FormTemplateDetail

/** 编辑器里要用到的那部分状态 */
interface EditorState {
  designerRef: unknown
  dirty: boolean
  save: () => Promise<boolean>
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.spyOn(formTemplates, 'listOptionSources').mockResolvedValue({ items: [] })
})

/** 打开编辑器，设计器由替身顶着：schema 是眼前的内容 */
function setup() {
  const wrapper = shallowMount(FormTemplateEditor, {
    props: { detail, show: true },
  })
  const state = wrapper.vm as unknown as EditorState
  const designer = {
    schema: {
      children: ['第一版'],
    },
    validate: () => [],
    requestUpdate: () => {},
    markSaved: vi.fn(() => {
      state.dirty = false
    }),
  }
  return { wrapper, state, designer }
}

describe('保存', () => {
  it('存进去的就是眼前这份：设计器记为已保存', async () => {
    vi.spyOn(formTemplates, 'update').mockResolvedValue({ ...detail, concurrencyStamp: '2' } as never)
    const { wrapper, state, designer } = setup()
    state.designerRef = designer
    await flushPromises()
    designer.schema = {
      children: ['第一版'],
    }
    state.dirty = true

    await expect(state.save()).resolves.toBe(true)
    expect(designer.markSaved).toHaveBeenCalledTimes(1)
    expect(state.dirty).toBe(false)
    wrapper.unmount()
  })

  it('请求途中又改过：照旧算未保存，下次保存带新的内容与并发戳', async () => {
    const { wrapper, state, designer } = setup()
    state.designerRef = designer
    await flushPromises()
    const update = vi.spyOn(formTemplates, 'update')
    update.mockImplementationOnce(async () => {
      (state.designerRef as typeof designer).schema = {
        children: ['第二版'],
      }
      return { ...detail, concurrencyStamp: '2' } as never
    })
    update.mockResolvedValue({ ...detail, concurrencyStamp: '3' } as never)
    state.dirty = true

    await state.save()
    expect(designer.markSaved).not.toHaveBeenCalled()
    expect(state.dirty).toBe(true)

    await state.save()
    expect(update.mock.lastCall?.[0]).toMatchObject({ concurrencyStamp: '2', draftSchema: '{"children":["第二版"]}' })
    expect(state.dirty).toBe(false)
    wrapper.unmount()
  })
})
