/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 表单模板编辑器挂进表单设计器的宿主操作：发布写成一个扩展的命令，落在「文件」菜单并上工具栏
 * 保存用设计器内置的 save 命令（Ctrl / ⌘ + S），回列表用设计器自带的关闭钮（closable），都不在这里
 *
 * 命令只读编辑会话此刻的状态、执行时交回编辑会话；状态变了由宿主调设计器的 requestUpdate() 刷新可用，
 * 扩展对象本身建一次、引用不变（换引用设计器当作卸下再装上）
 */
import type { FormDesignerExtension } from '~/designers/form-designer'
import { SendIcon } from '~/designers'

/** 宿主扩展的 id；命令 id 都以它加点开头 */
export const FORM_HOST_EXTENSION_ID = '@xihan/form-template'

export const FORM_HOST_COMMANDS = {
  publish: `${FORM_HOST_EXTENSION_ID}.publish`,
} as const

export interface FormHostOptions {
  t: (key: string) => string
  /** 能发布：有修改权限，没有在保存或发布 */
  canPublish: () => boolean
  publish: () => void
}

/** 造出挂进设计器的宿主扩展，里面只有「发布」一个命令 */
export function createFormHostExtension(options: FormHostOptions): FormDesignerExtension {
  const { t } = options
  return {
    id: FORM_HOST_EXTENSION_ID,
    commands: [
      {
        id: FORM_HOST_COMMANDS.publish,
        label: () => t('forms.templates.action_publish'),
        icon: SendIcon,
        placement: ['menubar:file', 'toolbar'],
        enabled: () => options.canPublish(),
        run: () => options.publish(),
      },
    ],
  }
}
