来源：https://basicapp.docs.xihanfun.com/backend/scheduling

# 定时任务

本页讲作业怎么登记、在多实例里怎么只跑一次、内建了哪些作业，以及运行时怎么暂停、改计划、立即执行。适合写后台清理逻辑的后端开发者，以及要调整计划、排查作业失败的运维人员。

作业的定义、触发器、运行记录、节点与领导租约全部由框架 `Scheduling.Database` 管理，参数在配置节 `XiHan:Scheduling`；BasicApp 的 Maintenance 包只提供管理面（「平台管理 › 系统服务 › 任务调度」，`/maintenance/jobs`）。

## 概念

### 作业、触发器与运行

| 名词 | 是什么 |
| --- | --- |
| 作业（Job） | 一个实现 `IJob` 的类加一个作业名（如 `files.uploads.expire`）。作业名首段即分组 |
| 作业类型 | 作业类在框架里的登记键（类型全名）。运行时新建的作业只能引用已登记的类型 |
| 触发器（Trigger） | 决定什么时候跑：计划触发器（cron、固定间隔、一次性）、立即执行时排进的一次性触发器、故障恢复的触发器 |
| 运行（Run） | 一次执行的记录：怎么触发的、第几次尝试、在哪个节点、耗时、结果与错误码 |

每次运行在新的作用域、新的调用上下文里经完整的内核管道执行；作业返回失败结果或抛出异常都算失败。取消与执行时限都在 `InvocationContext.CancellationToken` 上，`RunAsync` 不另传取消令牌。

### 多实例里怎么只跑一次

<PlatformJobLeaderDiagram />

`Scheduling.Database` 把作业、触发器、运行历史、节点与领导租约存在应用的关系库里（`job_entity`、`trigger_entity`、`job_run_entity`、`scheduler_node_entity`、`scheduler_lease_entity` 五张框架表），所有实例共用：

- **抢占触发器**：每个节点按 `PollIntervalSeconds`（缺省 1 秒）轮询，把到期的触发器标上自己的节点 ID 再执行；同一条触发器只有一个节点抢得到，所以按计划的触发在整个集群里只跑一次。
- **领导租约**：节点们争一份领导租约（资源 `scheduling.jobs`，存活 `LeaseTimeToLiveSeconds` 缺省 30 秒，持有者每个周期续约）。领导者不独占执行，它多做的是维护：心跳超过 `NodeTimeoutSeconds`（缺省 90 秒）的节点判为失联，把它们运行中的作业按定义恢复；按 `HistoryRetentionDays`（缺省 7 天）清运行历史。领导者挂了，租约过期后别的节点接手。
- **并发阻塞**：作业缺省不允许重叠（`AllowConcurrent` 为假），整个集群同一时刻最多一次运行；按计划的下一次触发被阻塞到上一次结束，手动触发返回 `SCHEDULING_CONFLICT_001`。
- **misfire**：停机、暂停或节点失联让触发器的到期时刻落后当前时刻超过 `MisfireThresholdSeconds`（缺省 60 秒）时，缺省策略是立即补跑一次，再从现在推算下一次；不会把停机期间错过的每一次都补齐。

这套做法的好处是不需要额外的调度服务，加实例即加执行能力；代价是所有节点都在轮询同一个库，作业很多、周期很短时库的压力随实例数上升。概念层面的集群取舍见[集群与水平扩展](/concepts/cluster)，多实例的部署配置（节点 ID、节点角色）见[多实例集群](/deployment/cluster)。

### 代码登记与运行时登记

| 来源 | 登记方式 | 能否删除 | 适合 |
| --- | --- | --- | --- |
| 代码登记 | 包的 `Configure` 里 `context.Services.AddJob<TJob>(new JobName(名称), 计划)` | 不能；可暂停、改计划、恢复代码定义 | 系统必须有的维护工作：保留清理、过期处理 |
| 运行时登记 | `jobs.create` 按已登记的作业类型新建 | 能（`jobs.delete`） | 同一类工作要按不同参数、不同计划跑多份，由运营在界面上配 |

代码登记的作业每次启动按代码定义写进库里；在界面上改过计划的标为 `Overridden`，重启后代码定义没变就保留这次修改，要改回去用 `jobs.restore`。

## 快速开始

