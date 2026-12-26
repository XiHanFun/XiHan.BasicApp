来源：https://basicapp.docs.xihanfun.com/mastery/workbench

# 工作台

工作台是登录后的第一页，由一块块小组件拼成，每个人自己增减、排序、调宽度。任何能力包都能往里放小组件：标题、图标和数据都由后端给出，前端不用改代码。

## 加自己的统计卡片

「今日统计」里可以多一格自己的数字。以报销包为例，显示待审批的张数：

```csharp [Infrastructure/ExpenseWidgets.cs]
public sealed class ExpenseWidgets(SideRows rows) : IWorkbenchWidgetProvider
{
    private const string Pending = "expense.pending"; // 以包名开头，全局不重复

    public IReadOnlyList<WorkbenchWidget> Widgets { get; } =
    [
        new(Pending, WorkbenchWidgetKind.Metric, ExpensePermissions.ExpensesRead,
            new WorkbenchWidgetDisplay("expense.widgets.pending.title", null, "lucide:receipt", 3)),
    ];

    public async ValueTask<Result<WorkbenchWidgetData>> GetAsync(string key, WorkbenchWidgetQuery query, InvocationContext context)
    {
        // 只取当前一侧（本租户或平台）的数据，工作台不会替你加条件
        var pending = rows.Query<SysExpense>(SideRows.SideOf(context)).Where(e => e.Status == ExpenseStatus.Pending);
        var total = await pending.Clone().CountAsync(context.CancellationToken).ConfigureAwait(false);
        return new WorkbenchWidgetData(Value: total);
    }
}
```

在 `<包>Feature.Configure` 里登记，再把标题的键写进本包的 `Localization/*.json`（见[多语言](/basics/i18n)）：

```csharp
context.Services.AddScoped<IWorkbenchWidgetProvider, ExpenseWidgets>();
```

重启后端、刷新工作台，「今日统计」末尾就多出一格，前端不用改，用户也不用手动添加。不对时：

| 看到什么 | 检查什么 |
| --- | --- |
| 没有这一格 | 漏了登记；或当前账号没有 `expense.expenses.read`，租户里还要套餐放行 |
| 标题是一串键名 | `Localization` 里没写这个键 |
| 数字是 `-` | 取数报错了，看后端日志 |

## 放一块列表

想列出最近五张，就在同一个类里再加一个小组件：

```csharp
// Widgets 里加一行，Latest = "expense.latest"；最后的 4 是缺省宽度，整行分 12 格
new(Latest, WorkbenchWidgetKind.List, ExpensePermissions.ExpensesRead,
    new WorkbenchWidgetDisplay("expense.widgets.latest.title", "expense.widgets.latest.description", "lucide:receipt", 4)),
```

```csharp
// GetAsync 里，返回总数之前
if (key == Latest)
{
    var latest = await pending.OrderBy(e => e.CreatedAt, OrderByType.Desc).Take(5).ToListAsync(context.CancellationToken).ConfigureAwait(false);
    return new WorkbenchWidgetData(
        Value: total,
        Items: [.. latest.Select(e => new WorkbenchItem(e.Id.ToString(), e.Title, null, e.CreatedAt, "/expense/expenses"))]);
}
```

列表和图表单独占一块，每个人自己决定放不放：重启后在工作台点「自定义 › 添加小组件」选中它，再点「完成」保存。

## 选一种形态

| `WorkbenchWidgetKind` | 要填的数据 | 显示成 |
| --- | --- | --- |
| `List` | `Value` 是总数，`Items` 是条目 | 条目列表，`Link` 以 `/` 开头即可点击跳转 |
| `Metric` | `Value`，可加昨日的值 `Previous` | 「今日统计」里的一格，悬停显示昨日的值 |
| `Chart` | `Series`：横轴与一条或多条线 | 折线图 |
| `Chart` | `Slices`：每一份的键、值与名称 | 环形占比图 |

折线图的数据长这样，每条线的值要和横轴一样多：

```csharp
return new WorkbenchWidgetData(Series: new WorkbenchSeries(
    ["12-01", "12-02", "12-03"],
    [new WorkbenchLine("金额", [120, 80, 260])]));
```

占比图只给 `Slices`，每一份依次写键、值和显示的名称，不写名称就显示键：

```csharp
return new WorkbenchWidgetData(Slices: [
    new WorkbenchSlice("travel", 1200, "差旅"),
    new WorkbenchSlice("office", 300, "办公")]);
```

「最近几天」由前端带在 `query` 里：`query.Days` 是天数，`query.StartOfRange(now)` 是起点，`query.Local(utc)` 把 UTC 的 `DateTime` 换成查看人的本地时间。按它们分天，结果和查看人的日历一致。

## 加上「查看全部」，并默认出现在看板上

想让列表不用添加、默认就在看板上、标题栏带「查看全部」，改由前端模块登记。先把后端的 `Display` 去掉：

```csharp
new(Latest, WorkbenchWidgetKind.List, ExpensePermissions.ExpensesRead)
```

再在模块的 `setup.ts` 里写：

```ts [frontend/src/modules/expense/setup.ts]
import { registerWorkbenchWidget } from '~/stores'

registerWorkbenchWidget({
  key: 'expense-latest',
  dataKey: 'expense.latest', // 后端的键
  titleKey: 'expense.latest_widget.title',
  descKey: 'expense.latest_widget.desc',
  emptyKey: 'expense.latest_widget.empty',
  icon: 'lucide:receipt',
  defaultSpan: 4,
  page: 'expense.expenses', // 看不到这个页面的人也看不到小组件
  moreLink: '/expense/expenses',
})
```

三个文案键写进模块的 `locales/<区域>.ts`。审批中心的「我的待办」就是这么做的，见 `frontend/src/modules/workflow/setup.ts`。已经保存过布局的用户不受影响，仍要自己添加。

## 画自己的图表

折线图和占比图不够用时，在工作台模块里写一个组件。照着「存储占用」抄最快，它由三处组成：

1. 后端 `FilesWidgets`：登记 `files.storage-mix`，不带 `Display`，返回 `Slices`（一组键和值）。
2. 组件 `frontend/src/modules/workbench/views/dashboard/components/charts/StorageMixWidget.vue`：用 `useWidgetData('files.storage-mix')` 取数，外面套 `ChartWidget`，加载中、出错和空数据都由它处理。
3. 同目录上一层的 `index.ts`：在 `WIDGETS` 里加一行，写上键、文案键、图标、宽度、组件和权限码。

<ModuleWorkbenchWidgetsDiagram />

## 布局存在哪

- 点「自定义」后可以拖动排序、拖边缘调宽度，点「完成」才保存；「恢复默认」回到缺省布局。
- 布局跟着账号走，换电脑也在。不想同步时，在「偏好设置 › 通用 › 同步」里关掉「仪表盘看板」，布局就只留在这台浏览器。
- 工作台是可选模块，把 `BasicApp:Modules:Workbench:Enabled` 设为 `false` 即关闭，登录后直接打开第一个有权限的页面。

## 相关

- 让小组件的数据做成图表、分组和大屏：[报表与数据大屏](/mastery/reporting)
- 插件也能贡献小组件：[编写插件](/mastery/plugin-development)
