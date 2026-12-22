/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { $t } from '~/locales'
import { errorText } from '~/utils'
import { toast } from './ui-service'

/** 提示语用通用那几句的操作：删除、保存、启停 */
export type ToastedAction = 'delete' | 'save' | 'status'

/** 操作成功的提示语 */
function successText(action: ToastedAction): string {
  if (action === 'delete')
    return $t('common.messages.delete_success')
  return action === 'save'
    ? $t('common.messages.save_success')
    : $t('common.messages.status_updated')
}

/** 失败却没带原因时的提示语 */
function failureText(action: ToastedAction): string {
  if (action === 'delete')
    return $t('common.messages.delete_failed')
  return action === 'save'
    ? $t('common.messages.save_failed')
    : $t('common.messages.status_failed')
}

/**
 * 执行一次操作并提示结果：成功提示后收尾，失败提示原因
 * @param action 哪种操作，决定提示语
 * @param run 要执行的操作；返回 false 表示没有提交（如还缺必填项），不提示也不收尾
 * @param done 成功之后的收尾，通常是刷新列表
 */
export async function runWithToast(action: ToastedAction, run: () => Promise<unknown> | undefined, done?: () => void): Promise<void> {
  try {
    if (await run() === false)
      return
    toast.success(successText(action))
    done?.()
  }
  catch (error) {
    toast.danger(errorText(error) || failureText(action))
  }
}

/** 数据没取到时提示原因，没有原因就提示通用的那句 */
export function toastLoadFailed(error: unknown): void {
  toast.danger(errorText(error) || $t('common.messages.load_failed'))
}
