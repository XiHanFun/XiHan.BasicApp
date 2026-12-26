来源：https://basicapp.docs.xihanfun.com/basics/transaction

# 事务与并发

写操作自动带事务，不用自己开。这篇讲什么时候提交和回滚、主单和明细怎么一起保存、两个人同时改一条数据怎么办、用户连点两下怎么办。

## 事务自动开关

操作返回成功就提交，返回失败或抛异常就回滚：

```csharp
public async ValueTask<Result<WidgetResponse>> HandleAsync(CreateWidgetRequest request, InvocationContext context)
{
    var added = await widgets.AddAsync(widget, context.CancellationToken).ConfigureAwait(false);
    if (added.IsFailure)
    {
        return added.Error!;
    }

    var logged = await logs.AddAsync(log, context.CancellationToken).ConfigureAwait(false);

    // 这里返回失败，上面已经写进去的 widget 也一起回滚
    return logged.IsFailure ? logged.Error! : WidgetResponse.From(widget);
}
```

- 保存的结果必须往上交。忽略它继续往下走，遇到「已被别人改过」这类失败，就会对用户报成功而数据没存上。
- `get`、`list` 和标了 `ReadOnly` 的操作不开写事务，在里面保存会得到 500 `PERSISTENCE_UNEXPECTED_001`。
- 直接用 SqlSugar 客户端写数据时，先调 `await unitOfWork.EnsureTransactionAsync(context.CancellationToken)`，否则这次写入不在事务里。

## 一次保存主单和明细

写在同一个操作里就在同一个事务里，要么都存上，要么都不存。明细表怎么建见[实体](/basics/entity)：

```csharp
// 请求里带着明细，每一行的注解也会校验，不通过时错误里写着 parts[0].quantity
public sealed record WidgetPartInput(
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Range(1, 9999)] int Quantity);

// 操作里：先存主单，再把它的主键填进明细
var added = await widgets.AddAsync(widget, context.CancellationToken).ConfigureAwait(false);
if (added.IsFailure)
{
    return added.Error!;
}

var rows = request.Parts.Select((p, index) => new WidgetPart
{
    Id = ids.NewId(),
    WidgetId = widget.Id,
    LineNo = index + 1,
    Name = p.Name.Trim(),
    Quantity = p.Quantity,
}).ToList();

// 批量写入每行一个结果，有一行失败就整单失败
foreach (var outcome in await parts.AddRangeAsync(rows, context.CancellationToken).ConfigureAwait(false))
{
    if (outcome.IsFailure)
    {
        return outcome.Error!;
    }
}
```

- **修改**：最省事的是整组替换，先 `RemoveRangeAsync` 删旧明细，再 `AddRangeAsync` 写新的。顺序反了会撞上旧行的唯一索引，得到 `PERSISTENCE_CONFLICT_003`。照 `ConstraintRuleService.cs` 的 `ReplaceItemsAsync` 写。
- **只改了明细也要更新一次主单**，主单的并发戳才会变，别人同时在改时才拦得住。
- **删除**：删主单不会自动删明细，自己先删明细再删主单，或者有明细时不让删。

## 提交之后才做的事

发推送、删缓存如果在提交之前就做了，回滚时收不回来。下面几种已经处理好了，在操作里直接调即可：

| 要做的事 | 用什么 |
| --- | --- |
| 删缓存 | `CacheInvalidation.RemoveAsync`，见[缓存](/advanced/caching) |
| 给浏览器推消息 | `IRealtimePush.SendAsync`，提交后发出，回滚就不发 |
| 触发别的功能、调外部系统 | 发事件，和数据一起提交，见[事件](/advanced/events) |

::: warning 不要在操作里直接调外部接口再保存
对方已经扣了款，你这边保存失败回滚，两边就对不上了。先存下来、发一个事件，由事件处理去调用，失败会自动重试。
:::

## 失败了也要存下来的

操作失败会回滚全部写入。登录失败计数这类「正因为失败才要记」的数据，用 `StoreScope` 单独开一个事务，不受外面影响。真实例子是 `LoginAttempts.cs`：

```csharp
var written = await StoreScope.WriteAsync(scopes, async (services, ct) =>
{
    // 在自己的作用域里重新取仓储，不要用外面注入的那个
    var widgets = services.GetRequiredService<IRepository<Widget, Guid>>();
    if (!(await widgets.FindAsync(id, ct).ConfigureAwait(false)).TryGetValue(out var widget))
    {
        return Result.Success();
    }

    widget.FailedCount++;
    return await widgets.UpdateAsync(widget, ct).ConfigureAwait(false);
}, context.CancellationToken).ConfigureAwait(false);
written.ThrowIfFailure();
```

`scopes` 是注入的 `IServiceScopeFactory`。只读的用 `ReadAsync`，写完马上要读到的用 `ReadPrimaryAsync`。

## 两个人同时改同一条

甲打开编辑框，乙先保存了，甲再保存就会盖掉乙的修改。想拦住它，把并发戳随数据带给前端，保存时交回来：

```csharp
// 响应里带上
public sealed record WidgetResponse(Guid Id, string Name, string ConcurrencyStamp);

// 修改请求里要求交回
public sealed record UpdateWidgetRequest(
    Guid Id,
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp);

// 操作里：用前端交回的值覆盖，再保存
widget.ConcurrencyStamp = request.ConcurrencyStamp;
var updated = await widgets.UpdateAsync(widget, context.CancellationToken).ConfigureAwait(false);
```

期间被别人改过，`UpdateAsync` 返回 `PERSISTENCE_CONFLICT_001`，用户看到冲突提示，刷新后重新改。每次保存都会换一个新的戳，`ConcurrencyStamp` 由基类提供，不用自己生成。完整例子看打印模板的 `UpdatePrintTemplate`。

不带并发戳也能保存，结果是后保存的覆盖先保存的。字典这种很少同时改的数据就没有带。

## 同时新建两条一样的

先查有没有、再新增，两个请求可能同时查到「没有」。最后一道防线是唯一索引，后到的那个得到 `PERSISTENCE_CONFLICT_003`，写法见[实体](/basics/entity)。

唯一索引表达不了的规则，如「同一间会议室的时间不能重叠」，用事务锁让它们排队：

```csharp
// 同一个 key 的调用逐个往下走，事务结束时自动释放
await TransactionLocks.AcquireAsync(unitOfWork, typeof(Widget), $"room:{roomId}", context.CancellationToken).ConfigureAwait(false);
```

它只在 PostgreSQL 上加锁，用别的数据库时不会等待，不能当作唯一的保证。

## 重复提交

用户连点两下，或网络重试，同一个请求会到两次。前端的保存按钮在提交中会变成加载状态，挡住大部分；调用方要确保只执行一次，就在请求头里带一个幂等键：

```http
POST /api/widgets
baggage: xihan.idempotency-key=3f0c9a52-order-1001
```

- 同一个人用同一个键再调一次，不会重复执行，直接得到第一次的结果，24 小时内有效。
- 第一次还没处理完，第二次得到 409 `CACHING_CONFLICT_002`，稍后再试。
- 第一次返回失败也会记住，改了内容再提交要换一个新的键；抛异常的不算，可以用原来的键重试。

不带这个头就不去重。跑多个实例时要配 Redis，各实例才认得同一个键。保留多久由 `XiHan:Caching:Idempotency:TimeToLiveSeconds` 决定。

## 相关

- 冲突和其他失败怎么显示给用户：[错误处理](/basics/error)
- 请求从进来到提交经过哪些步骤：[操作管道](/mastery/pipeline)
