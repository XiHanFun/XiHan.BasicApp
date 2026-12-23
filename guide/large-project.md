来源：https://basicapp.docs.xihanfun.com/guide/large-project

# 大型项目路线

本页给项目变大以后的团队：多个业务域、几个团队并行开发、要按租户售卖或给个别客户做物理隔离、单个实例扛不住。按「模块怎么分、租户与数据怎么隔离、性能、集群、团队的质量门禁」走一遍，每一项先说源码里现在是怎样，再给取舍建议，细节链到专题页。还没把系统跑起来的，先走[新手路线](./beginner)。

<GuideLargeProjectDiagram />

## 模块划分

后端由能力包组成，按 Tier 分层，用 `AppPackageRanks` 的秩表示：Contracts `0`、Runtime `1`、Identity `10` 到 Access `13`、平台能力 `20`、可选模块 `30`、宿主 `100`。架构测试 `TierDependencyTests` 只允许引用秩严格更小的包，所以**秩相同的包互相引用不了**。自己的业务包按 `AppPackageRanks.Module` 声明（写法见[动手加一个业务功能](./first-feature)），它们之间也一样。

同层的包要协作，只有两条路：

| 方式 | 怎么做 | 适合 | 代价 |
| --- | --- | --- | --- |
| `Contracts` 里的接口 | 接口与记录类型放进 `Contracts`，实现方在自己的 Feature 里登记，消费方以 `IEnumerable<>` 注入、要处理没有实现的情形 | 要立即拿到结果，如下单前校验库存 | `Contracts` 是 BasicApp 的基座包，往里加接口就是改内核，跟进上游时要合并 |
| 领域事件 | 发出方在 Feature 里 `AddDomainEvent(Topics.X, …)`，订阅方 `AddMessageHandler<THandler>(Topics.X)`；事件随业务写入同一事务进发件箱 | 结果可以稍后到，如出库后更新统计 | 至少一次投递，处理器要按消息 ID 幂等；跨实例要消息代理 |

现有的跨包接口（`IEditionGate`、`ITemporaryFiles`、`IOrganizationDirectory` 等）与事件的写法见[架构总览](../backend/introduction)和[缓存与异步](../backend/caching)。

**取舍建议**：

- 一个新功能只是现有业务域里多一种资源，就放进原包，不新建包。有了自己的实体、权限与页面，别的包只需要经一两个接口知道它时，才值得拆包。拆得越细，Contracts 里的接口越多、登记越多。
- 能用事件就不用同步接口：事件不改 `Contracts` 的接口面，发出方也不用等订阅方。只有「没有结果就做不下去」的调用才写接口。
- 包与团队一一对应。每个团队负责自己包的操作 ID、权限码、页面登记与错误码，这几样在动手前先定（见[动手加一个业务功能](./first-feature)的「先定契约」），前端模块 `src/modules/<包>` 跟着包走。
- 可选模块由 `BasicApp:Modules:<名>:Enabled` 开关，关掉后操作、权限、页面、作业与端点都不出现，表也不建。开关列在宿主的 `HostModules` 里，自己的包要能关，就在那里加一项并在 `BasicAppHost` 里按它装配，见[新增能力包](../backend/package)。部署方用不到的模块关掉，菜单与表都更少。

## 多租户与数据隔离

租户只从令牌的 `tenant` 声明解析，不接受查询串或请求头指定。实体先分两类：

| 实体 | 基类 | 落在哪 | 用在 |
| --- | --- | --- | --- |
| 租户库实体 | `TenantScoped*`（实现 `IMultiTenant`） | 共库租户在主库、按 `tenant_id` 过滤；独立库租户在它自己的库 | 业务数据：单据、档案、仓库 |
| 平台库实体 | `AppEntity`、`AppAuditedEntity` 等，不实现 `IMultiTenant` | 始终在主库 | 平台统一管理的数据（租户、套餐、菜单），以及平台与各租户各有一份的配置（如存储配置，用 `OwnerTenantId` 分侧） |

租户的隔离方式有两种，开通时选，独立库就绪后不能再改：

