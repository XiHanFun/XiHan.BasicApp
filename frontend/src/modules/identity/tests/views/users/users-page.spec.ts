/**
 * 用户页（users/index.vue）的列表刷新与编辑弹窗
 *
 * 锁定：重置双因素、保存角色、改所属部门之后列表跟着刷新，角色只成了一部分也刷新；编辑时登录策略取不到有提示
 */
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import UsersPage from '@/modules/identity/views/users/index.vue'
import { dialog, toast } from '~/composables'
import { roles, users } from '~/contracts'
import { useAuthStore } from '~/stores'

vi.mock('vue-i18n', async importOriginal => ({
  ...await importOriginal<typeof import('vue-i18n')>(),
  useI18n: () => ({
    t: (key: string) => key,
    locale: { value: 'zh-CN' },
  }),
}))

/** 页面里用到的那部分状态 */
interface PageState {
  schemaPageRef: unknown
  roleAssign: { start: (row: object) => Promise<void>, change: (next: string[]) => void }
  departments: { add: () => Promise<boolean>, setPrimary: (membership: object) => Promise<void>, remove: (id: string) => Promise<void> }
  onAddDepartment: () => Promise<void>
  onSetPrimaryDepartment: (membership: object) => Promise<void>
  confirmRemoveDepartment: (membership: object) => void
  resetTwoFactor: (row: object) => Promise<void>
  saveRoles: () => Promise<void>
  onAction: (payload: object) => void
}

const bob = { id: 'u-1', userName: 'bob', displayName: 'Bob' }

function setup() {
  const wrapper = shallowMount(UsersPage)
  const state = wrapper.vm as unknown as PageState
  const reload = vi.fn()
  state.schemaPageRef = { reload }
  return { wrapper, state, reload }
}

beforeEach(() => {
  setActivePinia(createPinia())
})

describe('改完刷新列表', () => {
  it('重置双因素：列表上的安全标记与行操作跟着变', async () => {
    vi.spyOn(users, 'resetTwoFactor').mockResolvedValue({
      succeeded: ['u-1'],
      failed: [],
    } as never)
    const { wrapper, state, reload } = setup()
    await state.resetTwoFactor(bob)
    expect(reload).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })

  it.each([
    ['都成了', []],
    [
      '有一个被拒',
      [
        { id: 'u-1', code: 'ACCESS_VALIDATION_005', message: '不能分配' },
      ],
    ],
  ])('保存角色（%s）：列表上的角色跟着变', async (_, failed) => {
    vi.spyOn(roles, 'list').mockResolvedValue({ items: [], total: 0 } as never)
    vi.spyOn(roles, 'byUser').mockResolvedValue({ items: [] } as never)
    vi.spyOn(roles, 'assign').mockResolvedValue({ succeeded: [], failed } as never)
    const { wrapper, state, reload } = setup()
    await state.roleAssign.start(bob)
    state.roleAssign.change(['r-1'])
    await state.saveRoles()
    expect(reload).toHaveBeenCalledTimes(1)
    wrapper.unmount()
  })
})

describe('改完所属部门刷新列表', () => {
  it('加入、设为主部门、移出：列表上的部门跟着变；没选部门时不刷新', async () => {
    vi.spyOn(dialog, 'confirm').mockImplementation(((options: { onOk: () => Promise<void> }) => options.onOk()) as never)
    const { wrapper, state, reload } = setup()
    const membership = { id: 'm-1', departmentName: '研发部' }
    const add = vi.spyOn(state.departments, 'add').mockResolvedValueOnce(false)
    await state.onAddDepartment()
    expect(reload).not.toHaveBeenCalled()

    add.mockResolvedValueOnce(true)
    await state.onAddDepartment()
    expect(reload).toHaveBeenCalledTimes(1)

    vi.spyOn(state.departments, 'setPrimary').mockResolvedValue()
    await state.onSetPrimaryDepartment(membership)
    expect(reload).toHaveBeenCalledTimes(2)

    vi.spyOn(state.departments, 'remove').mockResolvedValue()
    state.confirmRemoveDepartment(membership)
    await flushPromises()
    expect(reload).toHaveBeenCalledTimes(3)
    wrapper.unmount()
  })
})

describe('编辑弹窗', () => {
  it('登录策略取不到：提示原因，弹窗照样打开', async () => {
    const danger = vi.spyOn(toast, 'danger')
    vi.spyOn(users, 'loginPolicy').mockRejectedValue(new Error('服务不可用'))
    vi.spyOn(useAuthStore(), 'can').mockReturnValue(true)
    const { wrapper, state } = setup()
    state.onAction({ key: 'edit', row: bob })
    await flushPromises()
    expect(danger).toHaveBeenCalledExactlyOnceWith('服务不可用')
    wrapper.unmount()
  })
})
