/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Translate } from '../../labels'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { telegramBots as telegramBotsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { blankToNull } from '~/utils'
import { DEFAULT_BOT_LANGUAGE } from '../../labels'

export type TelegramBotRow = ResponseOf<'telegram-bots.list'>['items'][number]

/** 列表的后端筛选：关键字匹配名称；是否启用、是否兜底回复、是否群内互译按 true / false 精确匹配（缺省按排序再按名称） */
export const TELEGRAM_BOT_QUERY: PageQueryMapping = {
  filters: { isEnabled: 'eq', enableFallbackReply: 'eq', enableTranslation: 'eq' },
}

/** 令牌文法（与后端一致）：BotFather 给出的「数字:字符串」 */
export const TELEGRAM_TOKEN_PATTERN = /^\d{3,}:[\w-]{20,}$/

/** 群内互译最长翻译多少字（与后端一致） */
export const MAX_TRANSLATED_LENGTH = 2000

const LONG_MIN = -(2n ** 63n)
const LONG_MAX = 2n ** 63n - 1n

/** 逗号分隔的清单：逐项去空白、去掉空项（与后端 `Split` 一致） */
export function splitList(value: string): string[] {
  return value.split(',').map(item => item.trim()).filter(Boolean)
}

/**
 * 管理员、群组白名单与广播群：每项都是 64 位整数，空即不填
 * 群组的 chat ID 为负数；后端不合规即 NOTIFICATION_VALIDATION_013
 */
export function isIdList(value: string): boolean {
  return splitList(value).every(item => /^[+-]?\d+$/.test(item) && BigInt(item) >= LONG_MIN && BigInt(item) <= LONG_MAX)
}

/**
 * 命令白名单：每项去掉开头的 / 后只含字母、数字与下划线，最长 32
 * 空即不限；后端不合规即 NOTIFICATION_VALIDATION_014
 */
export function isCommandList(value: string): boolean {
  return splitList(value).every(item => /^[a-z0-9_]{1,32}$/.test(item.replace(/^\/+/, '').toLowerCase()))
}

/** 编辑弹窗的表单 */
export interface TelegramBotForm {
  id: null | string
  name: string
  /** 新的令牌；编辑时留空即保留原值 */
  token: string
  adminUsers: string
  allowedGroupChatIds: string
  allowedCommands: string
  broadcastChatIds: string
  /** 会话没用 /language 选过语言时用的语言 */
  language: string
  enableFallbackReply: boolean
  /** 在群里中英互译，消息会发给模型厂商 */
  enableTranslation: boolean
  isEnabled: boolean
  order: null | number
  remark: string
}

/** 新建时的初值：启用，不开兜底回复与群内互译 */
export function emptyTelegramBotForm(): TelegramBotForm {
  return {
    id: null,
    name: '',
    token: '',
    adminUsers: '',
    allowedGroupChatIds: '',
    allowedCommands: '',
    broadcastChatIds: '',
    language: DEFAULT_BOT_LANGUAGE,
    enableFallbackReply: false,
    enableTranslation: false,
    isEnabled: true,
    order: 100,
    remark: '',
  }
}

/** 已保存的机器人回填表单（令牌不回显） */
export function toTelegramBotForm(row: TelegramBotRow): TelegramBotForm {
  return {
    id: row.id,
    name: row.name,
    token: '',
    adminUsers: row.adminUsers ?? '',
    allowedGroupChatIds: row.allowedGroupChatIds ?? '',
    allowedCommands: row.allowedCommands ?? '',
    broadcastChatIds: row.broadcastChatIds ?? '',
    language: row.language,
    enableFallbackReply: row.enableFallbackReply,
    enableTranslation: row.enableTranslation,
    isEnabled: row.isEnabled,
    order: row.order,
    remark: row.remark ?? '',
  }
}

/** 提交前要校验的字段 */
export type TelegramBotField = 'adminUsers' | 'allowedCommands' | 'allowedGroupChatIds' | 'broadcastChatIds' | 'name' | 'token'

/**
 * 表单的全部问题（提交前校验，含令牌文法、广播群与命令白名单），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 */
export function telegramBotProblems(t: Translate, form: TelegramBotForm): FieldProblems<TelegramBotField> {
  const token = form.token.trim()
  return {
    name: !form.name.trim() && t('notification.telegram_bots.message.input_bot_name'),
    token: !token
      ? !form.id && t('notification.telegram_bots.message.input_token')
      : !TELEGRAM_TOKEN_PATTERN.test(token) && t('notification.telegram_bots.message.token_invalid'),
    adminUsers: !isIdList(form.adminUsers) && t('notification.telegram_bots.message.admin_users_invalid'),
    allowedGroupChatIds: !isIdList(form.allowedGroupChatIds) && t('notification.telegram_bots.message.group_chat_ids_invalid'),
    allowedCommands: !isCommandList(form.allowedCommands) && t('notification.telegram_bots.message.commands_invalid'),
    broadcastChatIds: !isIdList(form.broadcastChatIds) && t('notification.telegram_bots.message.broadcast_chat_ids_invalid'),
  }
}

/** 新建与修改共用的内容，清单原样交后端规整（去重、命令去 / 转小写） */
function draft(form: TelegramBotForm) {
  return {
    name: form.name.trim(),
    adminUsers: blankToNull(form.adminUsers),
    allowedGroupChatIds: blankToNull(form.allowedGroupChatIds),
    allowedCommands: blankToNull(form.allowedCommands),
    enableFallbackReply: form.enableFallbackReply,
    enableTranslation: form.enableTranslation,
    broadcastChatIds: blankToNull(form.broadcastChatIds),
    language: form.language,
    isEnabled: form.isEnabled,
    order: form.order ?? 0,
    remark: blankToNull(form.remark),
  }
}

/** 新建：令牌必填 */
export function toCreateBody(form: TelegramBotForm): RequestOf<'telegram-bots.create'> {
  return {
    ...draft(form),
    token: form.token.trim(),
  }
}

/** 编辑：令牌留空即保留原值 */
export function toUpdateBody(form: TelegramBotForm & { id: string }): RequestOf<'telegram-bots.update'> {
  return {
    id: form.id,
    ...draft(form),
    token: blankToNull(form.token),
  }
}

/**
 * SchemaPage 的资源：分页、删除与启停
 * 没有单独的启停操作，取最新一份再整体修改（令牌不带即保留）
 */
export function telegramBotResource(): SchemaResource<TelegramBotRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await telegramBotsApi.list(toPageRequest(params, TELEGRAM_BOT_QUERY)), params),
    remove: async id => throwOnFailed(await telegramBotsApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => {
      const current = await telegramBotsApi.get({
        id: String(id),
      })
      return telegramBotsApi.update(toUpdateBody({
        ...toTelegramBotForm(current),
        id: current.id,
        isEnabled: enabled,
      }))
    },
  }
}
