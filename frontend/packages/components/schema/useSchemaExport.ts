/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { ListFieldSchema } from './types'
import { ref } from 'vue'
import { islandStart } from '~/composables/useDynamicIsland'
import { i18n } from '~/locales'
import { csvCell, downloadBlob } from '~/utils'
import { formatFieldText } from './renderer'

/**
 * 将行集合按导出字段序列化为 CSV 文本（带 UTF-8 BOM，便于 Excel 正确识别中文）
 */
export function toCsv<TRow extends object>(fields: ListFieldSchema<TRow>[], rows: TRow[]): string {
  const header = fields.map(f => csvCell(f.title)).join(',')
  const body = rows
    .map(row => fields.map(f => csvCell(formatFieldText(f, row))).join(','))
    .join('\r\n')
  return `\uFEFF${header}${body
    ? `\r\n${body}`
    : ''}`
}

/** 触发浏览器下载文本文件 */
export function downloadText(filename: string, content: string, mime = 'text/csv;charset=utf-8'): void {
  downloadBlob(new Blob([content], { type: mime }), filename)
}

/**
 * Schema 同步导出（当前筛选结果 → CSV）
 * 字段、文件名、取数由 SchemaPage 提供（取数通常翻页拉全集，受安全上限约束）
 */
export interface UseSchemaExportOptions<TRow extends object> {
  /** 导出字段（已按权限过滤） */
  fields: () => ListFieldSchema<TRow>[]
  /** 文件名（不含扩展名） */
  fileName: () => string
  /** 取导出行（通常为全部筛选结果） */
  fetchRows: () => Promise<TRow[]>
}

/** 浏览器里导出 CSV：取行、生成文本、下载，过程在灵动岛提示 */
export function useSchemaExport<TRow extends object>(options: UseSchemaExportOptions<TRow>) {
  const exporting = ref(false)

  /** 导出一次；上一次还没完时不重复开始 */
  async function exportCsv(): Promise<void> {
    if (exporting.value) {
      return
    }
    exporting.value = true
    // 灵动岛过程提示：拉取为不确定态；完成给出「再次导出」操作，失败给出「重试」
    const task = islandStart('export', i18n.global.t('island.export.exporting'), { icon: 'lucide:download' })
    try {
      const rows = await options.fetchRows()
      // 没有数据只提示，不下载空文件
      if (rows.length === 0) {
        task.info(i18n.global.t('island.export.empty'))
        return
      }
      const fileName = `${options.fileName()}.csv`
      downloadText(fileName, toCsv(options.fields(), rows))
      task.success(i18n.global.t('island.export.success', { n: rows.length }), {
        detail: fileName,
        actions: [
          {
            key: 'again',
            label: i18n.global.t('island.export.again'),
            icon: 'lucide:rotate-cw',
            handler: () => void exportCsv(),
          },
        ],
      })
    }
    catch {
      task.error(i18n.global.t('island.export.failed'), {
        actions: [
          {
            key: 'retry',
            label: i18n.global.t('island.export.retry'),
            icon: 'lucide:rotate-cw',
            tone: 'brand',
            handler: () => void exportCsv(),
          },
        ],
      })
    }
    finally {
      exporting.value = false
    }
  }

  return { exporting, exportCsv }
}
