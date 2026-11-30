/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { DepartmentNode, MemberDataScopeDraft } from '@/modules/access/views/roles/data-scope'
import type { ResponseOf } from '~/contracts'
import { computed, ref } from 'vue'
import { useDataScopeDimensions } from '@/modules/access/views/roles/data-scope-dimensions'
import { departments as departmentsApi, userDataScopes as userDataScopesApi } from '~/contracts'
import { ApiError } from '~/request'

type UserRow = ResponseOf<'users.list'>['items'][number]

function describe(error: unknown): string {
  return error instanceof ApiError
    ? error.detail
    : String(error)
}

function same(left: MemberDataScopeDraft, right: MemberDataScopeDraft): boolean {
  return left.dataScope === right.dataScope
    && left.departments.length === right.departments.length
    && left.departments.every(d => right.departments.some(o => o.departmentId === d.departmentId && o.includeChildren === d.includeChildren))
}

/**
 * 成员数据范围抽屉：「跟随角色」即不覆盖；覆盖完全取代角色的数据范围（含业务维度取值，只有覆盖时才能挑）。只在租户侧
 */
export function useUserDataScope() {
  const open = ref(false)
  const user = ref<UserRow | null>(null)
  const loading = ref(false)
  const error = ref<null | string>(null)
  const tree = ref<DepartmentNode[]>([])
  const draft = ref<MemberDataScopeDraft>({ dataScope: null, departments: [] })
  const original = ref<MemberDataScopeDraft>({ dataScope: null, departments: [] })

  const dimensions = useDataScopeDimensions()
  const dirty = computed(() => !same(draft.value, original.value) || (draft.value.dataScope !== null && dimensions.dirty.value))
  /** 自定义要至少一个部门才能保存 */
  const complete = computed(() => draft.value.dataScope !== 'Custom' || draft.value.departments.length > 0)

  async function start(row: UserRow, canReadDimensions = false) {
    user.value = row
    open.value = true
    error.value = null
    draft.value = { dataScope: null, departments: [] }
    original.value = { dataScope: null, departments: [] }
    await dimensions.load(false, [])
    loading.value = true
    try {
      const [setting, departments] = await Promise.all([
        userDataScopesApi.get({ userId: row.id }),
        tree.value.length > 0
          ? Promise.resolve(null)
          : departmentsApi.tree({}),
      ])
      if (departments)
        tree.value = [...departments.items]
      const loaded: MemberDataScopeDraft = {
        dataScope: setting.dataScope ?? null,
        departments: setting.departments.map(d => ({ departmentId: d.departmentId, includeChildren: d.includeChildren ?? false })),
      }
      draft.value = loaded
      original.value = {
        ...loaded,
        departments: [...loaded.departments],
      }
      await dimensions.load(canReadDimensions, setting.dimensions)
    }
    catch (e) {
      error.value = describe(e)
    }
    finally {
      loading.value = false
    }
  }

  async function save(): Promise<boolean> {
    const target = user.value
    if (!target || loading.value || !complete.value)
      return false
    loading.value = true
    try {
      await userDataScopesApi.set({
        userId: target.id,
        dataScope: draft.value.dataScope,
        departments: draft.value.dataScope === 'Custom'
          ? draft.value.departments
          : [],
        dimensions: draft.value.dataScope === null
          ? undefined
          : dimensions.payload(),
      })
      dimensions.commit()
      original.value = {
        ...draft.value,
        departments: [...draft.value.departments],
      }
      return true
    }
    finally {
      loading.value = false
    }
  }

  return {
    open,
    user,
    loading,
    error,
    tree,
    draft,
    dirty,
    complete,
    dimensions,
    start,
    save,
  }
}
