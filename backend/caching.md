来源：https://basicapp.docs.xihanfun.com/backend/caching

# 缓存与异步

本页讲 BasicApp 后端怎么用缓存、怎么让缓存和数据库保持一致，以及「调用里只登记、提交之后再执行」的几种异步机制。适合要写读穿缓存、要排查「改了不生效」、或要把系统扩到多实例的后端开发者。

## 概念

### 三种缓存接口

缓存的契约都来自框架的 `Caching.Abstractions`，BasicApp 只用其中三个：

| 接口 | 存什么 | 谁在用 |
| --- | --- | --- |
| `ISharedCache` | 字符串或可序列化的值，跨实例共享 | 各能力包的读穿缓存（授权规则、会话门禁、参数、字典选项、消息模板、部门……）、验证码与登录节流 |
| `ICache` | 类型化对象；配了 Redis 时是两级缓存 | 框架自己的授予缓存、租户目录缓存与译文版本戳 |
| `ICacheStore` | 字节 | 分布式锁、操作调用的幂等去重 |

业务代码几乎只碰 `ISharedCache`。`GetOrCreateAsync` 在同一个进程的同一个缓存实例里合并同键并发：同一个键同时未命中，只有先到的调用回源，其余等它的结果；工厂抛出时异常交给所有在等的调用，失败不缓存。存储不可达时抛出 `CACHING_UNAVAILABLE_001`，不会伪装成未命中。

### 单实例与两级缓存

<PlatformCacheLayersDiagram />

宿主按配置决定装哪种实现（`HostProviders`）：

- **没配 Redis**：用框架 Full Profile 的进程内实现（`XiHan:Caching:InMemory`），零外部依赖。单实例部署这样就够了。
- **配了 Redis**（绑定 `cache`，或 `XiHan:Caching:Redis:Configuration`）：宿主再装 `Caching.Redis` 与 `Caching.Hybrid`。`ISharedCache`、字节存储与分布式锁直连 Redis；`ICache` 变成「本机 L1 + Redis L2」，读命中 L1 省一次网络往返，写入先 L2 再 L1，并经 Redis 频道让其他实例的 L1 立即失效。Redis 连不上时启动即失败，不退回内存实现。

两级缓存的取舍：

| | 只用共享缓存（`ISharedCache`） | 两级缓存（`ICache` + Hybrid） |
| --- | --- | --- |
| 读的开销 | 每次一次 Redis 往返 | L1 命中时没有网络往返 |
| 一致性 | 所有实例看到同一份 | 依赖变更通知；通知送达前的一小段时间里，别的实例 L1 可能还是旧值，最长不超过 `LocalTimeToLive` |
| 值的形态 | 要能序列化，取回的是副本 | L1 存对象引用，取回的对象不能原地修改 |
| 适合 | 鉴权、会话、配置这类要强一致的数据 | 框架内部读多写少、能容忍极短不一致的数据 |

BasicApp 的业务包统一用 `ISharedCache`，不直接用 `ICache`。

::: tip 值要能按 JSON 往返
进程内实现存对象引用，Redis 下值要序列化。开发时用内存实现跑通，换成 Redis 才暴露序列化问题，这是常见的坑。各包把缓存值序列化成 JSON 字符串再存（由各包的源生成上下文写），取回再反序列化；新写的缓存照此做。
:::

### 读穿缓存与提交后失效

读穿缓存（read-through）是 BasicApp 最常用的形态：读的时候先查缓存，未命中才回源读库、写回缓存；数据被写入时删掉对应的键，下次读再重建。它的难点不在读，而在**失效的时机**。

<PlatformCacheInvalidationDiagram />

回源读库走 `Runtime.Persistence.StoreScope`：在独立的作用域、独立的只读工作单元里读主库（`ReadPrimaryAsync`），所以看不到调用里还没提交的写入。如果写入方在提交之前就删键，同一个请求后面的读取、或者并发的请求在「删键」与「提交」之间未命中，就会读到旧值并写回缓存，变更要等缓存过期才生效。