写一个作业：实现 `IJob`，返回 `Result`。

```csharp
public sealed partial class MyCleanupJob(TenantSides sides, IServiceScopeFactory scopes, ILogger<MyCleanupJob> logger) : IJob
{
    public const string Name = "mypackage.cleanup";
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("0 4 * * *");

    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        var cancellationToken = context.CancellationToken;   // 取消与执行时限都在这里
        // … 失败返回 Error，运行历史里记为失败
        return Result.Success();
    }
}
```

在 `<包>Feature.Configure` 里登记：

```csharp
context.Services.AddJob<MyCleanupJob>(new JobName(MyCleanupJob.Name), MyCleanupJob.Schedule);
```

再给作业名补 10 种区域的显示名与说明：`jobs.<作业名>.title` / `.description`（作业名里的 `-` 换 `_`，如 `jobs.openplatform.oauth_cleanup.title`）。重启后作业出现在任务调度页。

## 计划写法

| 写法 | 例子 | 说明 |
| --- | --- | --- |
| Cron 5 段 | `0 3 * * *` | 分 时 日 月 周，秒视为 0 |
| Cron 6 段 | `0 0/15 * * * ?` | 秒 分 时 日 月 周 |
| Cron 7 段 | `0 0 3 1 1 ? 2030` | 再加年（1970 到 2099） |
| 文本写法 | `cron 0 3 * * *`、`every 00:05:00`、`once …`、`manual` | 固定间隔、一次性与只手动触发 |

Cron 支持 `*`、列表、范围、步长，日段的 `L`、`L-n`、`nW`、`LW`，周段的 `nL`、`n#k`，月与周可写英文缩写。**周按 Unix 约定**：0 与 7 都是周日、1 是周一（与 Quartz 的 1 = 周日不同）。日与周同时限定时任一匹配即可。

计划缺省按 UTC 计算；新建与改计划时可另给时区（如 `Asia/Shanghai`），按那个时区的墙上时间匹配，夏令时跳过的时刻不触发、重复的时刻只取第一次。内建作业的计划都按 UTC 写。

`jobs.validate-schedule` 只校验并列出接下来的运行时间、不改作业，前端的 Cron 构建器与预览用它；写错即 `MAINTENANCE_VALIDATION_002`。

## 内建作业 {#内建作业}

