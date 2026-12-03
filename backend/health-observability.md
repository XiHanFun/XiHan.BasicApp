来源：https://basicapp.docs.xihanfun.com/backend/health-observability

# 健康与可观测性

本页讲后端自带的健康项、维护模式、服务监控、链路关联与弹性限制在功能上怎么工作，以及开发者怎么接入。适合要让自己的包报健康、给操作加限流的后端开发者，以及想弄清这些信号含义的运维人员。

探针怎么接编排器与负载均衡、追踪与指标怎么导出、告警怎么配，见[健康检查与监控](/deployment/monitoring)；运行日志见[部署：日志](/deployment/logging)；业务审计日志见[日志审计](./logging)。

## 概念

### 三类信号

可观测性回答「系统现在怎么样、刚才发生了什么」。BasicApp 按问题分成三类信号：

| 信号 | 回答的问题 | 在哪里看 |
| --- | --- | --- |
| 健康 | 这个实例现在能不能服务、哪个依赖出了问题 | 探针、服务监控页 |
| 日志 | 某件事发生时的细节：业务审计日志按人按事查，运行日志按时间与类别查 | 日志页、日志平台 |
| 追踪与指标 | 一次请求经过了哪些环节、各用了多久；吞吐、延迟、错误率的趋势 | OpenTelemetry 后端 |

三者用同一个 trace-id 关联：服务监控或告警发现问题，到日志里按 trace-id 找到那次请求，再到追踪后端看它的完整链路。

### 降级而不是宕机

<PlatformHealthFlowDiagram />

每个 Provider 与包自己报健康项（数据库、Redis、消息代理、对象存储、调度租约、表结构……），汇成实例的聚合状态。关键的区分是：

- **硬依赖**（主库、服务绑定）连不上，启动就失败，实例不会进入就绪；
- **可选依赖**（Redis、消息代理、外部存储、向量库）在运行中断开，健康项报 `Degraded`，实例照常服务，`/health/ready` 仍然通过，不被负载均衡摘下。

这样做的理由：一个可选依赖抖动时，如果所有实例都报未就绪，负载均衡会把它们一起摘掉，局部故障变成整体不可用。代价是降级状态下部分功能可能出错（比如跨实例推送暂时送不到），要靠服务监控与告警发现，而不是靠探针。

## 健康检查

宿主 `MapXiHanHealth()` 映射三个探针端点，直接对应框架的应用状态机：

| 端点 | 用途 | 通过条件 |
| --- | --- | --- |
| `/health/startup` | 启动探针 | 所有 Feature 都已启动完毕 |
| `/health/ready` | 就绪探针 | 应用处于 Ready 或 Degraded |
| `/health/live` | 存活探针 | 应用没有 Failed |

