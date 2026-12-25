/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表导出
 * 职责：屏幕上这一份结果直接写成 Excel 工作簿下载（当时的参数、联动与卡片筛选都算在里面，不再取数）；
 * 超出取数上限的大数据交给文件的导出中心，后台以发起人的身份逐页调 report-dataset-rows.list 写文件
 */
import type { ParameterValues, ReportDocument } from '@xihan-report/core'
import type { ReportDatasetInfo } from './datasets'
import type { ResponseOf } from '~/contracts'
import { createDatasetRequest, findDataset, isDataView } from '@xihan-report/core'
import { exportTasks } from '~/contracts'
import { downloadBlob, exportValueType, getDisplayTimeZone } from '~/utils'

/** 导出中心逐页调的列表操作 */
export const REPORT_EXPORT_BUSINESS_TYPE = 'report-dataset-rows.list'

/** 能导出工作簿的查看器 */
export interface ExportableReport {
  export: (format: string, options?: Readonly<Record<string, unknown>>) => Promise<Blob | string>
}

/**
 * 把查看器此刻的结果写成工作簿并下载
 * @param viewer 报表查看器
 * @param fileName 文件名（不带扩展名），同时作工作表名
 * @throws RangeError 还没有可导出的表格（看板里只有图表与指标时）
 */
export async function downloadReportWorkbook(viewer: ExportableReport, fileName: string): Promise<void> {
  const file = await viewer.export('xlsx', { name: fileName })
  // 查看器给的可能是文本，统一包成文件再下载
  const blob = typeof file === 'string'
    ? new Blob([file], { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })
    : file
  downloadBlob(blob, `${fileName}.xlsx`)
}

/** 报表主体取数用的数据集与它的参数取值 */
export interface BodyDatasetRequest {
  dataset: string
  parameters: ParameterValues
}

/**
 * 报表主体（明细表、分组报表、交叉表）取数用的数据集与参数：参数按主体的绑定从报表参数解析，与查看器取数时一样
 * @param document 报表定义
 * @param parameters 报表参数此刻的取值
 * @returns 主体是看板、扩展视图或数据集不在定义里时为 undefined
 */
export function bodyDatasetRequest(document: ReportDocument, parameters: ParameterValues): BodyDatasetRequest | undefined {
  const body = document.body
  if (!isDataView(body))
    return undefined
  const dataset = findDataset(document, body.dataset)
  if (!dataset)
    return undefined
  return { dataset: body.dataset, parameters: createDatasetRequest(body, dataset, { parameters }).parameters }
}

/** 交给导出中心的一次数据集导出 */
export interface ReportDatasetExport {
  dataset: ReportDatasetInfo
  /** 数据集参数的取值，与报表此刻取数用的一样 */
  parameters: ParameterValues
  taskName: string
}

/**
 * 把一个数据集的全部明细交给导出中心写成工作簿；列取数据集的全部字段，时间按显示时区写，字段安全在后端逐页套
 * @returns 导出任务
 */
export function submitReportDatasetExport(input: ReportDatasetExport): Promise<ResponseOf<'export-tasks.submit'>> {
  return exportTasks.submit({
    businessType: REPORT_EXPORT_BUSINESS_TYPE,
    taskName: input.taskName,
    scope: 'All',
    format: 'Xlsx',
    querySnapshot: JSON.stringify({ datasetCode: input.dataset.code, parameters: input.parameters }),
    columns: input.dataset.fields.map(field => ({
      key: field.name,
      title: field.title,
      valueMap: null,
      type: exportValueType(field.type),
    })),
    timeZone: getDisplayTimeZone(),
  })
}