| 作业 | 计划（UTC） | 作用 |
| --- | --- | --- |
| `auditing.retention` | `0 3 * * *`（`BasicApp:Auditing:RetentionCron`） | 按平台参数 `auditing.retention-days`（为空即 `BasicApp:Auditing:DefaultRetentionDays`，缺省 180 天）逐批删除平台与各租户的过期日志，再清操作审计表；见[日志审计](./logging) |
| `openplatform.oauth-cleanup` | `30 3 * * *` | 物理删除过期一天的授权码与过期七天的令牌 |
| `openplatform.inbound-webhooks.cleanup` | `45 3 * * *` | 按参数 `openplatform.inbound-webhooks.retention-days`（缺省 30 天）删除更早的入站 Webhook 报文 |
| `openplatform.webhook-deliveries.cleanup` | `15 4 * * *` | 按参数 `openplatform.webhook-deliveries.retention-days`（缺省 30 天）删除更早入队、已经结束的出站 Webhook 投递记录（还在等待的不动） |
| `notification.broadcasts.deliver` | `*/5 * * * *` | 把平台群发逐家投进租户、撤回已删的群发：每批 50 家经 `ITenantScopeRunner` 以租户身份写入或删除副本，投不进的记下原因；发布、重投与删除提交后另立即排一次，见[消息通知](./messaging#群发到租户) |
| `notification.broadcasts.stats` | `*/10 * * * *` | 从各租户数 30 天内送达的群发的接收、已读与确认人数，写回平台的投递记录 |
| `notification.messages.cleanup` | `30 3 * * *` | 按参数 `notification.retention-days`（缺省 180 天）删除已结束（已发送、失败、已取消）的邮件、短信与机器人消息记录和 Telegram 出站审计，再在平台与各租户删系统投递的站内通知连同收件箱条目；排队中与发送中的不动，管理员发的通知公告不删 |
| `files.uploads.expire` | `15 * * * *` | 把过了时限的分片上传记为过期，放弃存储上的分片 |
| `files.temporary.purge` | `45 * * * *` | 删除过了到期时间的临时文件（代码生成的产物包、导出与导入的结果）：平台与各租户逐批（每批 100 条、一侧一次至多 20 批）删记录，存储里不再被引用的对象一起删 |
| `tenancy.tenants.expire` | `*/5 * * * *` | 把过了到期时间、仍生效的租户标为到期并停用目录记录（到期时间一过登录即被拒，不等作业） |
| `tenancy.tenants.remind` | `0 * * * *` | 按平台参数 `tenancy.expiry-reminder` 在到期前提醒生效租户的管理员，并按参数抄送平台运营；同一个到期时间的每个提醒点只发一次，见[多租户 SaaS](./multi-tenancy#到期提醒) |
| `chat.messages.cleanup` | `0 4 * * *` | Chat 模块开着才有：按平台参数 `chat.policy` 的保留天数（缺省 365 天）删过期消息、表情回应、通话记录与不再使用的附件；不删会话与成员 |
| `chat.calls.sweep` | `*/5 * * * *` | Chat 模块开着才有：收尾没人管的通话（响铃过点记未接听、发起人离线的取消、人不够时以中断结束） |
| `workflow.receipts.cleanup` | `30 4 * * *` | Workflow 模块开着才有：删 90 天前的工作流事件回执 |

保留类作业的天数参数不合法时作业直接失败，不按错误的保留期删数据。

## 管理操作（平台侧）

作业只在平台一侧管理，下面的操作都只在平台侧可用：

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `jobs.list` / `get` / `types` / `validate-schedule` | `maintenance.jobs.read` | 列表含代码与运行时作业，可按类型筛选 |
| `jobs.create` | `maintenance.jobs.create` | 新建运行时作业：类型须已登记（否则 `MAINTENANCE_CONFLICT_001`），参数须是 JSON 对象（`MAINTENANCE_VALIDATION_005`），作业名不合规 `MAINTENANCE_VALIDATION_004`，重名 `MAINTENANCE_CONFLICT_003`；计划写 `manual` 即没有触发器，只能立即执行。类型是 `http-call` 时参数另按[HTTP 调用作业](#http-调用作业)校验 |
| `jobs.delete` | `maintenance.jobs.delete` | 只删运行时作业，连同触发器与等待中的运行；代码登记的逐项给 `MAINTENANCE_CONFLICT_004` |
| `jobs.pause` / `resume` | `maintenance.jobs.update` | 批量；暂停后不再按计划触发，正在运行的不受影响，立即执行仍可；代码登记的作业重启后仍是暂停的 |
| `jobs.trigger` | `maintenance.jobs.trigger` | 排进一个一次性的手动触发器，由任一节点执行，不等结果，返回触发器名 |
| `jobs.reschedule` | `maintenance.jobs.reschedule` | 换计划，重试与时限按请求整体替换；作业只能有一个计划触发器（立即执行、故障恢复与失败重试排进的临时触发器不算，多个即 `MAINTENANCE_CONFLICT_002`），暂停状态保留 |
| `jobs.restore` | `maintenance.jobs.reschedule` | 丢弃运行时改过的计划，按代码定义重新登记，暂停状态保留；没有代码定义的逐项 `SCHEDULING_NOTFOUND_005` |
| `job-runs.list` | `maintenance.job-runs.read` | 运行历史，按计划时间倒序；可按作业、状态、触发方式、计划时间、是否失败、触发器名与节点筛选 |

### 重试与时限

`jobs.create` 与 `jobs.reschedule` 都可设：

| 字段 | 含义 |
| --- | --- |
| `timeoutSeconds` | 单次执行的时限，超过即取消并记失败（`SCHEDULING_TIMEOUT_001`）；不填不限，上限 30 天 |
| `maxRetries` | 失败后最多重试几次；不填不重试 |
| `retryDelaySeconds` | 第一次重试前等几秒（缺省 60） |
| `retryBackoff` | `Fixed` 每次相同，或 `Exponential` 指数退避 |
| `retryMaxDelaySeconds` | 指数退避的等待上限 |
| `allowConcurrent` | 是否允许上一次没跑完时再跑（只在 `jobs.create`） |

代码登记的作业写在框架 `JobDefinition` 的 `Timeout` 与 `Retry` 上。运行历史里重试的那次 `attempt` 大于 1，`retryOf` 指向它重试的首次运行。

## HTTP 调用作业

内建的作业类型 `http-call`：按计划向一个地址发一次 HTTP 请求，返回 2xx 即成功。适合定时触发外部系统的接口（日报推送、对账、缓存预热），不用为每个回调写代码。前端新建作业选这个类型时，参数换成地址、方法、请求头与请求体几个字段。

参数（作业参数的 JSON 对象）：

| 项 | 说明 |
| --- | --- |
| `url` | 必填，http 或 https 的完整地址，不带用户名与密码，最长 2048 |
| `method` | `GET`、`POST`、`PUT`、`PATCH`、`DELETE`、`HEAD`，缺省 `GET` |
| `headers` | 明文请求头，对象的键是头名、值是字符串 |
| `secretHeaders` | 密钥请求头：新建时逐个经 `ISecretProtector` 加密后存储，运行时才解开；作业的各个操作都不回显参数 |
| `body` | 请求体文本，`GET` 与 `HEAD` 不能带；内容类型取 `headers` 里的 `Content-Type`，没写即 `application/json; charset=utf-8`。请求体不加密，密钥放请求头 |
| `timeoutSeconds` | 等响应的秒数，1–300，缺省 30；与作业的执行时限（`timeoutSeconds` 字段）各管各的 |

认不出的项、同名请求头（不分大小写，跨两组）、`Host` / `Content-Length` / `Transfer-Encoding` 与换行都算不合规，`jobs.create` 报 `MAINTENANCE_VALIDATION_008` 并带出是哪一项。

```json
{
  "url": "https://partner.example.com/hooks/daily",
  "method": "POST",
  "headers": { "X-Source": "basicapp" },
  "secretHeaders": { "Authorization": "Bearer <令牌>" },
  "body": "{\"event\":\"daily\"}",
  "timeoutSeconds": 30
}
```

请求走具名客户端，过出站地址策略（`XiHan:Security:Outbound`，缺省只连公网，内网与本机地址要显式放行），记进出站调用日志（方法、地址、状态码、耗时与正文摘要，请求头不记）。运行的失败原因：

| 错误码 | 原因 |
| --- | --- |
| `MAINTENANCE_UNAVAILABLE_004` | 对方回了 2xx 以外的状态码 |
| `MAINTENANCE_UNAVAILABLE_005` | 连不上，包括被出站地址策略拒绝 |
| `MAINTENANCE_UNAVAILABLE_006` | 等响应超过 `timeoutSeconds` |
| `MAINTENANCE_UNAVAILABLE_003` | 密钥请求头解不开（密钥环换过），删掉重建作业 |

## 失败告警

作业最终失败时给平台管理员发提醒：失败后还会重试的那几次不发，重试用完或没设重试才发；运行随节点失联也发。告警订阅调度事件 `scheduling.run.failed` 与 `scheduling.run.lost`（竞争消费，多实例只发一次），代码登记与运行时登记的作业都算。

- 收件人是平台参数 `maintenance.job-alert` 里 `roleCodes` 角色的成员（缺省 `["admin"]`），发「系统」类站内信，点开到定时任务页；文案按收件人的界面语言，失败原因是进程缺省区域的。
- `email` 为真（缺省）时邮件通道可用即一并发邮件（用系统通知邮件模板，按收件人的邮件偏好筛）；没配邮件只发站内信。
- 同一作业发过一条后 `cooldownMinutes` 分钟（缺省 30，0 即每次都发）内不再发，冷却记在共享缓存里、多实例共用。
- 参数写错时告警失败（`MAINTENANCE_VALIDATION_009`），由消息重投；Notification 没装时不发。

## 租户级作业

作业没有调用主体，也没有租户上下文。要逐租户处理的，在作业里按 Runtime 的 `TenantSides` 逐侧遍历：

- 遍历范围是平台、共库的租户与已就绪的独立库；配了连接还没初始化的独立库不算。停用、到期的租户照样算（清理不看租户是否启用）。
- 每一侧的处理放进 Runtime 的 `StoreScope.InSideAsync(scopes, side, …)`：独立作用域，独立库先绑定分片，再开带 `TenantId` 的工作单元，执行完即提交、抛出即回滚；一批调一次。直接用 SqlSugar 客户端分几步写的，先调 `SqlSugarUnitOfWork.EnsureTransactionAsync`，否则回滚不了前面几步。
- 一侧失败只记日志、计入失败，其余照常处理完；最后用 `TenantSides.Outcome(Name, failures)` 汇总，有失败时整次记为失败（`RUNTIME_UNAVAILABLE_006`），作业页看得出来。

完整写法参照 `Files/Jobs/FileUploadExpiryJob.cs`。作业写库时操作人字段为空。

## 进阶与大型项目建议

- **作业要能被重复执行**。节点失联恢复、手动立即执行、重试都可能让同一段逻辑多跑一次；按「当前状态」判断该不该处理，而不是假设上一次没跑过。
- **保留天数从系统参数读**，用 `RetentionDays.ReadAsync`：参数没填用缺省天数，填错（不是 1–3650 的整数）整次失败、一条都不删。
- **大批量分批提交**。一批一个工作单元、每批有上限、一次运行处理的批数也有上限，积压留给下一次。长事务会锁表、拖慢业务。
- **设执行时限**。可能卡住的作业（调外部接口、扫大表）设 `timeoutSeconds`，并在循环里检查 `context.CancellationToken`。
- **错开整点**。多个清理作业都在 03:00 跑会叠在一起；内建的保留期清理作业分散在 03:00 到 04:30（03:00、03:30、03:45、04:00、04:15、04:30），其中 OAuth 清理与消息保留期清理都在 03:30。
- **短周期作业谨慎**。每分钟一次的作业乘以租户数可能比业务流量还大；能用事件驱动的别用轮询。
- **节点 ID 要唯一**。多实例时每个节点的 `XiHan:Scheduling:NodeId` 要不同（缺省由机器名、进程 ID 与随机数组成，通常无需配置）；容器里固定写成同一个值会让节点互相覆盖心跳。
- **运行历史的保留**。`HistoryRetentionDays` 缺省 7 天；要长期留存执行情况的，在作业里另写业务日志。

## 扩展与二次开发

- **新增代码登记的作业**：照上文「快速开始」，作业名用 `<包名>.<资源>.<动作>` 的写法，首段与包名一致；补 10 种区域的显示名与说明。
- **只提供作业类型、不自带计划**：`context.Services.AddJobType<TJob>("类型键")` 只登记类型，由运营在界面上用 `jobs.create` 按需建作业、配参数与计划；作业从 `run.Data` 读参数。类型的名称补在 10 种区域的 `job_types.<类型键>.title`（连字符换下划线），新建作业的「任务类型」与列表筛选会显示它；没补的只显示类型键。
- **在作业里调操作**：作业本身就在内核管道里运行，但没有调用主体；需要权限的业务逻辑直接调领域服务，不要伪造主体去调操作。
- **排除日历**：节假日不跑之类的需求，用框架的 `AddJobCalendar` 登记日历，再在 `JobDefinition` 的触发器上引用。

## 常见问题

**改了 `BasicApp:Auditing:RetentionCron`，任务调度页上还是旧计划？**
如果之前在界面上改过这个作业的计划（标为 `Overridden`），重启后以界面上的修改为准；用 `jobs.restore` 恢复代码定义即可采用新配置。

**立即执行了，怎么没有结果？**
`jobs.trigger` 只排进触发器、不等结果。到运行历史里按作业筛选看；如果上一次还在跑且作业不允许重叠，这次会被拒。

**多实例部署后作业跑了两遍？**
共用同一个库时不会。检查各实例是否连到了不同的库，或者作业登记时打开了「每个实例各跑一次」。

**作业失败了，错误码 `RUNTIME_UNAVAILABLE_006` 是什么？**
逐侧遍历时有租户处理失败，失败的处数在消息里，完整异常在应用日志里按作业名查。

## 延伸阅读

- [缓存与异步](./caching) · [日志审计](./logging) · [健康与可观测性](./health-observability)
- [配置参考：XiHan:Scheduling](../configuration#xihan-scheduling)
- [多实例集群](/deployment/cluster) · [集群与水平扩展](/concepts/cluster)
