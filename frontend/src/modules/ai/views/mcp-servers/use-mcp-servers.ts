/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { ResponseOf } from '~/contracts'
import { computed, reactive, ref } from 'vue'
import { mcpServers, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { blankToNull } from '~/utils'

type Translate = (key: string, values?: Record<string, unknown>) => string

export type McpServerRow = ResponseOf<'mcp-servers.list'>['items'][number]
export type McpServerDetail = ResponseOf<'mcp-servers.get'>
export type McpServerStatus = McpServerRow['status']
export type McpAuthentication = McpServerRow['authentication']

/** 密钥放在哪的选项，值与后端枚举一致 */
export const AUTHENTICATIONS: readonly { labelKey: string, value: McpAuthentication }[] = [
  { value: 'None', labelKey: 'ai.mcp_servers.auth_none' },
  { value: 'Bearer', labelKey: 'ai.mcp_servers.auth_bearer' },
  { value: 'Header', labelKey: 'ai.mcp_servers.auth_header' },
  { value: 'Query', labelKey: 'ai.mcp_servers.auth_query' },
]

/** 放在自定义请求头或地址参数里时，要填它的名字 */
export function needsParameterName(authentication: McpAuthentication): boolean {
  return authentication === 'Header' || authentication === 'Query'
}

/** 编辑弹窗的表单：新建与编辑共用；密钥编辑时留空即保留原密钥 */
export interface McpServerForm {
  code: string
  name: string
  endpoint: string
  authentication: McpAuthentication
  parameterName: string
  secret: string
  timeoutSeconds: number
  allowTenants: boolean
  order: number
  status: McpServerStatus
  remark: string
}

/** 新建服务的初始表单：缺省用 Bearer 密钥、不开放给租户 */
export function emptyMcpServerForm(): McpServerForm {
  return {
    code: '',
    name: '',
    endpoint: '',
    authentication: 'Bearer',
    parameterName: '',
    secret: '',
    timeoutSeconds: 30,
    allowTenants: false,
    order: 100,
    status: 'Active',
    remark: '',
  }
}

/** 编码：小写字母或数字开头，其后是小写字母、数字与 -，至多 32 个字符 */
const CODE_PATTERN = /^[a-z0-9][a-z0-9-]{0,31}$/
/** 请求头或地址参数的名字 */
const PARAMETER_PATTERN = /^[a-z0-9][\w.-]{0,99}$/i
/** 密钥要写进请求头或地址，只能是可打印的 ASCII 字符 */
const SECRET_PATTERN = /^[\x20-\x7E]*$/

/** 是不是完整的 http / https 地址，且不带用户名与密码；解析不出来的不是 */
function isServerUrl(value: string): boolean {
  try {
    const url = new URL(value)
    return (url.protocol === 'http:' || url.protocol === 'https:') && !url.username && !url.password
  }
  catch {
    return false
  }
}

/** 提交前要校验的字段 */
export type McpServerField = 'code' | 'endpoint' | 'name' | 'parameterName' | 'secret'

/**
 * 表单的全部问题（提交前校验），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 * @param saved 正在编辑的服务；新建为 null
 */
export function mcpServerProblems(t: Translate, form: McpServerForm, saved: McpServerDetail | null): FieldProblems<McpServerField> {
  const required = (label: string) => t('common.messages.field_required', {
    field: t(label),
  })
  const code = form.code.trim()
  // 编码先看填没填，再看格式
  const codeProblem = code === ''
    ? required('ai.mcp_servers.form_code')
    : !CODE_PATTERN.test(code) && t('ai.mcp_servers.validate_code')
  const endpoint = form.endpoint.trim()
  const endpointProblem = endpoint === ''
    ? required('ai.mcp_servers.form_endpoint')
    : !isServerUrl(endpoint) && t('ai.mcp_servers.validate_endpoint')
  return {
    code: !saved && codeProblem,
    name: !form.name.trim() && required('ai.mcp_servers.form_name'),
    endpoint: endpointProblem,
    parameterName: parameterNameProblem(),
    secret: secretProblem(),
  }

  /** 只有放在自定义请求头或地址参数里才看名字 */
  function parameterNameProblem() {
    if (!needsParameterName(form.authentication))
      return false
    const name = form.parameterName.trim()
    return name === ''
      ? required('ai.mcp_servers.form_parameter_name')
      : !PARAMETER_PATTERN.test(name) && t('ai.mcp_servers.validate_parameter_name')
  }

  /** 要密钥时：填了的看字符，没填的看能不能沿用原来的 */
  function secretProblem() {
    if (form.authentication === 'None')
      return false
    if (form.secret.trim() !== '')
      return !SECRET_PATTERN.test(form.secret) && t('ai.mcp_servers.validate_secret')
    if (!saved?.hasSecret)
      return required('ai.mcp_servers.form_secret')
    // 原密钥不会跟着改过的地址走
    return saved.endpoint !== endpoint && t('ai.mcp_servers.validate_secret_moved')
  }
}

/** SchemaPage 的资源：分页与删除，关键字匹配编码、名称与地址 */
export function mcpServersResource(): SchemaResource<McpServerRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await mcpServers.list(toPageRequest(params, {
        multiples: ['status'],
      })),
      params,
    ),
    remove: async id => throwOnFailed(await mcpServers.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/**
 * 外部 MCP 服务的新建与编辑弹窗
 * 编码、状态只在新建时填，之后走行内启停；编辑时密钥留空即保留
 * 详情不回显密钥，只说有没有
 */
export function useMcpServerEditor() {
  const open = ref(false)
  const editing = ref<McpServerDetail | null>(null)
  const form = reactive<McpServerForm>(emptyMcpServerForm())
  const submitting = ref(false)
  const isEdit = computed(() => editing.value !== null)

  /** 表单回到初始值，再盖上给定的字段 */
  function reset(next: Partial<McpServerForm> = {}) {
    Object.assign(form, emptyMcpServerForm(), next)
  }

  /** 打开新建弹窗，表单从空白开始 */
  function startCreate() {
    editing.value = null
    reset()
    open.value = true
  }

  /** 取详情回填后打开编辑弹窗，密钥不回显、留空；取不到原样抛出、弹窗不打开 */
  async function startEdit(id: string) {
    const detail = await mcpServers.get({ id })
    editing.value = detail
    reset({
      code: detail.code,
      name: detail.name,
      endpoint: detail.endpoint,
      authentication: detail.authentication,
      parameterName: detail.parameterName ?? '',
      timeoutSeconds: detail.timeoutSeconds,
      allowTenants: detail.allowTenants,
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
      // 新建与编辑共有的字段，用不上的名字与密钥提交 null；编码与状态只在新建时提交，编辑带上并发戳
      const current = editing.value
      const common = {
        name: form.name.trim(),
        endpoint: form.endpoint.trim(),
        authentication: form.authentication,
        parameterName: needsParameterName(form.authentication)
          ? blankToNull(form.parameterName)
          : null,
        secret: form.authentication === 'None'
          ? null
          : blankToNull(form.secret),
        timeoutSeconds: form.timeoutSeconds,
        allowTenants: form.allowTenants,
        order: form.order,
        remark: blankToNull(form.remark),
      }
      if (current) {
        await mcpServers.update({ id: current.id, concurrencyStamp: current.concurrencyStamp, ...common })
      }
      else {
        await mcpServers.create({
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
