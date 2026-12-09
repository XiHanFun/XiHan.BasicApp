/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表查看器（<xh-report-viewer>）的注册与样式
 * 报表中心、数据大屏与业务页面用到时才引入查看器代码与它的样式；经子路径 ~/reporting/viewer 取，不从包入口导出
 */
import { defineReportViewer } from '@xihan-report/runtime'
import { registerReportLocale } from './locale'
import '@xihan-report/runtime/style.css'

export type { ReportResults, XhReportViewer } from '@xihan-report/runtime'

/** 注册 <xh-report-viewer>（连同它排出的 UI 元素）并跟随应用语言；可重复调用 */
export function ensureReportViewer(): void {
  defineReportViewer()
  registerReportLocale()
}
