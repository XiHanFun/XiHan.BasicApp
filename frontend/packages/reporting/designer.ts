/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 报表设计器（<xh-report-designer>）的注册与样式
 * 只给报表设计页用，经子路径 ~/reporting/designer 取，不从包入口导出；画布与预览用的是查看器的绘制，样式一并引入
 */
import { defineReportDesigner } from '@xihan-report/designer'
import { registerReportLocale } from './locale'
import '@xihan-ui/designer-shell/style.css'
import '@xihan-report/runtime/style.css'
import '@xihan-report/designer/style.css'

export type { ReportDesignerEventMap, ReportDesignerExtension, XhReportDesigner } from '@xihan-report/designer'

/** 注册 <xh-report-designer>（连同查看器、UI 元素与设计器零件）并跟随应用语言；可重复调用 */
export function ensureReportDesigner(): void {
  defineReportDesigner()
  registerReportLocale()
}