| | 共库（`Field`，缺省） | 独立库（`Database`） |
| --- | --- | --- |
| 开通 | 建租户、建管理员即可用 | 中间多两步：`tenants.configure-database` 配连接，`tenants.initialize-database` 建库建表 |
| 隔离 | 逻辑隔离：框架按 `tenant_id` 严格相等过滤，没有租户上下文时什么都查不到 | 物理隔离：可以单独备份、迁移，放到客户指定的位置 |
| 库类型 | 与主库相同 | `postgresql`、`mysql`、`sqlserver`（另认只给测试用的 `sqlite`），可以与主库不同 |
| 升级 | 随主库一起升级 | 逐库升级；某个库失败只让这个租户暂不可用，平台库失败才中断启动 |
| 跨租户统计 | 一条 SQL | 逐库汇总 |
| 事务 | 同库 | 同时写主库与租户库是顺序提交，不是两阶段提交 |

**取舍建议**：

- 缺省用共库。只给合同里写明要物理隔离、或数据量大到要单独扩容的租户开独立库；独立库的数量就是运维要管的库的数量。
- 共库的隔离靠查询条件，所以直查一律以 `TenantScopedQuery.ForAsync<T>` 起手：直接用 `ISqlSugarClient` 不经它，就会漏掉租户与软删除条件，框架没有全局查询过滤器兜底。
- 要原子完成的写放在同一个库里；跨主库与租户库的写，按「后一步失败可重试」来设计。

租户之内，同一个操作对不同的人还要再收窄两层，三层依次生效：

| 层 | 回答 | 要点 |
| --- | --- | --- |
| 权限码 | 能不能调这个操作 | 租户主体还要与套餐白名单求交，套餐是商业边界，见[权限管理](../backend/permission) |
| 数据范围 | 能看、能动哪些行 | 五种范围（`SelfOnly`、`DepartmentOnly`、`DepartmentAndChildren`、`All`、`Custom`）在查询处显式套用；与组织无关的划分（客户、门店）用业务维度，登记后自动过滤 |
| 字段安全 | 行里哪些字段能读、能改 | 同一接口、不同人看到的详细程度不同时用；某类人永远不该看的字段，直接不放进响应 |

大型项目里数据范围的注意点：被过滤的列（归属人、部门、维度列）要建索引；几万人的 `Custom` 范围会展开成几万个键的 `IN` 条件，看全公司就直接给 `All`。完整规则见[数据权限与字段安全](../backend/data-permission)与[多租户 SaaS](../backend/multi-tenancy)。

## 性能

| 手段 | 现状 | 建议 |
| --- | --- | --- |
| 缓存 | 不配 Redis 时是进程内缓存（`XiHan:Caching:InMemory`：最多 10000 项，缺省存活 300 秒）；配了 Redis 是本机加 Redis 的两级缓存，写入经 Redis 频道让各实例的本机层失效 | 时长按「能容忍多久不一致」定，决定授权的数据取短；不把几百 KB 的大对象放进共享缓存；多个环境共用 Redis 时用 `XiHan:Caching:Redis:KeyPrefix` 区分 |
| 读写分离 | `BasicApp:Database:Replicas` 列从库与读权重；健康探测、摘除与恢复在 `XiHan:Persistence:SqlSugar:Replicas` | 只对平台库生效。只读操作（动词 `get`、`list` 或声明 `ReadOnly = true`）读从库，会写的读写都走主库，授权相关的读钉在主库，所以从库延迟不影响权限判定；独立库租户不走从库 |
| 分页 | `page.size` 1–500，`filters` 最多 32 条、`sorts` 最多 8 条，超出即 400 | 不要靠调大每页条数导数据，导出走导出中心；排序与筛选只开放有索引的字段 |
| 批量 | 批量操作一次 1 到 100 个主键，逐项返回成功与失败 | 前端分批提交，逐项展示失败原因 |
| 后台工作 | 定时任务存在关系库里、整个集群只跑一次；导出中心、导入任务在后台执行；领域事件经发件箱异步投递 | 超过一次请求能承受的工作都放到后台：导出一次最多一百万行，更大的按条件拆开 |
| SQL 观测 | 慢 SQL 缺省记录（阈值 `BasicApp:Database:SlowSqlThresholdMilliseconds`，1000 毫秒） | 压测时看慢 SQL 与回源次数是否随实例数线性增长 |

各项细节见[缓存与异步](../backend/caching)、[数据库配置](../backend/database)、[定时任务](../backend/scheduling)、[文件与存储](../backend/file)与[接口对接指南](../api-guide)。

