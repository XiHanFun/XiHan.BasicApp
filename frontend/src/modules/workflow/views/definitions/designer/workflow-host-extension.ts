/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 流程定义设计器挂进菜单栏的宿主操作：表单设置与引擎定义 JSON 写成扩展的命令，落在「文件」菜单（表单设置也上工具栏）；回列表用设计器自带的关闭钮（closable）
 * 引擎定义 JSON 编辑的是保存进库的那份，设计器「编辑」菜单里自带的「编辑 JSON」编辑的是设计器格式；
 * 两者都只在开发者模式开着时有（设置的「基础」页里开）
 * 保存用设计器内置的 save 命令（Ctrl / ⌘ + S），不在这里
 *
 * 扩展对象建一次、引用不变
 */
import type { FlowDesignerExtension } from '~/designers/flow'
import { ClipboardCheckIcon, FileTextIcon } from '~/designers'
import { developerModeOf } from '~/designers/settings'

/** 宿主扩展的 id；命令 id 都以它加点开头 */
export const WORKFLOW_HOST_EXTENSION_ID = '@xihan/workflow-host'

/** 两个宿主命令的 id */
export const WORKFLOW_HOST_COMMANDS = {
  engineJson: `${WORKFLOW_HOST_EXTENSION_ID}.engine-json`,
  formSettings: `${WORKFLOW_HOST_EXTENSION_ID}.form-settings`,
} as const

export interface WorkflowHostOptions {
  t: (key: string) => string
  openEngineJson: () => void
  /** 打开表单设置：绑定的表单模板、可发起范围与节点的字段权限 */
  openFormSettings: () => void
}

/** 造出宿主扩展：给设计器加上表单设置与引擎定义 JSON 两个命令，点了只通知宿主去开弹窗 */
export function createWorkflowHostExtension(options: WorkflowHostOptions): FlowDesignerExtension {
  const { t } = options
  return {
    id: WORKFLOW_HOST_EXTENSION_ID,
    commands: [
      {
        id: WORKFLOW_HOST_COMMANDS.formSettings,
        label: () => t('workflow.designer.form.title'),
        icon: ClipboardCheckIcon,
        placement: ['menubar:file', 'toolbar'],
        run: () => options.openFormSettings(),
      },
      {
        id: WORKFLOW_HOST_COMMANDS.engineJson,
        label: () => t('workflow.designer.engine_json'),
        icon: FileTextIcon,
        placement: ['menubar:file'],
        // 引擎定义 JSON 给开发者看，开发者模式关着就不显示
        visible: ({ settings }) => developerModeOf(settings),
        run: () => options.openEngineJson(),
      },
    ],
  }
}
