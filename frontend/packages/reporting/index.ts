/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * XiHan 前端报表公共包入口
 * 职责：集中导出数据集目录与报表定义的换算、带缓存的取数回调、报表定义的读入与校验、工作簿与导出中心的导出
 * 入口不带元素与样式：查看器经子路径 ~/reporting/viewer、设计器经 ~/reporting/designer 取用
 */
export * from './data-provider'
export * from './datasets'
export * from './document'
export * from './export'

// 报表定义的类型由报表核心给出；模块经这里取用，不直接依赖 @xihan-report/core
export type { ParameterValues, ReportDocument, ReportOperation, ValidationIssue } from '@xihan-report/core'
