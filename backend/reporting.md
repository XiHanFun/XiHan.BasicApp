来源：https://basicapp.docs.xihanfun.com/backend/reporting

# 报表与数据大屏

本页说明报表的作用域与版本、数据集登记与按调用方取数、操作与权限、导出、演示数据和模块开关，适用于要做报表、给自建包登记数据集，或在业务页面里嵌报表的后端与前端开发者。

Reporting 是 Tier 3 的可选模块（`BasicApp:Modules:Reporting:Enabled`，缺省开）：后端存报表定义的草稿与发布版本、按编码解析报表，并做数据集的取数门卫；设计、计算（筛选、分组、聚合、计算字段）与展示都在浏览器里由报表设计器完成，本包没有作业与普通端点。

## 概念

### 报表定义与数据集分开

一张报表由两部分组成：**定义**（用哪些数据集、主体是明细表、分组报表、交叉表还是看板，列、图表、指标卡片怎么摆）与**数据**（这一次查看时数据集交回的明细行）。

- **数据集**由业务包在代码里登记：编码、字段、参数、取数要的权限码与哪一侧能用，取数由同时登记的实现完成，复用该包自己的列表查询。没有 SQL 编辑、没有按表名取数，报表能看到的数据与该包的列表页一样多。
- **报表定义**是报表设计器产出的 JSON，按编码存，运营可以随时改版面、加卡片，不用发版。

查看报表时，查看器按定义算出取数请求，经 `report-datasets.query` 以**查看人的身份**取明细行（权限、租户与数据范围照常生效），筛选、分组、聚合与看板联动都在浏览器里算。同一数据集、同一组参数只取一次，联动与卡片筛选变了不再取。

这样分的好处：

- **不绕过权限**：后端不跑报表作者写的查询，取数走业务包的查询，看报表的人只能看到他本来就能看到的行；字段安全按同名字段逐行套用。
- **改报表不改代码**：加一张卡片、换一种图表、改分组只是改定义。
- **数据集即契约**：一个数据集可以被多张报表用，字段与参数的含义由登记它的包负责。

代价是**一次取数有上限**：明细行一次交回浏览器，超过上限（`BasicApp:Reporting:MaxRows`，数据集可以再收窄）即明确报错、不截断，要收窄参数，或把全部数据交给导出中心。

### 草稿与发布版本

报表的修改先存在**草稿**里，设计器保存只写草稿；**发布**把草稿冻成新的版本（版本号加一），报表中心、数据大屏与按编码解析只用最新发布的版本，草稿怎么改都不影响正在看的人。版本记录里任一版本可以恢复成草稿，再发布才生效。

### 全局报表与租户覆盖

平台维护**全局报表**，可以开放给租户使用；租户可以建同编码的**私有报表**。租户一侧按编码解析时先取本租户的，没有再取开放的全局报表；报表中心里同编码的全局报表被本租户的覆盖。

## 作用域

报表 `SysReport` 与版本 `SysReportVersion` 是平台库实体（实现 `IOwnedByTenant`）：`ownerTenantId` 为 `platform` 的是全局报表，否则是该租户的私有报表。独立库的租户也读写平台库里的这两张表。

| 规则 | 说明 |
| --- | --- |
| 编码 | 不含空白、不超过 100 个字符，所属一侧内唯一（部分唯一索引，删了可以重建），创建后不可改（`REPORTING_CONFLICT_001`） |
| 分类 | 可空；非空时必须是平台字典 `reporting.report-categories` 里启用的项（`REPORTING_VALIDATION_005`） |
| 刷新间隔 | 可空；10–3600 秒，数据大屏按它定时重新取数 |
| 定义 JSON | 结构：根是对象、`schemaVersion` 为 1、`id` 非空、`datasets` 是数组且不重复、`body.type` 是 `table` / `group` / `crosstab` / `dashboard` 之一（`REPORTING_VALIDATION_002`）；数据集：每个都已登记且在这一侧提供，非计算字段与登记的字段同名同类型，参数是登记参数的子集（`REPORTING_VALIDATION_003`）；视图、卡片与计算字段的写法由前端的报表核心校验 |
| 开放给租户 | 只对全局报表有意义；开放的全局报表只能用两侧都有或租户一侧的数据集（`REPORTING_VALIDATION_008`） |
| 发布 | 草稿与最新版本相同即 `REPORTING_CONFLICT_003`；发布前按当前登记的数据集再核对一遍 |
| 删除 | 只能删已停用的（`REPORTING_CONFLICT_002`），软删除，版本一起删 |
| 并发 | 修改、启停、发布与恢复版本要交回读到的 `concurrencyStamp`，与当前的不同即 409 `PERSISTENCE_CONFLICT_*` |

