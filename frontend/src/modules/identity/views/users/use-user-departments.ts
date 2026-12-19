/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { MembershipRow } from './use-user-detail'
import type { UserRow } from './use-users'
import type { ResponseOf } from '~/contracts'
import type { SelectOption } from '~/types'
import { computed, reactive, ref } from 'vue'
import { departments as departmentsApi, memberships as membershipsApi, positions as positionsApi } from '~/contracts'
import { throwOnFailed } from '~/request'
import { loadMemberships } from './use-user-detail'

type DepartmentNode = ResponseOf<'departments.tree'>['items'][number]

/** 加入部门时要装哪些候选（由页面按权限码决定） */
export interface DepartmentPickers {
  /** 部门候选（加入部门要用） */
  departments: boolean
  /** 岗位候选（可选的岗位） */
  positions: boolean
}

export interface MemberForm {
  departmentId: null | string
  positionId: null | string
}

/** 部门树展平成下拉选项，层级用全角空格缩进 */
export function flattenDepartments(nodes: DepartmentNode[], depth = 0, out: SelectOption[] = []): SelectOption[] {
  for (const node of nodes) {
    out.push({ label: `${'　'.repeat(depth)}${node.department.name}`, value: node.department.id })
    flattenDepartments(node.children, depth + 1, out)
  }
  return out
}

/**
 * 所属部门抽屉：列出、加入（可带岗位）、设主部门与移出用户的部门归属
 * 部门与岗位是租户数据，平台侧不出这个入口；失败抛给页面提示
 */
export function useUserDepartments() {
  const open = ref(false)
  const user = ref<null | UserRow>(null)
  const loading = ref(false)
  const working = ref(false)
  const memberships = ref<MembershipRow[]>([])
  const departmentOptions = ref<SelectOption[]>([])
  const positionOptions = ref<SelectOption[]>([])
  const form = reactive<MemberForm>({ departmentId: null, positionId: null })
  // 第几次打开：连点两行或改动途中换了人时，前一次的结果回来不写进后打开的那个人
  let seq = 0

  /** 加入部门的候选：已加入的部门不可再选 */
  const departmentChoices = computed<SelectOption[]>(() => {
    const joined = new Set(memberships.value.map(membership => membership.departmentId))
    return departmentOptions.value.map(option => joined.has(String(option.value))
      ? { ...option, disabled: true }
      : option)
  })

  /** 装载加入部门时的候选；没有权限的那一类不取，留空 */
  async function loadPickers(pickers: DepartmentPickers) {
    const [tree, positions] = await Promise.all([
      pickers.departments
        ? departmentsApi.tree({})
        : Promise.resolve(null),
      pickers.positions
        ? positionsApi.list({
            page: { index: 1, size: 100 },
            filters: [
              { field: 'status', operator: 'eq', value: 'Active' },
            ],
            sorts: [
              { field: 'order' },
            ],
          })
        : Promise.resolve(null),
    ])
    departmentOptions.value = tree
      ? flattenDepartments(tree.items)
      : []
    positionOptions.value = positions
      ? positions.items.map(position => ({ label: position.name, value: position.id }))
      : []
  }

  /** 按服务端重取此人的归属；opened 不是最近一次打开的就不写 */
  async function reload(userId: string, opened: number): Promise<void> {
    const rows = await loadMemberships(userId)
    if (opened === seq)
      memberships.value = rows
  }

  /** 打开抽屉并装载归属与候选；取数失败时抛出，由页面提示 */
  async function start(row: UserRow, pickers: DepartmentPickers): Promise<void> {
    const opened = ++seq
    user.value = row
    // 先清掉上一个人的归属与所选
    memberships.value = []
    form.departmentId = null
    form.positionId = null
    open.value = true
    loading.value = true
    try {
      await Promise.all([
        reload(row.id, opened),
        loadPickers(pickers),
      ])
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

  /** 加入部门：成功清空表单并重取归属；没选部门不提交、返回 false；被拒时抛出，所选保留 */
  async function add(): Promise<boolean> {
    const current = user.value
    if (!current || !form.departmentId)
      return false
    const opened = seq
    working.value = true
    try {
      await membershipsApi.create({ userId: current.id, departmentId: form.departmentId, positionId: form.positionId })
      // 途中换了人，那边的表单不动
      if (opened === seq) {
        form.departmentId = null
        form.positionId = null
      }
      await reload(current.id, opened)
      return true
    }
    finally {
      working.value = false
    }
  }

  /**
   * 设为主部门：同一用户原来的主部门随之取消
   * `memberships.update` 按整条写入，岗位、工号等其余字段原样带回；成功后重取归属，失败抛给页面提示
   */
  async function setPrimary(membership: MembershipRow): Promise<void> {
    const current = user.value
    if (!current || membership.isPrimary)
      return
    const opened = seq
    working.value = true
    try {
      await membershipsApi.update({
        id: membership.id,
        positionId: membership.positionId,
        // 只改这一项，其余照原样带回
        isPrimary: true,
        employeeNumber: membership.employeeNumber,
        jobGrade: membership.jobGrade,
        hiredAt: membership.hiredAt,
        order: membership.order,
        remark: membership.remark,
      })
      await reload(current.id, opened)
    }
    finally {
      working.value = false
    }
  }

  /** 移出部门：被后端拒绝时带着原因抛出；无论成败都按服务端重取归属 */
  async function remove(membershipId: string): Promise<void> {
    const current = user.value
    if (!current)
      return
    const opened = seq
    working.value = true
    try {
      const result = await membershipsApi.delete({
        ids: [membershipId],
      })
      // 先重取再报失败，抽屉里显示的始终是服务端的现状
      await reload(current.id, opened)
      throwOnFailed(result)
    }
    finally {
      working.value = false
    }
  }

  return {
    open,
    user,
    loading,
    working,
    memberships,
    departmentOptions,
    departmentChoices,
    positionOptions,
    form,
    start,
    add,
    setPrimary,
    remove,
  }
}
