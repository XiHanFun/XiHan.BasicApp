/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 打印运行时（@xihan-print/runtime 与本地打印客户端 SDK）的按需加载
 * 职责：首次打印时才加载排版与客户端代码，不进首屏；一份数据直接交给运行时，多份数据各自分页后接成一份一次打印
 * 整个页面共用一个客户端连接，创建时不连，第一次用到时才连
 */
import type { PaginationResult, PrintDocument } from '@xihan-print/core'
import type { ClientPrintOptions, PrintClient, PrintClientJob } from '@xihan-print/runtime/client'

/** 打印运行时：浏览器打印与本地客户端打印 */
export interface PrintRuntime {
  /** 在看不见的 iframe 里排出输出页并调起浏览器打印对话框；返回送去打印的页数 */
  printInBrowser: (document: PrintDocument, records: readonly unknown[], options: { title?: string }) => Promise<number>
  /** 交给本地打印客户端静默打印 */
  printWithClient: (document: PrintDocument, records: readonly unknown[], options: ClientPrintOptions) => PrintClientJob
  /** 页面共用的客户端连接 */
  client: () => PrintClient
}

let runtimePromise: Promise<PrintRuntime> | null = null

/**
 * 加载打印运行时；并发调用共享同一次加载，失败不缓存
 * @returns 打印运行时
 */
export function loadPrintRuntime(): Promise<PrintRuntime> {
  runtimePromise ??= createRuntime().catch((error) => {
    runtimePromise = null
    throw error
  })
  return runtimePromise
}

/** 加载排版、客户端与文案三块代码，组装成打印运行时 */
async function createRuntime(): Promise<PrintRuntime> {
  const [runtime, clientModule, locales] = await Promise.all([
    import('@xihan-print/runtime'),
    import('@xihan-print/runtime/client'),
    import('~/locales'),
  ])

  // 用到客户端时才建，之后一直复用
  let client: PrintClient | null = null
  const locale = () => locales.i18n.global.locale.value

  /** 多份数据各自分页再接成一份；分页的缺省注入项与 printDocument 相同 */
  function paginateRecords(document: PrintDocument, records: readonly unknown[]): PaginationResult {
    return runtime.mergePaginationResults(records.map(record => runtime.paginateDocument(document, record, {
      locale: locale(),
    })))
  }

  return {
    /** 在浏览器里打印，返回送去打印的页数 */
    async printInBrowser(document, records, options) {
      // 一份数据直接交给运行时排版并打印
      if (records.length === 1) {
        const outcome = await runtime.printDocument(document, records[0], {
          ...options,
          locale: locale(),
        })
        return outcome.sheets
      }
      // 多份数据各自分页后接成一份，只弹一次打印对话框
      const result = paginateRecords(document, records)
      await runtime.printSheets(result, options)
      return result.sheets.length
    },
    /** 交给本地打印客户端静默打印 */
    printWithClient(document, records, options) {
      const target = (client ??= clientModule.createPrintClient())
      return records.length === 1
        ? target.printDocument(document, records[0], {
            ...options,
            locale: locale(),
          })
        : target.printSheets(paginateRecords(document, records), options)
    },
    client: () => (client ??= clientModule.createPrintClient()),
  }
}
