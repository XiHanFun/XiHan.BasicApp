/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { VNode } from 'vue'
import { XhClipboardControl, XhClipboardCopyTrigger, XhClipboardIndicator, XhClipboardInput, XhClipboardLabel, XhClipboardRoot } from '@xihan-ui/vue'
import { h } from 'vue'
import { Icon } from '~/iconify'

/**
 * 一个只读的值与复制钮，复制态由剪贴板部件自己反馈
 * 放进提示对话框的正文，用来交代只显示一次的密码这类内容
 * @param value 值
 * @param label 值上方的说明
 * @param copyLabel 复制钮的可及名
 */
export function renderCopyField(value: string, label: string, copyLabel: string): VNode {
  // 占满正文宽度：说明多半是一整句话，按控件的缺省宽度会挤成几行
  return h(XhClipboardRoot, {
    value,
    style: { '--xh-clipboard-control-w': '100%' },
  }, () => [
    h(XhClipboardLabel, { class: 'leading-normal' }, () => label),
    h(XhClipboardControl, null, () => [
      h(XhClipboardInput),
      h(XhClipboardCopyTrigger, { 'aria-label': copyLabel }, () => [
        h(XhClipboardIndicator, null, () => h(Icon, { icon: 'lucide:copy' })),
        h(XhClipboardIndicator, { copied: true }, () => h(Icon, { icon: 'lucide:check' })),
      ]),
    ]),
  ])
}
