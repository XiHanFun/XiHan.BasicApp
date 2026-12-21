/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

// ==================== 产品与底座的链接 ====================
// 产品自己的文档与源码地址，关于页、页脚与工作台都从这里取；部署方的系统名、Logo 与版权在站点设置里

/** 开源生态的文档总站 */
export const ECOSYSTEM_DOCS_URL = 'https://docs.xihanfun.com'

/** 本应用：文档站、更新日志与三处源码托管 */
export const APP_LINKS = {
  docs: 'https://basicapp.docs.xihanfun.com',
  changelog: 'https://basicapp.docs.xihanfun.com/changelog',
  github: 'https://github.com/XiHanFun/XiHan.BasicApp',
  gitee: 'https://gitee.com/XiHanFun/XiHan.BasicApp',
  gitcode: 'https://gitcode.com/XiHanFun/XiHan.BasicApp',
} as const

/** 后端框架 */
export const FRAMEWORK_LINKS = {
  docs: 'https://framework.docs.xihanfun.com',
  github: 'https://github.com/XiHanFun/XiHan.Framework',
} as const

/** 前端组件库 */
export const UI_LINKS = {
  docs: 'https://ui.docs.xihanfun.com',
  github: 'https://github.com/XiHanFun/XiHan.UI',
} as const

/** 四款设计器，各有自己的文档与仓库 */
export const DESIGNER_LINKS = {
  docs: {
    flow: 'https://flow.docs.xihanfun.com',
    form: 'https://form.docs.xihanfun.com',
    print: 'https://print.docs.xihanfun.com',
    report: 'https://report.docs.xihanfun.com',
  },
  github: {
    flow: 'https://github.com/XiHanFun/XiHan.FlowDesigner',
    form: 'https://github.com/XiHanFun/XiHan.FormDesigner',
    print: 'https://github.com/XiHanFun/XiHan.PrintDesigner',
    report: 'https://github.com/XiHanFun/XiHan.ReportDesigner',
  },
} as const

/** 页脚署名列出的底座项目：后端框架与前端组件库 */
export const FOUNDATION_PROJECTS = [
  { name: 'XiHan.Framework', url: FRAMEWORK_LINKS.github },
  { name: 'XiHan.UI', url: UI_LINKS.github },
] as const
