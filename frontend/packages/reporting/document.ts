/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表定义 JSON 的读入、新建与校验
 * 职责：交给设计器与查看器之前确认它是当前格式的报表定义；不是时抛出明确的格式错误，不静默退回、不临时转换。
 * 新建报表按主体种类给一份能通过校验的起点；完整校验用报表核心的 validateDocument，计算字段与公式靠表达式引擎
 */
import type { ReportBody, ReportDocument, ValidationIssue } from '@xihan-report/core'
import type { ExpressionEngine } from '@xihan-ui/expression'
import type { ReportDatasetInfo } from './datasets'
import type { ReportBodyType } from '~/contracts'
import { REPORT_SCHEMA_VERSION, validateDocument } from '@xihan-report/core'
import { createExpressionEngine } from '@xihan-ui/expression'
import { datasetBindings, toDatasetSchema, toReportParameters } from './datasets'

/** 报表定义 JSON 不是当前格式（无效 JSON、根不是对象或版本不对） */
export class ReportFormatError extends Error {
  /** 出错报表的编码；读入未保存的草稿时为空 */
  readonly reportCode?: string

  constructor(message: string, reportCode?: string, options?: ErrorOptions) {
    super(message, options)
    this.name = 'ReportFormatError'
    this.reportCode = reportCode
  }
}

/** 是不是普通对象（null 与数组不算） */
function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

/**
 * 解析报表定义 JSON 并确认是当前格式
 * @param json 后端保存的草稿或发布的定义
 * @param reportCode 报表编码，写进错误信息
 * @throws ReportFormatError JSON 无效或不是当前格式
 */
export function parseReportJson(json: string, reportCode?: string): ReportDocument {
  const subject = reportCode
    ? `Report ${reportCode}`
    : 'Report'
  let value: unknown
  try {
    value = JSON.parse(json)
  }
  catch (error) {
    throw new ReportFormatError(`${subject} is not valid JSON.`, reportCode, { cause: error })
  }
  // 版本、数据集清单与主体都对得上才算当前格式
  if (!isRecord(value) || value.schemaVersion !== REPORT_SCHEMA_VERSION || !Array.isArray(value.datasets) || !isRecord(value.body))
    throw new ReportFormatError(`${subject} is not a schema version ${REPORT_SCHEMA_VERSION} report definition.`, reportCode)
  return value as unknown as ReportDocument
}

let engine: ExpressionEngine | null = null

/** 计算字段、公式度量与列汇总公式用的表达式引擎；页面内共用一个 */
export function reportExpressionEngine(): ExpressionEngine {
  engine ??= createExpressionEngine()
  return engine
}

/**
 * 按报表核心校验报表定义
 * @param document 报表定义
 * @returns 全部问题；没有问题时为空数组
 */
export function validateReport(document: unknown): ValidationIssue[] {
  return validateDocument(document, {
    expressionEngine: reportExpressionEngine(),
  })
}

/** 新建报表的起点 */
export interface NewReportInit {
  /** 报表身份，写报表编码 */
  id: string
  title: string
  bodyType: ReportBodyType
  /** 主体取数的数据集；看板可以不给，之后在设计器里加 */
  dataset?: ReportDatasetInfo
}

/** 明细表的起点列数：太多列一开始就挤，其余在设计器里拖进来 */
const STARTER_COLUMNS = 6

/** 按主体类型铺好新报表的起点，其余在设计器里改 */
function starterBody(init: NewReportInit): ReportBody {
  const info = init.dataset
  // 看板，或没给数据集：一块空看板
  if (init.bodyType === 'Dashboard' || !info) {
    return {
      type: 'dashboard',
      grid: { columns: 12, rowHeight: 80 },
      cards: [],
    }
  }
  // 其余主体都取这个数据集，参数绑到同名的报表参数
  const binding = {
    dataset: info.code,
    parameters: datasetBindings(info),
  }
  const fields = info.fields
  // 分组报表：第一个字段作分组，后面几个作列
  if (init.bodyType === 'Group') {
    const [first, ...rest] = fields
    return {
      type: 'group',
      ...binding,
      groups: first
        ? [
            { id: first.name, field: first.name },
          ]
        : [],
      columns: rest.slice(0, STARTER_COLUMNS).map(field => ({ id: field.name, field: field.name })),
    }
  }
  // 交叉表：第一个文本字段作行，先数行数，列留给使用者加
  if (init.bodyType === 'Crosstab') {
    const first = fields.find(field => field.type === 'string') ?? fields[0]
    return {
      type: 'crosstab',
      ...binding,
      rows: first
        ? [
            { id: first.name, field: first.name },
          ]
        : [],
      columns: [],
      measures: [
        { id: 'count', aggregate: 'count' },
      ],
    }
  }
  // 明细表：前几个字段作列
  return {
    type: 'table',
    ...binding,
    columns: fields.slice(0, STARTER_COLUMNS).map(field => ({ id: field.name, field: field.name })),
  }
}

/**
 * 新建一份报表定义：明细表、分组报表与交叉表绑着选的数据集并带几列起点，看板是空的；数据集的参数补成同名报表参数
 * @param init 编码、标题、主体种类与数据集
 */
export function createReportDocument(init: NewReportInit): ReportDocument {
  const info = init.dataset
  return {
    schemaVersion: REPORT_SCHEMA_VERSION,
    id: init.id,
    title: init.title,
    parameters: info
      ? toReportParameters(info)
      : [],
    datasets: info
      ? [
          toDatasetSchema(info),
        ]
      : [],
    body: starterBody(init),
  }
}
