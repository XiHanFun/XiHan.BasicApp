/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表编辑器挂进报表设计器的宿主操作：数据集、发布与版本记录写成一个扩展的命令
 * 数据集落在菜单栏的「数据」菜单，发布与版本记录落在「文件」菜单，常用的同时上工具栏；
 * 保存用设计器内置的 save 命令（Ctrl / ⌘ + S），回列表用设计器自带的关闭钮（closable），都不在这里
 *
 * 命令只读编辑会话此刻的状态、执行时交回编辑会话；状态变了由宿主调设计器的 requestUpdate() 刷新可用，
 * 扩展对象本身建一次、引用不变（换引用设计器当作卸下再装上）
 */
import type { ReportDesignerExtension } from '~/reporting/designer'
import { DatabaseIcon, HistoryIcon, RocketIcon } from '~/designers'

/** 宿主扩展的 id；命令 id 都以它加点开头 */
export const REPORT_HOST_EXTENSION_ID = '@xihan/report'

export const REPORT_HOST_COMMANDS = {
  datasets: `${REPORT_HOST_EXTENSION_ID}.datasets`,
  publish: `${REPORT_HOST_EXTENSION_ID}.publish`,
  versions: `${REPORT_HOST_EXTENSION_ID}.versions`,
} as const

export interface ReportHostOptions {
  t: (key: string) => string
  /** 设计器装好、报表装载完成 */
  ready: () => boolean
  /** 能改这份报表：不是只读查看的全局报表 */
  editable: () => boolean
  /** 有发布权限 */
  canPublish: () => boolean
  /** 正在保存或发布 */
  busy: () => boolean
  openDatasets: () => void
  publish: () => void
  openVersions: () => void
}

/** 建一个设计器扩展，把数据集、发布与版本记录挂进菜单栏和工具栏 */
export function createReportHostExtension(options: ReportHostOptions): ReportDesignerExtension {
  const { t } = options
  /** 现在能不能动这份报表：已装载、可编辑、没有在保存或发布 */
  const usable = (): boolean => options.ready() && options.editable() && !options.busy()

  return {
    id: REPORT_HOST_EXTENSION_ID,
    commands: [
      {
        id: REPORT_HOST_COMMANDS.datasets,
        label: () => t('reporting.reports.command_datasets'),
        icon: DatabaseIcon,
        placement: ['menubar:data', 'toolbar'],
        enabled: usable,
        run: () => options.openDatasets(),
      },
      {
        id: REPORT_HOST_COMMANDS.publish,
        label: () => t('reporting.reports.command_publish'),
        icon: RocketIcon,
        placement: ['menubar:file', 'toolbar'],
        enabled: () => usable() && options.canPublish(),
        run: () => options.publish(),
      },
      {
        id: REPORT_HOST_COMMANDS.versions,
        label: () => t('reporting.reports.command_versions'),
        icon: HistoryIcon,
        placement: ['menubar:file'],
        enabled: () => options.ready() && options.editable(),
        run: () => options.openVersions(),
      },
    ],
  }
}
