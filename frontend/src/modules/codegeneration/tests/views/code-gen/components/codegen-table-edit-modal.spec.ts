/**
 * CodegenTableEditModal.vue：取表配置与主从模式的主表候选
 *
 * 锁定：连着打开两张表只认最后一次，保存落在眼前这张表上；
 * 每次打开都重新取候选，只排除眼前这张表，上一次打开时排除的那张表可以选；候选取不到有提示
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import CodegenTableEditModal from '@/modules/codegeneration/views/code-gen/components/CodegenTableEditModal.vue'
import { toast } from '~/composables'
import { codegenTables } from '~/contracts'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

describe('取表配置', () => {
  it.each(['ok', 'fail'] as const)('先打开的表后回来（%s）：不盖掉眼前这张，保存也落在眼前这张上', async (outcome) => {
    const danger = vi.spyOn(toast, 'danger')
    const update = vi.spyOn(codegenTables, 'update').mockResolvedValue({} as never)
    let finish!: () => void
    const gate = new Promise<void>((resolve) => {
      finish = resolve
    })
    vi.spyOn(codegenTables, 'get').mockImplementation((async (request: { id: string }) => {
      if (request.id === 't-1') {
        await gate
        if (outcome === 'fail')
          throw new Error('超时')
      }
      return {
        table: {
          id: request.id,
          tableName: request.id,
          className: request.id,
          templateType: 'Single',
        },
        columns: [],
      }
    }) as never)
    const wrapper = shallowMount(CodegenTableEditModal, {
      props: { show: false, tableId: null },
    })
    const state = wrapper.vm as unknown as { form: { className: string }, loading: boolean, handleSubmit: () => Promise<void> }

    await wrapper.setProps({ show: true, tableId: 't-1' })
    await wrapper.setProps({ show: false })
    await wrapper.setProps({ show: true, tableId: 't-2' })
    await flushPromises()
    finish()
    await flushPromises()

    expect(state.form.className).toBe('t-2')
    expect(state.loading).toBe(false)
    expect(danger).not.toHaveBeenCalled()
    expect(wrapper.emitted('update:show')).toBeUndefined()
    await state.handleSubmit()
    expect(update).toHaveBeenCalledWith(expect.objectContaining({ id: 't-2', className: 't-2' }))
    wrapper.unmount()
  })
})

describe('主表候选', () => {
  it('取不到：提示原因', async () => {
    const danger = vi.spyOn(toast, 'danger')
    vi.spyOn(codegenTables, 'get').mockResolvedValue({
      table: {
        id: 't-1',
        tableName: 't-1',
        className: 't-1',
        templateType: 'MasterDetail',
      },
      columns: [],
    } as never)
    vi.spyOn(codegenTables, 'options').mockRejectedValueOnce(new Error('服务不可用')).mockResolvedValue({ items: [] } as never)
    const wrapper = shallowMount(CodegenTableEditModal, {
      props: { show: false, tableId: null },
    })
    await wrapper.setProps({ show: true, tableId: 't-1' })
    await flushPromises()
    expect(danger).toHaveBeenCalledWith('服务不可用')
    wrapper.unmount()
  })

  it('接着打开另一张表：候选里有上一张、没有自己', async () => {
    vi.spyOn(codegenTables, 'get').mockImplementation((async (request: { id: string }) => ({
      table: {
        id: request.id,
        tableName: request.id,
        className: request.id,
        templateType: 'MasterDetail',
      },
      columns: [],
    })) as never)
    const options = vi.spyOn(codegenTables, 'options').mockResolvedValue({
      items: ['t-1', 't-2', 't-3'].map(id => ({ id, tableName: id, className: id })),
    } as never)
    const wrapper = shallowMount(CodegenTableEditModal, {
      props: { show: false, tableId: null },
    })
    const candidates = () => (wrapper.vm as unknown as { tableOptions: { value: string }[] }).tableOptions.map(item => item.value)

    await wrapper.setProps({ show: true, tableId: 't-1' })
    await flushPromises()
    expect(candidates()).toEqual(['t-2', 't-3'])

    await wrapper.setProps({ show: false })
    // 两次打开之间又导入了一张表
    options.mockResolvedValue({
      items: ['t-1', 't-2', 't-3', 't-4'].map(id => ({ id, tableName: id, className: id })),
    } as never)
    await wrapper.setProps({ show: true, tableId: 't-2' })
    await flushPromises()
    expect(candidates()).toEqual(['t-1', 't-3', 't-4'])
    wrapper.unmount()
  })
})
