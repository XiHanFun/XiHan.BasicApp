/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { computed, ref } from 'vue'
import { externalParties, toPageRequest, toSchemaPageResult, users as usersApi } from '~/contracts'

export type ExternalPartyRow = ResponseOf<'external-parties.list'>['items'][number]
export type ExternalPartyDetail = ResponseOf<'external-parties.get'>
export type ExternalPartyAccount = ExternalPartyDetail['accounts'][number]
export type ExternalPartyStatus = RequestOf<'external-parties.set-status'>['status']
export type ExternalCategory = ResponseOf<'external-parties.categories'>['items'][number]
export type BatchOutcome = ResponseOf<'external-parties.set-status'>

/** 列表的筛选登记：状态与类别精确匹配；关键字匹配编码与名称 */
export const EXTERNAL_PARTY_QUERY: PageQueryMapping = {
  filters: { status: 'eq', category: 'eq' },
}

/** SchemaPage 的资源，只有分页；增删改由页面自己调 */
export function externalPartiesResource(): SchemaResource<ExternalPartyRow> {
  return {
    page: async params => toSchemaPageResult(await externalParties.list(toPageRequest(params, EXTERNAL_PARTY_QUERY)), params),
  }
}

/** 批量结果里第一个失败的原因；全成功为空 */
export function firstFailure(result: BatchOutcome): null | string {
  return result.failed.length > 0
    ? result.failed[0]!.message
    : null
}

/** 类别编码换成名称，字典里没有的原样显示 */
export function categoryLabel(categories: readonly ExternalCategory[], code: string): string {
  return categories.find(category => category.code === code)?.label ?? code
}

/**
 * 类别的下拉选项
 * 列表筛选列出全部（停用的类别下仍可能有主体）；表单里停用的置灰，只回显已选着的
 */
export function categoryOptions(categories: readonly ExternalCategory[], forForm: boolean): { label: string, value: string, disabled: boolean }[] {
  return categories.map(category => ({
    label: category.label,
    value: category.code,
    disabled: forForm && category.disabled,
  }))
}

export interface PartyForm {
  id: null | string
  code: string
  name: string
  category: null | string
  remark: string
}

/** 新建时的空表单 */
export function emptyPartyForm(): PartyForm {
  return {
    id: null,
    code: '',
    name: '',
    category: null,
    remark: '',
  }
}

/** 新建带编码；修改不带（编码不能改） */
export function toPartyPayload(form: PartyForm): RequestOf<'external-parties.create'> | RequestOf<'external-parties.update'> {
  const remark = form.remark.trim() || null
  return form.id === null
    ? {
        code: form.code.trim(),
        name: form.name.trim(),
        category: form.category ?? '',
        remark,
      }
    : {
        id: form.id,
        name: form.name.trim(),
        category: form.category ?? '',
        remark,
      }
}

/** 主体弹窗提交前要校验的字段 */
export type PartyField = 'category' | 'code' | 'name'

/** 主体弹窗的问题：新建要填编码，名称与类别都要填，字段名 → 文案 */
export function partyFormProblems(t: (key: string, values?: Record<string, unknown>) => string, form: PartyForm): FieldProblems<PartyField> {
  const required = (field: string) => t('common.messages.field_required', { field })
  return {
    code: form.id === null && !form.code.trim() && required(t('identity.external_parties.col_code')),
    name: !form.name.trim() && required(t('identity.external_parties.col_name')),
    category: form.category === null && required(t('identity.external_parties.col_category')),
  }
}

export interface UserOption {
  label: string
  value: string
  description: string
}

/**
 * 主体的账号抽屉：主账号在前；挂入时按关键字检索本侧用户（只认最后一次检索）
 */
export function useExternalPartyAccounts() {
  const open = ref(false)
  const detail = ref<ExternalPartyDetail | null>(null)
  const loading = ref(false)
  const saving = ref(false)
  const picked = ref<string[]>([])
  const userOptions = ref<UserOption[]>([])
  const userLoading = ref(false)
  let seq = 0

  const accounts = computed(() => detail.value?.accounts ?? [])

  /** 打开抽屉并取主体的账号；取数失败抛给页面提示 */
  async function start(id: string): Promise<void> {
    open.value = true
    // 先清掉上一个主体的账号与所选
    detail.value = null
    picked.value = []
    loading.value = true
    try {
      detail.value = await externalParties.get({ id })
    }
    finally {
      loading.value = false
    }
  }

  /** 账号变动后重取当前主体 */
  async function reload(): Promise<void> {
    if (detail.value)
      detail.value = await externalParties.get({ id: detail.value.party.id })
  }

  /** 按关键字找能挂入的用户，最多列 50 个 */
  async function searchUsers(keyword: string): Promise<void> {
    const current = ++seq
    userLoading.value = true
    try {
      const result = await usersApi.list({
        page: { index: 1, size: 50 },
        filters: [],
        sorts: [],
        keyword: keyword.trim() || null,
      })
      // 期间又换了关键字的，旧结果不用
      if (current === seq)
        userOptions.value = result.items.map(user => ({ value: user.id, label: user.displayName, description: `@${user.userName}` }))
    }
    finally {
      if (current === seq)
        userLoading.value = false
    }
  }

  /** 挂入选中的用户；返回第一个失败原因 */
  async function attach(): Promise<null | string> {
    const party = detail.value?.party
    // 没选用户就不发请求
    if (!party || picked.value.length === 0)
      return null
    saving.value = true
    try {
      const result = await externalParties.attachAccounts({
        id: party.id,
        userIds: [...picked.value],
      })
      // 已经提交过，清空所选；被拒的原因由返回值带回
      picked.value = []
      await reload()
      return firstFailure(result)
    }
    finally {
      saving.value = false
    }
  }

  /** 把一个用户移出主体；被拒时返回原因，成功为空 */
  async function detach(userId: string): Promise<null | string> {
    const party = detail.value?.party
    if (!party)
      return null
    saving.value = true
    try {
      const result = await externalParties.detachAccounts({
        id: party.id,
        userIds: [userId],
      })
      await reload()
      return firstFailure(result)
    }
    finally {
      saving.value = false
    }
  }

  /** 把一个用户设为主账号，接口直接给回最新的主体详情 */
  async function setMaster(userId: string): Promise<void> {
    const party = detail.value?.party
    if (!party)
      return
    saving.value = true
    try {
      detail.value = await externalParties.setMaster({ id: party.id, userId })
    }
    finally {
      saving.value = false
    }
  }

  return {
    open,
    detail,
    accounts,
    loading,
    saving,
    picked,
    userOptions,
    userLoading,
    start,
    searchUsers,
    attach,
    detach,
    setMaster,
  }
}
