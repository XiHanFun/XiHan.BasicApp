/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import type { SelectOption } from '~/types'
import { computed, reactive, ref } from 'vue'
import { aiAssistants, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type AssistantRow = ResponseOf<'ai-assistants.list'>['items'][number]
export type AssistantDetail = ResponseOf<'ai-assistants.get'>
export type AssistantStatus = AssistantRow['status']

/** 编辑弹窗的表单：新建与编辑共用 */
export interface AssistantForm {
  code: string
  name: string
  avatar: string
  description: string
  greeting: string
  promptCode: string
  providerCode: string
  enableKnowledge: boolean
  knowledgeProviderCode: string
  knowledgeTopK: number
  historyRounds: number
  tools: string[]
  isDefault: boolean
  order: number
  status: AssistantStatus
  remark: string
}

/** 新建助手的初始表单 */
export function emptyAssistantForm(): AssistantForm {
  return {
    code: '',
    name: '',
    avatar: '',
    description: '',
    greeting: '',
    promptCode: '',
    providerCode: '',
    enableKnowledge: true,
    knowledgeProviderCode: '',
    knowledgeTopK: 5,
    historyRounds: 10,
    tools: [],
    isDefault: false,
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
export type AssistantField = 'code' | 'name'

/**
 * 表单的全部问题（提交前校验），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param isEdit 是否编辑：编码建后不可改，编辑时不校验
 */
export function assistantProblems(t: Translate, form: AssistantForm, isEdit: boolean): FieldProblems<AssistantField> {
  const code = form.code.trim()
  // 编码必填，中间也不能有空白
  const codeProblem = code === ''
    ? t('common.messages.field_required', {
        field: t('ai.assistants.form_code'),
      })
    : /\s/.test(code) && t('ai.assistants.validate_code')
  return {
    code: !isEdit && codeProblem,
    name: !form.name.trim() && t('common.messages.field_required', {
      field: t('ai.assistants.form_name'),
    }),
  }
}

/** SchemaPage 的资源：分页与删除，关键字匹配编码、名称与简介 */
export function assistantsResource(): SchemaResource<AssistantRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await aiAssistants.list(toPageRequest(params, {
        multiples: ['status'],
      })),
      params,
    ),
    remove: async id => throwOnFailed(await aiAssistants.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/**
 * 助手的新建与编辑弹窗
 * 编码、状态只在新建时填，之后走行内启停；提供商与提示词填编码
 * 工具从后端目录勾选（方案 A3），没有向量库时给出提示（方案 D7b）
 */
export function useAssistantEditor() {
  const open = ref(false)
  const editing = ref<AssistantDetail | null>(null)
  const form = reactive<AssistantForm>(emptyAssistantForm())
  const submitting = ref(false)
  const isEdit = computed(() => editing.value !== null)
  const catalog = ref<ResponseOf<'ai-assistants.tools'>['items']>([])
  const knowledgeAvailable = ref(true)

  /** 目录里的工具，加上已勾选而目录里没有的（模块关掉了）：留着可见，保存时后端逐个拒绝 */
  const toolOptions = computed<SelectOption[]>(() => {
    const known = new Set(catalog.value.map(tool => tool.name))
    return [
      ...catalog.value.map(tool => ({
        value: tool.name,
        label: tool.description
          ? `${tool.name} - ${tool.description}`
          : tool.name,
      })),
      ...form.tools.filter(name => !known.has(name)).map(name => ({ value: name, label: name })),
    ]
  })

  /** 表单回到初始值，再盖上给定的字段 */
  function reset(next: Partial<AssistantForm> = {}) {
    Object.assign(form, emptyAssistantForm(), next)
  }

  /** 工具目录：每次打开弹窗都取，知识库能否使用也随之更新 */
  async function loadTools() {
    const result = await aiAssistants.tools({})
    catalog.value = result.items
    knowledgeAvailable.value = result.knowledgeAvailable
  }

  /** 打开新建弹窗，表单从空白开始 */
  function startCreate() {
    editing.value = null
    reset()
    open.value = true
  }

  /** 取详情回填后打开编辑弹窗；取不到原样抛出、弹窗不打开 */
  async function startEdit(id: string) {
    const detail = await aiAssistants.get({ id })
    editing.value = detail
    reset({
      code: detail.code,
      name: detail.name,
      avatar: detail.avatar ?? '',
      description: detail.description ?? '',
      greeting: detail.greeting ?? '',
      promptCode: detail.promptCode ?? '',
      providerCode: detail.providerCode ?? '',
      enableKnowledge: detail.enableKnowledge,
      knowledgeProviderCode: detail.knowledgeProviderCode ?? '',
      knowledgeTopK: detail.knowledgeTopK,
      historyRounds: detail.historyRounds,
      tools: [...detail.tools],
      isDefault: detail.isDefault,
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
        avatar: blankToNull(form.avatar),
        description: blankToNull(form.description),
        greeting: blankToNull(form.greeting),
        promptCode: blankToNull(form.promptCode),
        providerCode: blankToNull(form.providerCode),
        enableKnowledge: form.enableKnowledge,
        knowledgeProviderCode: blankToNull(form.knowledgeProviderCode),
        knowledgeTopK: form.knowledgeTopK,
        historyRounds: form.historyRounds,
        tools: form.tools,
        isDefault: form.isDefault,
        order: form.order,
        remark: blankToNull(form.remark),
      }
      if (current) {
        await aiAssistants.update({ id: current.id, concurrencyStamp: current.concurrencyStamp, ...common })
      }
      else {
        await aiAssistants.create({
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
    toolOptions,
    knowledgeAvailable,
    loadTools,
    startCreate,
    startEdit,
    submit,
  }
}
