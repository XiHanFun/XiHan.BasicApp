来源：https://basicapp.docs.xihanfun.com/backend/printing

# 打印模板

本页说明打印模板的作用域、数据源登记、操作与权限、演示数据和模块开关，适用于接入单据打印的后端与前端开发者。

Printing 是 Tier 3 的可选模块（`BasicApp:Modules:Printing:Enabled`，缺省开）：后端只存模板的设计 JSON、按编码解析模板、提供数据源目录；设计、样例数据、预览与打印都在浏览器里完成，本包没有作业与普通端点。

## 概念

### 模板与数据源分开

一张出库单的打印由两部分组成：**版面**（纸张、哪里放单号、明细表几列、条码放在哪）与**数据**（这一张单子的单号与明细）。Printing 把它们拆成两样东西：

- **数据源**是业务包登记的一份**字段契约**：有哪些字段、各是什么种类（文本、图片、条码、二维码、明细表），外加一份静态样例。它只是元数据，不连数据库、不取业务数据。
- **模板**是设计器画出来的版面 JSON，绑定一个数据源，按字段键引用数据。模板按编码存，运营可以随时改版面、换纸张，不用发版。

打印时，业务页面用**自己的操作**把单据数据取回来（权限、租户与数据范围照常生效），再按编码解析模板，两者在浏览器里合成排版。

这样分的好处：

- **改版面不改代码**：换 Logo、调列宽、加一行备注只是改模板；一个数据源可以有多张模板（如「出库单」「出库单（带价格）」）。
- **不绕过权限**：后端不替打印取数，也就不存在「能打印就能看到本不该看的数据」；能打的就是页面上已经拿到的。
- **样例即文档**：设计器按样例预览，设计的人不需要真实数据，也不需要后端环境。

代价是**契约要稳定**：模板按字段键引用数据，业务包改了字段名，老模板里引用旧键的地方会打成空白，后端不会替你核对模板与数据源是否对得上。改字段时同步改样例与模板，或者新加字段、保留旧字段。

<ModulePrintDataFlowDiagram />

### 全局模板与租户覆盖

平台维护**全局模板**，可以开放给租户使用；租户可以建同编码的**私有模板**。租户一侧按编码解析时先取本租户的，没有再取开放的全局模板。于是平台给出一张通用的出库单，个别租户要加自己的抬头，就建一张同编码的私有模板覆盖它，业务代码里的编码不用变。

### 浏览器打印与静默直打

- **浏览器打印**：在看不见的 iframe 里排好版面，打开浏览器的打印对话框，用户选打印机、可另存 PDF。不需要装任何东西，但每次都要人点一下，打印机与纸张也由用户在对话框里选。
- **静默直打**：经本机 WebSocket 交给 XiHan 打印客户端，按指定的打印机与份数直接打出。适合仓库、前台这类连续出单的岗位，但每台操作机都要装客户端。

