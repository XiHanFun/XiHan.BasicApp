/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 打印模板编辑器挂进打印设计器的宿主操作：样例预览、直接打印与打印机写成一个扩展的命令，
 * 落在菜单栏的「文件」菜单里，常用的同时上工具栏；保存用设计器内置的 save 命令（Ctrl / ⌘ + S），
 * 回列表用设计器自带的关闭钮（closable），都不在这里
 *
 * 命令只读编辑会话此刻的状态、执行时交回编辑会话；状态变了由宿主调设计器的 requestUpdate() 刷新可用与勾选，
 * 扩展对象本身建一次、引用不变（换引用设计器当作卸下再装上）
 */
import type { DesignerCommandMenuEntry } from '~/designers'
import type { PrintDesignerExtension } from '~/printing/designer'
import { PrinterIcon, ReceiptIcon, RefreshIcon, SendIcon } from '~/designers'

/** 宿主扩展的 id；命令 id 都以它加点开头 */
export const PRINT_HOST_EXTENSION_ID = '@xihan/print-template'

export const PRINT_HOST_COMMANDS = {
  samplePreview: `${PRINT_HOST_EXTENSION_ID}.sample-preview`,
  directPrint: `${PRINT_HOST_EXTENSION_ID}.direct-print`,
  printer: `${PRINT_HOST_EXTENSION_ID}.printer`,
} as const

/** 打印机子菜单里各台打印机条目的 value 前缀；客户端默认打印机的 value 是空串，加了前缀不与刷新撞 */
const PRINTER_VALUE_PREFIX = 'printer:'
const REFRESH_PRINTERS_VALUE = 'refresh'

export interface PrintHostOptions {
  t: (key: string) => string
  /** 设计器装好、模板装载完成 */
  ready: () => boolean
  /** 正在调起样例预览 */
  previewing: () => boolean
  /** 正在直接打印 */
  printing: () => boolean
  /** 这份模板此刻能直接打印（停用的模板不能） */
  canDirectPrint: () => boolean
  /** 打印机选项：客户端默认打印机（value 为空串）在前 */
  printers: () => readonly { label: string, value: string }[]
  /** 选中的打印机；null 交给客户端默认 */
  selectedPrinter: () => string | null
  /** 正在加载打印机列表 */
  loadingPrinters: () => boolean
  openSamplePreview: () => void
  directPrint: () => void
  /** 选打印机；null 是客户端默认 */
  selectPrinter: (printer: string | null) => void
  /** 强制刷新打印机列表 */
  refreshPrinters: () => void
}

/** 建一个设计器扩展，把样例预览、直接打印与打印机挂进菜单栏和工具栏 */
export function createPrintHostExtension(options: PrintHostOptions): PrintDesignerExtension {
  const { t } = options

  /** 打印机子菜单：各台打印机，选中的打勾，最后一项是刷新 */
  function printerMenu(): DesignerCommandMenuEntry[] {
    const selected = options.selectedPrinter() ?? ''
    return [
      ...options.printers().map(printer => ({
        value: `${PRINTER_VALUE_PREFIX}${printer.value}`,
        label: printer.label,
        checked: printer.value === selected,
        group: 'printer',
      })),
      'separator',
      {
        value: REFRESH_PRINTERS_VALUE,
        label: t('printing.print_templates.refresh_printers'),
        icon: RefreshIcon,
        disabled: options.loadingPrinters(),
      },
    ]
  }

  return {
    id: PRINT_HOST_EXTENSION_ID,
    commands: [
      {
        id: PRINT_HOST_COMMANDS.samplePreview,
        label: () => t('printing.print_templates.sample_preview'),
        icon: ReceiptIcon,
        placement: ['menubar:file', 'toolbar'],
        enabled: () => options.ready() && !options.previewing(),
        run: () => options.openSamplePreview(),
      },
      {
        id: PRINT_HOST_COMMANDS.directPrint,
        label: () => t('printing.print_templates.direct_print'),
        icon: SendIcon,
        placement: ['menubar:file', 'toolbar'],
        enabled: () => options.ready() && !options.printing() && options.canDirectPrint(),
        run: () => options.directPrint(),
      },
      {
        id: PRINT_HOST_COMMANDS.printer,
        label: () => t('printing.print_templates.printer'),
        icon: PrinterIcon,
        placement: ['menubar:file'],
        menu: printerMenu,
        // 选「刷新」就重取列表；选打印机则记为偏好，客户端默认那一项的值是空串，换成 null
        select: (value) => {
          if (value === REFRESH_PRINTERS_VALUE)
            options.refreshPrinters()
          else if (value.startsWith(PRINTER_VALUE_PREFIX))
            options.selectPrinter(value.slice(PRINTER_VALUE_PREFIX.length) || null)
        },
      },
    ],
  }
}
