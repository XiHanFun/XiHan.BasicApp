/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { useI18n } from 'vue-i18n'
import { toast } from '~/composables'
import { copyToClipboard } from '~/utils'

/** 个人中心各页签的复制：凭证、密钥与恢复码多半只显示这一次，没复制成必须让人知道 */
export function useCopyText() {
  const { t } = useI18n()

  /**
   * 复制到剪贴板并提示结果
   * @param text 要复制的内容
   * @param copiedMessage 复制成了提示什么
   */
  async function copyText(text: string, copiedMessage: string): Promise<void> {
    // 浏览器可能不许写剪贴板，失败时让人手动选中复制
    if (await copyToClipboard(text))
      toast.success(copiedMessage)
    else
      toast.danger(t('component.profile.msg_copy_failed'))
  }

  return { copyText }
}