两种方式都不经后端。设计器与打印客户端本身的用法见[打印设计器文档](https://print.docs.xihanfun.com)。

## 作用域

模板 `SysPrintTemplate` 是平台库实体（实现 `IOwnedByTenant`）：`ownerTenantId` 为 `platform` 的是平台全局模板，否则是该租户的私有模板。独立库的租户也读写平台库里的这张表。

| 规则 | 说明 |
| --- | --- |
| 编码 | 不含空白、不超过 100 个字符，所属一侧内唯一（部分唯一索引，删了可以重建），创建后不可改 |
| 数据源 | 可空：空即自由模板；非空时必须已登记（`PRINTING_VALIDATION_003`） |
| 模板 JSON | 只做最小结构校验：根是对象、`schemaVersion` 是数字 1、`pages` 是非空的对象数组（`PRINTING_VALIDATION_002`），其余原样保存；完整校验由设计器做 |
| 开放给租户 | 只对全局模板有意义，租户模板恒为否 |
| 删除 | 只能删已停用的（`PRINTING_CONFLICT_002`），软删除 |
| 并发 | 修改与启停要交回读到的 `concurrencyStamp`，与当前的不同即 409 `PERSISTENCE_CONFLICT_*` |

按编码解析（`print-templates.resolve`）的作用域：

| 请求一侧 | `Auto` | `Tenant` | `Global` |
| --- | --- | --- | --- |
| 平台 | 启用的全局模板，不要求开放 | 400 `PRINTING_VALIDATION_004` | 同 `Auto` |
| 租户 | 先取本租户启用的，没有（或已停用）再取启用且开放的全局模板 | 只取本租户启用的，不回退 | 只取启用且开放的全局模板 |

解析不到即 404 `PRINTING_NOTFOUND_002`。各侧「某编码的启用模板」进共享缓存（键 `printing:templates:<侧>:<编码>`，30 分钟，「没有」也缓存），模板写入后在事务提交之后失效对应的那一项。

## 数据源

数据源只是元数据：字段契约与静态样例，后端不取业务数据，真实打印数据由前端调用方传给打印服务。业务包在自己的 `Configure` 里经 `Contracts` 登记：

```csharp
context.Services.AddPrintDataSource(new PrintDataSourceDefinition(
    "sales.order",
    "销售订单",
    [
        new("orderNo", "订单号"),
        new("qr", "订单二维码", PrintFieldKinds.QrCode),
        new("items", "明细", PrintFieldKinds.Table, [new("sku", "物料"), new("quantity", "数量", 60, "number")]),
    ],
    """{ "orderNo": "SO-0001", "qr": "SO-0001", "items": [] }"""));
```

Printing 的注册表在启动时收下全部登记并按 `Contracts` 的 `PrintDataSourceRules` 校验，编码重复或契约不合法即启动失败：

| 项 | 规则 |
| --- | --- |
| 编码 / 字段键 | 不超过 100 个字符、不含空白，字段键在本数据源里唯一 |
| 名称 | 不为空 |
| 样例 | 根是对象或数组的 JSON |
| 字段种类 | `text`、`image`、`barcode`、`qrcode`、`table`；只有 `table` 能带列，且至少一列、列不重复 |
| 样例控件 | `boolean`、`date`、`datetime`、`number`、`text`、`textarea`，不写即按样例值推断 |

内置数据源 `system.print-demo`（全部字段种类的样板）总会登记。Printing 关掉时登记照样无害，没有消费方。

运行期贡献的数据源（`Contracts` 的 `IRuntimePrintDataSources`，现在是插件的，见[插件](./plugins#扩展点)）在列出与查找时合进来：它们安装时已按同一套规则核对过，插件停用即不再列出；已绑定它的模板留着，前端打印时数据源没登记即报错。浏览器里的数据源目录每个会话取一次，插件启用之后要刷新页面才看得到它的数据源。

## 操作与权限

| 操作 | 路由 | 权限 |
| --- | --- | --- |
| `print-templates.list` | `POST /api/print-templates:list` | `read` |
| `print-templates.get` | `GET /api/print-templates/{id}` | `read` |
| `print-templates.resolve` | `GET /api/print-templates:resolve?templateCode=&scope=` | `use` |
| `print-templates.create` | `POST /api/print-templates` | `create` |
| `print-templates.update` | `PUT /api/print-templates/{id}` | `update` |
| `print-templates.set-status` | `POST /api/print-templates/{id}:set-status` | `status` |
| `print-templates.delete` | `DELETE /api/print-templates?ids=` | `delete` |
| `print-data-sources.list` | `GET /api/print-data-sources` | `read` 或 `use` 其一（策略 `printing.data-source-catalog`） |

权限码 `printing.print-templates.{read,create,update,status,delete,use}` 两侧都有，`printing.print-templates.global-manage` 只在平台一侧：平台维护全局模板要同时持有对应的写权限与全局管理（`PRINTING_DENIED_001`）。写入一律写在调用方这一侧。

`use` 是给打印单据的人的：业务页面的使用者只需要它，不需要能进模板管理页（`read`）。

列表的作用域用筛选 `scope`（`eq`）：平台只有全局模板（全部状态）；租户缺省看本租户的，`Global` 看启用且开放的全局模板。租户读不开放或已停用的全局模板详情即 403 `PRINTING_DENIED_002`，别的租户的模板当作不存在。可筛选 `templateCode`、`templateName`、`dataSourceCode`、`status`、`allowTenantUse`，排序 `templateCode`、`templateName`、`dataSourceCode`、`status`、`order`、`createdAt`。模板实体登记了字段安全。

## 演示数据

`BasicApp:Seed:EnableDemoData` 打开时：

- 登记 5 个演示数据源：`demo.pickup-receipt`、`demo.delivery-note`、`demo.formats`、`demo.inspection`、`demo.outage-notice`；
- 种子 `printing.demo`（号段 950）写 6 张平台全局模板，向租户开放、启用：上面 5 个各一张，外加绑 `system.print-demo` 的「打印元素总览」。按编码先查后写（含已删除的），已有的不改、删掉的不补回；
- 种子 `printing.demo-scopes`（号段 951）写租户自己的模板：`demo` 有启用与停用的覆盖（停用的覆盖退回全局模板）和几张新编码，`sample-tech` 一张覆盖；平台另加一张不向租户开放的与一张停用的。

演示数据源与模板是嵌入的 `Seeds/Demo/DataSources`、`Seeds/Demo/Templates`，五张模板对应打印设计器文档站的示例；前端单测读同一批文件，核对每张模板都能通过设计器的完整校验、按样例排版不出错误级诊断。

## 前端

- 页面 `printing.print-templates`（路由 `/printing/print-templates`，在「平台管理 › 打印服务」目录下）在 `src/modules/printing`：平台管全局模板，租户在「本租户模板」与「可用全局模板」之间切换；新增与编辑元数据在弹窗里，版面在全屏设计器里改，另有样例数据预览与直打。
- `setup.ts` 调 `configurePrinting`：`resolveTemplate` 接 `print-templates.resolve`，`listDataSources` 接 `print-data-sources.list`。业务页面打印单据用 `~/printing` 的 `previewPrintByCode(code, data)` 或 `directPrintByCode`。
- 设计器 `@xihan-print/*`（文档见[打印设计器文档](https://print.docs.xihanfun.com)）经 `packages/printing` 接入，设计器共用的接线（跟随应用语言、属性编辑器、宿主命令图标、菜单栏标题与状态栏）在 `packages/designers`，流程设计器随 Workflow 接到同一处。接线细节见[设计器接入](../frontend/designers)。
- 静默直打依赖每台操作机装 XiHan 打印客户端（本机 WebSocket），连不上时不退回浏览器打印；预览只代表打印对话框已打开，不知道用户最终是打印还是取消。

业务页面里打一张单据：

```ts
import { previewPrintByCode } from '~/printing'

const order = await salesOrders.get({ id })            // 自己的操作，权限与数据范围照常
await previewPrintByCode('sales.order', order, { title: order.orderNo })
```

数据可以是数组，多张单据各自分页后一次打印。

## 模块开关 {#开关}

```json
{ "BasicApp": { "Modules": { "Printing": { "Enabled": false } } } }
```

写成 `true` / `false` 以外的值，宿主启动即失败。

| 层 | 开着 | 关掉 |
| --- | --- | --- |
| 后端装配 | 宿主装 Printing：数据源注册表、模板与数据源目录的操作、模板缓存与演示种子 | 不装，操作 404；其他包登记的数据源照样登记，没有消费方 |
| 页面与权限码下发 | `printing.*` 权限码进目录，页面 `printing.print-templates` 下发 | 不进目录，菜单种子删掉打印模板页 |
| 前端 | 打印模板页随菜单出现，业务页面的打印可用 | 菜单里没有这一页；业务页面调 `previewPrintByCode` 时解析模板失败、按模板不可用报错，打印按钮应当随 `use` 权限隐藏 |

表 `sys_print_template` 同样只在装配时建表补列，关掉之前的模板留着。

## 进阶与大型项目建议

- **编码按业务命名并固定下来**：编码写进业务代码，创建后不可改。用 `<包>.<单据>` 或加用途后缀（`sales.order.with-price`），不要用「模板1」这类名字。
- **数据源当作公开契约**：多个租户各自做了模板之后，字段键就很难再改。新加字段放心加，删改字段先确认没有模板引用，必要时保留旧键一段时间。
- **大批量打印放到前端分批**：一次传几百张单据会在浏览器里一次排版，内存与耗时都随张数增长。按几十张一批调用；静默直打的调用在当前页面里先进先出排队，一个任务完成再交下一个给客户端。
- **直打岗位统一客户端版本**：仓库、门店这类岗位的机器批量装同一版本的打印客户端，打印机名统一命名，前端按名字选打印机更稳。
- **缓存与多实例**：解析结果在共享缓存里 30 分钟，写入后提交即失效；多实例部署时共享缓存要配 Redis，否则别的实例要等过期才看到新模板，见[缓存](./caching)。

## 扩展与二次开发

| 想做的事 | 怎么做 |
| --- | --- |
| 给自建包加单据打印 | 在 `<包>Feature.Configure` 里 `AddPrintDataSource(...)` 登记字段契约与样例，前端页面调 `previewPrintByCode` / `directPrintByCode`；模板由运营在打印模板页设计 |
| 插件提供数据源 | 插件清单里声明打印数据源，安装时按同一套规则核对，启用后合进目录，见[插件 › 扩展点](./plugins#扩展点) |
| 新的字段种类 | 字段种类与打印设计器的元素对应，属于设计器的能力；先在打印设计器里有对应元素，再扩 `PrintDataSourceRules` |
| 服务端生成 PDF | 不在本模块的范围里：打印全程在浏览器，后端没有排版引擎。需要后端出 PDF（如邮件附件）时另建服务 |

## 常见问题

**打印时报「数据源未注册」？** 模板绑的数据源已不在目录里：插件停用了，或业务包改了数据源编码。启用插件或把模板改绑到现有的数据源。

**租户看不到平台的模板？** 全局模板要同时「启用」与「开放给租户」；解析结果缓存 30 分钟，但写入提交后立即失效，看不到通常是这两个开关之一没开。

**静默直打一直失败？** 先确认操作机上的打印客户端在运行、浏览器能连上它的本机端口；直打连不上时不会退回浏览器打印。

## 延伸阅读

- [插件](./plugins) · [设计器接入](../frontend/designers) · [配置参考](../configuration#basicapp-modules)
- [打印设计器文档](https://print.docs.xihanfun.com)
