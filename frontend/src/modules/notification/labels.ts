/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 通知包各页（通知公告、发送记录、消息模板、邮件 / 短信 / 机器人配置、Telegram 机器人、我的消息）共用的枚举文案、语气与报错文案
 * 没有枚举元数据接口，取值是契约字面量，文案键按字面量逐个静态写出，供 i18n 门禁核对
 */
import type { Tone } from '@xihan-ui/core'
import type { BotProvider, DeliveryChannel, MessageSendStatus, NotificationContentFormat, NotificationPriority, NotificationTargetType, NotificationTenantDeliveryStatus, NotificationType, SmsProvider, TemplateChannel, TenantAudience } from '~/contracts'
import type { SelectOption } from '~/types'
import { LOCALE_NAMES } from '~/constants'

export type Translate = (key: string, values?: Record<string, unknown>) => string

/** 机器人的模板与缺省语言不填时用的语言（与后端 `BotLanguages.Default` 一致） */
export const DEFAULT_BOT_LANGUAGE = 'zh-CN'

/** 机器人能用的语言，用各自的本名 */
export const BOT_LANGUAGE_OPTIONS: SelectOption[] = Object.entries(LOCALE_NAMES).map(([value, label]) => ({
  value,
  label,
}))

/** 机器人语言的本名；不分语言的模板没有，显示短横线 */
export function botLanguageLabel(language: null | string | undefined): string {
  return BOT_LANGUAGE_OPTIONS.find(option => option.value === language)?.label ?? language ?? '-'
}

/** 通知类型的文案 */
export function notificationTypeLabel(t: Translate, type: NotificationType): string {
  switch (type) {
    case 'Security': return t('notification.notifications.type_security')
    case 'Business': return t('notification.notifications.type_business')
    case 'Todo': return t('notification.notifications.type_todo')
    case 'Emergency': return t('notification.notifications.type_emergency')
    default: return t('notification.notifications.type_system')
  }
}

/** 类型标签的语气：系统 info、安全 warning、业务 success、待办 neutral、紧急 danger */
export function notificationTypeTone(type: NotificationType): Tone {
  switch (type) {
    case 'Security': return 'warning'
    case 'Business': return 'success'
    case 'Todo': return 'neutral'
    case 'Emergency': return 'danger'
    default: return 'info'
  }
}

/** 通知对象的文案：本侧的全员、角色、部门、用户，或下发给全部租户、按套餐与指定租户 */
export function targetTypeLabel(t: Translate, type: NotificationTargetType): string {
  switch (type) {
    case 'Role': return t('notification.notifications.target_role')
    case 'Department': return t('notification.notifications.target_department')
    case 'User': return t('notification.notifications.target_user')
    case 'AllTenants': return t('notification.notifications.target_all_tenants')
    case 'Editions': return t('notification.notifications.target_editions')
    case 'Tenants': return t('notification.notifications.target_tenants')
    default: return t('notification.notifications.target_all')
  }
}

/** 下发到租户后通知谁的文案：管理员或全部用户 */
export function tenantAudienceLabel(t: Translate, audience: TenantAudience): string {
  return audience === 'Admins'
    ? t('notification.notifications.audience_admins')
    : t('notification.notifications.audience_all_users')
}

/** 下发到各租户的状态文案 */
export function tenantDeliveryStatusLabel(t: Translate, status: NotificationTenantDeliveryStatus): string {
  switch (status) {
    case 'Delivered': return t('notification.notifications.delivery_delivered')
    case 'Failed': return t('notification.notifications.delivery_failed')
    case 'Withdrawing': return t('notification.notifications.delivery_withdrawing')
    case 'Withdrawn': return t('notification.notifications.delivery_withdrawn')
    default: return t('notification.notifications.delivery_pending')
  }
}

