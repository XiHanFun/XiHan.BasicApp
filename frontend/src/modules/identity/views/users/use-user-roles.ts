/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { UserRow } from './use-users'
import type { GrantTransferItem } from '~/components'
import type { ResponseOf } from '~/contracts'
import { computed, ref } from 'vue'
import { partitionApprovals } from '@/modules/access/views/constraint-rules/constraint-rule'
import { roles as rolesApi } from '~/contracts'

type RoleRow = ResponseOf<'roles.list'>['items'][number]

/** 穿梭框条目：主键即角色 ID */
export interface RoleGrantItem extends GrantTransferItem {
  basicId: string
  name: string
  code: string
  disabled: boolean
}

/** 一次保存的结果：新分配与移除的角色数，转为审批的说明（触犯需审批的约束规则，已替用户发起授权申请） */
export interface RoleSaveResult {
  assigned: number
  unassigned: number
  submitted: string[]
}

/** 后端 `PageInfo.MaxSize`：角色目录一次取全 */
const ROLE_CATALOG_SIZE = 500

/** 角色 → 穿梭框条目，停用的角色记下来，供行尾显示停用标签 */
function toItem(role: Pick<RoleRow, 'code' | 'id' | 'name' | 'status'>): RoleGrantItem {
  return {
    basicId: role.id,
    name: role.name,
    code: role.code,
    disabled: role.status === 'Disabled',
  }
}

/**
 * 分配角色抽屉：左栏当前作用侧的角色目录，右栏已有角色，一次保存
 * 指派接口以角色为主体，按差异逐个指派或撤销；逐项被拒的原因汇成一条抛出，已落地的随后重取
 * 用户须与角色同一侧（注册地 = 角色所属侧），页面据此决定入口出不出现
 */
export function useUserRoles() {
  const open = ref(false)
  const user = ref<null | UserRow>(null)
  const loading = ref(false)
  const items = ref<RoleGrantItem[]>([])
  const assigned = ref<string[]>([])
  const draft = ref<string[]>([])
  // 第几次打开：连点两行或保存途中换了人时，前一次的结果回来不写进后打开的那个人
  let seq = 0

  const dirty = computed(() => {
    const current = new Set(assigned.value)
    return draft.value.length !== current.size || draft.value.some(id => !current.has(id))
  })

  /** 取角色目录与此人已有的角色，草稿回到已保存的样子；opened 不是最近一次打开的就不写 */
  async function load(userId: string, opened: number) {
    const [catalog, mine] = await Promise.all([
      rolesApi.list({
        page: { index: 1, size: ROLE_CATALOG_SIZE },
        filters: [],
        sorts: [
          { field: 'order' },
          { field: 'code' },
        ],
      }),
      rolesApi.byUser({ userId }),
    ])
    if (opened !== seq)
      return
    // 已有却不在目录里的（目录超过一页）补进条目，右栏「已分配」才看得全
    const known = new Set(catalog.items.map(role => role.id))
    items.value = [
      ...catalog.items,
      ...mine.items.filter(role => !known.has(role.id)),
    ].map(toItem)
    assigned.value = mine.items.map(role => role.id)
    draft.value = [...assigned.value]
  }

  /** 打开抽屉并装载；取数失败时抛出（抽屉保持打开、条目为空），由页面提示 */
  async function start(row: UserRow): Promise<void> {
    const opened = ++seq
    user.value = row
    items.value = []
    assigned.value = []
    draft.value = []
    open.value = true
    loading.value = true
    try {
      await load(row.id, opened)
    }
    catch (error) {
      // 作废的那次出错也不提示
      if (opened === seq)
        throw error
    }
    finally {
      if (opened === seq)
        loading.value = false
    }
  }

  /** 穿梭框改动写进草稿；装载与保存中不收 */
  function change(next: string[]) {
    if (!loading.value)
      draft.value = next
  }

  /** 保存：按差异逐个指派与撤销，没有变化不发请求 */
  async function save(): Promise<RoleSaveResult> {
    const current = user.value
    if (!current)
      return { assigned: 0, unassigned: 0, submitted: [] }
    // 草稿与已保存的比较，得出要指派与要撤销的角色
    const before = new Set(assigned.value)
    const after = new Set(draft.value)
    const toAssign = draft.value.filter(id => !before.has(id))
    const toUnassign = assigned.value.filter(id => !after.has(id))
    if (toAssign.length === 0 && toUnassign.length === 0)
      return { assigned: 0, unassigned: 0, submitted: [] }
    const opened = seq
    loading.value = true
    try {
      const failed: string[] = []
      const submitted: string[] = []
      let interrupted: unknown = null
      try {
        for (const roleId of toAssign) {
          // 触犯需审批规则的已转为审批，不算失败，说明单独带回
          const result = partitionApprovals((await rolesApi.assign({
            id: roleId,
            userIds: [current.id],
          })).failed)
          failed.push(...result.failed.map(f => f.message))
          submitted.push(...result.submitted.map(f => f.message))
        }
        for (const roleId of toUnassign) {
          failed.push(...(await rolesApi.unassign({
            id: roleId,
            userIds: [current.id],
          })).failed.map(f => f.message))
        }
      }
      catch (error) {
        interrupted = error
      }
      // 中途失败时前面几笔可能已落地：先按服务端重取，再把原因抛给页面
      await load(current.id, opened)
      if (interrupted)
        throw interrupted
      // 有被拒的就整条报错，已转审批的说明一并写上
      if (failed.length > 0) {
        throw new Error([
          ...failed,
          ...submitted,
        ].join('; '))
      }
      return { assigned: toAssign.length - submitted.length, unassigned: toUnassign.length, submitted }
    }
    finally {
      // 途中换了人，那边自己的装载还没完，不替它收起
      if (opened === seq)
        loading.value = false
    }
  }

  return {
    open,
    user,
    loading,
    items,
    assigned,
    draft,
    dirty,
    start,
    change,
    save,
  }
}
