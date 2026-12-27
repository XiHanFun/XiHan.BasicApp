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

/** 一条登记的命令，命令白名单从里面选 */
export type TelegramBotCommand = ResponseOf<'telegram-bots.options'>['commands'][number]

/** 列表的后端筛选：关键字匹配名称；是否启用、是否兜底回复、是否群内互译按 true / false 精确匹配（缺省按排序再按名称） */
export const TELEGRAM_BOT_QUERY: PageQueryMapping = {
  filters: { isEnabled: 'eq', enableFallbackReply: 'eq', enableTranslation: 'eq' },
}

/** 令牌文法（与后端一致）：BotFather 给出的「数字:字符串」 */
export const TELEGRAM_TOKEN_PATTERN = /^\d{3,}:[\w-]{20,}$/

/** 群内互译最长翻译多少字（与后端一致） */
export const MAX_TRANSLATED_LENGTH = 2000

/** 每份清单拼成逗号串后最长多少字符（与后端一致） */
export const MAX_LIST_LENGTH = 500

/** 标签输入里除回车外还在哪些字符处断成一条：打字与粘贴都算，从表格或聊天里复制的一串能直接贴 */
export const ID_SEPARATORS = [',', '，', ' ', '\n']

const LONG_MIN = -(2n ** 63n)
const LONG_MAX = 2n ** 63n - 1n

/** 逗号分隔的清单：逐项去空白、去掉空项（与后端 `Split` 一致） */
export function splitList(value: string): string[] {
  return value.split(',').map(item => item.trim()).filter(Boolean)
}

/**
 * 是否合规的用户或会话 ID：64 位整数，群组的 chat ID 为负数
 * 后端不合规即 NOTIFICATION_VALIDATION_013
 */
export function isChatId(value: string): boolean {
  return /^[+-]?\d+$/.test(value) && BigInt(value) >= LONG_MIN && BigInt(value) <= LONG_MAX
}

/**
 * 命令白名单的选项：登记的命令在前，别名跟在命令名后面，说明里带上是否仅管理员
 * @param t 翻译
 * @param commands 登记的命令；还没取到为 null
 * @param selected 已选的命令
 */
export function commandOptions(t: Translate, commands: null | readonly TelegramBotCommand[], selected: readonly string[]): CommandOption[] {
  const known = new Set((commands ?? []).map(command => command.name))
  return [
    ...(commands ?? []).map(command => ({
      value: command.name,
      label: `/${command.name}`,
      hint: command.aliases.length > 0
        ? t('notification.telegram_bots.form.command_aliases', {
            aliases: command.aliases.map(alias => `/${alias}`).join(' '),
          })
        : '',
      description: [
        command.description,
        command.adminOnly && t('notification.telegram_bots.form.command_admin_only'),
      ].filter(Boolean).join(' · '),
    })),
    // 存过、现在没有哪个包登记的命令照样列出来：看得到才能取消，不会在保存时悄悄丢掉
    ...selected.filter(name => !known.has(name)).map(name => ({
      value: name,
      label: `/${name}`,
      hint: '',
      // 清单还没取到时不下结论
      description: commands
        ? t('notification.telegram_bots.form.command_unavailable')
        : '',
    })),
  ]
}

/**
 * 白名单里写的别名换成它的主命令并去重，两者在后端等效，选项里只有主命令
 * @param commands 登记的命令；还没取到为 null，原样返回
 * @param selected 已选的命令
 */
export function toMainCommands(commands: null | readonly TelegramBotCommand[], selected: readonly string[]): string[] {
  return [
    ...new Set(selected.map(name => commands?.find(command => command.aliases.includes(name))?.name ?? name)),
  ]
}

/** 命令白名单的一个选项 */
export interface CommandOption {
  label: string
  value: string
  /** 跟在命令名后面的别名；没有为空 */
  hint: string
  description: string
}

/** 编辑弹窗的表单 */
export interface TelegramBotForm {
  id: null | string
  name: string
  /** 新的令牌；编辑时留空即保留原值 */
  token: string
  /** 管理员、群组白名单与广播群一个 ID 一条 */
  adminUsers: string[]
  allowedGroupChatIds: string[]
  /** 命令名，不带斜杠；空即不限 */
  allowedCommands: string[]
  broadcastChatIds: string[]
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
    adminUsers: [],
    allowedGroupChatIds: [],
    allowedCommands: [],
    broadcastChatIds: [],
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
    adminUsers: splitList(row.adminUsers ?? ''),
    allowedGroupChatIds: splitList(row.allowedGroupChatIds ?? ''),
    allowedCommands: splitList(row.allowedCommands ?? ''),
    broadcastChatIds: splitList(row.broadcastChatIds ?? ''),
    language: row.language,
    enableFallbackReply: row.enableFallbackReply,
    enableTranslation: row.enableTranslation,
    isEnabled: row.isEnabled,
    order: row.order,
    remark: row.remark ?? '',
  }
}

/** 填 ID 的清单字段 */
export type TelegramBotIdField = 'adminUsers' | 'allowedGroupChatIds' | 'broadcastChatIds'

/** 提交前要校验的字段 */
export type TelegramBotField = 'allowedCommands' | 'name' | 'token' | TelegramBotIdField

/** 清单太长的提示；没超出为 false */
function tooLong(t: Translate, items: readonly string[]): false | string {
  return items.join(',').length > MAX_LIST_LENGTH && t('notification.telegram_bots.message.list_too_long', { max: MAX_LIST_LENGTH })
}

/** 一份 ID 清单的问题：先指出第一个不是整数的，再看总长 */
function idListProblem(t: Translate, items: readonly string[]): false | string {
  const invalid = items.find(item => !isChatId(item))
  return invalid === undefined
    ? tooLong(t, items)
    : t('notification.telegram_bots.message.id_invalid', { item: invalid })
}

/**
 * 表单的全部问题（提交前校验，含令牌文法与各份清单），字段名 → 文案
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
    adminUsers: idListProblem(t, form.adminUsers),
    allowedGroupChatIds: idListProblem(t, form.allowedGroupChatIds),
    allowedCommands: tooLong(t, form.allowedCommands),
    broadcastChatIds: idListProblem(t, form.broadcastChatIds),
  }
}

/** 新建与修改共用的内容，清单拼成逗号串，一条都没有写 null */
function draft(form: TelegramBotForm) {
  return {
    name: form.name.trim(),
    adminUsers: blankToNull(form.adminUsers.join(',')),
    allowedGroupChatIds: blankToNull(form.allowedGroupChatIds.join(',')),
    allowedCommands: blankToNull(form.allowedCommands.join(',')),
    enableFallbackReply: form.enableFallbackReply,
    enableTranslation: form.enableTranslation,
    broadcastChatIds: blankToNull(form.broadcastChatIds.join(',')),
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
