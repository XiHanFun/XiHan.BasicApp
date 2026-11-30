/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Tone } from '@xihan-ui/core'
import type { Translate } from '../../labels'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { PageQueryMapping, RequestOf, ResponseOf } from '~/contracts'
import { telegramChatBindings as bindingsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

export type TelegramChatBindingRow = ResponseOf<'telegram-chat-bindings.list'>['items'][number]
export type TelegramChatBindingOptions = ResponseOf<'telegram-chat-bindings.options'>
export type TelegramChatBindingCode = ResponseOf<'telegram-chat-bindings.create'>

/** 列表的后端筛选：关键字匹配主体显示名、主体键与群名称；状态按值精确匹配（缺省按生成时间倒序） */
export const TELEGRAM_CHAT_BINDING_QUERY: PageQueryMapping = {
  filters: { status: 'eq' },
}

/** 绑定码有效分钟数的范围与缺省（与后端一致） */
export const VALID_MINUTES = { min: 1, max: 10080, fallback: 60 } as const

/** 行的显示状态：没用掉且过了到期时间的绑定码单独算「已过期」 */
export type BindingDisplayStatus = 'active' | 'awaiting' | 'code_issued' | 'expired'

export function bindingDisplayStatus(row: Pick<TelegramChatBindingRow, 'codeExpiresAt' | 'status'>, now: Date = new Date()): BindingDisplayStatus {
  switch (row.status) {
    case 'Active': return 'active'
    case 'AwaitingConfirmation': return 'awaiting'
    case 'CodeIssued': return new Date(row.codeExpiresAt).getTime() <= now.getTime()
      ? 'expired'
      : 'code_issued'
  }
}

export function bindingStatusLabel(t: Translate, status: BindingDisplayStatus): string {
  switch (status) {
    case 'active': return t('notification.telegram_chat_bindings.status.active')
    case 'awaiting': return t('notification.telegram_chat_bindings.status.awaiting')
    case 'code_issued': return t('notification.telegram_chat_bindings.status.code_issued')
    case 'expired': return t('notification.telegram_chat_bindings.status.expired')
  }
}

export function bindingStatusTone(status: BindingDisplayStatus): Tone {
  switch (status) {
    case 'active': return 'success'
    case 'awaiting': return 'warning'
    case 'code_issued': return 'info'
    case 'expired': return 'neutral'
  }
}

/** 群的显示：有群名称带上 chat ID，还没绑群为空 */
export function chatLabel(row: Pick<TelegramChatBindingRow, 'chatId' | 'chatTitle'>): string {
  if (row.chatId == null)
    return ''
  return row.chatTitle
    ? `${row.chatTitle} (${row.chatId})`
    : String(row.chatId)
}

/** 生成绑定码的表单 */
export interface TelegramChatBindingForm {
  botId: null | string
  ownerKind: null | string
  ownerKey: null | string
  validMinutes: null | number
  remark: string
}

export function emptyTelegramChatBindingForm(): TelegramChatBindingForm {
  return {
    botId: null,
    ownerKind: null,
    ownerKey: null,
    validMinutes: VALID_MINUTES.fallback,
    remark: '',
  }
}

/** 表单的第一处问题；都好为空 */
export type TelegramChatBindingProblem = 'bot' | 'owner' | 'owner_kind' | 'valid_minutes'

export function findTelegramChatBindingProblem(form: TelegramChatBindingForm): TelegramChatBindingProblem | null {
  if (!form.botId)
    return 'bot'
  if (!form.ownerKind)
    return 'owner_kind'
  if (!form.ownerKey)
    return 'owner'
  const minutes = form.validMinutes
  if (minutes == null || !Number.isInteger(minutes) || minutes < VALID_MINUTES.min || minutes > VALID_MINUTES.max)
    return 'valid_minutes'
  return null
}

export function telegramChatBindingProblemMessage(t: Translate, problem: TelegramChatBindingProblem): string {
  switch (problem) {
    case 'bot': return t('notification.telegram_chat_bindings.message.select_bot')
    case 'owner_kind': return t('notification.telegram_chat_bindings.message.select_owner_kind')
    case 'owner': return t('notification.telegram_chat_bindings.message.select_owner')
    case 'valid_minutes': return t('notification.telegram_chat_bindings.message.valid_minutes_invalid', { min: VALID_MINUTES.min, max: VALID_MINUTES.max })
  }
}

/** 提交前须先过 findTelegramChatBindingProblem */
export function toCreateBody(form: TelegramChatBindingForm): RequestOf<'telegram-chat-bindings.create'> {
  return {
    botId: form.botId ?? '',
    ownerKind: form.ownerKind ?? '',
    ownerKey: form.ownerKey ?? '',
    validMinutes: form.validMinutes ?? VALID_MINUTES.fallback,
    remark: form.remark.trim() || null,
  }
}

/** 主体候选：给 XCombobox 的选项 */
export async function searchOwners(ownerKind: string, keyword: string): Promise<{ label: string, value: string }[]> {
  const found = await bindingsApi.owners({ ownerKind, keyword: keyword.trim() || undefined })
  return found.items.map(item => ({ label: item.label, value: item.key }))
}

/** 批量确认一条 */
export async function confirmBinding(id: string): Promise<void> {
  throwOnFailed(await bindingsApi.confirm({
    ids: [
      id,
    ],
  }))
}

/** SchemaPage 的资源：分页与解绑 */
export function telegramChatBindingResource(): SchemaResource<TelegramChatBindingRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await bindingsApi.list(toPageRequest(params, TELEGRAM_CHAT_BINDING_QUERY)), params),
    remove: async id => throwOnFailed(await bindingsApi.delete({
      ids: [
        String(id),
      ],
    })),
  }
}
