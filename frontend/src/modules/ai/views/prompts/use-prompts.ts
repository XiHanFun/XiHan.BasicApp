/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { aiPrompts, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type PromptRow = ResponseOf<'ai-prompts.list'>['items'][number]
export type PromptDetail = ResponseOf<'ai-prompts.get'>
export type PromptStatus = PromptRow['status']

/** 编辑弹窗的表单：新建与编辑共用 */
export interface PromptForm {
  code: string
  name: string
  category: string
  version: string
  content: string
  order: number
  status: PromptStatus
  remark: string
}

/** 新建提示词的初始表单 */
export function emptyPromptForm(): PromptForm {
  return {
    code: '',
    name: '',
    category: '',
    version: '',
    content: '',
    order: 100,
    status: 'Active',
    remark: '',
  }
}

/** 去掉首尾空白；只有空白的按没填提交（null） */
function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 提交前要校验的字段 */
export type PromptField = 'code' | 'content' | 'name'

/**
 * 表单的全部问题（提交前校验），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param isEdit 是否编辑：编码建后不可改，编辑时不校验
 */
export function promptProblems(t: Translate, form: PromptForm, isEdit: boolean): FieldProblems<PromptField> {
  const required = (value: string, label: string) => !value.trim() && t('common.messages.field_required', {
    field: t(label),
  })
  return {
    code: !isEdit && required(form.code, 'ai.prompts.form_code'),
    name: required(form.name, 'ai.prompts.form_name'),
    content: required(form.content, 'ai.prompts.form_content'),
  }
}

/** SchemaPage 的资源：分页与删除，关键字匹配编码与名称 */
export function promptsResource(): SchemaResource<PromptRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await aiPrompts.list(toPageRequest(params, {
        multiples: ['status'],
      })),
      params,
    ),
    remove: async id => throwOnFailed(await aiPrompts.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/**
 * 提示词的新建与编辑弹窗
 * 编码、状态只在新建时填，之后走行内启停；列表不带正文，编辑先取详情
 */
export function usePromptEditor() {
  const open = ref(false)
  const editing = ref<null | PromptDetail>(null)
  const form = reactive<PromptForm>(emptyPromptForm())
  const submitting = ref(false)
  const isEdit = computed(() => editing.value !== null)

  /** 表单回到初始值，再盖上给定的字段 */
  function reset(next: Partial<PromptForm> = {}) {
    Object.assign(form, emptyPromptForm(), next)
  }

  /** 打开新建弹窗，表单从空白开始 */
  function startCreate() {
    editing.value = null
    reset()
    open.value = true
  }

  /** 取详情回填后打开编辑弹窗；取不到原样抛出、弹窗不打开 */
  async function startEdit(id: string) {
    const detail = await aiPrompts.get({ id })
    editing.value = detail
    reset({
      code: detail.code,
      name: detail.name,
      category: detail.category ?? '',
      version: detail.version ?? '',
      content: detail.content,
      order: detail.order,
      status: detail.status,
      remark: detail.remark ?? '',
    })
    open.value = true
  }

  /** 保存成功关弹窗；失败原样抛出，由页面提示 */
  async function submit() {
    submitting.value = true
    try {
      // 新建与编辑共有的字段；编码与状态只在新建时提交，编辑带上并发戳
      const current = editing.value
      const common = {
        name: form.name.trim(),
        category: blankToNull(form.category),
        version: blankToNull(form.version),
        content: form.content,
        order: form.order,
        remark: blankToNull(form.remark),
      }
      if (current) {
        await aiPrompts.update({ id: current.id, concurrencyStamp: current.concurrencyStamp, ...common })
      }
      else {
        await aiPrompts.create({
          ...common,
          code: form.code.trim(),
          status: form.status,
        })
      }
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
    submitting,
    startCreate,
    startEdit,
    submit,
  }
}
