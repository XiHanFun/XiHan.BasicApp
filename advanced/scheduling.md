来源：https://basicapp.docs.xihanfun.com/advanced/scheduling

# 定时任务

每天凌晨对账、每小时清理、到点发提醒，这类按时间自动做的事写成一个作业。登记一次就按计划运行，部署多个实例也只跑一份，运行记录和手动执行都在「任务调度」页面里。

## 写一个作业

照着 `backend/src/XiHan.BasicApp.OpenPlatform/Jobs/OAuthCleanupJob.cs` 写，它最短。实现 `IJob`，把作业名和计划写成常量；作业在自己的作用域和事务里运行，直接注入服务或仓储就能用：

```csharp [Jobs/RateSyncJob.cs]
public sealed class RateSyncJob(RateService rates) : IJob
{
    public const string Name = "mypackage.rates.sync";

    // 每天 03:00 运行
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("0 3 * * *", "Asia/Shanghai");

    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
        => await rates.SyncAsync(context.CancellationToken).ConfigureAwait(false);
}
```

在 `<包>Feature.Configure` 里登记：

```csharp
context.Services.AddJob<RateSyncJob>(new JobName(RateSyncJob.Name), RateSyncJob.Schedule);
```

重启后端，打开「平台管理 › 系统服务 › 任务调度」，列表里有它了。不用等到凌晨：在这一行点「立即执行」，再打开「执行日志」，看到「执行成功」就是通了。返回失败或抛异常会回滚，执行日志里写着错误码。

| 看到的 | 原因 |
| --- | --- |
| 列表里没有它 | 漏了 `AddJob`，或后端没重启 |
| 启动报 `Job name '…' is invalid` | 名字用了大写、空格等不允许的字符 |
| 写的 3 点，却在上午 11 点跑 | 没写时区，按 UTC 算了 |
| 执行成功，但一条数据也没处理 | 作业在平台一侧，看不到租户的数据，见下面「处理每个租户的数据」 |

作业名用小写字母、数字、点、连字符和下划线，第一段会显示成任务分组。页面上的名称和说明写在包的语言文件里，键是 `jobs.<作业名>.title` 和 `jobs.<作业名>.description`，作业名里的连字符换成下划线。

## 换一种计划

| 写法 | 意思 |
| --- | --- |
| `JobSchedule.FromCron("*/10 * * * *")` | 每 10 分钟；不写时区按 UTC |
| `JobSchedule.FromCron("0 0 9 * * MON-FRI", "Asia/Shanghai")` | 6 段写法，第一段是秒：工作日 9:00 |
| `JobSchedule.Every(TimeSpan.FromMinutes(5))` | 每隔 5 分钟 |
| `JobSchedule.Manual` | 只在页面或代码里触发 |

周按 0 和 7 都是周日、1 是周一；月末写 `L`，如 `0 2 L * *`。

服务停着的时候错过了时间，恢复后会马上补跑一次，再按计划继续。

## 失败后重试、限制时长

要设置这些时，用 `JobDefinition` 登记：

```csharp
context.Services.AddJob<RateSyncJob>(new JobDefinition(new JobName(RateSyncJob.Name), RateSyncJob.Schedule, typeof(RateSyncJob))
{
    Retry = JobRetryPolicy.Fixed(3, TimeSpan.FromMinutes(1)),   // 失败后隔 1 分钟再试，最多 3 次
    Timeout = TimeSpan.FromMinutes(10),                         // 超过 10 分钟算失败
});
```

不写 `Retry` 就不重试，等下一次计划。上一次还没跑完时，下一次会等它结束，不会同时跑两份。

作业最终失败，会给平台的 `admin` 角色发站内信，邮件可用时一并发邮件。收件角色、多久内不重复告警由参数 `maintenance.job-alert` 决定，在「参数配置」里改。

## 处理每个租户的数据

作业在平台一侧运行，直接查租户的表什么也查不到。先列出启用的租户，再逐个进去处理：