所以调用里的失效一律经 `CacheInvalidation.RemoveAsync` / `RemoveManyAsync`（Runtime）：调用里只记下要删的键，由 Transaction 阶段开头、排在工作单元之外的 `CacheInvalidationMiddleware` 在工作单元提交或回滚之后，按缓存一次往返删掉。回滚了照样删，多失效一次只是多读一次库。不在调用里（种子、作业、后台循环）调用时立即删除。

回源为什么读主库而不是从库：这些缓存大多决定授权（会话门禁、角色指派、权限规则、访问策略），读到落后的从库时，被撤销的权限要等缓存过期才失效，从库一直落后就一直不失效。没配从库时两者没有差别。

| 优点 | 代价 |
| --- | --- |
| 读多写少的数据省掉绝大多数查询 | 失效写错位置就是「改了不生效」，而且只在并发时出现，难复现 |
| 失效按键精确删除，不用整体刷新 | 每类数据要想清楚键怎么分（按侧、按用户、按编码） |
| 缓存坏了可以整个删掉，按需重建 | 未命中时多一次独立工作单元的开销 |

## 快速开始

写一个读穿缓存，照 Settings 的参数缓存（`ConfigEntries`）的写法：单例、键带包名前缀、值存 JSON 字符串、回源经 `StoreScope`、失效经 `CacheInvalidation`。

```csharp
public sealed class WidgetEntries(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromMinutes(10);

    public async Task<WidgetEntry?> OfAsync(string owner, string code, CancellationToken cancellationToken)
    {
        var raw = await cache.GetOrCreateAsync(KeyOf(owner, code), ct => LoadAsync(owner, code, ct),
            CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        // 空串表示「没有」：不存在的也缓存，免得每次都查库
        return raw.Length == 0 ? null : JsonSerializer.Deserialize(raw, MyJsonContext.Default.WidgetEntry);
    }

    // 写入方在操作里调用：只记下，提交或回滚之后才删
    public ValueTask InvalidateAsync(string owner, string code, CancellationToken cancellationToken)
        => CacheInvalidation.RemoveAsync(cache, KeyOf(owner, code), cancellationToken);

    private static CacheKey KeyOf(string owner, string code) => new($"mypackage:widgets:{owner}:{code}");

    private async ValueTask<string> LoadAsync(string owner, string code, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            var row = /* 用仓储按 owner + code 查一条 */;
            return row is null ? string.Empty : JsonSerializer.Serialize(WidgetEntry.From(row), MyJsonContext.Default.WidgetEntry);
        }, cancellationToken).ConfigureAwait(false);
}
```

再在 `<包>Feature.Configure` 里登记单例与命名空间：

```csharp
context.Services.AddSingleton<WidgetEntries>();
context.Services.AddCacheNamespace("mypackage", CacheValueAccess.Editable);
```

## 缓存时长与失效 {#缓存时长与失效}

各包的读穿缓存与失效时机（都在 `ISharedCache` 上）：

| 数据 | 键前缀 | 时长 | 失效 |
| --- | --- | --- | --- |
| 会话门禁 | `identity:session:` | `BasicApp:Auth:SessionCacheSeconds`（缺省 30 秒） | 注销、吊销、改密、开启双因素、锁屏与解锁、切换租户、二次验证、结束模仿、改登录 IP 白名单等改变会话状态时 |
| 用户设置（用户 × 场景 × 键，没存过的也缓存） | `identity:user-settings:` | 10 分钟 | 写这一条设置时 |
| 套餐门控（按租户） | `tenancy:edition-gate:` | 30 秒 | 换套餐、改套餐的放行范围时 |
| 权限规则、角色指派、继承图、委托、权限条件 | `access:` | 60 秒 | 写入方即时失效 |
| 访问策略、字段安全规则、约束规则、二次验证规则 | `access:` | 60 秒 | 写入方即时失效 |
| 部门与各部门成员数（按租户整份） | `organization:departments:` | 60 秒 | 部门增删改与移动、任职增删、导入用户时 |
| 参数（侧 × 键，加密的存密文） | `settings:configs:` | 10 分钟 | 参数增删改、内建参数对齐时 |
| 字典项（侧 × 字典编码，下拉选项与 `IDictItemReader` 共用） | `settings:dict-items:` | 10 分钟 | 字典与字典项增删改时 |
| 消息模板（侧 × 渠道 × 编码，只存启用的） | `notification:templates:` | 10 分钟 | 模板增删改时 |
| Telegram 群绑定（机器人 × 群） | `notification:telegram:binding:` | 10 分钟 | 绑定确认、解绑时 |
| 打印模板（侧 × 编码） | `printing:templates:` | 30 分钟 | 模板写入时 |
| 报表的最新发布版本（侧 × 编码） | `reporting:reports:` | 30 分钟 | 报表增删改、启停与发布时 |

