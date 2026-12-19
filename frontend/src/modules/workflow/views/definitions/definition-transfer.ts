/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 流程定义的复制、导出与导入：表单、校验与结果文案（纯函数）
 */
import type { Tone } from '@xihan-ui/core'
import type { Translate } from '../approvals/approval-labels'
import type { RequestOf, ResponseOf } from '~/contracts'
import { isWorkflowName } from './definition-metadata'

export type ImportResult = ResponseOf<'workflow-definitions.import'>

/** 导入时文件选择框认的文件 */
export const IMPORT_ACCEPT = '.json,application/json'

/** 流程编码的最大长度，与后端一致 */
const MAX_CODE_LENGTH = 128

/** 复制弹窗的表单 */
export interface CopyForm {
  code: string
  name: string
}

/**
 * 复制弹窗的初值：编码在原编码后接 -copy（超长时截掉原编码的尾巴），名称空着即沿用原来的
 * @param code 原流程编码
 */
export function copyForm(code: string): CopyForm {
  const suffix = '-copy'
  return {
    code: `${code.slice(0, MAX_CODE_LENGTH - suffix.length)}${suffix}`,
    name: '',
  }
}

/** 前端能查出的问题，键是字段名 */
export function copyProblems(t: Translate, form: CopyForm): Record<string, string | false> {
  return {
    code: !isWorkflowName(form.code.trim()) && t('workflow.definitions.code_invalid'),
  }
}

/**
 * 复制请求：编码去掉首尾空白，名称空着不传（后端沿用原来的）
 * @param id 被复制的定义 ID
 * @param form 表单
 */
export function toCopyRequest(id: string, form: CopyForm): RequestOf<'workflow-definitions.copy'> {
  const name = form.name.trim()
  return {
    id,
    name: form.code.trim(),
    displayName: name === ''
      ? null
      : name,
  }
}

/**
 * 导入结果的提示：都建成了是成功，一个都没建成是失败，其余是警告；带上第一个失败的定义名与原因
 * @param t 文案函数
 * @param result 导入结果
 */
export function importSummary(t: Translate, result: ImportResult): { tone: Extract<Tone, 'success' | 'warning' | 'danger'>, text: string } {
  const first = result.failed[0]
  if (!first) {
    return {
      tone: 'success',
      text: t('workflow.definitions.msg_imported', { count: result.succeeded.length }),
    }
  }

  // 连定义名都读不出来时，用它在文件里的序号指认
  const named = {
    name: first.name ?? `#${first.index + 1}`,
    message: first.message,
  }
  return result.succeeded.length === 0
    ? {
        tone: 'danger',
        text: t('workflow.definitions.msg_import_failed', named),
      }
    : {
        tone: 'warning',
        text: t('workflow.definitions.msg_import_partial', { ...named, ok: result.succeeded.length, failed: result.failed.length }),
      }
}
