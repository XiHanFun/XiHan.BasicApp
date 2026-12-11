/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { onBeforeUnmount, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { toast } from '~/composables'

/** 一条提示的文案；按当前语言现取，切换语言时重取 */
export interface AuthNoticeContent {
  title: string
  description?: string
  actionLabel?: string
}

/**
 * 登录相关页面的整页状态提示（只读演示、取不到登录配置等）：同一种常驻轻提示，不占表单
 * 一个实例管一条：再 show 换掉上一条，切换语言改写文案，离开页面撤下；按了动作钮的由它自己收起
 */
export function useAuthNotice(tone: 'danger' | 'warning') {
  const { locale } = useI18n()
  let id: null | string = null
  let content: (() => AuthNoticeContent) | null = null

  function hide(): void {
    if (id)
      toast.dismiss(id)
    id = null
    content = null
  }

  function show(next: () => AuthNoticeContent, onAction?: () => void): void {
    hide()
    const { title, ...rest } = next()
    content = next
    id = toast[tone](title, {
      ...rest,
      duration: 0,
      onAction: onAction && (() => {
        id = null
        content = null
        onAction()
      }),
    })
  }

  watch(locale, () => {
    if (id && content)
      toast.update(id, content())
  })
  onBeforeUnmount(hide)

  return { show, hide }
}
