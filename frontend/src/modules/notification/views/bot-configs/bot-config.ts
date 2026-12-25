/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Translate } from '../../labels'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { BotProvider, PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { botConfigs as botConfigsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { blankToNull } from '~/utils'
import { DEFAULT_BOT_LANGUAGE, MESSAGING_CODE_PATTERN } from '../../labels'

export type BotConfigRow = ResponseOf<'bot-configs.list'>['items'][number]

/** 列表的后端筛选：关键字匹配编码与名称；服务商多选（合成 in），是否启用按 true / false 精确匹配（缺省按服务商、默认的在前） */
export const BOT_CONFIG_QUERY: PageQueryMapping = {
  multiples: ['provider'],
  filters: { isEnabled: 'eq' },
}

/** 各服务商的官方 Webhook 主机（与后端 `BotConfigService` 一致：租户填的地址不许指向别处） */
export const BOT_WEBHOOK_HOSTS: Readonly<Record<BotProvider, readonly string[]>> = {
  DingTalk: ['oapi.dingtalk.com'],
  Lark: ['open.feishu.cn', 'open.larksuite.com'],
  WeCom: ['qyapi.weixin.qq.com'],
}

/**
 * Webhook 是否官方地址：https、缺省端口、主机在官方清单里（不分大小写）
 * 后端不合规即 NOTIFICATION_VALIDATION_011，前端先拦一道免得白提交
 */
export function isOfficialWebhook(provider: BotProvider, value: string): boolean {
  let url: URL
  try {
    url = new URL(value.trim())
  }
  catch {
    return false
  }
  return url.protocol === 'https:' && url.port === '' && BOT_WEBHOOK_HOSTS[provider].includes(url.hostname.toLowerCase())
}

/** 签名密钥与安全关键词只有钉钉、飞书有；企业微信的 key 在 Webhook 地址里，没有签名 */
export function supportsSigning(provider: BotProvider): boolean {
  return provider !== 'WeCom'
}

/** 编辑弹窗的表单 */
export interface BotConfigForm {
  id: null | string
  code: string
  name: string
  provider: BotProvider
  webhookUrl: string
  /** 新的签名密钥；编辑时留空即保留原值 */
  secret: string
  keyword: string
  /** 发到这个群用哪种语言的模板 */
  language: string
  isEnabled: boolean
  order: null | number
  remark: string
}

/** 新建时的表单：缺省钉钉、启用 */
export function emptyBotConfigForm(): BotConfigForm {
  return {
    id: null,
    code: '',
    name: '',
    provider: 'DingTalk',
    webhookUrl: '',
    secret: '',
    keyword: '',
    language: DEFAULT_BOT_LANGUAGE,
    isEnabled: true,
    order: 100,
    remark: '',
  }
}

/** 已保存的配置回填表单（签名密钥不回显） */
export function toBotConfigForm(row: BotConfigRow): BotConfigForm {
  return {
    id: row.id,
    code: row.code,
    name: row.name,
    provider: row.provider,
    webhookUrl: row.webhookUrl,
    secret: '',
    keyword: row.keyword ?? '',
    language: row.language,
    isEnabled: row.isEnabled,
    order: row.order,
    remark: row.remark ?? '',
  }
}

/** 提交前要校验的字段 */
export type BotConfigField = 'code' | 'name' | 'webhookUrl'

/**
 * 表单的全部问题（提交前校验，含官方地址核对），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 */
export function botConfigProblems(t: Translate, form: BotConfigForm): FieldProblems<BotConfigField> {
  return {
    code: !form.id && !MESSAGING_CODE_PATTERN.test(form.code.trim()) && t('notification.bot_configs.message.input_config_code'),
    name: !form.name.trim() && t('notification.bot_configs.message.input_config_name'),
    webhookUrl: !form.webhookUrl.trim()
      ? t('notification.bot_configs.message.input_webhook_url')
      : !isOfficialWebhook(form.provider, form.webhookUrl) && t('notification.bot_configs.message.webhook_url_invalid'),
  }
}

/** 新建与修改共用的内容；企业微信不带签名密钥与关键词，空白写 null */
function draft(form: BotConfigForm) {
  const signing = supportsSigning(form.provider)
  return {
    name: form.name.trim(),
    provider: form.provider,
    webhookUrl: form.webhookUrl.trim(),
    secret: signing
      ? blankToNull(form.secret)
      : null,
    keyword: signing
      ? blankToNull(form.keyword)
      : null,
    language: form.language,
    isEnabled: form.isEnabled,
    order: form.order ?? 0,
    remark: blankToNull(form.remark),
  }
}

/** 新建：本侧这个服务商的第一个机器人由后端自动设为默认（并强制启用） */
export function toCreateBody(form: BotConfigForm): RequestOf<'bot-configs.create'> {
  return {
    code: form.code.trim(),
    ...draft(form),
  }
}

/** 编辑：编码不改；签名密钥留空即保留原值 */
export function toUpdateBody(form: BotConfigForm & { id: string }): RequestOf<'bot-configs.update'> {
  return {
    id: form.id,
    ...draft(form),
  }
}

/**
 * SchemaPage 的资源：分页、删除与启停
 * 没有单独的启停操作，取最新一份再整体修改（签名密钥不带即保留）
 * 默认机器人不能删除、不能停用、不能换服务商（NOTIFICATION_CONFLICT_005）
 */
export function botConfigResource(): SchemaResource<BotConfigRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await botConfigsApi.list(toPageRequest(params, BOT_CONFIG_QUERY)), params),
    remove: async id => throwOnFailed(await botConfigsApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => {
      const current = await botConfigsApi.get({
        id: String(id),
      })
      return botConfigsApi.update(toUpdateBody({
        ...toBotConfigForm(current),
        id: current.id,
        isEnabled: enabled,
      }))
    },
  }
}
