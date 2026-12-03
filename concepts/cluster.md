来源：https://basicapp.docs.xihanfun.com/concepts/cluster

# 集群与水平扩展

一台机器撑不住，或者不能接受「这台机器一停，系统就停」，就要把应用部署成多个实例。本页讲垂直与水平扩展、无状态与共享状态外置、分布式锁与选主、一致性与复制延迟，以及本应用从单实例扩到多实例时要补哪些组件、改哪些配置。

## 是什么

### 垂直扩展与水平扩展

| | 垂直扩展（Scale Up） | 水平扩展（Scale Out） |
| --- | --- | --- |
| 做法 | 给同一台机器加 CPU、内存、更快的磁盘 | 增加实例数，由负载均衡分摊请求 |
| 对应用的要求 | 几乎没有 | 实例要无状态，共享状态必须外置 |
| 上限 | 单机规格的上限，越往上越贵 | 理论上可以一直加，直到共享的数据库、缓存成为瓶颈 |
| 可用性 | 仍是单点，升级与故障都会中断 | 单个实例故障或升级时，其余实例继续服务 |

见[可扩展性](https://zh.wikipedia.org/wiki/可扩展性)与[横向扩展的设计原则](https://learn.microsoft.com/zh-cn/azure/architecture/guide/design-principles/scale-out)。

### 无状态与共享状态外置

**无状态**指实例不在自己的内存或本地磁盘里保存需要跨请求共享的东西，任何一个请求交给任何一个实例处理，结果都一样。多实例部署时，下面这些状态都要搬到各实例共用的外部存储里：

| 状态 | 单实例时常放在 | 多实例时外置到 |
| --- | --- | --- |
| 登录状态 | 进程内的会话 | 自包含的令牌，加上数据库里的会话记录 |
| 缓存、验证码、限流计数 | 进程内存 | 分布式缓存（如 Redis） |
| 实时连接的推送 | 进程内的连接表 | 背板，在实例之间转发消息 |
| 上传的文件 | 本地目录 | 共享目录或对象存储 |
| 加密用的密钥 | 本地目录 | 共享目录或密钥服务 |
| 「谁来执行」定时任务 | 进程内的定时器 | 数据库或协调服务上的锁与租约 |

### 分布式锁与选主

- **分布式锁**：保证多个实例中同一时刻只有一个在做某件事，例如升级同一个库的表结构、推进同一个工作流实例。常见实现有数据库的行锁或条件更新、Redis 的「不存在才设置并带过期时间」（见 [Redis 分布式锁](https://redis.io/docs/latest/develop/clients/patterns/distributed-locks/)），以及专门的协调服务。
- **租约**：锁必须带过期时间，否则持有者宕机后就永远不释放。过期又带来新问题：持有者如果卡顿超过租期，别人已经接手，它醒来后还以为自己持有锁。所以长任务要定期续约，写入时还要核对自己仍是持有者（或带上单调递增的围栏令牌）。见[分布式锁](https://zh.wikipedia.org/wiki/分布式锁)。
- **选主**：在一组实例里选出一个来做只能由一个人做的事，例如清理过期数据、接管宕机节点的任务、轮询外部系统。选主通常就是一把不断续约的锁，见[领导选举模式](https://learn.microsoft.com/zh-cn/azure/architecture/patterns/leader-election)。

### 一致性与复制延迟

- **读写分离**：写操作走主库，读操作分到一个或多个从库。从库通常是异步复制，有延迟，所以「刚写完立刻去读」可能读到旧数据。对延迟敏感的读要钉在主库。见 PostgreSQL 的[高可用、负载均衡与复制](https://www.postgresql.org/docs/current/high-availability.html)。
- **最终一致**：缓存、背板、从库在一段时间后才与源头一致，这叫[最终一致性](https://zh.wikipedia.org/wiki/最终一致性)。设计时要想清楚「这段时间内读到旧值会怎样」，例如被撤销的权限要多久后才真正失效。
- [CAP 定理](https://zh.wikipedia.org/wiki/CAP定理)：网络分区发生时，一致性与可用性只能保一个。多数业务系统对核心数据选择一致性（主库单写），对缓存、在线状态这类数据接受短暂不一致。

## 解决什么问题

- **容量**：负载超过单机上限时，靠加实例分摊。
- **高可用**：一个实例故障，负载均衡把它摘掉，其余实例继续服务。
- **不停机升级**：逐个替换实例（滚动升级），升级期间始终有实例在服务。

## 优缺点

| | 说明 |
| --- | --- |
| 优点 | 容量可以按实例数扩大；没有单个应用实例成为单点；可以滚动升级、按负载自动扩缩 |
| 缺点 | 要引入并运维缓存、消息代理、共享存储等组件；要处理锁、选主与复制延迟带来的一致性问题；排查问题要聚合各实例的日志与链路追踪；数据库仍然是共享的，它本身的高可用要另外解决 |

## 适用场景

- 并发不高、能接受短暂停机维护的中后台系统，单实例加垂直扩展通常就够了。
- 要求不停机升级或单实例故障不中断时，至少部署两个实例。
- 瓶颈在数据库时，加应用实例无济于事，要先优化查询，再考虑读写分离或把大租户分到独立库（见[多租户 SaaS](./multi-tenancy)）。

## 怎么取舍

- **小型项目**：单实例，先垂直扩展；缓存与消息用进程内实现，不引入 Redis 与消息代理；重点放在数据库与文件的定期备份上。
- **大型项目**：至少两个实例，同时补齐 Redis、消息代理、共享存储（或对象存储）与共享的密钥目录；数据库做主从高可用；读写分离只用于能容忍延迟的读；为每个实例配好就绪与存活探针；用集中日志、指标与链路追踪观察整个集群；滚动升级时考虑新旧两个版本并存的那段时间。

## 本应用怎么落地

<ConceptScaleOutDiagram />

本应用缺省零外部依赖，单实例时缓存、消息、调度都在进程内或平台库里。扩到多实例时，按下面几项补齐。

### 实例本身无状态

- 访问令牌是自包含的 JWT，任一实例用同一把密钥都能校验；会话（刷新令牌的散列、吊销状态）保存在平台库里。见[JWT、OAuth 2.0 与 OIDC](./authentication)。
- 以下配置各实例必须相同：
  - `XiHan:Security:Jwt:Secret`：签发与校验访问令牌。
  - `XiHan:ObjectStorage:SignedUrls:Secret`：一个实例签发的文件下载地址，要能被另一个实例验证。
  - `BasicApp:DataProtection:KeysDirectory`：数据保护的密钥环，要指向各实例都能读写的同一个目录。否则一个实例加密保存的值（租户独立库的连接串、对象存储的访问密钥等），另一个实例解不开。
- 会话门禁在每个实例上缓存 `BasicApp:Auth:SessionCacheSeconds`（缺省 30 秒），吊销会话最迟在这么久后对其他实例生效。

### 配了才装：Redis 与消息代理

| 组件 | 怎么接入 | 多实例时承担什么 | 不配时 |
| --- | --- | --- | --- |
| Redis | 绑定 `XiHan:Bindings:cache`，或 `XiHan:Caching:Redis:Configuration` | 共享缓存与两级缓存：会话门禁、图形验证码、登录节流、第三方登录的 `state` 与一次性票据、权限与访问策略的缓存；SignalR 背板与在线状态 | 都只在本实例内：第三方登录的发起与回调落到不同实例就会失败，验证码与节流计数各实例各算各的，推送到不了别的实例上的连接 |
| 消息代理 | 绑定 `XiHan:Bindings:queue`（RabbitMQ），或 Redis Streams | 发件箱派发；广播订阅（强制下线时由各实例断开自己的连接，插件变更通知每个实例） | 消息只在本实例内传递 |

两个消息代理只能装一个，都配了启动即报错。宿主按配置自动装配，不需要改代码，见[缓存与异步](/backend/caching)。

### 文件放到共享位置

本地存储的根目录 `BasicApp:Files:LocalRootPath` 与框架缺省的文件系统存储 `XiHan:ObjectStorage:FileSystem:RootPath`，多实例时要指向各实例共同挂载的目录；也可以在存储配置里把缺省存储改成 S3 兼容的对象存储（S3、OSS、COS、MinIO）。分片上传的各个分片可能落在不同实例上，所以这一项不能省。见[文件与存储](/backend/file)。

### 协调都落在数据库上

本应用不依赖单独的分布式锁组件，需要「只有一个实例做」的地方都用平台库里的行与租约：

| 场景 | 做法 | 相关配置 |
| --- | --- | --- |
| 定时作业 | 作业、触发器、节点与领导租约都在平台库；每条到期的触发器只由先抢到的节点运行；领导者负责恢复宕机节点上运行中的作业 | `XiHan:Scheduling`：`NodeId` 缺省为「机器名:进程号:随机串」，写死时每个实例必须不同；`LeaseResource` `scheduling.jobs`、`LeaseTimeToLiveSeconds` 30、`NodeTimeoutSeconds` 90 |
| Telegram 机器人的长轮询 | 借用调度的领导租约，只有持有者在轮询，续不上即停 | `BasicApp:Notification:Telegram:PollingLeaseTimeToLive` |
| 工作流推进 | 同一个工作流实例同一时刻只由一个节点推进，靠数据库里带过期时间的锁 | `XiHan:Workflow:Database:LockLeaseSeconds` 60；`HolderId` 缺省同样是「机器名:进程号:随机串」 |
| 表结构升级 | 启动时自动升级，锁放在版本台账行上，靠条件更新抢占；其他实例等它升完 | `BasicApp:Schema:LockWaitMinutes` 10（等不到即中断启动）、`LockExpiryMinutes` 30（持锁实例中途退出后，过这么久别人才能接手） |
| 消息代理上的实例标识 | 不写时每次启动随机生成 | `XiHan:Messaging:InstanceId`，写死时每个实例必须不同 |

见[定时任务](/backend/scheduling)、[工作流](/backend/workflow)与[表结构升级](/backend/upgrade)。

### 读写分离与复制延迟

- `BasicApp:Database:Replicas` 列出平台库的从库（连接串与读权重），`XiHan:Persistence:SqlSugar:Replicas` 管从库的健康探测、摘除与恢复。不配即单库。
- 声明为只读的操作读从库，会写的操作走主库。
- 决定授权的读取（会话门禁、角色指派、权限规则、访问策略等）一律钉在主库：这些结果会进缓存，读到落后的从库时，被撤销的权限要等缓存过期才失效。
- 其他只读查询可能读到稍旧的数据，例如刚保存就刷新列表时偶尔看不到最新一条。要监控从库的复制延迟。见[数据库配置](/backend/database)。

### 负载均衡

接口路径可以任意分发；`/hubs/` 要会话粘滞，因为前端的 SignalR 客户端先协商再连接，并允许回退到 SSE 与长轮询（见 [WebSocket 与 SignalR](./realtime)）。就绪检查用 `/health/ready`，存活检查用 `/health/live`（见[反向代理与负载均衡](./reverse-proxy)）。

### 详细说明

- [多实例集群](/deployment/cluster) · [健康检查与监控](/deployment/monitoring) · [配置参考](/configuration)
- 镜像与编排见[容器与编排](./containers)

## 延伸阅读

- [计算机集群](https://zh.wikipedia.org/wiki/计算机集群)、[可扩展性](https://zh.wikipedia.org/wiki/可扩展性)、[分布式锁](https://zh.wikipedia.org/wiki/分布式锁)、[CAP 定理](https://zh.wikipedia.org/wiki/CAP定理) 与 [最终一致性](https://zh.wikipedia.org/wiki/最终一致性)（维基百科）
- Microsoft Learn：[横向扩展的设计原则](https://learn.microsoft.com/zh-cn/azure/architecture/guide/design-principles/scale-out)、[领导选举模式](https://learn.microsoft.com/zh-cn/azure/architecture/patterns/leader-election)、[分片模式](https://learn.microsoft.com/zh-cn/azure/architecture/patterns/sharding)、[ASP.NET Core 中的分布式缓存](https://learn.microsoft.com/zh-cn/aspnet/core/performance/caching/distributed)、[配置数据保护](https://learn.microsoft.com/zh-cn/aspnet/core/security/data-protection/configuration/overview)、[横向扩展 SignalR](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/scale)
- [Redis 分布式锁](https://redis.io/docs/latest/develop/clients/patterns/distributed-locks/)（redis.io）
- PostgreSQL：[高可用、负载均衡与复制](https://www.postgresql.org/docs/current/high-availability.html)（postgresql.org）
- [Kubernetes 水平 Pod 自动扩缩](https://kubernetes.io/zh-cn/docs/concepts/workloads/autoscaling/horizontal-pod-autoscale/)（kubernetes.io）
