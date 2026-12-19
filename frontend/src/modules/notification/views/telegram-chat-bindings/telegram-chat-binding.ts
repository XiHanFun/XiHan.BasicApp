/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Tone } from '@xihan-ui/core'
import type { Translate } from '../../labels'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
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

/** 由后端状态算出显示状态；过期不是后端状态，按绑定码的到期时间在这里判断 */
export function bindingDisplayStatus(row: Pick<TelegramChatBindingRow, 'codeExpiresAt' | 'status'>, now: Date = new Date()): BindingDisplayStatus {
  switch (row.status) {
    case 'Active': return 'active'
    case 'AwaitingConfirmation': return 'awaiting'
    // 码发出后没人用，到期即作废
    case 'CodeIssued': return new Date(row.codeExpiresAt).getTime() <= now.getTime()
      ? 'expired'
      : 'code_issued'
  }
}

/** 显示状态的文案 */
export function bindingStatusLabel(t: Translate, status: BindingDisplayStatus): string {
  switch (status) {
    case 'active': return t('notification.telegram_chat_bindings.status.active')
    case 'awaiting': return t('notification.telegram_chat_bindings.status.awaiting')
    case 'code_issued': return t('notification.telegram_chat_bindings.status.code_issued')
    case 'expired': return t('notification.telegram_chat_bindings.status.expired')
  }
}

/** 显示状态的配色：已生效绿、等人确认黄、码待使用蓝、已过期中性 */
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
  // 绑定码还没在群里用过，不知道是哪个群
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

/** 生成绑定码的初值，有效期取缺省分钟数 */
export function emptyTelegramChatBindingForm(): TelegramChatBindingForm {
  return {
    botId: null,
    ownerKind: null,
    ownerKey: null,
    validMinutes: VALID_MINUTES.fallback,
    remark: '',
  }
}

/** 提交前要校验的字段 */
export type TelegramChatBindingField = 'botId' | 'ownerKey' | 'ownerKind' | 'validMinutes'

/**
 * 表单的全部问题，字段名 → 文案；主体随类型选，没选类型时只报类型
 * @param t 翻译
 * @param form 表单
 */
export function telegramChatBindingProblems(t: Translate, form: TelegramChatBindingForm): FieldProblems<TelegramChatBindingField> {
  const minutes = form.validMinutes
  return {
    botId: !form.botId && t('notification.telegram_chat_bindings.message.select_bot'),
    ownerKind: !form.ownerKind && t('notification.telegram_chat_bindings.message.select_owner_kind'),
    ownerKey: Boolean(form.ownerKind) && !form.ownerKey && t('notification.telegram_chat_bindings.message.select_owner'),
    validMinutes: (minutes == null || !Number.isInteger(minutes) || minutes < VALID_MINUTES.min || minutes > VALID_MINUTES.max)
      && t('notification.telegram_chat_bindings.message.valid_minutes_invalid', { min: VALID_MINUTES.min, max: VALID_MINUTES.max }),
  }
}

/** 提交前须先过 telegramChatBindingProblems */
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