按编码解析（`reports.resolve`）的作用域：

| 请求一侧 | `Auto` | `Tenant` | `Global` |
| --- | --- | --- | --- |
| 平台 | 启用且发布过的全局报表 | 400 `REPORTING_VALIDATION_004` | 同 `Auto` |
| 租户 | 先取本租户的，没有再取开放的全局报表 | 只取本租户的，不回退 | 只取开放的全局报表 |

解析不到即 404 `REPORTING_NOTFOUND_002`；报表里有调用方取不了数的数据集即 403 `REPORTING_DENIED_003` / `004`，一次说清，不等到逐张卡片取数时才报。各侧「某编码的最新版本」进共享缓存（键 `reporting:reports:<侧>:<编码>`，30 分钟），发布、恢复、启停与删除在事务提交之后失效对应的那一项。

## 数据集

业务包在自己的 `Configure` 里经 `Contracts` 登记数据集与它的实现：

```csharp
context.Services.AddReportDataset<LoginLogReportDataset>(LoginLogReportDataset.Definition);
```

```csharp
public sealed class LoginLogReportDataset(LoginLogQueries logs) : IReportDataset
{
    public static ReportDatasetDefinition Definition { get; } = new(
        "auditing.login-logs",
        "登录日志",
        PermissionScope.Both,
        [AuditingPermissions.LoginLogsRead],
        [
            new("occurredAt", ReportFieldTypes.DateTime, "发生时间"),
            new("userName", ReportFieldTypes.Text, "登录名"),
            new("succeeded", ReportFieldTypes.Boolean, "成功"),
        ],
        [
            new("from", ReportFieldTypes.Date, "起始日期"),
            new("to", ReportFieldTypes.Date, "结束日期"),
            new("succeeded", ReportFieldTypes.Boolean, "成功"),
        ],
        new ReportDatasetTimeRange("from", "to", MaxDays: 92, DefaultDays: 7),
        FieldSecurityEntity: "auditing.login-logs");

    public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
    {
        var filters = new List<PageFilter>(query.TimeRange!.Filters("occurredAt"));
        if (query.Flag("succeeded") is { } succeeded)
            filters.Add(new PageFilter("succeeded", "eq", succeeded ? "true" : "false"));
        return ReportDatasetRows.FromPagesAsync(query, AuditingJsonContext.Default.LoginLogResponse,
            page => logs.ListAsync(new PageRequest { Page = page, Filters = filters }, context));
    }
}
```

Reporting 的注册表在启动时收下全部登记并按 `Contracts` 的 `ReportDatasetRules` 校验，编码重复、权限码没登记或作用侧不覆盖本数据集即启动失败：

| 项 | 规则 |
| --- | --- |
| 编码 | 不超过 100 个字符、不含空白，登记后不变 |
| 作用侧 | `Platform`、`Tenant` 或 `Both`；调用方不在这一侧即 `REPORTING_DENIED_004` |
| 权限码 | 至少一个，取数要全部持有（`REPORTING_DENIED_003`）；须已登记且作用侧覆盖本数据集 |
| 字段 | 至少一个，名称唯一、不以 `$` 开头，类型 `string`、`number`、`boolean`、`date`、`datetime`；名称是数据行里的键 |
| 参数 | 名称唯一，类型同字段；可必填、多选，字符串参数可给候选项；取值不合格即 `REPORTING_VALIDATION_006` |
| 时间区间 | 两个单选的 `date` 参数按业务时区换成起止时刻（起含、止不含）：都不给即最近 `DefaultDays` 天，跨度超过 `MaxDays` 即参数不合格 |
| 字段安全 | 写了 `FieldSecurityEntity` 即按同名字段套那个实体的规则（掩码、隐藏），须已登记 |
| 行数上限 | 数据集的 `MaxRows` 比全局上限小时生效 |