## 集群

单实例时所有缺省实现都在进程内，不需要任何外部服务；扩成多个实例前，下面几样要先换成共享的：

| 项 | 单实例 | 多实例要做的 |
| --- | --- | --- |
| 缓存 | 进程内 | 配 Redis（绑定 `cache`），否则一个实例的失效别的实例看不到，授权变更会有窗口 |
| 领域事件与消息 | 进程内投递 | 配一个消息代理：RabbitMQ（绑定 `queue`）或 Redis Streams（`queue` 绑定类型为 `cache:distributed`）。两个都配启动即报错 |
| 实时推送 | 只送到本实例的连接 | 配了 Redis 即接 SignalR 的 Redis 背板，推送跨实例送达 |
| 文件 | 本地目录 | 多个实例挂同一个共享目录，或改用 S3 兼容存储；`XiHan:ObjectStorage:SignedUrls:Secret` 各实例相同 |
| 定时任务 | — | 不用改：调度存在关系库里，同一次触发在集群里只跑一次 |
| 导出与导入 | 进程内执行 | 不用改，但任务跟着接到它的实例走，滚动发布会让进行中的任务记为中断 |

配了 Redis 或消息代理而连不上时，宿主启动即失败，不会悄悄退回进程内实现。部署层面的做法（节点、负载均衡、密钥与目录的共享）见[多实例集群](../deployment/cluster)。

**取舍建议**：先把单实例的瓶颈看清再扩。多数中后台的瓶颈在数据库，加实例不如先加索引、开从库、把大查询挪到后台；确实要扩时一次把 Redis 与消息代理配齐，不要只配一半。

## 团队的质量门禁

多人并行时，约定靠门禁守，不靠评审记忆。本地与 CI 用的是同一套门禁，只是测试在本地只跑改动影响到的，全部测试由 CI 跑：

| 门禁 | 守什么 | 在哪跑 |
| --- | --- | --- |
| Release 构建 | 警告即错误：缺 XML 文档、操作没显式写 `Expose`（`XHG004`）、请求类型没登记序列化（`XHG002`） | `dotnet build backend/XiHan.BasicApp.slnx -c Release` |
| 架构测试 | 依赖方向与同层不引用（`TierDependencyTests`）、目录白名单与 10 个区域文件的键集（`PackageStructureTests`）、实体映射写法（`EntityMappingTests`）、操作与权限码文法（`OperationContractTests`）、协议暴露（`OperationExposureTests`）、稳定级别（`StabilityTests`）、DTO 写法、XML 文档格式与配置项 | `backend/test/XiHan.BasicApp.Architecture.Tests` |
| 集成测试 | 经真实 HTTP 验证权限、租户隔离、事务、取消与错误码；页面登记与前端视图双向核对（`PageViewsTests`） | 缺省用 SQLite；CI 另在 PostgreSQL、MySQL、SQL Server 上分片跑全量 |
| 契约漂移 | 后端重新导出的 `openapi.json` 与入库的一致，再生成的契约层也没有差异 | CI 的契约漂移门禁；本地是 `pnpm check` 里的 `contracts:check` |
| 前端门禁 | 类型、lint、裸 px、令牌、文案键对称、模块结构、测试位置、版权头、契约、权限码，共十项 | `pnpm check` |
| 单测、构建与冒烟 | 前端逻辑、生产构建；登录、开通租户、审批主干的端到端流程 | `pnpm test <包>`、`pnpm build`、`pnpm e2e` |

**取舍建议**：

- 生产者与消费者放进同一个提交：后端操作、导出的契约、生成的契约层、前端调用与测试一起提交，契约漂移门禁才有意义。
- 门禁失败就修代码，不放宽门禁：不删断言、不加白名单、不调低检查来换绿色。
- 跨团队改公共契约（操作 ID、权限码、页面路径、错误码）时先写清迁移顺序；不用双字段、双接口长期并存。

## 下一步

- [架构总览](../backend/introduction) · [新增能力包](../backend/package) · [多租户 SaaS](../backend/multi-tenancy) · [数据权限与字段安全](../backend/data-permission)
- [缓存与异步](../backend/caching) · [数据库配置](../backend/database) · [多实例集群](../deployment/cluster)
- 要换主题、换库、换存储、接设计器或插件，读[二次开发路线](./customization)。
