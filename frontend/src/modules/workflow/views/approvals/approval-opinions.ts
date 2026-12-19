/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 常用意见：编辑表单、校验与填进意见框的规则（纯函数）
 */
import type { Translate } from './approval-labels'
import type { RequestOf, ResponseOf } from '~/contracts'

export type OpinionRow = ResponseOf<'my-workflow-opinions.list'>['items'][number]

/** 每人至多几条，与后端一致 */
export const MAX_OPINIONS = 50

/** 内容至多几个字，与后端一致 */
export const MAX_OPINION_LENGTH = 500

/** 编辑弹窗的表单 */
export interface OpinionForm {
  id: string | null
  content: string
  sort: number | null
}

/** 新建的表单，可以先带上内容 */
export function emptyOpinionForm(content = ''): OpinionForm {
  return {
    id: null,
    content,
    sort: 0,
  }
}

/** 已有的意见转成编辑表单 */
export function opinionForm(row: OpinionRow): OpinionForm {
  return {
    id: row.id,
    content: row.content,
    sort: row.sort,
  }
}

/** 前端能查出的问题，键是字段名 */
export function opinionProblems(t: Translate, form: OpinionForm): Record<string, string | false> {
  return {
    content: form.content.trim() === '' && t('workflow.opinions.content_required'),
  }
}

/** 表单转成新建的请求，修改另带 id */
export function toOpinionRequest(form: OpinionForm): RequestOf<'my-workflow-opinions.create'> {
  return {
    content: form.content.trim(),
    sort: form.sort ?? 0,
  }
}

/**
 * 把一条常用意见填进意见框：空着就填上，已有内容就另起一行接在后面，已经有这一行的不再重复
 * @param current 意见框里现在的内容
 * @param content 常用意见
 */
export function applyOpinion(current: string, content: string): string {
  // 末尾的空行不算内容，接在后面时也不留空行
  const text = current.trimEnd()
  if (text === '')
    return content
  if (text.split('\n').some(line => line.trim() === content))
    return current
  return `${text}\n${content}`
}

/**
 * 意见框里的内容能不能存成常用意见：不是空白、不超长、还没存过、没到上限
 * @param current 意见框里现在的内容
 * @param opinions 本人已有的常用意见
 */
export function canSaveOpinion(current: string, opinions: readonly OpinionRow[]): boolean {
  const text = current.trim()
  return text !== ''
    && text.length <= MAX_OPINION_LENGTH
    && opinions.length < MAX_OPINIONS
    && !opinions.some(opinion => opinion.content === text)
}
