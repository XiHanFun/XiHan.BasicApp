/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { stepUpRules, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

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

/** 新建规则的初始表单，有效期预填 5 分钟 */
export function emptyStepUpRuleForm(): StepUpRuleForm {
  return {
    operationId: '',
    maxAge: 300,
    remark: '',
  }
}

/** 规则表单的全部问题（必填项），字段名 → 文案；操作只在新建时选 */
export function stepUpRuleProblems(t: Translate, form: StepUpRuleForm, isEdit: boolean): FieldProblems<'maxAge' | 'operationId'> {
  return {
    operationId: !isEdit && !form.operationId && t('common.messages.field_required', {
      field: t('access.step_up_rules.fields.operation'),
    }),
    maxAge: form.maxAge == null && t('common.messages.field_required', {
      field: t('access.step_up_rules.fields.max_age'),
    }),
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
  const submitting = ref(false)
  const operations = ref<StepUpOperation[]>([])
  const operationsLoading = ref(false)
  const isEdit = computed(() => editing.value !== null)

  /** 选中操作在代码里声明的有效期；没有为 null */
  const declaredMaxAge = computed(() => editing.value?.declaredMaxAge
    ?? operations.value.find(o => o.id === form.operationId)?.declaredMaxAge
    ?? null)

  /** 表单回到初始值，再盖上给定的字段 */
  function reset(next: Partial<StepUpRuleForm> = {}) {
    Object.assign(form, emptyStepUpRuleForm(), next)
  }

  /** 取能配置规则的操作，取过一次就一直用 */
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

  /** 打开新建弹窗并取候选操作；取失败原样抛出，由调用处提示 */
  function startCreate() {
    editing.value = null
    reset()
    open.value = true
    return loadOperations()
  }

  /** 打开编辑弹窗，用列表行的值回填；操作不能改，不取候选 */
  function startEdit(row: StepUpRuleRow) {
    editing.value = row
    reset({
      operationId: row.operationId,
      maxAge: row.maxAge,
      remark: row.remark ?? '',
    })
    open.value = true
  }

  /** 保存成功即关闭弹窗；失败原样抛出，由调用处提示 */
  async function submit(): Promise<void> {
    submitting.value = true
    try {
      // 备注只有空白的按没填提交
      const remark = form.remark.trim() === ''
        ? null
        : form.remark.trim()
      const maxAge = form.maxAge ?? 0
      const current = editing.value
      // 编辑只改有效期与备注，操作只在新建时提交
      if (current)
        await stepUpRules.update({ id: current.id, maxAge, remark })
      else
        await stepUpRules.create({ operationId: form.operationId, maxAge, remark })
      open.value = false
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
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}
