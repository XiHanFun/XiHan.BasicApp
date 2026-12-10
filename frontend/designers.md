来源：https://basicapp.docs.xihanfun.com/frontend/designers

# 设计器接入

本页说明 BasicApp 前端怎样接入打印、流程、表单与报表四款设计器，它们共用的接线，以及前后端的分工。适用于要改设计器页面、在业务里调打印、填表或嵌报表的前端开发者。

设计器本身的用法（元素属性、事件、扩展点、模板格式）见各自的文档站：

| 设计器 | 包 | 在 BasicApp 里 | 文档 |
| --- | --- | --- | --- |
| 打印设计器 | `@xihan-print/*` | 已接入：打印模板页、业务页面打印 | [print.docs.xihanfun.com](https://print.docs.xihanfun.com/) |
| 流程设计器 | `@xihan-flow/*` | 已接入：流程定义页、流程图查看 | [flow.docs.xihanfun.com](https://flow.docs.xihanfun.com/) |
| 表单设计器 | `@xihan-form/*` | 已接入：表单模板页、发起中心与审批详情的填表 | [form.docs.xihanfun.com](https://form.docs.xihanfun.com/) |
| 报表设计器 | `@xihan-report/*` | 已接入：报表设计页、报表中心、数据大屏 | [report.docs.xihanfun.com](https://report.docs.xihanfun.com/) |

## 设计器在这里是什么

四款设计器都是原生 Web Components（标签以 `xh-` 开头），不绑定前端框架。它们只吃 schema 与数据、吐 schema 与事件；模板存在哪、谁能改、数据从哪取、保存前怎么复核，都由宿主决定。在 BasicApp 里，宿主的这几件事分别落在：

| 宿主职责 | 在 BasicApp 里 |
| --- | --- |
| 持久化 | 后端能力包的操作（`print-templates.*`、`workflow-definitions.*`、`form-templates.*`、`reports.*`） |
| 权限 | 后端操作的权限码；前端按同一个码隐藏按钮 |
| 取数 | 打印走数据源目录与业务页面交来的数据；流程走后端的活动类型目录；填表走流程绑定的已发布模板与单据；报表经取数回调按查看人调 `report-datasets.query` |
| 服务端复核 | 打印模板保存时做最小结构校验；流程定义发布时做结构校验；表单模板发布时做结构校验，提交的数据按模板与字段权限复核；报表保存与发布时核对结构与用到的数据集 |
| 界面接线 | `packages/designers`、`packages/printing` 与 `packages/reporting` |

这样分的好处是设计器可以单独发版、单独测试，BasicApp 升级设计器时只动接线层；代价是要写一层接线，把语言、图标、设置这些应用里的东西接到 Web Components 上。下面讲的就是这层接线。

## 接线全貌

<FeDesignerWiringDiagram />

模块页面不直接依赖 npm 上的设计器包，而是经应用内的几个包取：

- `~/printing`（`packages/printing`）：打印的公共能力，任何模块都可以用它打印；
- `~/reporting`（`packages/reporting`）：报表的公共能力：数据集目录与报表定义的换算、带缓存的取数回调、工作簿与导出中心的导出，任何模块都可以用它嵌报表；
- `~/designers`（`packages/designers`）：设计器共用的接线，流程设计器的接口与 WorkflowJson 换算，以及表单设计器、渲染器的接口与按字段权限填表。

这样设计器包的升级、换名、拆分只影响这几个包，业务模块不跟着改。

## 依赖与引入

| 位置 | 内容 |
| --- | --- |
| `frontend/pnpm-workspace.yaml` | catalog 里声明 `@xihan-print/*`、`@xihan-flow/*`、`@xihan-form/*`、`@xihan-report/*` 与 `@xihan-ui/*` 的版本范围，是唯一的版本约束 |
| `packages/printing/package.json` | `@xihan-print/core`、`runtime`、`designer`，以及 `@xihan-ui/designer-kit`、`designer-shell`、`web-components` 等，都写 `catalog:` |
| `packages/designers/package.json` | `@xihan-flow/core`、`runtime`、`designer`，`@xihan-form/core`、`runtime`、`designer`，以及 `@xihan-ui/designer-kit`、`designer-shell`、`icons`、`web-components` 等 |
| `packages/reporting/package.json` | `@xihan-report/core`、`runtime`、`designer`，以及 `@xihan-ui/expression`、`viz`、`xlsx`、`designer-shell`、`web-components` 等 |
| `vite.config.ts` | `isCustomElement: tag => tag.startsWith('xh-')`，让 Vue 把 `xh-` 标签当原生元素，不去解析成组件 |

设计器代码按需加载，不进首屏：

- 编辑页在组件 `setup` 里调 `ensurePrintDesigner()`（`~/printing/designer`）、`ensureFlowDesigner()`（`~/designers/flow-designer`）、`ensureFormDesigner()`（`~/designers/form-designer`）或 `ensureReportDesigner()`（`~/reporting/designer`）注册元素，可重复调用；设计器的代码与样式随这几个子路径一起引入，包入口不导出它们。
- 只看流程图的页面用 `ensureFlowViewer()`（`~/designers/flow`），填表的页面用 `ensureFormRenderer()`（`~/designers/form`），只看报表的页面用 `ensureReportViewer()`（`~/reporting/viewer`），都不带上设计器的代码。
- 打印的排版运行时与本地打印客户端的 SDK 在第一次打印时才加载（`loadPrintRuntime`），整个页面共用一个客户端连接，第一次用到时才连。

## 共用接线

`packages/designers` 放每款设计器都要的接线，四款共用，长相与行为一致：

| 能力 | 入口 | 做什么 |
| --- | --- | --- |
| 跟随语言 | `registerXhElementsLocale(locale => config)` | Web Components 读的是 `@xihan-ui/web-components` 的全局配置，与 Vue 一侧经 `provideXhConfig` 拿到的配置不通。每款设计器登记自己的语言包，这里把组件库语言包与它们合并后整份写入，切换界面语言时重写一遍；某种语言没有时，元素落到缺省的英文 |
| 属性编辑器 | `createVuePropertyEditor(appContext, render)` | 用 Vue 渲染函数做设计器属性面板里的编辑器，挂在应用上下文下，照常能用 i18n、Pinia 与应用组件；设计器撤掉编辑器时卸载 |
| 图标 | `~/designers` 导出的图标 | 宿主挂进菜单栏与工具栏的命令用的图标，与设计器内置命令同一套（`@xihan-ui/icons`），工具栏只显示图标时不突兀 |
| 菜单栏标题 | `DesignerMenubarTitle` | 菜单栏正中显示「名称 · 编码」，放不下时截断 |
| 状态栏 | `DesignerStatusText` | 状态栏右端的一项（如所绑数据源、保存状态），排在设计器自己的状态项左边 |
| 设置同步 | `useDesignerSettings(pageCode, defaults)` | 主题、面板布局、工具栏、新手引导走过与否按用户存进用户设置（分区 `designer`，与这一页的列设置同一条记录），换浏览器、换电脑都在；只存用户改过的项，其余取宿主缺省 |
| 开发者模式 | `developerModeOf` | 宿主自己的 JSON 类命令按它显隐，与设计器自带的「编辑 JSON」同一口径 |

菜单栏标题与状态栏项作为设计器元素的直接子元素放进去，由设计器转交到对应位置。关闭编辑器用设计器自带的关闭钮（`closable`），保存用设计器内置的保存命令（Ctrl / ⌘ + S）。宿主自己的操作（样例预览、直接打印、编辑引擎定义 JSON 等）写成一个设计器扩展，命令落在菜单栏的「文件」菜单里，常用的同时上工具栏；扩展对象建一次、引用不变，状态变化时调设计器的 `requestUpdate()` 刷新命令的可用与勾选。

`useDesignerSettings` 在用户设置取回之前 `ready` 为 `false`，宿主等它为 `true` 再挂设计器，设计器第一次铺好时就用上用户存过的设置。

## 打印设计器

### 页面

打印模板页 `printing.print-templates`（`/printing/print-templates`，模块 `src/modules/printing`）：

- 列表用 [SchemaPage](./schema-page)：平台维护全局模板，租户在「本租户模板」与「可用全局模板」之间切换；
- 名称、编码、数据源等元数据在新增、编辑弹窗里改；
- 版面在全屏编辑器里改：`PrintTemplateEditor` 管编辑会话（草稿、未保存守卫、保存并发锁、样例预览、直打与打印机），`PrintDesignerCanvas` 承载 `<xh-print-designer>`，给它字段树与样例数据，装上宿主扩展；
- 列表行上可直接用样例数据预览或直打。

### 启动接线

模块的 `setup.ts` 把后端的模板解析与数据源目录接进打印包：

```ts
// src/modules/printing/setup.ts（节选）
configurePrinting({
  resolveTemplate: async (templateCode, scope) => {
    const resolved = await printTemplates.resolve({ templateCode, scope })
    return {
      basicId: resolved.id,
      rowVersion: resolved.concurrencyStamp,
      templateCode: resolved.templateCode,
      templateName: resolved.templateName,
      templateJson: resolved.templateJson,
      dataSourceCode: resolved.dataSourceCode ?? null,
      requestedScope: resolved.requestedScope,
      resolvedScope: resolved.resolvedScope,
    }
  },
  listDataSources: async () => (await printDataSources.list({})).items as RemotePrintDataSourceDto[],
})
```

打印模块关掉时页面不下发，`setup.ts` 只做登记、不发请求。没调过 `configurePrinting` 就打印，会直接报「打印能力尚未初始化」。

### 数据源与模板

- **数据源目录以后端为准**：`ensureRemotePrintDataSourcesLoaded()` 经 `listDataSources` 拉取后端注册表并入本地注册表，设计与打印前确保已加载；并发调用共享同一次拉取，失败时抛出、下次重试。
- **代码数据源**：`registerPrintDataSource(definition)` 在前端登记数据源，编码重复立即抛错，不让后注册的模块静默覆盖。
- **字段树**：数据源的字段目录换成设计器 `fields` 认的字段树（点号路径拆成对象层级，明细表是列表），物料面板的「字段」一组与属性面板的绑定字段都从这里来。
- **模板格式**：`parsePrintTemplateJson` 在交给设计器、预览与客户端之前确认它是当前格式（`schemaVersion` 为 1、至少一张页面模板），不是即抛 `PrintTemplateFormatError`，不静默退回、不临时转换。完整校验由设计器做。

### 在业务页面里打印

任何模块都可以经 `~/printing` 按模板编码打印，数据由页面交进来：

```ts
import { directPrintByCode, previewPrintByCode } from '~/printing'

// demo.delivery-note 是演示数据里的送货单模板，data 按它所绑数据源的字段组织
// 浏览器打印：在看不见的 iframe 里排好版，再打开打印对话框；数组即多份数据各自分页后一次打印
await previewPrintByCode('demo.delivery-note', data, { title: '送货单' })

// 静默直打：进入本会话的先进先出队列，交给本地打印客户端
await directPrintByCode('demo.delivery-note', data, { title: '送货单' })
```

模板编码与数据源由后端的打印模块管，作用域缺省是 `Auto`（租户先取本租户启用的模板，没有再取启用且开放的全局模板），规则见[打印服务](../backend/printing)。直打连不上客户端时明确报错，不退回浏览器打印。所选打印机按当前用户、租户与模板编码存在浏览器本地，不上传服务端。打印客户端的安装与授权见[打印客户端](https://print.docs.xihanfun.com/guide/client)。

## 流程设计器

### 页面

流程定义页（`src/modules/workflow/views/definitions`）：

- 列表、元数据弹窗与发起弹窗在页面里；
- 「设计」满屏打开 `WorkflowDesigner`，它承载 `<xh-flow-designer>`，装上工作流引擎预设与 BasicApp 的扩展；
- 流程定义与流程实例的只读流程图用 `WorkflowGraphView`，承载 `<xh-flow-viewer>`，实例上按节点状态着色。

### 定义的换算

后端收发的是工作流引擎的 WorkflowJson，流程设计器的工作流引擎预设有自己的定义格式。`~/designers/flow` 的 `fromWorkflowJson` / `toWorkflowJson` 逐项换算：

- 定义名与显示名、节点的超时与重试间隔（TimeSpan 文本与秒数），以及预设与引擎叫法不同的几个节点属性互相对应；
- 设计器的画面数据（节点坐标、连线形状、扩展数据）存在 WorkflowJson 的 `properties` 里，原样往返；
- 没列出的字段原样往返，往返两次的结果一致。

换算有单测守着（`packages/designers/tests/flow-workflow-json.spec.ts`）。改动换算时，先看后端引擎的定义格式，再改这里。

### BasicApp 的扩展

| 扩展 | 做什么 |
| --- | --- |
| 物料收窄 | 取到后端 `workflow-definitions.activity-types` 后，物料面板只留目录里有的活动类型；查看器不收窄，存量定义里的节点照样画得出来 |
| 受理人规则 | 属性面板里的受理人编辑器选用户、角色、部门、岗位，查的是应用自己的数据（经 `createVuePropertyEditor`） |
| 连线条件 | 条件表达式加源节点常见办理结果的一键填入 |
| 校验规则 | 预设覆盖不到、后端发布时同样会拒绝的情况，在设计器里先标出来 |
| 宿主命令 | 开发者模式下可直接编辑存进库的引擎定义 JSON |

发布被后端拒绝时，响应的字段级错误按 JSON 路径（如 `nodes[2].properties.Cron`）落到对应的节点与连线上：页面打开草稿的设计器，把问题标在图上。

## 表单设计器

### 页面

- 表单模板页（`src/modules/forms/views/templates`）：列表与元数据弹窗在页面里，「设计」满屏打开 `FormTemplateEditor`，它承载 `<xh-form-designer>`；保存只写草稿，「发布」（菜单栏「文件」与工具栏）把草稿定成新版本，没有修改权限时设计器只读。
- 流程设计器的「表单设置」（`FormSettingsModal`）选模板、可发起范围与字段 × 节点的权限，写回定义文档后整份换进画布，可撤销。
- 发起中心与审批详情用 `WorkflowFormView` 填表，它承载 `<xh-form-renderer>`。

### 按字段权限填表

`~/designers/form` 的 `applyFormAccess(controller, document, access)` 在渲染器就绪后按节点的字段权限对顶层字段设隐藏与只读；`pickWritable(values, document, access)` 从表单数据里只取可写的字段，提交前先过渲染器的整表校验，问题标在字段上。服务端按同一份权限再核一遍，见[表单与发起中心](../backend/forms#服务端校验什么)。

## 报表设计器

### 页面

报表设计页 `reporting.reports`（`/reporting/reports`，模块 `src/modules/reporting`）：

- 列表、元数据弹窗（名称、编码、分类、主体种类与起点数据集、刷新间隔）在页面里，新建后接着打开设计器；
- 定义在全屏编辑器里改：`use-report-editor` 管编辑会话（草稿、未保存守卫、保存与发布的并发锁、加减数据集、恢复版本），`ReportDesignerCanvas` 承载 `<xh-report-designer>`，给它取数回调与表达式引擎，装上宿主扩展（数据集、发布、版本记录）；
- 设计器的数据集编辑是 `fields`：数据集只能从后端目录里加，设计器里只改字段标题与计算字段、增删报表参数。

报表中心 `reporting.report-center` 与数据大屏 `reporting.screens` 用 `ReportViewerHost` 承载 `<xh-report-viewer>`：按编码解析出最新发布的定义交给查看器，刷新时丢掉取数缓存重新取。

### 取数与导出

`createReportDataSource()` 给查看器与设计器一个 `dataProvider`：按数据集与参数（不论先后）缓存明细行，并发的相同请求共用一次调用；失败与取消不缓存，等着的调用方都放弃了才取消请求本身。筛选、分组、聚合与看板联动由报表核心在浏览器里算，所以联动变了不再取数。

- `downloadReportWorkbook(viewer, name)`：把查看器此刻的结果写成工作簿下载，不再取数；
- `submitReportDatasetExport(...)`：把主体数据集的全部明细交给导出中心（业务类型 `report-dataset-rows.list`），参数取查看器此刻用的那组（`bodyDatasetRequest` 按主体的绑定解析）。

数据集目录、权限与取数规则见[报表与数据大屏](../backend/reporting)。

## 前后端分工

| 事情 | 前端 | 后端 |
| --- | --- | --- |
| 画模板、画流程、设计报表 | 设计器 | 不参与 |
| 保存 | 设计器的保存命令 → 页面调操作 | 打印模板做最小结构校验后原样保存；流程定义与表单模板存为草稿，不做结构校验；报表核对结构与数据集后存为草稿，发布成版本 |
| 校验 | 设计器内置的完整校验与 BasicApp 的规则 | 流程与表单发布时做结构校验，失败给字段级错误；填表提交按模板与字段权限复核 |
| 谁能改 | 按权限码隐藏入口 | 操作权限、作用域（全局模板与租户模板） |
| 数据 | 打印由页面交数据进来；样例只在浏览器内存；报表在浏览器里计算 | 数据源目录、活动类型目录；报表数据集按查看人取明细 |
| 执行 | 浏览器打印与客户端直打 | 流程引擎执行实例 |

前端的校验只为早点告诉用户哪里不对；保存与发布是否成立，以后端为准。见[打印服务](../backend/printing)、[工作流](../backend/workflow)、[表单与发起中心](../backend/forms)与[报表与数据大屏](../backend/reporting)。

## 进阶与大型项目建议

- **业务模块只经应用内的包用设计器**。打印一律调 `~/printing`，不在业务模块里直接引 `@xihan-print/*`；以后升级设计器时只改接线层。
- **编辑器按需加载**。设计器代码只在编辑页引入，查看与打印用更轻的运行时，首屏不受影响。
- **模板与定义随版本管理**。打印模板、流程定义是数据，不是代码：上线前在测试环境导出核对，升级设计器后用演示模板回归一遍（`packages/printing/tests/demo-templates.spec.ts` 读后端的演示种子，核对每张模板都能通过设计器的完整校验）。
- **服务端复核不能省**。设计器的校验在浏览器里，可以被绕过；会影响执行结果的规则（流程能不能发布、模板能不能用）后端要再判一次。
- **通用问题回组件库修**。设计器外壳、零件的缺陷属于 XiHan.UI 或对应设计器仓库，不在 BasicApp 里写样式补丁。

## 扩展与二次开发

| 想做的事 | 做法 |
| --- | --- |
| 业务单据加打印 | 后端登记数据源，打印模板页新建模板，业务页面调 `previewPrintByCode` / `directPrintByCode` |
| 前端临时数据源 | `registerPrintDataSource` 登记字段与样例工厂；正式的数据源仍建议登记在后端 |
| 给设计器加宿主命令 | 在对应的宿主扩展（`print-host-extension.ts`、`workflow-host-extension.ts`、`report-host-extension.ts`）里加命令，图标从 `~/designers` 取 |
| 业务页面嵌报表 | `reports.resolve` 取定义，`ensureReportViewer()` 后挂 `<xh-report-viewer>`，取数回调用 `createReportDataSource()` |
| 属性面板加自定义编辑器 | 用 `createVuePropertyEditor` 写 Vue 渲染函数，注册到设计器扩展 |
| 新的受理人类型 | 后端注册解析器，前端受理人编辑器加对应的选择方式 |
| 设计器的默认设置 | 改宿主缺省（如 `FLOW_DESIGNER_DEFAULT_SETTINGS`），用户改过的项不受影响 |

## 常见问题

**设计器显示英文？**
设计器的语言包没登记，或当前界面语言设计器没有提供。检查注册函数里是否调了 `registerXhElementsLocale`。

**Vue 报「无法解析组件 xh-…」？**
`vite.config.ts` 里的 `isCustomElement` 被改掉了，或标签不以 `xh-` 开头。

**打印时报「打印能力尚未初始化」？**
打印模块的 `setup.ts` 没执行，通常是模块被关掉了却仍在别处调打印。

**直打失败，能不能退回浏览器打印？**
不会自动退回。页面可以捕获错误后让用户改用浏览器打印。

**流程发布失败，但设计器里没有标出问题？**
定位不到具体节点、连线的问题作为整份定义的问题列出；对应的节点或连线已在草稿里删掉的，不再标出。

## 延伸阅读

- [打印服务](../backend/printing) · [工作流](../backend/workflow) · [表单与发起中心](../backend/forms) · [报表与数据大屏](../backend/reporting) · [Schema 驱动页面](./schema-page) · [框架简介](./introduction)
- [打印设计器：与宿主集成](https://print.docs.xihanfun.com/guide/host) · [流程设计器：与宿主集成](https://flow.docs.xihanfun.com/guide/host) · [流程设计器：XiHan 工作流引擎预设](https://flow.docs.xihanfun.com/guide/xihan-workflow) · [表单设计器：与宿主集成](https://form.docs.xihanfun.com/guide/host) · [报表设计器：与宿主集成](https://report.docs.xihanfun.com/guide/host)
