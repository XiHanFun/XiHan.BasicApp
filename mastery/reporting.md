来源：https://basicapp.docs.xihanfun.com/mastery/reporting

# 报表与数据大屏

登记一个数据集之后，明细表、分组报表、交叉表和图表看板都在页面上拖出来，同一张看板还能直接投到大屏上。取数走查看人自己的权限和数据范围，同一张报表，不同的人看到的只是自己有权看的行。

## 让报表取到自己的表

报表自己不查库，要先把表登记成一个**数据集**，写明有哪些字段、谁能看。以报销单为例，直接复用列表页的查询：

```csharp [Queries/ExpenseReportDataset.cs]
public sealed class ExpenseReportDataset(ExpenseQueries expenses) : IReportDataset
{
    public static ReportDatasetDefinition Definition { get; } = new(
        "expense.expenses",                 // 编码，全局唯一
        "报销单",
        PermissionScope.Both,               // 平台和租户都能用
        [ExpensePermissions.ExpensesRead],  // 查看人要有的权限码
        [
            // 字段名与列表返回的 JSON 属性名一致
            new("title", ReportFieldTypes.Text, "事由"),
            new("amount", ReportFieldTypes.Number, "金额"),
            new("status", ReportFieldTypes.Text, "状态"),
            new("createdAt", ReportFieldTypes.DateTime, "提交时间"),
        ],
        [
            // 参数：查看报表时可以填的筛选条件
            new("from", ReportFieldTypes.Date, "起始日期"),
            new("to", ReportFieldTypes.Date, "结束日期"),
            new("status", ReportFieldTypes.Text, "状态", Multiple: true, Options: Enum.GetNames<ExpenseStatus>()),
        ],
        new ReportDatasetTimeRange("from", "to", MaxDays: 366, DefaultDays: 30));

    public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
    {
        // 报表参数换成列表页的筛选条件
        var filters = new List<PageFilter>(query.TimeRange!.Filters("createdAt"));
        if (query.Texts("status") is { Count: > 0 } statuses)
        {
            filters.Add(new PageFilter("status", "in", string.Join(',', statuses)));
        }

        // 逐页调用列表查询，看得到哪些行与列表页一致
        return ReportDatasetRows.FromPagesAsync(
            query,
            ExpenseJsonContext.Default.ExpenseResponse,
            page => expenses.ListAsync(new PageRequest { Page = page, Filters = filters }, context));
    }
}
```

`ExpenseQueries.ListAsync` 就是列表页用的那个查询，写法见[查询与分页](/basics/query)。在 `Configure` 里登记：

```csharp
context.Services.AddReportDataset<ExpenseReportDataset>(ExpenseReportDataset.Definition);
```

重启后端，新建报表时「数据集」下拉里就有「报销单」了。不对时：

| 看到什么 | 原因 |
| --- | --- |
| 启动失败，日志里有 `Report dataset 'expense.expenses' …` | 字段重名、权限码没登记等，后半句写明是哪一处 |
| 下拉里没有 | 漏了 `AddReportDataset`，或当前账号没有它要的权限码 |
| 有一列全是空的 | 字段名和返回的 JSON 属性名不一致，注意首字母小写 |
| 比列表页少很多行 | 两个日期都不填时只取最近 30 天 |

框架在调用 `QueryAsync` 前已核对权限和参数，并把日期换成起止时间，跨度超过 366 天会被拒绝。仓库里可以照抄的还有 `LoginLogReportDataset`（登录日志）和 `UserReportDataset`（用户，带字段脱敏）。

## 做一张报表

1. 打开「平台管理 › 报表开发 › 报表设计」，点「新增报表」。填报表编码（如 `expense-overview`，创建后不能改）和报表名称，「主体种类」选「看板」，「数据集」选「报销单」。
2. 点「设计」。把物料拖到网格上：指标卡的度量放 `amount`，就是报销总额；柱线图的维度放 `status`、度量放 `amount`，就是各状态的金额。
3. 看板用到别的数据集时，点「数据集」勾选。
4. 点「预览」看真实数据，保存后点「发布」。打开旁边的「报表中心」就能看到它；没发布的不会列出来。查看的人看到的总是最近发布的版本，草稿怎么改都不影响他们。
5. 发错了就打开「版本记录」，把之前那一版「恢复为草稿」，再发布一次。

四种主体按要看的东西选：

| 主体种类 | 适合 |
| --- | --- |
| 明细表 | 逐行列出数据 |
| 分组报表 | 按字段分组，每组带小计 |
| 交叉表 | 行、列各放一个维度，如「部门 × 月份」 |
| 看板 | 图表和指标卡，点一块筛选其他块，能上大屏 |

## 查看、导出和投屏

- **报表中心**按分类列出已发布的报表，没有数据集权限的不会列出。分类在字典「报表分类」里维护。「下载 Excel」导出屏幕上的结果，「全部数据交给导出中心」在后台导出全部明细。要给别人直接打开某一张，发 `/reporting/report-center?report=expense-overview`。
- **数据大屏**列出已发布的看板，可以全屏。在报表的编辑弹窗里填「刷新间隔」，大屏就按这个秒数自动取数。

能看报表的人需要两样权限：`reporting.reports.view`，以及报表用到的每个数据集自己的权限码。

## 自己汇总再返回

数据量大时，在数据库里汇总好再交给报表，比逐行取回快得多：

```csharp
public sealed record ExpenseStatusRow(string Status, decimal Amount);

public async ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
{
    var amounts = await rows.Query<SysExpense>(SideRows.SideOf(context))
        .GroupBy(e => e.Status)
        .Select(e => new { e.Status, Amount = SqlFunc.AggregateSum(e.Amount) })
        .ToListAsync(context.CancellationToken).ConfigureAwait(false);

    var items = amounts.Select(a => new ExpenseStatusRow(a.Status.ToString(), a.Amount)).ToList();
    return ReportDatasetRows.Of(items.Skip(query.Offset).Take(query.Limit), ExpenseJsonContext.Default.ExpenseStatusRow, items.Count);
}
```

这样写要自己限定当前一侧，也要自己套[数据权限](/advanced/data-permission)；返回的类型记得加进 `ExpenseJsonContext`。

::: warning 行数超过上限会报错，不会悄悄截断
一次取数最多 20000 行（`BasicApp:Reporting:MaxRows`）。截断的结果算出来的合计是错的，所以宁可报错。遇到时缩短时间范围，或改成上面的汇总写法。导出中心逐页取数，不受这个上限限制。
:::

## 平台做好的报表给所有租户用

平台新增报表时勾选「开放给租户」，租户就能在自己的报表中心里看到它，查出来的是租户自己的数据。租户想要不同的版式，用同一个报表编码新建一张，看到的就换成自己的。

## 相关

- 把几个数字放到登录后的首页：[工作台](/mastery/workbench)
- 导出中心怎么工作：[导入导出](/advanced/import-export)
