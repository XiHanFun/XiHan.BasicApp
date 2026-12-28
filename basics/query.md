来源：https://basicapp.docs.xihanfun.com/basics/query

# 仓储与查询

读写数据有两条路：按主键或简单条件用仓储 `IRepository`；分页列表、联表、统计写成查询类，放在 `Queries/` 里直接用 SqlSugar。两条路都自动限定当前租户、排除已删除的数据。

## 增删改查

每个实体都有自动生成的仓储，构造函数里注入 `IRepository<Widget, Guid>` 就能用：

```csharp
// 取一条：找不到是空，不是异常
if (!(await widgets.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var widget))
{
    return Error.NotFound(MyPackageErrors.WidgetNotFound, MyPackageMessages.WidgetNotFound, MessageArguments.Of(("id", request.Id)));
}

widget.Name = request.Name.Trim();
var updated = await widgets.UpdateAsync(widget, context.CancellationToken).ConfigureAwait(false);
return updated.IsFailure ? updated.Error! : WidgetResponse.From(widget);
```

新增用 `AddAsync`，删除用 `RemoveAsync`，一次多条用 `FindMapAsync`、`AddRangeAsync` 等。批量写入每行各有结果，用 `FirstFailure()` 取第一个失败：

```csharp
var added = (await widgets.AddRangeAsync(rows, context.CancellationToken).ConfigureAwait(false)).FirstFailure();
if (added.IsFailure)
{
    return added.Error!;
}
```

## 按条件查一条

```csharp
var code = request.Code.Trim();
if (!(await widgets.FirstAsync(w => w.Code == code, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var widget))
{
    return Error.NotFound(MyPackageErrors.WidgetNotFound, MyPackageMessages.WidgetNotFound, MessageArguments.Of(("code", code)));
}
```

只想知道有没有，用 `AnyAsync`；要数目，用 `CountAsync`，条件写法相同。条件里判断可空的日期或数字，写 `!w.DueAt.HasValue`，不写 `w.DueAt == null`。

::: warning ListAsync 最多只给 1000 行
多出来的不报错，只是读不到。行数会随用户、租户、单据增长的，一律用 `ListAllAsync` 读全；`ListAsync` 只用来取一个人、一张单名下的几条。
:::

## 按条件改一批、删一批

不用先读出来，一条语句改完，返回改了几行：

```csharp
var disabled = await widgets.UpdateWhereAsync(
    w => w.CategoryId == categoryId && w.Status == WidgetStatus.Active,
    set => set.Set(w => w.Status, WidgetStatus.Disabled),
    context.CancellationToken).ConfigureAwait(false);
```

- **只记次数或最近使用时间的**，传 `new UpdateWhereOptions { AsModification = false }`：不改修改时间，也不会让正在编辑这一行的人保存时报冲突。
- **`PurgeWhereAsync`** 按条件真正删掉，不进回收状态，用来清过期数据。
- **先读再改、又怕别人同时改的**（发号、扣减），用 `FindForUpdateAsync` 读：读到就锁住这一行，到这次请求的事务结束才放开。

## 分页列表

写成查询类，操作只转交请求。照 `XiHan.BasicApp.Settings/Queries/DictQueries.cs` 改最快，化简后是这样：

```csharp [Queries/WidgetQueries.cs]
public sealed class WidgetQueries(SqlSugarUnitOfWork unitOfWork)
{
    public async ValueTask<Result<PageResult<WidgetResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        // 起手固定这一句：当前租户、未删除两个条件已带上
        var query = await TenantScopedQuery.ForAsync<Widget>(unitOfWork.ConnectionFor(typeof(Widget)), context).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(w => w.Code.Contains(keyword) || w.Name.Contains(keyword));
        }

        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 用户没点列头时的缺省顺序；按 request.Sorts 排序的写法见 DictQueries.cs
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(w => w.CreatedAt, OrderByType.Desc);
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<WidgetResponse>(rows.Select(WidgetResponse.From).ToList(), total.Value, request.Page);
    }

    // 能筛什么在这里列清楚，没列的返回 400
    private static Result<ISugarQueryable<Widget>> Apply(ISugarQueryable<Widget> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            ("name", "contains") => Result.Success(query.Where(w => w.Name.Contains(value))),
            ("status", "eq") when FilterEnums.One<WidgetStatus>(value) is { } status => Result.Success(query.Where(w => w.Status == status)),
            _ => Error.Validation(MyPackageErrors.QueryUnsupported, MyPackageMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
```

最后在 `Feature` 里登记 `context.Services.AddScoped<WidgetQueries>()`，漏了启动就报 `Unable to resolve service`。

- **字段名**是响应里的小驼峰。日期用 `FilterTimes.Of(value)` 解析，下拉多选用 `FilterEnums.Of<T>(value)`。
- **`ToStablePageAsync`** 会在最后补上按主键排序，翻页时不会重复或漏行，自己不要再排主键。

## 列表里带出名称