通过 200，否则 503。探针不经过内核管道、匿名可访问，所以只给总状态（`status`、`state`），不带各 Feature 与健康项的详情（详情会暴露装配了哪些 Provider）；详情见下文的[服务监控](#服务监控)。各编排器的写法与探针时限见[健康检查与监控](/deployment/monitoring)。

单个 Feature 的启动超时是 `XiHan:Kernel:StartTimeoutSeconds`（BasicApp 取 60 秒，表结构升级与开发环境建表都在启动阶段完成），失败策略见 `XiHan:Kernel:FailurePolicy`（BasicApp 取 `TerminateStartup`）。

## 健康项

健康项大多由各 Provider 自带，BasicApp 另加表结构与插件两项。常见的有：

| 健康项 | 来源 |
| --- | --- |
| `persistence.sqlsugar.database` | 平台库；配了从库另有 `persistence.sqlsugar.replicas`（有从库不可读时 Degraded） |
| `basicapp.schema` | BasicApp 的结构升级：有租户独立库没有升到当前结构版本时 Degraded（这些租户暂不可用），数据带不可用的库数与库名，见[表结构升级](./upgrade) |
| `basicapp.plugins` | Plugins 模块开着时：有启用的插件在本节点加载失败即 Degraded，数据带失败的插件数与清单 ID；加载成功的插件各报一项 `plugins.<清单 ID>` |
| `scheduling.database.leader` | 调度的领导租约表，不可达时 Degraded |
| `workflow.database.poller` | 工作流到期书签的轮询 |
| `objectstorage.store.<名>` | Files 存储配置对应的每个命名实例 |
| `persistence.datasource.<名>` | 代码生成登记的外部数据源（`codegen-<ID>`），连不上 Degraded |
| `localization.database.translations` | 数据库译文：还没加载为 Started，加载失败为 Degraded 并保留上一份快照 |
| `ai.vectordata.store` | 配了 Qdrant 时的知识库向量库，连不上 Degraded |
| `caching.redis.connection` / `messaging.rabbitmq.connection` / `messaging.redis.connection` | 配了 Redis 缓存、RabbitMQ 或 Redis Streams 消息代理时：启动时连不上即启动失败，之后按 `HealthProbeIntervalSeconds`（15 秒）重探，断开时 Degraded、应用照常服务 |
| `caching.inmemory.capacity` / `messaging.inmemory.capacity` | 没配 Redis / 消息代理时的进程内实现的容量 |
| `messaging.outbox.backlog` | 发件箱的积压与死信：未投递的行数、最老一条等了多久、死信行数；超过阈值或探测失败时 Degraded |

以服务监控里实际列出的为准。条目带 `description`、`checkedAt`、`durationMs` 与 `data`；多数健康项的重探间隔在各自配置节的 `HealthProbeIntervalSeconds`，见[配置参考](../configuration)。

## 维护模式

一个节点升级共享库时，别的节点上的 `MaintenanceModeMiddleware`（宿主里排在转发头、安全响应头与跨域之后）对除健康检查与 `/.well-known/` 之外的请求返回 503（`RUNTIME_UNAVAILABLE_003`，带 `Retry-After: 30`），普通端点与 Hub 也一样挡住。

判定依据是平台库的版本台账：每个节点每 10 秒读一次，有节点持着没过期的升级锁（过期时间 `BasicApp:Schema:LockExpiryMinutes`，缺省 30 分钟）即进入维护模式。台账还没建或读不到时不进入；读出错只记日志，保持上一次的结论。健康端点不受拦截，升级期间负载均衡仍能探测。

为什么要挡：升级可能改表结构、搬数据，老节点这时照常读写会读到一半的结构或写坏数据。挡住请求比给出错误结果安全，`Retry-After` 让客户端稍后重试。升级本身见[表结构升级](./upgrade)。

## 服务监控 {#服务监控}

Maintenance 的 `server.get`（`GET /api/server`，`maintenance.server.read`，平台侧），页面在「平台管理 › 系统监控 › 服务监控」（`/maintenance/server`）：

- **运行信息**：取自框架的 `IHostMonitor`（不启动外部命令），包括 .NET 运行时与进程、处理器、内存、磁盘、网卡、显卡、主板与 BIOS。读不到的字段为空（区分「没有」与「为零」）；CPU 使用率与网卡速率由后台按 `XiHan:Observability:Host:SampleIntervalSeconds`（5 秒）采样，启动后第一个采样间隔内为空。
- **健康项**：各 Provider 最近一次检查的名字、状态、错误码与本地化的原因、说明、检查时间、耗时与明细数据。

`server.packages`（`GET /api/server:packages`，同一权限，平台侧）给关于页的后端依赖清单：已加载的 `XiHan*` 程序集直接引用的第三方程序集与版本，不含 `XiHan`、`Microsoft`、`System` 开头的，同名取最高版本。

## 链路与日志

| 能力 | 做法 |
| --- | --- |
| Trace | 前端每个请求带 W3C `traceparent`；缺失或不合法时框架并入 ASP.NET Core 当前的请求 Activity，也没有时生成新的 trace-id |
| 关联 | 失败响应的 Problem Details 带 `traceId`；成功响应不另带 trace 头，以客户端自己生成的 `traceparent` 为准 |
| 业务日志 | 审计日志与按 trace-id 的链路时间线，见[日志审计](./logging) |
| 结构化日志 | ASP.NET Core `ILogger`，`appsettings.json` 的 `Logging` 节；Development 把 `XiHan` 调到 `Debug` |
| OpenTelemetry | 宿主的 Full Profile 带 `Observability.OpenTelemetry`：追踪、指标与日志缺省都开（`XiHan:Observability:OpenTelemetry`），配了 OTLP 端点（`Otlp:Endpoint` 或环境变量 `OTEL_EXPORTER_OTLP_ENDPOINT`）才导出 |

命令模式下日志只写 stderr，stdout 只承载命令输出，方便脚本处理。

## 弹性

框架内核的 Resilience 阶段按操作 ID 提供三种保护，配置在 `XiHan:Kernel:Resilience`：根上的键是默认策略，`Operations:<操作 ID>` 按操作覆盖。缺省不限流、不限并发、不熔断。

| 保护 | 键 | 解决什么 | 拒绝时 |
| --- | --- | --- | --- |
| 固定窗口限流 | `PermitLimit`、`WindowSeconds`（缺省 1）、`QueueLimit`（缺省 0） | 每个窗口最多放多少次调用，挡住突发流量与刷接口 | 429 `KERNEL_UNAVAILABLE_002`，带 `Retry-After` |
| 并发上限 | `ConcurrencyLimit`、`ConcurrencyQueueLimit`（缺省 0） | 同时执行的调用数，保护耗资源的操作（导出、报表、AI） | 503 `KERNEL_UNAVAILABLE_003` |
| 熔断 | `FailureThreshold`、`BreakSeconds`（缺省 30） | 连续失败多少次后暂停调用一段时间，到期放一次试探，避免下游坏了还在不停重试 | 503 `KERNEL_UNAVAILABLE_004` |

- 限制实例**按操作 ID 各一份**，对这个操作的全部调用方生效，不分用户与租户；宿主自定义的端点与消息派发不受限。
- 熔断只把下游不可用、超时、意外错误与未处理异常算作失败；校验不过、不存在、没有权限是调用方的问题，不计。
- 排队上限缺省 0，即超出直接拒绝，不排队等待。

截止时间由请求头 `xihan-deadline`（带偏移的绝对时间，如 `2026-11-18T11:25:00+08:00`）携带，gRPC 用 `grpc-timeout`；超时即 504（`KERNEL_TIMEOUT_001`），取消令牌随之触发，下游的数据库与外部调用一起停下。

## 多实例下的语义

部署层面见[多实例集群](/deployment/cluster)。这些能力本身在多实例下：

| 方面 | 行为 |
| --- | --- |
| 健康项与聚合状态 | 每个实例各自探测、各有一份；一个实例连不上 Redis 只让它自己降级 |
| 服务监控 | 显示处理这次请求的那个实例；经负载均衡访问时，刷新可能换到另一个实例。要逐个查看，直接访问各实例或看指标后端 |
| 维护模式 | 由平台库的台账驱动，所有实例几乎同时（10 秒内）进入与退出 |
| 弹性限制 | 计数在各实例的内存里：配 `PermitLimit: 100` 跑三个实例，集群整体每窗口最多放 300 次。要全局限流放在网关或反向代理上 |
| 追踪 | trace-id 跨实例传递，同一次请求在不同实例上的环节串在一起 |

## 进阶与大型项目建议

- **探针接 `/health/ready`，告警看健康项**。探针只决定摘不摘实例；降级要靠服务监控或指标后端发现，见[告警建议](/deployment/monitoring)。
- **生产接上 OpenTelemetry**。单机看服务监控与日志即可；多实例或调用链长时，配一个 OTLP 端点把追踪与指标送到集中的后端，再按需调低采样（`SamplingRatio`）。
- **限流按操作配，不要一刀切**。默认策略作用于每个操作，设得太紧会误伤正常的列表与查询；先给登录、导出、AI、开放接口这类操作单独配，再看是否需要默认策略。
- **熔断用在依赖外部服务的操作上**。下游挂了时快速失败，比每个请求都等到超时更能保住线程与连接。
- **截止时间往下传**。前端或网关给请求设了截止时间，服务端在长循环里检查 `context.CancellationToken`，超时就停，不做没人等的活。
- **升级窗口提前告知**。维护模式期间所有业务请求 503，安排在低峰期，并在前端提示用户稍后重试。

## 扩展与二次开发

- **自己的包报健康**：实现框架的 `IHealthContributor`，在 Feature 里 `context.Services.AddSingleton<IHealthContributor, MyHealthContributor>()`；返回一到多个带名字、状态与数据的条目，名字按 `<包>.<对象>` 写（如 `basicapp.schema`）。探测代价大的，用后台周期探测、读时返回缓存的结论，不要在读的时候现探。
- **报什么状态**：依赖不可用但本包还能部分工作，报 `Degraded`；不要因为可选依赖断开就让整个应用不可用。
- **接自己的追踪与指标**：代码里用标准的 `ActivitySource` 与 `Meter`，再把它们的名字写进 `XiHan:Observability:OpenTelemetry` 的 `Sources` 与 `Meters`，即随框架的导出器一起导出。
- **给操作加限制**：在配置的 `XiHan:Kernel:Resilience:Operations` 下按操作 ID 写策略，不需要改代码。

## 常见问题

**服务监控里某项一直是 Degraded，但功能看起来正常？**
看这一项的错误码与数据：可选依赖断开时应用照常服务，但依赖它的那部分功能（跨实例推送、分布式缓存、外部存储）会受影响。

**升级时请求都返回 503？**
别的节点持着升级锁，处于维护模式。升级完成后 10 秒内恢复；节点中途退出的，锁过期（缺省 30 分钟）后由别的节点接手。

**配了限流，多实例下好像没生效？**
限流计数按实例算，总量是单实例配置乘以实例数。

**服务监控每次刷新数据都不一样？**
负载均衡把请求分到了不同实例，每个实例只报自己的运行信息与健康项。

## 延伸阅读

- [健康检查与监控](/deployment/monitoring) · [部署：日志](/deployment/logging) · [多实例集群](/deployment/cluster)
- [日志审计](./logging) · [表结构升级](./upgrade) · [请求生命周期](./request-lifecycle) · [配置参考](../configuration)
