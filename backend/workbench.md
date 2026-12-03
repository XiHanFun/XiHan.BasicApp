来源：https://basicapp.docs.xihanfun.com/backend/workbench

# 工作台

工作台是登录后的落点：一块可拖放的看板，摆着各能力包贡献的统计、图表与列表。本页讲小组件怎样由各包登记、由 Workbench 汇总，以及怎样给自己的包加一个小组件。

## 概念

### 分散取数、集中汇总

看板上的每个小组件都属于某个能力包：登录统计属于 Auditing，在线设备属于 Identity，我的待办属于 Workflow。工作台不自己查这些表，而是让各包实现 Contracts 里的 `IWorkbenchWidgetProvider`，登记「我有哪几个小组件、看它们要什么权限码」，并在被问到时按自己的口径取数。Workbench 包只做三件事：按调用方的权限列出看得到的小组件、核对权限后把取数请求转给登记它的包、登记工作台页面。它没有表，也没有权限码。

这样分的原因有三个：

- **层级**：Workbench 是 Tier 3 的可选模块，Auditing、Identity 等在更低的层级，低层不能依赖高层（见[架构总览](./introduction)）。接口放在 Tier 0 的 Contracts 里，低层包实现它、Workbench 消费它，依赖方向不被打破。
- **口径一致**：小组件的数字与对应列表页出自同一个包、同一套查询（同一侧、同样的数据范围），不会出现「看板说 12 条、列表里 10 条」。
- **可拆可装**：关掉 Workbench，各包的提供者照常登记，只是没有消费方；加一个包，只要登记一个提供者，工作台不用改。

代价是每个小组件各发一次请求。看板一屏十几个小组件就是十几次 `workbench.widget-data`；好处是一个小组件取数失败只影响它自己那一格，其余照常显示。

### 数据在后端，呈现在前端

后端只给数据：指标值、序列、构成或条目。标题、图标、缺省宽度、画成折线还是环形图，都由前端工作台模块按小组件的键决定。这样换图表样式、调文案不用动后端，各区域的翻译也留在前端文案里。

插件贡献的小组件是例外：前端事先不认得它的键，所以由后端随 `workbench.widgets` 给出展示信息（标题、说明、图标、缺省宽度），前端按取数形态通用渲染。

<ModuleWorkbenchWidgetsDiagram />

### 取数形态

`WorkbenchWidgetKind` 规定小组件交回哪种数据，前端据此选外观：

| 形态 | 数据（`WorkbenchWidgetData`） | 看板上的样子 |
| --- | --- | --- |
| `Metric` | `value` 指标值，可带 `previous`（今日对昨日） | 并进「今日统计」里的一格，前端算涨跌 |
| `Chart` | `series`（同一组类目上的几条序列）或 `slices`（构成） | 单独一块图表 |
| `List` | `items` 条目，`value` 可带总数 | 单独一块列表，标题栏是总数 |

按时间分桶的序列，类目是每小时的起点（ISO 8601、UTC），前端按查看者的时区合成日、星期与小时；「今天」与按日统计按查看者的本地日计算，库里按 UTC 取数再换算。

## 快速开始

给一个业务包加「今日订单」指标，后端两步、前端一步。

先在包的 `Infrastructure/` 实现提供者，口径与订单列表页一致：

```csharp{4-8,15-19}
public sealed class SalesWidgets(SqlSugarUnitOfWork unitOfWork, TimeProvider clock) : IWorkbenchWidgetProvider
{
    public const string OrdersToday = "sales.orders-today";

    public IReadOnlyList<WorkbenchWidget> Widgets { get; } =
    [
        new(OrdersToday, WorkbenchWidgetKind.Metric, SalesPermissions.OrdersRead),
    ];

    public async ValueTask<Result<WorkbenchWidgetData>> GetAsync(string key, WorkbenchWidgetQuery query, InvocationContext context)
    {
        var now = clock.GetUtcNow();
        var today = query.StartOfToday(now);
        var orders = await TenantScopedQuery.ForAsync<SysSalesOrder>(unitOfWork.ConnectionFor(typeof(SysSalesOrder)), context);
        var current = await orders.Clone().Where(o => o.CreatedAt >= today && o.CreatedAt < now).CountAsync(context.CancellationToken);
        var previous = await orders.Clone().Where(o => o.CreatedAt >= today.AddDays(-1) && o.CreatedAt < today).CountAsync(context.CancellationToken);
        return new WorkbenchWidgetData(Value: current, Previous: previous);
    }
}
```

再在 `<包>Feature.Configure` 里登记：

```csharp
context.Services.AddScoped<IWorkbenchWidgetProvider, SalesWidgets>();
```