/** 下发状态的语气：已送达绿、失败红、待下发黄，撤回中与已撤回中性 */
export function tenantDeliveryStatusTone(status: NotificationTenantDeliveryStatus): Tone {
  switch (status) {
    case 'Delivered': return 'success'
    case 'Failed': return 'danger'
    case 'Pending': return 'warning'
    default: return 'neutral'
  }
}

/** 优先级的文案 */
export function priorityLabel(t: Translate, priority: NotificationPriority): string {
  switch (priority) {
    case 'Low': return t('notification.notifications.priority_low')
    case 'High': return t('notification.notifications.priority_high')
    case 'Urgent': return t('notification.notifications.priority_urgent')
    default: return t('notification.notifications.priority_normal')
  }
}

/** 正文格式的文案 */
export function contentFormatLabel(t: Translate, format: NotificationContentFormat): string {
  switch (format) {
    case 'Markdown': return t('notification.notifications.format_markdown')
    case 'Html': return t('notification.notifications.format_html')
    default: return t('notification.notifications.format_text')
  }
}

/** 发送渠道的文案 */
export function deliveryChannelLabel(t: Translate, channel: DeliveryChannel): string {
  switch (channel) {
    case 'Email': return t('notification.notifications.channel_email')
    case 'Sms': return t('notification.notifications.channel_sms')
    case 'Bot': return t('notification.notifications.channel_bot')
    default: return t('notification.notifications.channel_in_app')
  }
}

/** 发送状态的文案 */
export function sendStatusLabel(t: Translate, status: MessageSendStatus): string {
  switch (status) {
    case 'Sending': return t('notification.messaging.statuses.sending')
    case 'Success': return t('notification.messaging.statuses.success')
    case 'Failed': return t('notification.messaging.statuses.failed')
    case 'Cancelled': return t('notification.messaging.statuses.cancelled')
    default: return t('notification.messaging.statuses.pending')
  }
}

/** 发送状态的语气 */
export function sendStatusTone(status: MessageSendStatus): Tone {
  switch (status) {
    case 'Sending': return 'warning'
    case 'Success': return 'success'
    case 'Failed': return 'danger'
    case 'Cancelled': return 'neutral'
    default: return 'info'
  }
}

/** 模板渠道的文案 */
export function templateChannelLabel(t: Translate, channel: TemplateChannel): string {
  switch (channel) {
    case 'InApp': return t('notification.messaging.channels.in_app')
    case 'Sms': return t('notification.messaging.channels.sms')
    case 'Bot': return t('notification.messaging.channels.bot')
    default: return t('notification.messaging.channels.email')
  }
}

/** 短信服务商的文案 */
export function smsProviderLabel(t: Translate, provider: SmsProvider): string {
  return provider === 'Tencent'
    ? t('notification.messaging.providers.tencent')
    : t('notification.messaging.providers.aliyun')
}

/** 机器人平台的文案 */
export function botProviderLabel(t: Translate, provider: BotProvider): string {
  switch (provider) {
    case 'Lark': return t('notification.messaging.bot_providers.lark')
    case 'WeCom': return t('notification.messaging.bot_providers.we_com')
    default: return t('notification.messaging.bot_providers.ding_talk')
  }
}

/** 启用状态的搜索选项：后端按 `isEnabled eq true / false` 精确匹配 */
export function enabledOptions(t: Translate): { label: string, value: string }[] {
  return [
    {
      label: t('notification.messaging.enabled'),
      value: 'true',
    },
    {
      label: t('notification.messaging.disabled'),
      value: 'false',
    },
  ]
}

/** 启停状态的文案 */
export function enabledLabel(t: Translate, enabled: boolean): string {
  return enabled
    ? t('notification.messaging.enabled')
    : t('notification.messaging.disabled')
}

/** 模板与配置的编码文法（与后端 `MessagingCodes.Pattern` 一致） */
export const MESSAGING_CODE_PATTERN = /^[a-z0-9][a-z0-9._-]{0,63}$/
