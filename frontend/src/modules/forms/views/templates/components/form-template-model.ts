/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 表单模板页的表单模型与契约投影
 * 行、详情与入参都取自后端契约（~/contracts），这里只放元数据表单与入参之间的换算
 */
import type { RequestOf, ResponseOf } from '~/contracts'

/** 列表行（不带模板文档） */
export type FormTemplateRow = ResponseOf<'form-templates.list'>['items'][number]

/** 模板详情（带草稿文档与并发戳） */
export type FormTemplateDetail = ResponseOf<'form-templates.get'>

/** 模板编码：与后端同一条规则，字母或数字开头，可带点、短横线与下划线 */
export const FORM_TEMPLATE_CODE_PATTERN = /^[A-Z0-9][\w.-]{0,99}$/i

/** 表单模板的元数据表单 */
export interface FormTemplateFormModel {
  templateCode: string
  templateName: string
  category: string
  description: string
  order: number
}

/** 元数据表单里前端自己查的问题：值是文案键 */
export type FormTemplateProblems = Partial<Record<'templateCode' | 'templateName', string>>

/** 新增时的空表单 */
export function createDefaultFormTemplateForm(): FormTemplateFormModel {
  return {
    templateCode: '',
    templateName: '',
    category: '',
    description: '',
    order: 0,
  }
}

/** 按详情填表单 */
export function toFormTemplateForm(detail: FormTemplateDetail): FormTemplateFormModel {
  return {
    templateCode: detail.templateCode,
    templateName: detail.templateName,
    category: detail.category ?? '',
    description: detail.description ?? '',
    order: detail.order,
  }
}

/**
 * 查元数据表单的问题
 * @param form 表单
 * @param editing 编辑已有模板：编码不能改，不再查
 * @returns 字段 → 文案键；没问题的字段省略
 */
export function checkFormTemplateForm(form: FormTemplateFormModel, editing: boolean): FormTemplateProblems {
  const problems: FormTemplateProblems = {}
  const code = form.templateCode.trim()
  if (!editing) {
    if (!code)
      problems.templateCode = 'forms.templates.template_code_required'
    else if (!FORM_TEMPLATE_CODE_PATTERN.test(code))
      problems.templateCode = 'forms.templates.template_code_invalid'
  }
  if (!form.templateName.trim())
    problems.templateName = 'forms.templates.template_name_required'
  return problems
}

/** 空串换成 null：后端可空的文本不收空串 */
function optional(value: string): null | string {
  const trimmed = value.trim()
  return trimmed || null
}

/** 新增的入参：草稿留空，后端建一份空白模板 */
export function toFormTemplateCreateInput(form: FormTemplateFormModel): RequestOf<'form-templates.create'> {
  return {
    templateCode: form.templateCode.trim(),
    templateName: form.templateName.trim(),
    category: optional(form.category),
    description: optional(form.description),
    draftSchema: null,
    order: form.order,
  }
}

/**
 * 修改的入参
 * @param detail 打开时取的详情：并发戳与草稿取自它
 * @param form 元数据表单
 * @param draftSchema 草稿文档；改元数据时沿用详情里的，设计器保存时是设计器里的
 */
export function toFormTemplateUpdateInput(detail: FormTemplateDetail, form: FormTemplateFormModel, draftSchema: string): RequestOf<'form-templates.update'> {
  return {
    id: detail.id,
    concurrencyStamp: detail.concurrencyStamp,
    templateName: form.templateName.trim(),
    draftSchema,
    category: optional(form.category),
    description: optional(form.description),
    order: form.order,
  }
}