框架另有两份经 `ICache` 的缓存：租户目录与权限授予，兜底存活时间分别是 `XiHan:MultiTenancy:Database:CacheTimeToLiveSeconds` 与 `XiHan:Security:Database:CacheTimeToLiveSeconds`（都是 30 秒），框架的 `TenantRecordStore` / `PermissionGrantRecordStore` 写入时与提交之后各失效一次；配了 Redis 时所有实例一起失效。

几条设计上的共性：

- **按侧分键**：参数、字典选项、消息模板、打印模板、报表按「平台 / 租户」各存一份。租户读时先看自己的、再看平台的；平台那一份改了只失效平台的键，不用逐个租户失效。
- **「没有」也缓存**：这一侧没有的也缓存成空串，新建时一并失效，避免不存在的键每次都打到库。
- **时间判定不进缓存**：授予与指派的生效、到期在判定时按当前时间比较，不依赖缓存重建；到期的授予不会因为缓存还活着而继续生效。
- **部门例外**：部门是租户库实体，要在调用自己的租户上下文里读，只在只读操作（`departments.tree`）里读；只读工作单元可能读从库，所以它的时长取 60 秒。
- **密文不出库**：加密参数在缓存里存的是密文，读出再解密，明文不进缓存。

## 命名空间与缓存管理

每个包用 `AddCacheNamespace(包名, CacheValueAccess)` 登记键前缀 `<包名>:` 与缓存管理里对值的权限：`Editable` 能看能改，`ReadOnly` 只能看，`Hidden` 不给值。缓存管理只开放登记过的前缀，框架自己的键（如分布式锁）不出现。

| 命名空间 | 对值的权限 | 原因 |
| --- | --- | --- |
| `identity:` | 不回显 | 登录与找回流程的票据、验证码与节流计数，看到值就可能冒用；只列键、大小与过期 |
| `access:`、`tenancy:`、`openplatform:` | 只读 | 鉴权、签名与套餐门控相关 |
| `settings:`、`organization:` | 只读 | 参数里有密文，部门数据要整份一致 |
| `ai:` | 只读 | 提供商目录的戳键 |
| `maintenance:` | 只读 | 作业失败告警的冷却标记，删掉后下次失败立即再告警 |
| `realtime:`（配了 Redis 时才有） | 只读 | 在线状态 |
| `notification:`、`printing:`、`reporting:` | 能改写 | |

只读与不回显的命名空间仍可删除，删除后缓存按需重建。

缓存管理在 Maintenance 包，权限码只在平台一侧，页面在「平台管理 › 系统服务 › 缓存管理」（`/maintenance/caches`）：

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `caches.namespaces` | `maintenance.caches.read` | 已登记的命名空间 |
| `caches.keys` | `maintenance.caches.read` | 按前缀列键，按续页标记（`continuation`）往下翻 |
| `caches.inspect` | `maintenance.caches.read` | 查看值、类型与剩余存活 |
| `caches.update` | `maintenance.caches.update` | 改写值，保留原到期时间；只对可改写的命名空间 |
| `caches.delete` / `caches.delete-by-prefix` | `maintenance.caches.delete` | 按键或按前缀删除 |

进程内模式下对象缓存与字节存储是两张表，`caches.keys` 两层合起来列（先对象缓存、再字节存储），每个键标出所在的层。Redis 下只有一层，列键是 SCAN：一段可能一个键都没有，`caches.keys` 在操作里接着列到攒满一页（扫空一段提示值加倍，最多 100 次往返）；同一个键可能出现在两页，同一页内去重。续页标记认不出即 `MAINTENANCE_VALIDATION_006`。

## 异步与后台工作

