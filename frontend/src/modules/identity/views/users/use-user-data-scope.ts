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

/** 报错文案：问题详情只取已本地化的正文，其余转成文字 */
function describe(error: unknown): string {
  return error instanceof ApiError
    ? error.detail
    : String(error)
}

/** 两份数据范围是否一样：范围相同，部门与是否含下级逐个对得上 */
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
  // 第几次打开：连点两行或保存途中换了人时，前一次的结果回来不写进后打开的那个人
  let seq = 0
  const dirty = computed(() => !same(draft.value, original.value) || (draft.value.dataScope !== null && dimensions.dirty.value))
  /** 自定义要至少一个部门才能保存 */
  const complete = computed(() => draft.value.dataScope !== 'Custom' || draft.value.departments.length > 0)

  /** 打开抽屉并装载此人的数据范围；取数失败把原因留在 error 上 */
  async function start(row: UserRow, canReadDimensions = false) {
    const opened = ++seq
    user.value = row
    open.value = true
    // 先清空，装载期间不显示上一个人的设置
    error.value = null
    draft.value = { dataScope: null, departments: [] }
    original.value = { dataScope: null, departments: [] }
    await dimensions.load(false, [])
    loading.value = true
    try {
      const [setting, departments] = await Promise.all([
        userDataScopesApi.get({ userId: row.id }),
        // 部门树只取一次，看下一个人时接着用
        tree.value.length > 0
          ? Promise.resolve(null)
          : departmentsApi.tree({}),
      ])
      if (departments)
        tree.value = [...departments.items]
      // 期间又打开了别的人，这次的结果作废（部门树与人无关，照存）
      if (opened !== seq)
        return
      const loaded: MemberDataScopeDraft = {
        dataScope: setting.dataScope ?? null,
        departments: setting.departments.map(d => ({ departmentId: d.departmentId, includeChildren: d.includeChildren ?? false })),
      }
      draft.value = loaded
      // 另留一份原值作比较；部门数组要复制，改草稿才不会连原值一起改
      original.value = {
        ...loaded,
        departments: [...loaded.departments],
      }
      // 没有读取权限时业务维度整块不出现，保存时也不带
      await dimensions.load(canReadDimensions, setting.dimensions)
    }
    catch (e) {
      if (opened === seq)
        error.value = describe(e)
    }
    finally {
      if (opened === seq)
        loading.value = false
    }
  }

  /** 保存；还在装载或自定义没选部门时不提交，返回 false */
  async function save(): Promise<boolean> {
    const target = user.value
    if (!target || loading.value || !complete.value)
      return false
    const opened = seq
    loading.value = true
    try {
      await userDataScopesApi.set({
        userId: target.id,
        dataScope: draft.value.dataScope,
        // 只有自定义才带部门；跟随角色即不覆盖，业务维度也不带
        departments: draft.value.dataScope === 'Custom'
          ? draft.value.departments
          : [],
        dimensions: draft.value.dataScope === null
          ? undefined
          : dimensions.payload(),
      })
      // 存好后以当前草稿为新的原值，不再算有改动；途中换了人，眼前的草稿就不是存的那份
      if (opened === seq) {
        dimensions.commit()
        original.value = {
          ...draft.value,
          departments: [...draft.value.departments],
        }
      }
      return true
    }
    finally {
      if (opened === seq)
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