```csharp
public sealed partial class OrderCloseJob(ITenantStore tenants, TenantSides sides, ITenantScopeRunner runner, ILogger<OrderCloseJob> logger) : IJob
{
    public const string Name = "mypackage.orders.close";

    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        var listed = await tenants.ListAllAsync(context.CancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var all))
        {
            return listed.Error!;
        }

        var failures = new SweepFailures();
        foreach (var tenant in all.Where(static t => t.IsEnabled && !TenantSchemas.IsPending(t)))
        {
            // 每个租户一个独立事务，一家失败不影响别家
            var closed = await runner.RunAsync(
                tenant.Id,
                async ctx => await ctx.Services.GetRequiredService<OrderService>().CloseOverdueAsync(ctx.CancellationToken).ConfigureAwait(false),
                context.CancellationToken).ConfigureAwait(false);
            if (closed.IsFailure)
            {
                failures.Add(tenant.Id, closed.Error!);
                LogTenantFailed(logger, tenant.Id, closed.Error!.Code);
            }
        }

        // 有一家失败，这次运行就记为失败，失败原因里写明是哪家、为什么
        return await sides.OutcomeAsync(Name, failures, context.CancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closing overdue orders failed for tenant '{TenantId}': {Code}.")]
    private static partial void LogTenantFailed(ILogger logger, string tenantId, string code);
}
```

失败后，「执行日志」的详情和告警的站内信里直接看得到原因，最多列 5 处，其余只写还有几处：

```text
后台作业 'mypackage.orders.close' 有 2 处没有处理成功：
示例公司 (demo)：[ORDERS_CONFLICT_003] 订单已经关闭
华东分部 (east)：ArgumentNullException: Value cannot be null. (Parameter 'value')
```

抛出异常的要看堆栈，登录那个租户，在「平台管理 › 系统日志 › 异常日志」里按时间找。

`ITenantScopeRunner` 相当于该租户的一次正常调用：领域事件照常派发，停用的租户、独立库还没初始化的租户进不去，所以先过滤掉。

清理日志、删过期文件这类租户停用后也要做的事，用 `TenantSides` 列出各侧，再用 `StoreScope.InSideAsync` 进去，写法见 `TemporaryFilePurgeJob`。这种方式不派发领域事件，抛出的异常也不进「异常日志」，堆栈在服务日志里。

## 从代码里触发，带上参数

耗时的操作可以交给作业做，请求马上返回。注入 `IJobScheduler`，把参数放进 `JsonObject`：

```csharp
var queued = await scheduler.EnqueueAsync(
    new JobName(RateSyncJob.Name),
    new JsonObject { ["currency"] = "USD" },
    context.CancellationToken).ConfigureAwait(false);
```

作业里从 `run.Data` 取：

```csharp
var currency = run.Data?["currency"]?.GetValue<string>();
```

`EnqueueAsync` 由任意一个实例执行，不等结果。

::: warning 入队不跟着当前事务
`EnqueueAsync` 立刻生效，作业可能在当前操作提交之前就开始跑，查不到刚写的数据。作业要用这次写入的数据时，改为[发一个领域事件](/advanced/events)，它在提交之后才送达。
:::

## 在页面上调整

「任务调度」页可以立即执行、启用停用、看每次的执行日志，也能修改计划。改过的计划重启后仍然有效，点「恢复代码计划」回到代码里的写法。

页面上还能新建作业：选一个代码里登记过的任务类型，或者用内置的「HTTP 调用」，按计划请求一个地址，返回 2xx 算成功。地址缺省只能是公网；要调内网，在 `XiHan:Security:Outbound` 里放行。

## 部署多个实例时

调度信息存在数据库里，同一个触发只会被一个实例抢到，不用额外配置。

想让某些实例只处理请求、不跑作业，给它们的 `XiHan:Hosting:Roles` 去掉 `worker`。至少留一个带 `worker` 的实例，否则作业没有人跑。

想让每个实例都各跑一份（如刷新本机缓存），登记时写 `RunOnEveryInstance = true`。

## 相关

- [事件与后台任务](/advanced/events)：提交后再处理的事，以及常驻的后台循环
- [参数、字典与编号](/advanced/settings)：把保留天数、开关做成能在页面上改的参数
- [多实例集群](/engineering/cluster)：各实例怎么分工