BasicApp 没有自建的后台任务框架。需要「晚一点做」或「在请求之外做」的事，分成下面几类，各有各的可靠性：

| 类型 | 机制 | 可靠性 | 例子 |
| --- | --- | --- | --- |
| 提交后失效 | `CacheInvalidation` 暂存，`CacheInvalidationMiddleware` 在工作单元结束后删键 | 回滚也删 | 本页上文的各类读穿缓存 |
| 提交后推送 | `IRealtimePush.SendAsync` 在调用里暂存，`RealtimeDispatchMiddleware` 在调用成功、事务提交之后发出 | 尽力而为，不落库 | `ForceLogout`、`ReceiveNotification`、`TaskProgress`，见[实时推送](./realtime) |
| 领域事件 | 发件箱随业务写入同一事务，后台投递给订阅方 | 至少一次 | 用户创建、成员变动，见下文 |
| 应用发件箱 | 待发送记录是应用表，发送循环领取 | 失败重试、可人工重发 | 邮件、短信、机器人消息，见[消息通知](./messaging) |
| 有界队列 | 调用里只入队，后台批量落库 | 队列满了丢弃新到的并计数 | 八类分表日志，见[日志审计](./logging) |
| 进程内任务队列 | 调用里入队，后台以发起人凭据执行 | 进程重启即中断 | 导出与导入任务，见[文件与存储](./file) |
| 定时作业 | 框架 `Scheduling.Database`，`AddJob` 登记 | 多实例下每次触发只由一个节点执行 | 保留清理、过期处理，见[定时任务](./scheduling) |
| 后台循环 | 能力包的 `IHostedFeature` 随特性启停 | 每轮的意外异常记日志后继续 | Notification 的发送循环与 Telegram 机器人、Auditing 的日志写入、Files 的导出导入执行、Realtime 的在线状态心跳 |

不落库的瞬时推送（正在输入、助手的流式增量）用 `IRealtimePush.SendNowAsync`，只能在事务开始之前调用。

### 领域事件与发件箱

宿主装了框架的 `OutboxFeature`。领域事件随业务写入同一个事务落进发件箱表，事务提交了事件才算发出；后台的派发循环再把它投递到消息代理（`XiHan:Messaging:Outbox`），投递失败按退避重试，次数用尽进死信。这就是「事务性发件箱」：业务数据与事件要么一起成功、要么一起回滚，不会出现「数据改了、事件没发」或反过来。

代价是**至少一次投递**：派发成功但确认之前进程挂了，同一条消息会再投一次；不同主题之间、甚至同一主题的两条消息之间也可能乱序。所以处理器要按消息 ID 幂等，并且读处理时的当前状态做判断，而不是相信消息里的旧快照。

消息代理按配置装一个：

| 配置 | 代理 | 多实例语义 |
| --- | --- | --- |
| 都没配 | 进程内 | 只在本实例内投递 |
| 绑定 `queue`（类型 `queue`）或 `XiHan:Messaging:RabbitMQ:Configuration` | RabbitMQ | 各实例按主题竞争消费 |
| 绑定 `queue`（类型 `cache:distributed`）或 `XiHan:Messaging:Redis:Configuration` | Redis Streams | 每个主题一条流，订阅方按消费组竞争消费 |

两个都配了启动即报错。订阅分两种：竞争（`AddMessageHandler<T>(topic)`，一条消息只有一个实例处理，失败重试到 `XiHan:Messaging:MaxAttempts` 后进死信）与广播（`SubscriptionMode.Broadcast`，每个实例都收到，用于「通知各实例断开某个连接」这类本机动作）。

发件箱有健康项 `messaging.outbox.backlog`：积压过多、最老的一条等太久或出现死信时降级，见[健康与可观测性](./health-observability)。

## 多实例下的语义

扩到多个实例时（部署做法见[多实例集群](/deployment/cluster)，概念见[集群与水平扩展](/concepts/cluster)）：

