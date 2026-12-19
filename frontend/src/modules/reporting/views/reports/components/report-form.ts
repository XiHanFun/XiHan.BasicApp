/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表元数据表单与保存入参：列表页的新增、编辑弹窗与设计器的保存共用
 */
import type { ReportCreateInput, ReportDetail, ReportFormModel, ReportUpdateInput } from './models'

/**
 * 保存时由页面决定的上下文：是否在维护全局报表（只有全局报表能开放给租户）
 * 写入的一侧由登录上下文决定（平台即全局报表），不随请求传作用域
 */
export interface ReportSaveContext {
  globalMode: boolean
}

/** 新报表的默认元数据 */
export function createDefaultReportForm(): ReportFormModel {
  return {
    reportCode: '',
    reportName: '',
    categoryCode: null,
    bodyType: 'Dashboard',
    datasetCode: null,
    refreshSeconds: null,
    allowTenantUse: false,
    status: 'Active',
    order: 100,
    remark: '',
  }
}

/** 从详情回填一份独立的表单对象 */
export function toReportForm(detail: ReportDetail): ReportFormModel {
  return {
    reportCode: detail.reportCode,
    reportName: detail.reportName,
    categoryCode: detail.categoryCode ?? null,
    bodyType: detail.bodyType,
    datasetCode: null,
    refreshSeconds: detail.refreshSeconds ?? null,
    allowTenantUse: detail.allowTenantUse,
    status: detail.status,
    order: detail.order,
    remark: detail.remark ?? '',
  }
}

/** 编码、名称都填了；明细表、分组报表与交叉表还要选数据集 */
export function isReportFormComplete(form: ReportFormModel, creating: boolean): boolean {
  if (!form.reportCode.trim() || !form.reportName.trim())
    return false
  // 数据集只在新增时选，编辑时不看；看板可以先不绑数据集
  return !creating || form.bodyType === 'Dashboard' || Boolean(form.datasetCode)
}

/** 新增报表的入参 */
export function toReportCreateInput(form: ReportFormModel, draftJson: string, context: ReportSaveContext): ReportCreateInput {
  return {
    reportCode: form.reportCode.trim(),
    reportName: form.reportName.trim(),
    draftJson,
    categoryCode: form.categoryCode || null,
    refreshSeconds: form.refreshSeconds,
    allowTenantUse: context.globalMode && form.allowTenantUse,
    status: form.status,
    order: form.order,
    remark: form.remark.trim() || null,
  }
}

/** 更新报表的入参；编码与状态不在这里改，并发戳取自最后读到的详情 */
export function toReportUpdateInput(detail: ReportDetail, form: ReportFormModel, draftJson: string, context: ReportSaveContext): ReportUpdateInput {
  return {
    id: detail.id,
    concurrencyStamp: detail.concurrencyStamp,
    reportName: form.reportName.trim(),
    draftJson,
    categoryCode: form.categoryCode || null,
    refreshSeconds: form.refreshSeconds,
    allowTenantUse: context.globalMode && form.allowTenantUse,
    order: form.order,
    remark: form.remark.trim() || null,
  }
}
