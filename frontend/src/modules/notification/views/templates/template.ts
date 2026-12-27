/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Translate } from '../../labels'
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { FieldProblems } from '~/composables'
import type { NotificationContentFormat, PageQueryMapping, RequestOf, ResponseOf, TemplateChannel } from '~/contracts'
import { exportCenter, messageTemplates as templatesApi, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'
import { blankToNull } from '~/utils'
import { DEFAULT_LANGUAGE, MESSAGING_CODE_PATTERN } from '../../labels'

export type TemplateRow = ResponseOf<'message-templates.list'>['items'][number]

/** 列表的后端筛选：关键字匹配编码与名称；渠道与语言多选（合成 in），是否启用按 true / false 精确匹配 */
export const TEMPLATE_QUERY: PageQueryMapping = {
  multiples: ['channel', 'language'],
  filters: { isEnabled: 'eq' },
}

/** 换渠道时带出的正文格式：邮件 HTML，机器人 Markdown，短信与站内通知纯文本；带出后可以自己改 */
export function defaultContentFormat(channel: TemplateChannel): NotificationContentFormat {
  switch (channel) {
    case 'Email': return 'Html'
    case 'Bot': return 'Markdown'
    default: return 'Text'
  }
}

/** 站内通知不分语言，别的渠道同一个编码可以每种语言各一份：邮件与短信用收件人的语言，机器人用群的语言 */
export function hasLanguage(channel: TemplateChannel): boolean {
  return channel !== 'InApp'
}

/** 主题是邮件主题与站内通知的标题：短信与机器人不带主题 */
export function hasSubject(channel: TemplateChannel): boolean {
  return channel === 'Email' || channel === 'InApp'
}

/** 这行模板是否属于调用方这一侧：只有本侧的能改、启停与删除（租户看得到平台的） */
export function isOwnTemplate(row: Pick<TemplateRow, 'isPlatform'>, platformCaller: boolean): boolean {
  return row.isPlatform === platformCaller
}

/** 租户可以覆盖平台的模板：建一份同编码、同渠道、同语言的，发送时先用租户的 */
export function canOverrideTemplate(row: Pick<TemplateRow, 'isPlatform'>, platformCaller: boolean): boolean {
  return !platformCaller && row.isPlatform
}

/** 编辑弹窗的表单（编码、渠道与语言建好不改） */
export interface TemplateForm {
  id: null | string
  code: string
  channel: TemplateChannel
  /** 站内通知不分语言，提交时不带 */
  language: string
  name: string
  subject: string
  content: string
  contentFormat: NotificationContentFormat
  description: string
  isEnabled: boolean
  order: null | number
  remark: string
}

/** 新建时的初值：邮件渠道及其缺省格式、启用 */
export function emptyTemplateForm(): TemplateForm {
  return {
    id: null,
    code: '',
    channel: 'Email',
    language: DEFAULT_LANGUAGE,
    name: '',
    subject: '',
    content: '',
    contentFormat: defaultContentFormat('Email'),
    description: '',
    isEnabled: true,
    order: 100,
    remark: '',
  }
}

/** 已保存的模板回填表单 */
export function toTemplateForm(row: TemplateRow): TemplateForm {
  return {
    id: row.id,
    code: row.code,
    channel: row.channel,
    language: row.language ?? DEFAULT_LANGUAGE,
    name: row.name,
    subject: row.subject ?? '',
    content: row.content,
    contentFormat: row.contentFormat,
    description: row.description ?? '',
    isEnabled: row.isEnabled,
    order: row.order,
    remark: row.remark ?? '',
  }
}

/** 覆盖平台模板的表单：照平台那份预填，存成本侧的新模板（编码、渠道与语言不改） */
export function toOverrideForm(row: TemplateRow): TemplateForm {
  return {
    ...toTemplateForm(row),
    id: null,
    isEnabled: true,
  }
}

/** 提交前要校验的字段 */
export type TemplateField = 'code' | 'content' | 'name'

/**
 * 表单的全部问题（提交前校验，编码另按后端文法核对），字段名 → 文案
 * @param t 翻译
 * @param form 表单
 */
export function templateProblems(t: Translate, form: TemplateForm): FieldProblems<TemplateField> {
  return {
    code: !form.id && !MESSAGING_CODE_PATTERN.test(form.code.trim()) && t('notification.templates.msg_code_invalid'),
    name: !form.name.trim() && t('notification.templates.msg_name_required'),
    content: !form.content.trim() && t('notification.templates.msg_content_required'),
  }
}

/**
 * 新建与修改共用的内容，正文不裁剪：Scriban 的空白有意义
 * 短信与机器人不带主题
 */
function draft(form: TemplateForm) {
  return {
    name: form.name.trim(),
    content: form.content,
    subject: hasSubject(form.channel)
      ? blankToNull(form.subject)
      : null,
    contentFormat: form.contentFormat,
    description: blankToNull(form.description),
    isEnabled: form.isEnabled,
    order: form.order ?? 0,
    remark: blankToNull(form.remark),
  }
}

/** 新建：编码、渠道与语言只在这时定 */
export function toCreateBody(form: TemplateForm): RequestOf<'message-templates.create'> {
  return {
    code: form.code.trim(),
    channel: form.channel,
    language: hasLanguage(form.channel)
      ? form.language
      : null,
    ...draft(form),
  }
}

/** 编辑：编码、渠道与语言建好不改，不带 */
export function toUpdateBody(form: TemplateForm & { id: string }): RequestOf<'message-templates.update'> {
  return {
    id: form.id,
    ...draft(form),
  }
}

/**
 * SchemaPage 的资源：分页、删除与启停
 * 没有单独的启停操作，取最新一份再整体修改
 */
export function templateResource(): SchemaResource<TemplateRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(await templatesApi.list(toPageRequest(params, TEMPLATE_QUERY)), params),
    export: exportCenter('message-templates.list', TEMPLATE_QUERY),
    remove: async id => throwOnFailed(await templatesApi.delete({
      ids: [
        String(id),
      ],
    })),
    updateStatus: async (id, enabled) => {
      const current = await templatesApi.get({
        id: String(id),
      })
      return templatesApi.update(toUpdateBody({
        ...toTemplateForm(current),
        id: current.id,
        isEnabled: enabled,
      }))
    },
  }
}
