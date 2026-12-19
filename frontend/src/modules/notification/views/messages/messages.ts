/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { MessageSendStatus, PageQueryMapping, ResponseOf } from '~/contracts'
import { emails as emailsApi, exportCenter, sms as smsApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

export type EmailRecordRow = ResponseOf<'emails.list'>['items'][number]
export type SmsRecordRow = ResponseOf<'sms.list'>['items'][number]
/** 详情抽屉显示的是哪一种记录 */
export type MessageTab = 'email' | 'sms'

/**
 * 两种记录共用的后端筛选：关键字（邮件匹配收件地址与主题，短信匹配手机号与正文）；状态多选（合成 in）；
 * 模板编码与业务类型精确匹配；写入时间按区间（拆成 ge / le）。可排序的只有写入时间与发出时间
 */
export const RECORD_QUERY: PageQueryMapping = {
  multiples: ['status'],
  ranges: ['createdAt'],
  filters: { templateCode: 'eq', businessType: 'eq' },
}

/** 验证码类记录的业务类型（后端 MessageBusinessTypes.Verification） */
const VERIFICATION_BUSINESS_TYPE = 'identity.verification'

/**
 * 能否重发：排队中与发送中的不行（后端 NOTIFICATION_CONFLICT_006）；
 * 验证码的正文发完即清空，什么状态都不行（后端 NOTIFICATION_CONFLICT_009）
 */
export function canResend(row: { status: MessageSendStatus, businessType?: null | string }): boolean {
  return row.businessType !== VERIFICATION_BUSINESS_TYPE && row.status !== 'Pending' && row.status !== 'Sending'
}

/** 取消：只有还在排队的（NOTIFICATION_CONFLICT_007） */
export function canCancel(status: MessageSendStatus): boolean {
  return status === 'Pending'
}

/** 删除：发送中的不行（NOTIFICATION_CONFLICT_006） */
export function canDelete(status: MessageSendStatus): boolean {
  return status !== 'Sending'
}

/** 尝试次数：已尝试 / 最多尝试 */
export function formatAttempts(row: { attempts: number, maxAttempts: number }): string {
  return `${row.attempts}/${row.maxAttempts}`
}

/** SchemaPage 的资源：分页与删除（逐项拒绝的原因拼成一条报错） */
export function emailRecordResource(): SchemaResource<EmailRecordRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await emailsApi.list(toPageRequest(params, RECORD_QUERY)), params),
    export: exportCenter('emails.list', RECORD_QUERY),
    remove: async id => throwOnFailed(await emailsApi.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/** 短信记录的 SchemaPage 资源，与邮件那份同一形态 */
export function smsRecordResource(): SchemaResource<SmsRecordRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await smsApi.list(toPageRequest(params, RECORD_QUERY)), params),
    export: exportCenter('sms.list', RECORD_QUERY),
    remove: async id => throwOnFailed(await smsApi.delete({
      ids: [
        String(id),
      ],
    })),
  }
}

/** 重发（重新排队、清零尝试次数）与取消：批量接口逐项拒绝即抛错 */
export async function resendRecord(tab: MessageTab, id: string): Promise<void> {
  throwOnFailed(tab === 'email'
    ? await emailsApi.resend({
        ids: [id],
      })
    : await smsApi.resend({
        ids: [id],
      }))
}

/** 取消还在排队的一条；已经开始发的后端拒绝，这里抛错 */
export async function cancelRecord(tab: MessageTab, id: string): Promise<void> {
  throwOnFailed(tab === 'email'
    ? await emailsApi.cancel({
        ids: [id],
      })
    : await smsApi.cancel({
        ids: [id],
      }))
}

/** 短信模板参数（JSON）排版成多行；不是合法 JSON 的原样返回 */
export function prettyJson(value: null | string | undefined): string {
  if (!value)
    return ''
  // 参数是自由文本，解析不了就照原样显示，不能让详情打不开
  try {
    return JSON.stringify(JSON.parse(value), null, 2)
  }
  catch {
    return value
  }
}
