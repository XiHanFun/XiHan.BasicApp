/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 表单模板编辑器挂进表单设计器的扩展：发布写成命令，落在「文件」菜单并上工具栏；「选项来源」从能用的来源里选
 * 保存用设计器内置的 save 命令（Ctrl / ⌘ + S），回列表用设计器自带的关闭钮（closable），都不在这里
 *
 * 命令只读编辑会话此刻的状态、执行时交回编辑会话；状态变了由宿主调设计器的 requestUpdate() 刷新可用，
 * 扩展对象本身建一次、引用不变（换引用设计器当作卸下再装上）
 */
import type { AppContext } from 'vue'
import type { ResponseOf } from '~/contracts'
import type { FormDesignerExtension } from '~/designers/form-designer'
import { h } from 'vue'
import { createVuePropertyEditor, SendIcon } from '~/designers'
import OptionSourceField from './OptionSourceField.vue'

/** 宿主扩展的 id；命令 id 都以它加点开头 */
export const FORM_HOST_EXTENSION_ID = '@xihan/form-template'

export const FORM_HOST_COMMANDS = {
  publish: `${FORM_HOST_EXTENSION_ID}.publish`,
} as const

export interface FormHostOptions {
  /** 应用上下文，属性面板里的 Vue 组件靠它用上文案与组件 */
  appContext: AppContext | null
  t: (key: string) => string
  /** 能发布：有修改权限，没有在保存或发布 */
  canPublish: () => boolean
  publish: () => void
  /** 字段能用的选项来源，还没取回时为 null */
  optionSources: () => ResponseOf<'form-templates.list-option-sources'>['items'] | null
}

/** 造出挂进设计器的宿主扩展：「发布」命令与「选项来源」的下拉 */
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
    editors: {
      byPath: {
        'data.optionSource': createVuePropertyEditor(options.appContext, context => h(OptionSourceField, {
          'value': typeof context.value === 'string'
            ? context.value
            : undefined,
          'sources': options.optionSources(),
          'label': context.descriptor.label,
          'readonly': context.readonly,
          'onUpdate:value': (source: string | undefined) => {
            // 清空写 undefined，属性从字段上去掉；每选一次是一步可撤销的修改
            context.setValue(source)
            context.commit()
          },
        })),
      },
    },
  }
}
