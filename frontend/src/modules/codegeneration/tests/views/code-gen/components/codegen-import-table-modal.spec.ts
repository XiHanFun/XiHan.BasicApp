/**
 * CodegenImportTableModal.vue：列出库里的表
 *
 * 锁定：换了数据源只认最后一次，慢回来的旧结果不覆盖候选，旧的那次失败也不提示
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import CodegenImportTableModal from '@/modules/codegeneration/views/code-gen/components/CodegenImportTableModal.vue'
import { toast } from '~/composables'
import { codegenDatasources, codegenTables } from '~/contracts'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
  }),
}))

/** 弹窗里用到的那部分状态 */
interface ModalState {
  dataSourceId: string
  tableOptions: { value: string }[]
  tableLoading: boolean
  onDataSourceChange: () => void
}

interface Pending { resolve: (value: unknown) => void, reject: (error: Error) => void }

beforeEach(() => {
  vi.spyOn(codegenDatasources, 'options').mockResolvedValue({ items: [] } as never)
})

/** 打开弹窗（先列主库）再换到数据源 ds-1，两次列表都扣着，由用例放行 */
async function setup() {
  const pending: Pending[] = []
  vi.spyOn(codegenTables, 'dbTables').mockImplementation((() => new Promise((resolve, reject) => {
    pending.push({ resolve, reject })
  })) as never)
  const wrapper = shallowMount(CodegenImportTableModal, {
    props: { show: false },
  })
  await wrapper.setProps({ show: true })
  const state = wrapper.vm as unknown as ModalState
  state.dataSourceId = 'ds-1'
  state.onDataSourceChange()
  expect(pending).toHaveLength(2)
  return {
    wrapper,
    state,
    primary: pending[0]!,
    source: pending[1]!,
  }
}

/** 只有一张表的一页 */
function pageOf(name: string) {
  return {
    items: [
      { name, comment: null },
    ],
    total: 1,
  }
}

describe('换数据源', () => {
  it('主库的表晚回来：候选仍是新数据源的', async () => {
    const { wrapper, state, primary, source } = await setup()
    source.resolve(pageOf('orders'))
    await flushPromises()
    primary.resolve(pageOf('sys_users'))
    await flushPromises()
    expect(state.tableOptions.map(item => item.value)).toEqual(['orders'])
    wrapper.unmount()
  })

  it('主库的表先回来：新数据源的还没到，仍在加载', async () => {
    const { wrapper, state, primary } = await setup()
    primary.resolve(pageOf('sys_users'))
    await flushPromises()
    expect(state).toMatchObject({ tableOptions: [], tableLoading: true })
    wrapper.unmount()
  })

  it('主库那次晚失败：不提示，候选不清空', async () => {
    const danger = vi.spyOn(toast, 'danger').mockReturnValue('')
    const { wrapper, state, primary, source } = await setup()
    source.resolve(pageOf('orders'))
    await flushPromises()
    primary.reject(new Error('超时'))
    await flushPromises()
    expect(danger).not.toHaveBeenCalled()
    expect(state.tableOptions.map(item => item.value)).toEqual(['orders'])
    wrapper.unmount()
  })
})
