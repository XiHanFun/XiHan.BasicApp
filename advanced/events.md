来源：https://basicapp.docs.xihanfun.com/advanced/events

# 事件与后台任务

保存成功后要通知另一个模块，就发一个领域事件：它和业务数据在同一个事务里保存，提交之后再送给处理方。发的一方不用知道谁在听，处理得慢或失败也不影响这次请求。

## 发一个事件，在另一处处理

以「订单发货后生成账单」为例。仓库里照着抄的例子：用户加进部门时 `Organization` 发出 `MembershipChanged`，`Chat` 的 `MembershipChangedHandler.cs` 收到后把人拉进部门群。

示例省略了 XML 注释，落地时要补上，否则编译报 `CS1591`。先定义事件，它是一个实现 `IDomainEvent` 的 record，主题写成 `basicapp.<包>.<事件>`：

```csharp [OrderShipped.cs]
public sealed record OrderShipped(Guid OrderId, DateTimeOffset OccurredAt) : IDomainEvent
{
    public const string Topic = "basicapp.mypackage.order-shipped";
}
```

实体继承 `AppAggregateRoot`（租户数据用 `TenantScopedAggregateRoot`），在方法里记下事件：

```csharp
public void Ship(DateTimeOffset at)
{
    Status = OrderStatus.Shipped;
    Raise(new OrderShipped(Id, at));
}
```

操作里照常改完保存，提交时框架自动把事件发出去：

```csharp
order.Ship(clock.GetUtcNow());
var updated = await orders.UpdateAsync(order, context.CancellationToken).ConfigureAwait(false);
```

处理方实现 `IMessageHandler`。它在新的作用域和事务里运行，带着事件发生时的租户，可以直接注入仓储读写：

```csharp
public sealed class OrderShippedHandler(BillingService billing) : IMessageHandler
{
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        var shipped = JsonSerializer.Deserialize(delivery.Envelope.Data.Span, MyPackageJsonContext.Default.OrderShipped)!;
        // 已经有这张订单的账单就直接返回成功
        return await billing.CreateForOrderAsync(shipped.OrderId, context.CancellationToken).ConfigureAwait(false);
    }
}
```

最后在 `<包>Feature.Configure` 里登记两边，并给包的 JSON 上下文加上 `[JsonSerializable(typeof(OrderShipped))]`：

```csharp
context.Services.AddDomainEvent(OrderShipped.Topic, OrderShipped.Topic, MyPackageJsonContext.Default.OrderShipped, static e => e.OrderId.ToString());
context.Services.AddMessageHandler<OrderShippedHandler>(OrderShipped.Topic);
```

处理方在另一个包里时，把事件 record 放进 `Contracts` 包，主题放进 `Topics`，两个包都能用。

## 处理器没有反应

重启后发一次货，一两秒后账单就该出现。没有的话对着现象查：

| 看到的 | 原因 |
| --- | --- |
| 发货直接失败，400 `MESSAGING_VALIDATION_003`，提示「领域事件 … 未登记」 | 漏了 `AddDomainEvent`，这次发货已经整个回滚 |
| 发货成功，处理器里的断点不进，也没有报错 | 漏了 `AddMessageHandler`，或两边主题不一致；没人订阅的事件会直接丢掉 |
| 同上，但两边都登记了 | 数据不是经 `IRepository` 写的。直接用 SqlSugar 更新、在自己开的 `StoreScope` 里写，都不会发事件 |
| 后端日志里有 `was dead-lettered after attempt 3 failed` | 处理器一直失败，冒号后面就是错误码 |

## 写处理器要注意什么

- **同一条消息可能来两次。** 按业务状态判断做没做过，例如先查账单存不存在，重复执行也只有一个结果。
- **失败会重试。** 返回失败或抛异常都算，缺省一共投递 3 次（`XiHan:Messaging:MaxAttempts`），还不行就进死信，不再自动处理。不值得重试的情况返回 `Result.Success()`。
- **不同消息不保证先后。** 以处理时库里的数据为准，不要依赖「先收到 A 再收到 B」。
- **多个实例只有一个处理。** 要让每个实例都收到（如刷新各自内存里的东西），登记时传 `SubscriptionMode.Broadcast`。

必须和主流程一起成功或一起失败的事，不要用事件，直接在同一个操作里调用。

## 选消息代理

事件先写进发件箱表，后台每秒取出来交给消息代理，再由代理送到处理器。发不出去会隔一段时间重试，最多 10 次。

| 代理 | 怎么启用 | 适合 |
| --- | --- | --- |
| 进程内（缺省） | 不用配置 | 开发、单实例；进程退出时内存里还没处理的会丢 |
| RabbitMQ | 配 `queue` 绑定 | 多实例，或不能丢消息 |
| Redis Streams | 配 `queue` 绑定，类型写 `cache:distributed` | 已经有 Redis，不想再装 RabbitMQ |

```bash
export XiHan__Bindings__queue__type='queue'
export XiHan__Bindings__queue__value='amqp://<用户>:<密码>@127.0.0.1:5672'
```

两种只能配一个，配了却连不上时启动失败。业务代码不用改。发件箱积压太多或有死信时，健康检查项 `messaging.outbox.backlog` 会报降级。

## 让外部系统也能订阅

公开事件可以被 [Webhook](/advanced/webhook) 推给第三方，也可以被[插件](/mastery/plugins)订阅。自带的有新建用户、账号状态变化、部门归属变化、开通租户、审批结束，以及待办的到达、办理、退回、转办等。

把自己的事件公开出去：

1. 事件 record 放进 `Contracts`，主题加到 `Topics`，并在 `PublicEventsJsonContext` 上登记它的序列化。
2. 在 `PublicEvents.All` 加一项，写上主题、包名、显示名的消息键和英文说明；显示名要在本包的 10 个区域文件里都有。
3. 在本包的 `Configure` 里调 `context.Services.AddPublicEvent(Topics.…)`。
4. 重新[导出契约](/basics/contract)，`events.json` 随之更新。

事件里只放 ID 和必要的字段，它会发到系统外面。

## 写一个一直运行的后台循环

要持续做的事（如盯着一个外部队列）写成 `BackgroundService`，用 `context.Services.AddHostedService<OrderSyncLoop>()` 登记：

```csharp
public sealed partial class OrderSyncLoop(ITenantScopeRunner runner, ILogger<OrderSyncLoop> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            // 每一轮新开作用域与事务，经管道执行；失败回滚，下一轮再来
            var outcome = await runner.RunAsync(
                TenantIds.Platform,
                ctx => ctx.Services.GetRequiredService<OrderSync>().RunOnceAsync(ctx),
                stoppingToken).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                LogRoundFailed(logger, outcome.Error!.Code);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Order sync failed: {Code}.")]
    private static partial void LogRoundFailed(ILogger logger, string code);
}
```

循环在每个实例上都会跑。到点执行一次、或整个集群只能跑一份的，写成[定时任务](/advanced/scheduling)。

## 相关

- 按计划执行、失败重试、看运行历史：[定时任务](/advanced/scheduling)
- 把事件推给第三方系统：[Webhook](/advanced/webhook)
- 多实例还要配什么：[多实例集群](/engineering/cluster)
