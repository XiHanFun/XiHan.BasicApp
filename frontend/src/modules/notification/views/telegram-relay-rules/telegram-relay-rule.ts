/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Translate } from '../../labels'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { telegramRelayRules as relayRulesApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { blankToNull } from '~/utils'
import { isChatId, MAX_LIST_LENGTH, splitList } from '../telegram-bots/telegram-bot'

export type TelegramRelayRuleRow = ResponseOf<'telegram-relay-rules.list'>['items'][number]

/** 能选的机器人，停用的也在里面 */
export type TelegramRelayBot = ResponseOf<'telegram-relay-rules.options'>['bots'][number]

/** 列表的后端筛选：关键字匹配两边的名单、写法与备注；是否启用按 true / false 精确匹配（缺省按创建时间倒序） */
export const TELEGRAM_RELAY_RULE_QUERY: PageQueryMapping = {
  filters: { isEnabled: 'eq' },
}

/** 发过去的写法缺省原样转 */
export const DEFAULT_TEMPLATE = '{{text}}'

/** 写法的例子：在前面加上对方认的命令；文案里不能直接写花括号，经参数带进去 */
export const TEMPLATE_EXAMPLE = '/check@a3_bot {{text}}'

/** 写法里能用的变量，经参数带进说明 */
export const TEMPLATE_VARIABLES = { text: '{{text}}', name: '{{name}}', username: '{{username}}' } as const

/** 等回复的分钟数的范围与缺省（与后端一致） */
export const WAIT_MINUTES = { min: 1, max: 1440, fallback: 5 } as const

/** 每条规则每分钟至多转多少条（与后端一致） */
export const MAX_ASKS_PER_MINUTE = 10

/** 名单里的一项：用户名（4 到 32 个字母、数字或下划线，字母开头，@ 可带可不带）或用户 ID（与后端一致） */
const SENDER_PATTERN = /^(?:@*[a-z]\w{3,31}|[1-9]\d{0,18})$/i

/** 是不是用户名或用户 ID，后端不合规即 NOTIFICATION_VALIDATION_022 */
export function isSender(value: string): boolean {
  return SENDER_PATTERN.test(value)
}

/** 名单的显示：用户名带上 @，用户 ID 原样 */
export function sendersLabel(value: string): string {
  return splitList(value).map(item => (/^\d+$/.test(item)
    ? item
    : `@${item}`)).join(', ')
}

/** 编辑弹窗的表单 */
export interface TelegramRelayRuleForm {
  id: null | string
  botId: null | string
  /** 群的 chat ID，按文字填 */
  sourceChatId: string
  targetChatId: string
  /** 来源群里听谁的、目标群里等谁回，用户名或用户 ID 一条一个 */
  sourceSenders: string[]
  targetSenders: string[]
  /** 只转哪些；空即全转 */
  pattern: string
  template: string
  waitMinutes: null | number
  notifyOnTimeout: boolean
  acceptUnquoted: boolean
  isEnabled: boolean
  remark: string
}

/** 新建时的初值：原样转、等 5 分钟、没等到不提示、只认引用的回复 */
export function emptyTelegramRelayRuleForm(): TelegramRelayRuleForm {
  return {
    id: null,
    botId: null,
    sourceChatId: '',
    targetChatId: '',
    sourceSenders: [],
    targetSenders: [],
    pattern: '',
    template: DEFAULT_TEMPLATE,
    waitMinutes: WAIT_MINUTES.fallback,
    notifyOnTimeout: false,
    acceptUnquoted: false,
    isEnabled: true,
    remark: '',
  }
}

/** 已保存的规则回填表单 */
export function toTelegramRelayRuleForm(row: TelegramRelayRuleRow): TelegramRelayRuleForm {
  return {
    id: row.id,
    botId: row.botId,
    sourceChatId: String(row.sourceChatId),
    targetChatId: String(row.targetChatId),
    sourceSenders: splitList(row.sourceSenders),
    targetSenders: splitList(row.targetSenders),
    pattern: row.pattern ?? '',
    template: row.template,
    waitMinutes: row.waitMinutes,
    notifyOnTimeout: row.notifyOnTimeout,
    acceptUnquoted: row.acceptUnquoted,
    isEnabled: row.isEnabled,
    remark: row.remark ?? '',
  }
}

/** 填名单的字段 */
export type TelegramRelaySenderField = 'sourceSenders' | 'targetSenders'

/** 提交前要校验的字段 */
export type TelegramRelayRuleField = 'botId' | 'sourceChatId' | 'targetChatId' | 'template' | 'waitMinutes' | TelegramRelaySenderField

/** 一个群的问题：没填，或不是群的 ID（负数） */
function chatProblem(t: Translate, value: string): false | string {
  const chatId = value.trim()
  if (!chatId)
    return t('notification.telegram_relay_rules.message.input_chat')
  return !(isChatId(chatId) && Number(chatId) < 0) && t('notification.telegram_relay_rules.message.chat_invalid')
}

/** 一份名单的问题：一条都没有，有一条不是用户名或用户 ID，或总长超了 */
function sendersProblem(t: Translate, items: readonly string[]): false | string {
  if (items.length === 0)
    return t('notification.telegram_relay_rules.message.input_senders')
  const invalid = items.find(item => !isSender(item))
  if (invalid !== undefined)
    return t('notification.telegram_relay_rules.message.sender_invalid', { item: invalid })
  return items.join(',').length > MAX_LIST_LENGTH && t('notification.telegram_relay_rules.message.list_too_long', { max: MAX_LIST_LENGTH })
}

/**
 * 表单的全部问题，字段名 → 文案；正则、模板语法与成环由后端查
 * @param t 翻译
 * @param form 表单
 */
export function telegramRelayRuleProblems(t: Translate, form: TelegramRelayRuleForm): FieldProblems<TelegramRelayRuleField> {
  const minutes = form.waitMinutes
  const targetProblem = chatProblem(t, form.targetChatId)
  return {
    botId: !form.botId && t('notification.telegram_relay_rules.message.select_bot'),
    sourceChatId: chatProblem(t, form.sourceChatId),
    // 目标群自己写对了，再看是不是和来源群同一个
    targetChatId: targetProblem || (Number(form.targetChatId) === Number(form.sourceChatId) && t('notification.telegram_relay_rules.message.chats_same')),
    sourceSenders: sendersProblem(t, form.sourceSenders),
    targetSenders: sendersProblem(t, form.targetSenders),
    template: !form.template.trim() && t('notification.telegram_relay_rules.message.input_template'),
    waitMinutes: (minutes == null || !Number.isInteger(minutes) || minutes < WAIT_MINUTES.min || minutes > WAIT_MINUTES.max)
      && t('notification.telegram_relay_rules.message.wait_minutes_invalid', { min: WAIT_MINUTES.min, max: WAIT_MINUTES.max }),
  }
}

/** 提交的内容，提交前须先过 telegramRelayRuleProblems */
export function toCreateBody(form: TelegramRelayRuleForm): RequestOf<'telegram-relay-rules.create'> {
  return {
    botId: form.botId ?? '',
    sourceChatId: Number(form.sourceChatId),
    sourceSenders: form.sourceSenders.join(','),
    targetChatId: Number(form.targetChatId),
    targetSenders: form.targetSenders.join(','),
    pattern: blankToNull(form.pattern),
    template: form.template.trim(),
    waitMinutes: form.waitMinutes ?? WAIT_MINUTES.fallback,
    notifyOnTimeout: form.notifyOnTimeout,
    acceptUnquoted: form.acceptUnquoted,
    isEnabled: form.isEnabled,
    remark: blankToNull(form.remark),
  }
}

/** 编辑：内容与新建一样，另带规则 ID */
export function toUpdateBody(form: TelegramRelayRuleForm & { id: string }): RequestOf<'telegram-relay-rules.update'> {
  return {
    id: form.id,
    ...toCreateBody(form),
  }
}

/**
 * SchemaPage 的资源：分页、删除与启停
 * 没有单独的启停操作，取最新一份再整体修改；启用会成环的规则时后端拒绝
 */
export function telegramRelayRuleResource(): SchemaResource<TelegramRelayRuleRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await relayRulesApi.list(toPageRequest(params, TELEGRAM_RELAY_RULE_QUERY)), params),
    remove: async id => throwOnFailed(await relayRulesApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => {
      const current = await relayRulesApi.get({
        id: String(id),
      })
      return relayRulesApi.update(toUpdateBody({
        ...toTelegramRelayRuleForm(current),
        id: current.id,
        isEnabled: enabled,
      }))
    },
  }
}