Reporting 是**门卫**：先核对作用侧、权限码与参数，再调实现取数，最后套字段安全、只留声明的字段、核对行数上限；租户过滤与数据范围由实现自己套（复用它的列表查询即与列表页一致）。**按某个字段筛选的参数与那个字段同名**：字段对调用方受保护时，带这个参数取数即 `REPORTING_DENIED_005`，与列表的查询门控同一口径；实现里不做跨字段的关键字匹配，免得绕过这道核对。

首批登记的数据集：

| 编码 | 包 | 权限码 | 时间区间 |
| --- | --- | --- | --- |
| `identity.users` | Identity | `identity.users.read` | 无 |
| `auditing.login-logs` | Auditing | `auditing.login-logs.read` | 最近 7 天，最多 92 天 |
| `auditing.operation-logs` | Auditing | `auditing.operation-logs.read` | 最近 7 天，最多 92 天 |
| `notification.notifications` | Notification | `notification.notifications.read` | 最近 90 天，最多 366 天 |
| `workflow.workflow-instances` | Workflow | `workflow.workflow-instances.read` | 最近 30 天，最多 366 天 |

操作日志的 `resource` 是操作所属资源的显示名（如「用户」「流程实例」），按调用的语言取，可以直接拿来分组。

Reporting 关掉时登记照样无害，没有消费方。

## 操作与权限

| 操作 | 路由 | 权限 |
| --- | --- | --- |
| `reports.list` | `POST /api/reports:list` | `read` |
| `reports.get` | `GET /api/reports/{id}` | `read` |
| `reports.create` | `POST /api/reports` | `create` |
| `reports.update` | `PUT /api/reports/{id}` | `update` |
| `reports.set-status` | `POST /api/reports/{id}:set-status` | `status` |
| `reports.delete` | `DELETE /api/reports?ids=` | `delete` |
| `reports.publish` | `POST /api/reports/{id}:publish` | `publish` |
| `reports.list-versions` | `GET /api/reports/{id}:list-versions` | `read` |
| `reports.restore-version` | `POST /api/reports/{id}:restore-version` | `update` |
| `reports.browse` | `GET /api/reports:browse?categoryCode=&bodyType=` | `view` |
| `reports.resolve` | `GET /api/reports:resolve?reportCode=&scope=` | `view` |
| `report-datasets.list` | `GET /api/report-datasets` | `read`、`create`、`update`、`view` 其一（策略 `reporting.dataset-catalog`） |
| `report-datasets.query` | `POST /api/report-datasets:query` | `view`、`create`、`update` 其一（策略 `reporting.dataset-query`），另加数据集自己的权限码 |
| `report-dataset-rows.list` | `POST /api/report-dataset-rows:list` | 同 `report-datasets.query` |

权限码 `reporting.reports.{read,create,update,publish,status,delete,view}` 两侧都有，`reporting.reports.global-manage` 只在平台一侧：平台维护全局报表要同时持有对应的写权限与全局管理（`REPORTING_DENIED_001`）。写入一律写在调用方这一侧。

`view` 是给看报表的人的：报表中心与数据大屏只要它，不需要能进报表设计页（`read`）。`reports.browse` 只列调用方能取数的报表：用到了他缺权限的数据集的报表不出现。

列表的作用域用筛选 `scope`（`eq`）：平台只有全局报表（全部状态）；租户缺省看本租户的，`Global` 看启用、发布过且开放的全局报表（只读）。租户读不开放或已停用的全局报表详情即 403 `REPORTING_DENIED_002`，别的租户的报表当作不存在。可筛选 `categoryCode`、`bodyType`、`status`，排序 `reportCode`、`reportName`、`categoryCode`、`bodyType`、`status`、`order`、`publishedVersion`、`createdAt`、`modifiedAt`。报表实体登记了字段安全。

