/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { aiProviders, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type ProviderRow = ResponseOf<'ai-providers.list'>['items'][number]
export type ProviderDetail = ResponseOf<'ai-providers.get'>
export type ProviderStatus = ProviderRow['status']
export type ProviderTestResult = ResponseOf<'ai-providers.test'>

/** 厂商建议项的值（只用于分组展示，都走 OpenAI 兼容协议，可自填） */
export const VENDOR_VALUES = [
  'OpenAI',
  'DeepSeek',
  'Azure',
  'Moonshot',
  'SelfHosted',
  'Custom',
] as const

/** 品牌厂商的显示名；自建与自定义按语言取文案 */
const VENDOR_BRAND_LABELS: Record<string, string> = {
  OpenAI: 'OpenAI',
  DeepSeek: 'DeepSeek',
  Azure: 'Azure OpenAI',
  Moonshot: 'Moonshot',
}

/** 这个厂商要不要写端点：只有 OpenAI 能留空 */
export function endpointRequired(vendor: string): boolean {
  const name = vendor.trim().toLowerCase()
  return name !== '' && name !== 'openai'
}

/** 厂商建议项：label 由调用方的翻译函数补上自建与自定义 */
export function vendorOptions(t: (key: string) => string): { label: string, value: string }[] {
  return VENDOR_VALUES.map(value => ({
    value,
    label: VENDOR_BRAND_LABELS[value] ?? t(value === 'SelfHosted'
      ? 'ai.providers.vendor_self_hosted'
      : 'ai.providers.vendor_custom'),
  }))
}

/** 编辑弹窗的表单：新建与编辑共用；API 密钥编辑时留空即保留原密钥 */
export interface ProviderForm {
  code: string
  name: string
  vendor: string
  chatModel: string
  embeddingModel: string
  endpoint: string
  apiKey: string
  maxOutputTokens: null | number
  temperature: null | number
  timeoutSeconds: null | number
  isDefault: boolean
  order: number
  status: ProviderStatus
  remark: string
}

export function emptyProviderForm(): ProviderForm {
  return {
    code: '',
    name: '',
    vendor: 'OpenAI',
    chatModel: '',
    embeddingModel: '',
    endpoint: '',
    apiKey: '',
    maxOutputTokens: null,
    temperature: null,
    timeoutSeconds: null,
    isDefault: false,
    order: 100,
    status: 'Active',
    remark: '',
  }
}

function blankToNull(value: string): null | string {
  return value.trim() === ''
    ? null
    : value.trim()
}

/** 编码：小写字母或数字开头，其后是小写字母、数字与 . _ -，至多 64 个字符 */
const CODE_PATTERN = /^[a-z0-9][a-z0-9._-]{0,63}$/

function isHttpUrl(value: string): boolean {
  try {
    const url = new URL(value)
    return url.protocol === 'http:' || url.protocol === 'https:'
  }
  catch {
    return false
  }
}

/** 提交前要校验的字段 */
export type ProviderField = 'chatModel' | 'code' | 'endpoint' | 'name' | 'vendor'

/**
 * 表单的全部问题（提交前校验，含编码与端点的格式），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param isEdit 是否编辑：编码建后不可改，编辑时不校验
 */
export function providerProblems(t: Translate, form: ProviderForm, isEdit: boolean): FieldProblems<ProviderField> {
  const required = (value: string, label: string) => !value.trim() && t('common.messages.field_required', {
    field: t(label),
  })
  const code = form.code.trim()
  const codeProblem = code === ''
    ? t('common.messages.field_required', {
        field: t('ai.providers.form_code'),
      })
    : !CODE_PATTERN.test(code) && t('ai.providers.validate_code')
  const endpoint = form.endpoint.trim()
  const endpointProblem = endpoint === ''
    ? endpointRequired(form.vendor) && t('common.messages.field_required', {
      field: t('ai.providers.form_endpoint'),
    })
    : !isHttpUrl(endpoint) && t('ai.providers.validate_endpoint')
  return {
    code: !isEdit && codeProblem,
    name: required(form.name, 'ai.providers.form_name'),
    vendor: required(form.vendor, 'ai.providers.form_vendor'),
    chatModel: required(form.chatModel, 'ai.providers.form_chat_model'),
    endpoint: endpointProblem,
  }
}

/** SchemaPage 的资源：分页与删除，关键字匹配编码、名称与聊天模型 */
export function providersResource(): SchemaResource<ProviderRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await aiProviders.list(toPageRequest(params, {
        multiples: ['status'],
      })),
      params,
    ),
    remove: async id => throwOnFailed(await aiProviders.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/** 一次探测的结果行：成功给耗时（嵌入另给维度），失败给提供商的原因 */
export interface ProbeLine {
  kind: 'chat' | 'embedding'
  success: boolean
  elapsedMilliseconds: number
  message: null | string
  dimensions: null | number
}

/**
 * 测试连接的结果拆成会话、嵌入两行
 * 没配嵌入模型时，嵌入一行说明不能用于知识库
 */
export function probeLines(result: ProviderTestResult): { lines: ProbeLine[], embeddingAbsent: boolean } {
  const lines: ProbeLine[] = [
    {
      kind: 'chat',
      success: result.chat.success,
      elapsedMilliseconds: result.chat.elapsedMilliseconds,
      message: result.chat.message ?? null,
      dimensions: null,
    },
  ]
  if (result.embedding) {
    lines.push({
      kind: 'embedding',
      success: result.embedding.success,
      elapsedMilliseconds: result.embedding.elapsedMilliseconds,
      message: result.embedding.message ?? null,
      dimensions: result.embedding.dimensions ?? null,
    })
  }
  return { lines, embeddingAbsent: !result.embedding }
}

/**
 * 提供商的新建与编辑弹窗
 * 编码、状态只在新建时填，之后走行内启停；编辑时 API 密钥留空即保留
 * 详情不回显 API 密钥，只说有没有
 */
export function useProviderEditor() {
  const open = ref(false)
  const editing = ref<null | ProviderDetail>(null)
  const form = reactive<ProviderForm>(emptyProviderForm())
  const submitting = ref(false)
  const isEdit = computed(() => editing.value !== null)

  function reset(next: Partial<ProviderForm> = {}) {
    Object.assign(form, emptyProviderForm(), next)
  }

  function startCreate() {
    editing.value = null
    reset()
    open.value = true
  }

  async function startEdit(id: string) {
    const detail = await aiProviders.get({ id })
    editing.value = detail
    reset({
      code: detail.code,
      name: detail.name,
      vendor: detail.vendor,
      chatModel: detail.chatModel,
      embeddingModel: detail.embeddingModel ?? '',
      endpoint: detail.endpoint ?? '',
      maxOutputTokens: detail.maxOutputTokens ?? null,
      temperature: detail.temperature ?? null,
      timeoutSeconds: detail.timeoutSeconds ?? null,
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
      const current = editing.value
      const common = {
        name: form.name.trim(),
        vendor: form.vendor.trim(),
        chatModel: form.chatModel.trim(),
        embeddingModel: blankToNull(form.embeddingModel),
        endpoint: blankToNull(form.endpoint),
        apiKey: blankToNull(form.apiKey),
        maxOutputTokens: form.maxOutputTokens,
        temperature: form.temperature,
        timeoutSeconds: form.timeoutSeconds,
        isDefault: form.isDefault,
        order: form.order,
        remark: blankToNull(form.remark),
      }
      if (current) {
        await aiProviders.update({ id: current.id, concurrencyStamp: current.concurrencyStamp, ...common })
      }
      else {
        await aiProviders.create({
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
