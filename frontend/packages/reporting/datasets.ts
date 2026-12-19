/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 后端数据集目录与报表定义之间的换算
 * 职责：把后端登记的数据集（report-datasets.list）写成报表里的数据集与报表参数，并算出加入、移出数据集的编辑操作
 * 数据集只能取自目录：字段、参数与类型以后端登记为准，后端保存时再核对一遍
 */
import type {
  DatasetSchema,
  FieldType,
  ParameterRef,
  ReportDocument,
  ReportOperation,
  ReportParameter,
} from '@xihan-report/core'
import type { ResponseOf } from '~/contracts'
import { datasetUsage, planRemoveDataset } from '@xihan-report/core'
import { reportDatasets } from '~/contracts'

/** 后端登记的一个数据集 */
export type ReportDatasetInfo = ResponseOf<'report-datasets.list'>['items'][number]

let catalogPromise: Promise<readonly ReportDatasetInfo[]> | null = null

/**
 * 调用方能用的数据集目录；页面内共用一次加载，失败不缓存
 * @param refresh 丢掉已加载的目录重新取
 */
export function loadReportDatasets(refresh = false): Promise<readonly ReportDatasetInfo[]> {
  if (refresh)
    catalogPromise = null
  // 加载中或已加载的直接共用；失败清掉，下次再取
  catalogPromise ??= reportDatasets.list({}).then(response => response.items).catch((error) => {
    catalogPromise = null
    throw error
  })
  return catalogPromise
}

/** 后端的字段类型与报表核心的同名，按字符串原样换过来 */
function fieldType(type: string): FieldType {
  return type as FieldType
}

/**
 * 目录里的数据集写成报表里的数据集：id 是数据集编码，字段与参数照登记
 * @param info 后端登记的数据集
 */
export function toDatasetSchema(info: ReportDatasetInfo): DatasetSchema {
  return {
    id: info.code,
    title: info.name,
    fields: info.fields.map(field => ({
      name: field.name,
      type: fieldType(field.type),
      title: field.title,
    })),
    parameters: info.parameters.map(parameter => ({
      name: parameter.name,
      type: fieldType(parameter.type),
      title: parameter.title,
      ...(parameter.required
        ? { required: true }
        : {}),
      ...(parameter.multiple
        ? { multiple: true }
        : {}),
    })),
  }
}

/**
 * 数据集的参数写成同名的报表参数，参数栏据此让使用者填；登记了候选值的带上候选项
 * 时间区间不写缺省值，留空时后端取最近若干天
 * @param info 后端登记的数据集
 */
export function toReportParameters(info: ReportDatasetInfo): ReportParameter[] {
  return info.parameters.map(parameter => ({
    name: parameter.name,
    type: fieldType(parameter.type),
    title: parameter.title,
    ...(parameter.multiple
      ? { multiple: true }
      : {}),
    ...(parameter.options?.length
      ? {
          options: parameter.options.map(value => ({ value })),
        }
      : {}),
  }))
}

/**
 * 数据集参数到同名报表参数的绑定，写进视图或卡片的 parameters
 * @param info 后端登记的数据集
 */
export function datasetBindings(info: ReportDatasetInfo): Record<string, ParameterRef> {
  return Object.fromEntries(info.parameters.map(parameter => [
    parameter.name,
    { parameter: parameter.name },
  ]))
}

/**
 * 加入数据集的编辑操作：报表里还没有的数据集加进来，它的参数补成还没有的同名报表参数
 * @param document 当前报表
 * @param infos 要加入的数据集
 */
export function planAddDatasets(document: ReportDocument, infos: readonly ReportDatasetInfo[]): ReportOperation[] {
  const present = new Set(document.datasets.map(dataset => dataset.id))
  const parameters = new Set((document.parameters ?? []).map(parameter => parameter.name))
  const operations: ReportOperation[] = []
  for (const info of infos) {
    // 报表里已有，或这一批里重复的，跳过
    if (present.has(info.code))
      continue
    present.add(info.code)
    operations.push({
      type: 'addDataset',
      dataset: toDatasetSchema(info),
    })
    // 同名的报表参数已有就共用，不重复加
    for (const parameter of toReportParameters(info)) {
      if (parameters.has(parameter.name))
        continue
      parameters.add(parameter.name)
      operations.push({ type: 'addParameter', parameter })
    }
  }
  return operations
}

/** 移出数据集的结果：能移的操作与还有卡片或视图在用、移不了的数据集 */
export interface DatasetRemovalPlan {
  operations: ReportOperation[]
  inUse: string[]
}

/**
 * 移出数据集的编辑操作；还有卡片或视图在用的不移，交回给调用方提示
 * @param document 当前报表
 * @param ids 要移出的数据集编码
 */
export function planRemoveDatasets(document: ReportDocument, ids: readonly string[]): DatasetRemovalPlan {
  const plan: DatasetRemovalPlan = { operations: [], inUse: [] }
  for (const id of ids) {
    // 报表里本就没有的，跳过
    if (!document.datasets.some(dataset => dataset.id === id))
      continue
    if (datasetUsage(document, id) > 0) {
      plan.inUse.push(id)
      continue
    }
    plan.operations.push(...planRemoveDataset(document, id))
  }
  return plan
}
