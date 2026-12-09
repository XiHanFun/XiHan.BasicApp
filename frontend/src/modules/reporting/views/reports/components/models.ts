/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表设计页内部表单模型与契约投影
 * 职责：在列表页、新增与编辑弹窗、设计器之间共享强类型状态；行、详情与入参都取自后端契约（~/contracts），这里不另写字段
 */
import type { ReportBodyType, ReportStatus, RequestOf, ResponseOf } from '~/contracts'

/** 列表行（不带定义 JSON） */
export type ReportRow = ResponseOf<'reports.list'>['items'][number]

/** 报表详情（带草稿 JSON 与并发戳） */
export type ReportDetail = ResponseOf<'reports.get'>

/** 一个发布的版本 */
export type ReportVersion = ResponseOf<'reports.list-versions'>['items'][number]

/** 新建报表的入参 */
export type ReportCreateInput = RequestOf<'reports.create'>

/** 修改报表的入参 */
export type ReportUpdateInput = RequestOf<'reports.update'>

/** 维护的一侧：平台只有全局报表；租户在本租户报表与开放的全局报表（只读）之间切换 */
export type ReportListScope = 'Tenant' | 'Global'

/** 报表元数据表单 */
export interface ReportFormModel {
  reportCode: string
  reportName: string
  /** 报表分类：内建字典 reporting.report-categories 的项编码；null 不归类 */
  categoryCode: null | string
  /** 新建时的主体种类；已有报表在设计器里换 */
  bodyType: ReportBodyType
  /** 新建时主体取数的数据集编码；看板可以不选 */
  datasetCode: null | string
  /** 大屏与报表中心的定时刷新（秒）；null 不定时刷新 */
  refreshSeconds: null | number
  allowTenantUse: boolean
  status: ReportStatus
  order: number
  remark: string
}

/** 报表分类的内建字典编码 */
export const REPORT_CATEGORY_DICT = 'reporting.report-categories'

/** 报表设计页的设置键：列设置、搜索设置与报表设计器的设置同一条用户设置记录 */
export const REPORT_PAGE_CODE = 'reporting.reports'

/** 定时刷新的上下限（秒），与后端的取值范围一致 */
export const REFRESH_SECONDS_MIN = 10
export const REFRESH_SECONDS_MAX = 3600