- **没配 Redis 就上多实例**：各实例的缓存互不相干，写入方的失效只对本实例生效，其他实例最迟按上表的时长过期。授权、会话门禁这类数据会出现「这台已生效、那台还没生效」的窗口。多实例部署应配 Redis。
- **配了 Redis**：失效对所有实例同时生效；`GetOrCreateAsync` 的并发合并仍只在单个实例内，多个实例同时未命中会各回源一次。要跨实例只回源一次，用 `IDistributedLock`。
- **领域事件**：没配消息代理时只在本实例内投递，订阅方在别的实例上收不到；多实例要配 RabbitMQ 或 Redis Streams。

## 进阶与大型项目建议

- **时长按「能容忍多久不一致」定**，不是按「多久变一次」定。决定授权的数据取短（30 到 60 秒），哪怕失效写漏了，影响也有上限；纯展示的取长。
- **键的粒度跟着失效的粒度走**。按侧、按用户、按编码分键，失效时能精确删；整份缓存（如部门树）失效简单，但写入频繁时命中率低。
- **压测时看回源次数**。缓存管理能看键数与剩余存活；数据库侧看 `StoreScope` 发出的查询量是否随实例数线性增长。
- **不要把大对象放进共享缓存**。Redis 单键过大时每次往返都慢，几百 KB 以上的结构应拆分或改为按需查询。
- **Redis 的键前缀要按环境区分**（`XiHan:Caching:Redis:KeyPrefix`），多个环境共用一个 Redis 时避免互相覆盖。
- **领域事件的处理器写成可重入的**：先查当前状态、再决定做不做，重复处理没有副作用；需要「只做一次」的副作用（发通知）在同一事务里先写回执表（租户 + 消息 ID 唯一）。

## 扩展与二次开发

- **新包登记缓存命名空间**：`context.Services.AddCacheNamespace("<包名>", CacheValueAccess.X)`，前缀即包名加 `:`。值里有凭据、票据的登记成 `Hidden`；决定鉴权的登记成 `ReadOnly`；运营可以手动纠正的才 `Editable`。
- **新写读穿缓存**：照上文「快速开始」的四个要点（单例、JSON 字符串、`StoreScope` 回源、`CacheInvalidation` 失效）。测试时写一条「改完立刻请求」的集成用例，不要靠拨钟让缓存过期来通过，那样会掩盖提交前删键的问题。
- **发布领域事件**：发出方的实体是聚合根、在方法里记事件，`Configure` 里 `AddDomainEvent(Topics.X, …)`；主题常量在 `Contracts/Topics.cs`。要让插件与 Webhook 订阅方也能收到，再登记成公开事件（`AddPublicEvent`），见[开放平台](./open-api#出站-webhook)。
- **订阅领域事件**：`context.Services.AddMessageHandler<THandler>(Topics.X)`，处理器按消息 ID 幂等。
- **常驻后台循环**：属于某个能力包、要随它启停的，由 Feature 实现 `IHostedFeature`（在 `StartAsync` 里开始、`StopAsync` 里取消并等它结束，开平台调用前等 `app.State.IsServing()`）；与特性无关的宿主级循环直接登记成 `BackgroundService`，它在特性就绪之后才开始、特性停止之前停下。

## 常见问题

**改了参数（或权限），过一会儿才生效？**
先确认是不是多实例而没配 Redis：那是预期行为，最迟按缓存时长生效。单实例或配了 Redis 时仍要等，多半是某处写入直接调了 `cache.RemoveAsync`，在提交之前删了键；换成 `CacheInvalidation.RemoveAsync`。

**缓存管理里改了值，为什么很快又变回去了？**
读穿缓存的值以库为准。改写只在下次失效或过期之前有效，适合临时纠正；要长期改，改库里的数据。

**开发环境好好的，上了 Redis 报序列化错误？**
进程内实现存的是对象引用，不经过序列化。缓存的值要能按 JSON 往返，按上文的写法先序列化成字符串再存。

**本地能不能不装 Redis？**
能。单实例开发用进程内实现即可；`appsettings.Development.json` 里配了本机 Redis 的绑定，注释掉就退回内存实现。

## 延伸阅读

- [定时任务](./scheduling) · [消息通知](./messaging) · [实时推送](./realtime) · [文件与存储](./file)
- [配置参考：分布式缓存与消息](../configuration#分布式缓存与消息)
- [多实例集群](/deployment/cluster) · [集群与水平扩展](/concepts/cluster)