最后在前端 `src/modules/workbench` 的小组件登记表里加一项（标题、图标、宽度与文案键），见[扩展与二次开发](#扩展与二次开发)。

::: tip
`GetAsync` 被调到时，工作台已经核过权限、键也一定是本包登记的；提供者只管按当前一侧取数。SqlSugar 的查询对象会被 `Where` 原地修改，同一个查询要取两次数时先 `Clone()`。
:::

## 提供者契约

`Contracts/Workbench/IWorkbenchWidgetProvider`：

| 成员 | 说明 |
| --- | --- |
| `Widgets` | 本包登记的小组件（`WorkbenchWidget`）：键、取数形态与所需权限码（为空即登录就能看）；运行期才有的小组件另带展示信息 `Display`（标题与说明的消息键、图标、缺省宽度） |
| `GetAsync(key, query, context)` | 按键返回 `WorkbenchWidgetData`；权限已由工作台核过，键一定是本包登记的 |

取数参数 `WorkbenchWidgetQuery` 带统计天数 `Days` 与查看者的时区偏移 `Offset`，并提供 `StartOfToday(now)`（查看者本地今天零点）、`StartOfRange(now)`（往前数 `Days` 天的那天零点）与 `Local(utc)`（把 UTC 时刻换成查看者本地时刻）。

数据只取当前一侧（租户主体是本租户、平台主体是平台一侧），与各包列表页同一口径。

## 操作

| 操作 | 路由 | 说明 |
| --- | --- | --- |
| `workbench.widgets` | `GET /api/workbench:widgets` | 自助、只读：按调用方的权限列出可见的小组件，按键排序；带展示信息的另给按调用方区域翻译好的 `title` / `description` 与 `icon` / `span`，内置的这几项为空 |
| `workbench.widget-data` | `GET /api/workbench:widget-data` | 自助、只读：找不到键 `WORKBENCH_NOTFOUND_001`，没有权限 `WORKBENCH_DENIED_001`，再交给登记它的包取数 |

`workbench.widget-data` 的参数：

| 参数 | 规则 |
| --- | --- |
| `key` | 小组件的键，1–100 个字符 |
| `days` | 统计最近几天（含今天），1–366，缺省 30；趋势与构成类用，指标与列表忽略 |
| `offset` | 查看者所在时区相对 UTC 的分钟数，-840–840，缺省 0（东八区为 480）；前端取应用时区此刻的偏移 |

两个操作都只要登录（`Policy = "authenticated"`），可见与否由小组件自己声明的权限码决定。权限判定本身失败（如授予存储读不到）时整个请求失败，不会把小组件悄悄藏掉。

## 内置小组件

| 包 | 键 | 形态 | 权限 |
| --- | --- | --- | --- |
| Auditing | `auditing.logins-today`、`auditing.requests-today`、`auditing.exceptions-today` | Metric | 对应日志的读权限：`auditing.login-logs.read`、`auditing.access-logs.read`、`auditing.exception-logs.read` |
| Auditing | `auditing.login-trend`、`auditing.login-failures` | Chart | `auditing.login-logs.read` |
| Auditing | `auditing.request-kpi`、`auditing.request-heatmap`、`auditing.top-operations` | Chart | `auditing.access-logs.read` |
| Auditing | `auditing.exception-types` | Chart | `auditing.exception-logs.read` |
| Identity | `identity.online-users` | Metric | `identity.sessions.read` |
| Identity | `identity.session-devices` | Chart | `identity.sessions.read` |
| Files | `files.storage-mix` | Chart | `files.files.read` |
| Maintenance | `maintenance.job-runs` | Chart | `maintenance.job-runs.read` |
| Notification | `notification.announcements` | List | 无（本人收件箱里最近的几条公告，不含系统投递的待办与安全提醒） |
| Notification | `notification.deliveries` | Chart | `notification.emails.read`（短信那部分另要 `notification.sms.read`） |
| Workflow | `workflow.todo` | List | 无（Workflow 开着才有，见[工作流](./workflow#待办与审批中心)） |

前端据此渲染公告轮播、今日统计与访问概况、在线设备、登录失败原因、登录趋势、存储占用、热门操作、访问时段、作业执行、异常类型、消息发送等图表；图表壳带取数中、出错与无数据的占位。欢迎、时间、便签待办（存在本机）与收藏入口是纯前端的小组件，不经后端取数。

## 看板布局

布局不另建表，存放在 Identity 的用户设置里（场景 `Page`、键 `workbench:widgets`），本地即时保存并跨端同步：

- 同步开关在「偏好设置 › 同步 › 仪表盘看板」，缺省开；开着时以后端那份为准，关掉后只存在本机。
- 其他设备改了布局，经通知 Hub 的 `UserSettingChanged` 推过来实时应用（见[实时推送](./realtime)）。
- 编辑看板时点「完成」且有改动才落地。
- 插件的小组件随 `workbench.widgets` 取回，取回之前布局里存的这些格子先空着，取回时看不到的滤掉。

## 模块开关

```json
{ "BasicApp": { "Modules": { "Workbench": { "Enabled": false } } } }
```

开关的三层含义与其他可选模块一致：

| 层 | 开着 | 关掉 |
| --- | --- | --- |
| 后端装配 | 宿主 `UseFeature<WorkbenchFeature>()`，两个操作可调 | 不装 Workbench，两个操作 404；各包的提供者照常登记，没有消费方 |
| 页面与权限码下发 | 页面 `workbench.dashboard`（`/workbench/dashboard`，不要权限、排序 0、固定在标签栏）下发，是菜单的第一页 | 菜单种子删掉工作台页，下发的第一页变成下一个有权限的页面 |
| 前端 | 工作台模块随菜单出现，登录后落在看板 | 前端把 `VITE_HOME_PATH` 留空（即 `/`），登录后落到第一个有权限的页面 |

写成 `true` / `false` 以外的值，宿主启动即失败。

## 进阶与大型项目建议

- **控制单个小组件的开销**：工作台一打开，每个人都会把看板上的小组件各取一次。小组件的查询要落在有索引的列上；跨大表的聚合（如访问日志按小时分桶）按时间范围收窄，按月分表的日志用 `SplitTable(from, to)` 只扫相关的分表。数字不要求实时的，可以在提供者里加短时缓存（`ISharedCache`，键里带上侧与参数）。
- **口径跟着列表页走**：提供者复用包里列表页的查询（`Queries/` 或 `TenantScopedQuery` 起手，再套数据范围），不要另写一套过滤，否则数字会与列表页对不上。
- **权限码要真实**：小组件声明的权限码就是看它的门槛，取数时工作台还会再核一次。展示了别人看不到的数据的小组件，一定要写权限码。
- **布局键稳定**：看板布局按键存，改小组件的键等于让所有人的看板上那一格消失。键一旦发布就别改。
- **多租户的数据量差异**：大租户与小租户的数据量可能差几个数量级，测试时用接近真实规模的数据看一眼取数耗时，不要只在演示库上验证。

## 扩展与二次开发

### 为能力包添加小组件

1. 在包的 `Infrastructure/` 实现 `IWorkbenchWidgetProvider`，登记键（`<包>.<名>`）、形态与权限码，`GetAsync` 按键分派、只取当前一侧的数据。
2. 在 `Configure` 里 `context.Services.AddScoped<IWorkbenchWidgetProvider, XxxWidgets>()`。
3. 在前端 `src/modules/workbench/views/dashboard/components/index.ts` 的登记表里加一项：看板上的键、文案键、图标、缺省宽度、渲染组件与权限码（与后端声明的一致，前端据此决定显隐，后端照样核对），文案进工作台模块的 10 个区域文件。

### 可选模块登记列表型小组件

可选模块不改工作台：在模块的 `setup.ts` 里以 `registerWorkbenchWidget`（`~/stores`）登记一个列表型小组件。

```ts
registerWorkbenchWidget({
  key: 'workflow-todo',              // 看板上的键，也是布局里存的键
  dataKey: 'workflow.todo',          // 后端小组件的键
  titleKey: 'workflow.todo_widget.title',
  descKey: 'workflow.todo_widget.desc',
  emptyKey: 'workflow.todo_widget.empty',
  icon: 'lucide:list-checks',
  defaultSpan: 4,
  page: 'workflow.approvals',        // 所属页面：没下发就隐藏
  moreLink: '/workflow/approvals?tab=todo',
})
```

看板用同一个列表外观渲染（标题栏是总数与「查看全部」，正文是最近几条），排在内置小组件之后、进缺省看板，按所属页面是否下发决定显隐，模块关掉时随之隐藏。工作流的「我的待办」就是这样接的。

### 插件贡献小组件

插件在旁挂清单的 `extends` 里写 `workbench.widget`，取数由插件的一个只读操作完成，不用改前端：数值形态并进「今日统计」，标题与图标用后端给的；图表与列表形态在添加面板里列出，摆上看板后按形态通用渲染（图表每条线一个系列，列表点条目跳站内链接）。写法见[插件](./plugins#工作台小组件)。

## 常见问题

**看板上少了某个小组件？** 小组件按调用方的权限列出：先确认角色是否有它声明的权限码（见上表），再确认对应模块开着；插件的小组件还要插件已启用并在应答的节点上加载。

**数字与列表页对不上？** 先看时区：「今天」按看板请求里的 `offset` 算，应用时区与列表页筛选用的时区不同会差出一段。再看数据范围：两边应当按同一侧、同一数据范围取数。

**关掉 Workbench 后登录落在哪？** 菜单里第一个有权限的页面。前端的 `VITE_HOME_PATH` 要同时留空，否则守卫兜底时会跳到已不存在的工作台路由。

## 延伸阅读

- [架构总览](./introduction) · [系统设置](./settings) · [实时推送](./realtime) · [插件](./plugins)
- [前端框架简介](../frontend/introduction) · [菜单与路由](../frontend/routing)
