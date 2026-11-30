/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { stepUpRules, toPageRequest, toSchemaPageResult } from '~/contracts'
import { ApiError, throwOnFailed } from '~/request'

export type StepUpRuleRow = ResponseOf<'step-up-rules.list'>['items'][number]
export type StepUpOperation = ResponseOf<'step-up-rules.operations'>['items'][number]

/** 有效期的上下限（秒），与后端 SysStepUpRule 一致 */
export const MIN_MAX_AGE = 30
export const MAX_MAX_AGE = 86_400

/** 编辑弹窗的表单：新建与编辑共用，操作只在新建时选 */
export interface StepUpRuleForm {
  operationId: string
  maxAge: null | number
  remark: string
}

export function emptyStepUpRuleForm(): StepUpRuleForm {
  return {
    operationId: '',
    maxAge: 300,
    remark: '',
  }
}

/** SchemaPage 的资源：分页与删除，关键字匹配操作 ID 与备注 */
export function stepUpRulesResource(): SchemaResource<StepUpRuleRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await stepUpRules.list(toPageRequest(params)),
      params,
    ),
    remove: async id => throwOnFailed(await stepUpRules.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/**
 * 二次验证规则的新建与编辑弹窗
 * 新建时从能配置的操作里选（带代码声明的有效期），编辑只改有效期与备注
 */
export function useStepUpRuleEditor() {
  const open = ref(false)
  const editing = ref<null | StepUpRuleRow>(null)
  const form = reactive<StepUpRuleForm>(emptyStepUpRuleForm())
  const fieldErrors = ref<Record<string, string[]>>({})
  const submitError = ref<null | string>(null)
  const submitting = ref(false)
  const operations = ref<StepUpOperation[]>([])
  const operationsLoading = ref(false)
  const isEdit = computed(() => editing.value !== null)

  /** 选中操作在代码里声明的有效期；没有为 null */
  const declaredMaxAge = computed(() => editing.value?.declaredMaxAge
    ?? operations.value.find(o => o.id === form.operationId)?.declaredMaxAge
    ?? null)

  function reset(next: Partial<StepUpRuleForm> = {}) {
    Object.assign(form, emptyStepUpRuleForm(), next)
    fieldErrors.value = {}
    submitError.value = null
  }

  async function loadOperations() {
    if (operations.value.length > 0)
      return
    operationsLoading.value = true
    try {
      operations.value = (await stepUpRules.operations({})).items
    }
    finally {
      operationsLoading.value = false
    }
  }

  function startCreate() {
    editing.value = null
    reset()
    open.value = true
    void loadOperations().catch((error: unknown) => {
      submitError.value = error instanceof Error
        ? error.message
        : String(error)
    })
  }

  function startEdit(row: StepUpRuleRow) {
    editing.value = row
    reset({
      operationId: row.operationId,
      maxAge: row.maxAge,
      remark: row.remark ?? '',
    })
    open.value = true
  }

  function fieldError(field: keyof StepUpRuleForm): string | undefined {
    return fieldErrors.value[field]?.[0]
  }

  async function submit(): Promise<boolean> {
    submitting.value = true
    submitError.value = null
    fieldErrors.value = {}
    try {
      const remark = form.remark.trim() === ''
        ? null
        : form.remark.trim()
      const maxAge = form.maxAge ?? 0
      const current = editing.value
      if (current)
        await stepUpRules.update({ id: current.id, maxAge, remark })
      else
        await stepUpRules.create({ operationId: form.operationId, maxAge, remark })
      open.value = false
      return true
    }
    catch (error) {
      if (error instanceof ApiError) {
        fieldErrors.value = error.errors ?? {}
        if (!error.hasFieldErrors)
          submitError.value = error.detail
      }
      else {
        submitError.value = String(error)
      }
      return false
    }
    finally {
      submitting.value = false
    }
  }

  return {
    open,
    editing,
    isEdit,
    form,
    operations,
    operationsLoading,
    declaredMaxAge,
    fieldError,
    submitError,
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}