小部件存的是 `CategoryId`，列表要显示分类名：先取一页，再把这一页的名称一次取回来：

```csharp
var found = await categories.FindMapAsync(rows.Select(w => w.CategoryId).ToList(), context.CancellationToken).ConfigureAwait(false);
// 组装响应时取 found.GetValueOrDefault(row.CategoryId)?.Name
```

人名同理，用 `IUserDirectory.FindAsync`。要按分类名筛选或排序时才联表：

```csharp
var client = unitOfWork.ConnectionFor(typeof(Widget));
var widgets = await TenantScopedQuery.ForAsync<Widget>(client, context).ConfigureAwait(false);
var categories = await TenantScopedQuery.ForAsync<WidgetCategory>(client, context).ConfigureAwait(false);

var rows = await widgets.LeftJoin(categories, (w, c) => w.CategoryId == c.Id)
    .OrderBy((w, c) => c.Name)
    .Select((w, c) => new WidgetRow { Id = w.Id, Name = w.Name, CategoryName = c.Name })
    .ToListAsync(context.CancellationToken).ConfigureAwait(false);
```

::: danger 联的每张表都要起手
写成 `LeftJoin<WidgetCategory>(…)`、`client.Queryable<T>()` 或 `SqlFunc.Subqueryable<T>()` 都不带条件，会带出别的租户和已删除的数据。
:::

- 联表后要分页，照 `InboxQueries.cs` 写：自己先按主键排，再调 `ToPageListAsync`，没排的话架构测试会拦。
- 租户表和平台表不要联：租户用独立库时，两张表不在一个库里。用上面分两次取的写法。

## 主单带明细

不要在循环里逐条查明细。取出这一页主单后，一次取回它们的全部明细再分组：

```csharp
var widgetIds = rows.Select(w => w.Id).ToList();
var query = await TenantScopedQuery.ForAsync<WidgetPart>(client, context).ConfigureAwait(false);
var parts = await query.Where(p => widgetIds.Contains(p.WidgetId)).OrderBy(p => p.LineNo)
    .ToListAsync(context.CancellationToken).ConfigureAwait(false);
var partsOf = parts.ToLookup(p => p.WidgetId); // partsOf[id]：没有明细时是空集合
```

明细表怎么建见[实体](/basics/entity)，主单和明细怎么一起保存见[事务与并发](/basics/transaction)。

## 树

一次取出全部，在内存里组树，真实例子是 `DepartmentTree.cs`：

```csharp
var query = await TenantScopedQuery.ForAsync<WidgetCategory>(client, context).ConfigureAwait(false);
var all = await query.OrderBy(c => c.Order).ToListAsync(context.CancellationToken).ConfigureAwait(false);
var known = all.Select(c => c.Id).ToHashSet();
// 上级已删除的当作顶层，否则它和下级都不会出现在树上
var byParent = all.ToLookup(c => c.ParentId is { } parent && known.Contains(parent) ? parent : Guid.Empty);

List<CategoryNode> Build(Guid parent) => byParent[parent].Select(c => new CategoryNode(c.Id, c.Name, Build(c.Id))).ToList();
return Build(Guid.Empty);
```

改上级时要拦住「移到自己的下级里」，否则这一枝会从树上消失。

## 写原生 SQL

按状态计数这类统计不用写 SQL，在起手的查询上接 `.GroupBy(w => w.Status).Select(w => new { w.Status, Count = SqlFunc.AggregateCount(w.Id) })`。

SqlSugar 写不出来时再用原生 SQL。租户和未删除的条件**每张表都要自己写**：

```csharp
var rows = await client.Ado.SqlQueryAsync<WidgetRow>(
    """
    select w.id as Id, w.name as Name, c.name as CategoryName
    from mypackage_widget w
    left join mypackage_widget_category c on c.id = w.category_id and c.tenant_id = w.tenant_id and c.is_deleted = @deleted
    where w.tenant_id = @tenantId and w.is_deleted = @deleted
    """,
    new { tenantId = context.GetSecurity().Tenant?.Id, deleted = false },
    context.CancellationToken).ConfigureAwait(false);
```

值一律走参数，不拼进字符串。列的别名要和属性同名，对不上的那一列是空的，不报错。

## 查出来不对时

| 现象 | 多半是 |
| --- | --- |
| 列表是空的，库里明明有 | 登录的是平台账号，而表是租户数据 |
| 能查到别的租户的数据 | 有一张表没从 `TenantScopedQuery` 起手；或实体是 `IOwnedByTenant`，还要加 `.OwnedByCurrentTenant(context)` |
| 搜 `abc` 找不到 `ABC` | PostgreSQL 的 `Contains` 区分大小写，编码这类字段存的时候就统一大小写 |
| 筛选返回 400 | 字段或运算符没写进 `Apply` |
| 查询里保存，返回 500 | `get`、`list` 和 `ReadOnly` 的操作不能写库 |

想看实际执行的 SQL，见[调试](/basics/debugging)；只看本部门或本人的数据，见[数据权限](/advanced/data-permission)。