## 导出

- **屏幕上这一份**：报表中心的「下载 Excel」把查看器此刻的结果（当时的参数、联动与卡片筛选都算在里面）在浏览器里写成工作簿，不再取数。看板上只有图表与指标时没有可导出的表格。
- **全部数据**：明细表、分组报表与交叉表的主体数据集可以交给[导出中心](./file#导出中心)：任务的业务类型是 `report-dataset-rows.list`，后台以发起人的身份逐页取（每页最多 500 行），不受一次取数的行数上限限制，字段安全同样逐页套用；列取数据集的全部字段，取值是数据集交回的原值（如枚举名），报表里的计算字段不在其中。

## 演示数据

- 分类字典 `reporting.report-categories`（平台内建字典，两侧可用）：`operations`（运营分析）、`security`（安全审计）、`workflow`（流程分析）、`general`（通用，缺省），由 Settings 的字典种子写入，与演示开关无关。
- `BasicApp:Seed:EnableDemoData` 打开时，种子 `reporting.demo`（号段 960）写 3 张平台全局报表，向租户开放、启用并发布为 v1：「登录概况」（看板：指标、每日趋势、事件占比、最近的失败记录）、「用户清单」（明细表带合计行）、「流程实例统计」（交叉表）。按编码先查后写（含已删除的），已有的不改、删掉的不补回。
- 种子 `reporting.demo-states`（号段 961）与 `reporting.demo-screens`（962）铺开发布状态：`demo` 有覆盖全局的报表、有未发布修改的、只有草稿的与停用的报表，以及两块数据大屏；平台另加不开放的、停用的报表与一块开放的大屏。

数据集交回的是枚举名与布尔值，演示报表用计算字段（`IF` 表达式）把状态、事件与是否锁定显示成中文，筛选仍按原值。演示报表是嵌入的 `Seeds/Demo/*.json`；前端单测读同一批文件，核对每张都能通过报表核心的校验、计算字段算出的文字。

## 前端

页面在 `src/modules/reporting`，都在「平台管理 › 报表开发」目录下：

| 页面 | 路由 | 权限 | 内容 |
| --- | --- | --- | --- |
| `reporting.reports` | `/reporting/reports` | `read` | 报表设计：平台管全局报表，租户在「租户报表」与「可用全局报表」（只读）之间切换；新增与编辑元数据在弹窗里，定义在全屏设计器里改，数据集、发布与版本记录是设计器菜单栏里的宿主命令 |
| `reporting.report-center` | `/reporting/report-center` | `view` | 报表中心：按分类列出能看的已发布报表，选中即看；可刷新、下载 Excel、把全部数据交给导出中心 |
| `reporting.screens` | `/reporting/screens` | `view` | 数据大屏：选一张看板铺满工作区，可全屏；报表定了刷新间隔时定时重新取数，页面在后台时暂停、回到前台补一次 |

报表中心与大屏的地址带 `?report=<编码>` 时打开即选中这张报表，大屏机器开这个地址即可；页内切换报表不改地址。设计器与查看器 `@xihan-report/*` 经 `packages/reporting`（`~/reporting`）接入，接线细节见[设计器接入](../frontend/designers#报表设计器)。

业务页面里嵌一张报表（业务模块经 `~/reporting` 用查看器，不引用 Reporting 模块里的组件）：

```vue
<script setup lang="ts">
import type { XhReportViewer } from '~/reporting/viewer'
import { onMounted, ref } from 'vue'
import { reports } from '~/contracts'
import { createReportDataSource, parseReportJson, reportExpressionEngine } from '~/reporting'
import { ensureReportViewer } from '~/reporting/viewer'

ensureReportViewer()
const viewer = ref<XhReportViewer | null>(null)
const source = createReportDataSource()          // 同一数据集、同一组参数只取一次

onMounted(async () => {
  const resolved = await reports.resolve({ reportCode: 'sales.monthly', scope: 'Auto' })
  viewer.value!.expressionEngine = reportExpressionEngine()
  viewer.value!.dataProvider = source.provider    // 经 report-datasets.query 按查看人取数
  viewer.value!.schema = parseReportJson(resolved.reportJson, resolved.reportCode)
})
</script>

<template>
  <xh-report-viewer ref="viewer" />
</template>
```

## 模块开关 {#开关}

```json
{ "BasicApp": { "Modules": { "Reporting": { "Enabled": false } } } }
```

写成 `true` / `false` 以外的值，宿主启动即失败。

| 层 | 开着 | 关掉 |
| --- | --- | --- |
| 后端装配 | 宿主装 Reporting：数据集注册表与门卫、报表与版本的操作、解析缓存、分类字典与演示种子 | 不装，操作 404；其他包登记的数据集照样登记，没有消费方 |
| 页面与权限码下发 | `reporting.*` 权限码进目录，三个页面下发 | 不进目录，菜单种子删掉这三页 |
| 前端 | 报表设计、报表中心与数据大屏随菜单出现 | 菜单里没有这三页 |

表 `sys_report`、`sys_report_version` 同样只在装配时建表补列，关掉之前的报表留着。

## 配置

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `BasicApp:Reporting:MaxRows` | `20000` | 一次取数交回的明细行上限（1–200000），超过即 `REPORTING_VALIDATION_007`、不截断；数据集可以声明更小的上限，导出中心逐页取，不受它限制。写错启动即失败 |

## 进阶与大型项目建议

- **数据集按业务口径登记，复用列表查询**：取数实现调该包自己的列表查询，租户过滤、数据范围与列表页自然一致；不要为报表另写一套查询绕开它们。
- **参数与字段同名**：按某个字段筛选的参数就叫那个字段的名字，字段安全才能据此拦下按受保护字段的筛选；不要做跨字段的关键字参数。
- **给时间区间设上限**：日志、流水这类随时间增长的数据集都声明 `ReportDatasetTimeRange`，缺省只取最近几天，`MaxDays` 限住跨度，一次取数才不会撞上行数上限。
- **大数据走导出中心**：查看器里的报表适合几千到几万行；更多的数据收窄参数看汇总，明细交给导出中心。
- **缓存与多实例**：解析结果在共享缓存里 30 分钟，写入后提交即失效；多实例部署时共享缓存要配 Redis，否则别的实例要等过期才看到新版本，见[缓存](./caching)。

## 扩展与二次开发

| 想做的事 | 怎么做 |
| --- | --- |
| 给自建包加报表数据 | 写一个 `IReportDataset`（复用列表查询），在 `<包>Feature.Configure` 里 `AddReportDataset<T>(definition)` 登记；报表由运营在报表设计页设计 |
| 新的报表分类 | 在平台字典「报表分类」（`reporting.report-categories`）里加项 |
| 业务页面嵌报表 | `reports.resolve` 取定义，交给 `ReportViewerHost`；取数照常经 `report-datasets.query` 按查看人取 |
| 聚合下推到数据库 | 不在本模块的范围里：取数交回明细行，聚合在浏览器里算。数据量大到不适合明细时，登记一个已按业务口径汇总的数据集 |

## 常见问题

**取数报「超过行数上限」？** 这一次要的明细行比 `BasicApp:Reporting:MaxRows`（或数据集自己的上限）多：收窄日期等参数，或把全部数据交给导出中心。

**报表中心里看不到某张报表？** 报表要启用并发布过；租户看全局报表还要开放给租户；用到了你缺权限的数据集的报表也不列出。

**筛选某个字段时报「受保护」？** 这个字段对你配了字段安全规则（掩码或隐藏），按它筛选会泄露它的值，所以拒绝取数；去掉这个参数的取值，或请管理员调整字段安全规则。

**大屏不自动刷新？** 报表没有设刷新间隔，或页面在后台（切到别的标签页、锁屏）时暂停，回到前台会补一次。

## 延伸阅读

- [设计器接入](../frontend/designers) · [导出中心](./file#导出中心) · [字段安全](./permission) · [配置参考](../configuration#basicapp-modules)
- [报表设计器文档](https://report.docs.xihanfun.com)
