来源：https://basicapp.docs.xihanfun.com/backend/database

# 数据库配置

本页讲 BasicApp 的数据层：支持哪些库，平台库怎么连，读写分离与 SQL 日志怎么配，租户独立库怎么接，代码里怎么访问数据，表怎么建出来，测试用什么库。适用于后端开发者与部署人员。

<ArchDatabaseTopologyDiagram />

## 概念

### 数据层由什么组成

BasicApp 的 ORM 是 SqlSugar，经框架的 SqlSugar 持久化接入。框架负责仓储、工作单元、实体落点、租户与软删除条件、并发戳，见框架的 [SqlSugar 持久化](https://framework.docs.xihanfun.com/persistence/sqlsugar)与[工作单元](https://framework.docs.xihanfun.com/persistence/unit-of-work)。应用只做一件事：提供一个连接配置回调（`SqlSugarRuntime`），说明连哪个库、表名列名怎么取、操作人怎么填、要不要挂从库和 SQL 日志。

业务数据层只用这一套 ORM，不另引入 EF Core。这样落点规则、租户过滤、软删除与建表约定只维护一份，各包写出的查询行为一致。

### 三种库

| | 平台库主库 | 平台库从库 | 租户独立库 |
| --- | --- | --- | --- |
| 放什么 | 平台库实体（账号、角色、租户、菜单、参数等）、共库租户的租户库实体、框架记录（租户目录、权限授予、操作审计、发件箱、作业等） | 主库的只读副本 | 一个租户的租户库实体（部门、文件、通知、日志、聊天等） |
| 谁来读写 | 会写的工作单元（读写都在这里）、钉主库的读、共库租户的全部调用 | 只读工作单元的读 | 这个租户的调用、平台扫租户库的后台工作 |
| 连接 | `default` | 挂在 `default` 上 | `shard`（带分片的调用才有） |
| 怎么配 | 服务绑定 `XiHan:Bindings:db` | `BasicApp:Database:Replicas` | 租户的隔离方式与连接串，存在租户目录 |
| 必需 | 是 | 否 | 否 |

实体属于哪一侧，由它的基类决定，见[数据模型](./data-model)与[实体基类](./entity)。

### 取舍

| 方案 | 好处 | 代价 |
| --- | --- | --- |
| 单库（缺省） | 结构最简单，一次调用的写入都在一个事务里，备份与升级只有一个库 | 读写都压在一个库上 |
| 加从库 | 列表、报表这类只读查询分到从库，主库压力下降 | 复制有延迟，跨调用不保证读到自己刚写的；多一组库要运维与监控 |
| 独立库租户 | 物理隔离，能单独备份、迁移，放到客户指定的位置；一个库升级失败只影响这一个租户 | 连接、备份、升级都按库计；跨库写入不是两阶段提交 |

选择建议：

- 起步用一个 PostgreSQL 单库。没有既定的 MySQL 或 SQL Server 运维体系时，优先选 PostgreSQL：它是缺省库，从库也只在它上面实测过。
- 主库忙时先看慢 SQL 与索引（见[SQL 日志](#sql-日志)），再考虑从库；从库解决的是读的量，不解决慢查询。
- 独立库只给有合规、数据量或单独备份要求的租户，其余租户用共库，两种方式可以混用，见[多租户 SaaS](./multi-tenancy#共库还是独立库)。

## 支持的数据库

| 库 | `provider` | 要求 | 说明 |
| --- | --- | --- | --- |
| PostgreSQL | `postgresql` | 14 及以上 | 缺省库 |
| MySQL | `mysql` | 8.0.13 及以上，字符集 utf8mb4 | 软删除实体的唯一索引是函数索引，8.0.13 起才有 |
| SQL Server | `sqlserver` | 实测 2022，库要打开 `READ_COMMITTED_SNAPSHOT` | 字符串列建成 `nvarchar`。缺省的读已提交是加锁读，读未提交的行要等写入方结束，在调用事务之外另开连接的读会一直等到超时。还没有表的新库由结构升级打开这个选项；已有表的库没打开即升级失败，由 DBA 执行 `ALTER DATABASE [库名] SET READ_COMMITTED_SNAPSHOT ON` |
| Oracle | `oracle` | 尚未完成，不能用于部署 | 能建表，但 Oracle 把空字符串当 NULL，框架与 BasicApp 按空字符串存取的值还没有改完；库是 DBA 事先建好的用户（不经 `CreateDatabase` 建），字符串列建成 `nvarchar2`，最长 2000 个字符 |
| SQLite | `sqlite` | — | 只给测试用 |

CI 在 PostgreSQL、MySQL、SQL Server 上各跑一遍集成测试（见[测试库](#测试库)），日常的集成测试用 SQLite。

各库的差异由 ORM 与框架约定抹平，实体照常写：

- 字符串列的长度按字符计。SQL Server 与 Oracle 建成 Unicode 类型（`nvarchar` / `nvarchar2`）；超过 2000 个字符的列写 `[LongText]`（Oracle 的 `nvarchar2` 装不下），长文本列不能进索引。
- 索引键不超过 MySQL 的 3072 字节（utf8mb4 每字符 4 字节）与 SQL Server 的 1700 字节（每字符 2 字节）：单列字符串索引最长 768 个字符，组合索引按各列之和算。集成测试 `ColumnWidthTests` 逐个核对全部实体。
- 日期时间列精度到微秒（MySQL `datetime(6)`、Oracle `timestamp(6)`），`DateTimeOffset` 按 UTC 存取。
- 软删除实体的唯一索引只约束未删除的行：PostgreSQL、SQL Server 是带条件的索引，MySQL 与 Oracle 是函数索引；可空列为空的行不参与唯一，各库一致。
- 关键字搜索（`Contains` / `StartsWith` / `EndsWith`）按字面匹配，大小写照各库自己的规则：PostgreSQL 与 Oracle 区分大小写，MySQL 与 SQL Server 按库的排序规则（缺省不区分），SQLite 只对 ASCII 字母不区分。

## 平台库连接

连接写在框架的服务绑定 `XiHan:Bindings:db`，主值是连接串，属性 `provider` 是库类型：

::: code-group

```json [appsettings.Development.json]
{
  "XiHan": {
    "Bindings": {
      "db": {
        "type": "connection:relational",
        "value": "Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=postgres;Password=postgres;Maximum Pool Size=200",
        "provider": "postgresql"
      }
    }
  }
}
```

```bash [环境变量]
XiHan__Bindings__db__type=connection:relational
XiHan__Bindings__db__provider=postgresql
XiHan__Bindings__db__value=Host=<主机>;Port=5432;Database=<库名>;Username=<用户>;Password=<密码>
```

:::

- 数据库是启动硬要求：绑定缺失或为空即 `RUNTIME_VALIDATION_001` 中断启动，不回退到任何内存实现。
- `provider` 不写即 `postgresql`（也认 `postgres` / `pgsql` / `npgsql`），另认 `mysql`、`sqlserver`（`mssql`）、`oracle`、`sqlite`；写了别的即 `RUNTIME_VALIDATION_002`。
- 不提交真实连接串：`appsettings.json` 不写绑定，本机开发写在 `appsettings.Development.json`（上面是仓库里自带的本机开发值），部署用环境变量（`docker-compose.yml` 即如此）或 Kubernetes Service Binding。
- 库不存在时：`BasicApp:Schema:CreateDatabase`（缺省 `false`，开发环境打开）为 `true` 才经各库的维护库建库，连接账号要有建库权限；关着时库名写错会启动失败，而不是悄悄建一个空库。

框架在 `XiHan:Persistence:SqlSugar` 下还有几项与连接有关的设置：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `CommandTimeoutSeconds` | `300` | 语句超时（秒），对特性建出的每个连接生效。个别长任务在调用点用 `Ado.CommandTimeOut` 临时调大 |
| `HealthProbeIntervalSeconds` | `15` | 健康项 `persistence.sqlsugar.database` 的重探间隔，也是单次探测的超时 |
| `InitTables` | `false` | 启动时按已登记的实体建表，只用于开发与测试，见[建表策略](#建表策略) |

## 读写分离

`BasicApp:Database:Replicas` 给平台库配从库：

```json
{
  "BasicApp": {
    "Database": {
      "Replicas": [
        { "ConnectionString": "Host=<从库主机>;Port=5432;Database=<库名>;Username=<用户>;Password=<密码>", "HitRate": 10 }
      ]
    }
  }
}
```

| 键 | 说明 |
| --- | --- |
| `Replicas:<n>:ConnectionString` | 从库连接串，必填；空着即启动失败 |
| `Replicas:<n>:HitRate` | 读权重，正整数，数字越大分到的读越多；不写即用框架的 `DefaultHitRate` |

从库的健康探测与摘除在框架的 `XiHan:Persistence:SqlSugar:Replicas`：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `DefaultHitRate` | `10` | 没写权重的从库用的权重 |
| `HealthCheck` | `true` | 周期探测从库；关掉后从库宕机时，分到它的读直接失败 |
| `HealthCheckIntervalSeconds` | `30` | 探测间隔 |
| `FailureCooldownSeconds` | `120` | 从库探测失败后，要过了这段时间并且再次探测成功才恢复读流量，避免抖动 |

读怎么分：

- 只读工作单元（动词 `get` / `list` 或声明了 `ReadOnly = true` 的操作）的读按权重分到从库。
- 会写的工作单元从第一条读开始就钉在主库：写之前的判重、取并发戳不能读到落后的数据。提交之后同一作用域里的读也留在主库。
- 决定授权的读（会话门禁、角色指派、权限规则、访问策略等）经 `StoreScope.ReadPrimaryAsync` 钉在主库。这些结果会进缓存，读到落后的从库时，被撤销的权限要等缓存过期才失效。
- 探测把连不上的从库摘掉；全部不可读时读回到主库。健康项是 `persistence.sqlsugar.replicas`。探测只看连通，复制延迟要另外监控。

从库只给平台库。回调只把从库挂到 `default` 连接上，独立库租户的读写都走它自己的库；主库不同的连接共用从库是装配错误（`PERSISTENCE_VALIDATION_009`）。多实例部署时的清单与注意事项见[多实例集群](/deployment/cluster#读写分离)。

## SQL 日志

`BasicApp:Database` 下还有几项诊断开关，日志类别是 `XiHan.BasicApp.Sql`：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `LogSql` | `false` | 记录每条 SQL（`Information`），日志量大，只在排查时打开 |
| `LogSqlErrors` | `true` | 记录执行出错的 SQL（`Error`） |
| `LogSlowSql` | `true` | 记录慢 SQL（`Warning`） |
| `SlowSqlThresholdMilliseconds` | `1000` | 慢 SQL 阈值，只影响记录，不影响执行 |

只记语句，不记参数值；超过 4000 个字符的语句截断后记录。开关写成 `true` / `false` 以外的值、阈值不是正整数，启动即失败。

## 连接配置回调

宿主这样装配持久化：

```csharp
.UseFeature(new SqlSugarPersistenceFeature(SqlSugarRuntime.ConfigureWith(builder.Configuration)) { DiffLog = DiffLogBuffer.IsLogged })
```

回调对 `default` 连接调用一次，带分片的调用再对 `shard` 连接调用一次，做这些事：

| 项 | 内容 |
| --- | --- |
| 库类型与连接串 | 读绑定 `db`；分片连接的绑定由框架按租户目录推出后交进来 |
| 命名约定 | 只给框架的数据库记录：表名、列名 snake_case（`AuditRecord` → `audit_record`）。BasicApp 的实体显式写 `[SugarTable]` / `[SugarColumn]`，不经这条约定 |
| 操作人 | `AopEvents.DataExecuting` 填 `CreatedBy` / `ModifiedBy` / `DeletedBy`，见[实体基类](./entity) |
| 字符串缺省长度 | 框架记录里没有 `[LongText]` / `[StringLength]` / `[MaxLength]` 的字符串列一律 `varchar(512)`；BasicApp 的实体在 `[SugarColumn]` 里写长度 |
| 建表只增不改 | 已有的表不删列、不改列。SqlSugar 缺省会删掉实体里没有的列、按实体改已有列的类型、长度与可空，正式库上会丢数据或改写大表 |
| 差异日志 | 全审计实体（`AppAuditedEntity` 一系）的写入带差异事件，供数据变更日志使用；标了 `[DiffLogIgnored]` 的实体除外 |
| 从库与 SQL 日志 | 按 `BasicApp:Database` 挂上，从库只挂在 `default` 上 |

框架随后施加它的协议约定：主键、并发戳（长度 32）、软删除、租户列、`DateTimeOffset` 按 UTC 往返、日期时间列精度、SQL Server 与 Oracle 的 Unicode 字符串列、可空列。

## 租户独立库

### 实体落在哪个连接

作用域客户端带 `default` 连接，独立库租户的调用再多一个 `shard` 连接。框架按顺序决定实体落点：

1. 实体带 `[Tenant(configId)]`，或登记仓储时指定了命名连接的，落那个连接；
2. 实现 `IMultiTenant` 且客户端有 `shard` 连接的，落分片连接；
3. 其余落默认连接。

所以平台库实体永远在平台库，独立库租户的账号、角色也在平台库；共库租户的调用没有 `shard` 连接，租户库实体与平台库同库，靠 `tenant_id` 过滤。

### 连接串从哪来

隔离方式与连接串由平台管理员经 `tenants.configure-database` 设在租户上（开通步骤见[多租户 SaaS](./multi-tenancy#共库还是独立库)）：

1. 连接串经 `ISecretProtector` 加密后存进 `SysTenant`，并同步到框架租户目录（`tenant_record` 的 `ConnectionString` / `DatabaseProvider` 属性），目录里存的也是密文。
2. 带租户的调用到来时，框架的分片解析器按租户目录取出分片；Runtime 的 `ProtectedTenantShardResolver` 包在它外面，解密后交给持久化建 `shard` 连接。
3. `tenants.initialize-database` 在这个库里建库（Oracle 除外）、只建租户库实体的表、登记当前结构版本；成功即就绪，失败把原因写回租户，改连接后可以重试。

独立库的库类型不写即与平台库相同，也可以不同。

### 出错时

| 码 | 含义 |
| --- | --- |
| `RUNTIME_UNAVAILABLE_004` | 租户连接串解不开（数据保护密钥换了，或密文被改过）。这个租户的调用失败，不降级为共库 |
| `RUNTIME_UNAVAILABLE_007` | 独立库没有升级到当前结构版本。这个租户的调用一律 503，平台一侧不受影响，见[表结构升级](./upgrade#租户独立库) |
| `RUNTIME_UNAVAILABLE_008` | 配了独立库还没初始化就绪。这个租户的调用一律 503，后台也不往这个库里写日志；平台管理员初始化之后即可用 |
| `RUNTIME_UNAVAILABLE_005` | 初始化、升级或读取独立库的结构版本失败。初始化时记在租户上（操作照常返回、状态为失败）；命令行升级有库失败时以它结束 |
| `RUNTIME_VALIDATION_005` | 对没有独立库的租户（共库，或目录里没有连接串）做独立库的初始化或升级 |

::: warning 跨库写入不是两阶段提交
工作单元在第一次写入时开事务，之后首次取用的连接再补开；提交与回滚逐连接进行，是顺序提交：第二个连接提交失败时第一个已经提交。需要严格原子的写入放在同一个库里。租户开通只写平台库（租户与框架租户目录在同一个工作单元里）；独立库的建库建表是单独的操作 `tenants.initialize-database`，结果写回租户，失败可改连接后重试。
:::

## 数据访问

| 场景 | 用什么 | 约束 |
| --- | --- | --- |
| 按 ID 取、按规约列、计数、增删改、批量 | `IRepository<TEntity, Guid>`（Feature 里 `AddGeneratedRepositories()` 登记），见框架的[仓储](https://framework.docs.xihanfun.com/persistence/repositories) | 自动处理租户、软删除、并发戳、时间；`EntityQuery` 的 `Take` 只收 1–1000，超过是 400 `PERSISTENCE_VALIDATION_005` |
| 分页、投影、联表、聚合 | 包内 `Queries/`，用 `ISqlSugarClient` | 必须以 `await TenantScopedQuery.ForAsync<T>(context)` 或 `ForAsync<T>(client, context)` 起手：按落点取连接，补软删除、租户与实体过滤器（如数据范围）的条件；平台库里分侧的实体再接 `OwnedByCurrentTenantOrPlatform(context)`（读共享）或 `OwnedByCurrentTenant(context)`（只要自己的） |
| 平台一侧的租户库实体 | Runtime 的 `SideRows` | 框架仓储要求调用带租户；平台一侧的行（租户为 `platform`）经它按侧读写，写之前开事务，与操作的其余写入一起提交 |
| 按月分表的日志 | 仓储按 `[SplitTable(SplitType.Month)]` 自动走分表入口，`EntityQuery<T>.Within(from, to)` 限定扫描的表；`Queries/` 里用 `.SplitTable(from, to)` | 不给时间范围即扫全部分表 |
| 独立于调用事务的读写 | `Runtime.Persistence.StoreScope.ReadAsync` / `ReadPrimaryAsync` / `WriteAsync` | 失败计数、会话门禁、读穿缓存的加载 |
| 后台作业逐侧读写 | `Runtime.Persistence.StoreScope.InSideAsync` | 自建作用域，独立库先绑定分片，执行完即提交、抛出即回滚 |
| 先查重再写入、又没有唯一索引可挡 | `Runtime.Persistence.TransactionLocks.AcquireAsync` | 在调用事务里按键加锁，提交或回滚时释放；PostgreSQL 用事务级咨询锁，其他数据库不加锁。能用唯一索引挡住的不用它 |
| 后台对租户库的其他工作 | 框架 `TenantShardScope` 或 Contracts 的 `ITenantScopeRunner` | 在自建作用域里、首次取持久化客户端之前按租户绑定分片 |

参数列表的查询（`Settings/Queries/ConfigQueries.cs`，节选）就是这样起手的：

```csharp
var query = (await TenantScopedQuery.ForAsync<SysConfig>(unitOfWork.ConnectionFor(typeof(SysConfig)), context).ConfigureAwait(false))
    .OwnedByCurrentTenantOrPlatform(context);
// 关键字、筛选与排序条件接在 query 上
var total = new RefAsync<int>();
var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
```

::: danger 三条容易漏的约束
- 框架没有全局查询过滤器：直接用 `ISqlSugarClient` 而不经 `TenantScopedQuery` 起手，就会漏掉租户与软删除条件，读到别的租户或已删除的行。
- 取页用 `ToStablePageAsync`，不直接调 `ToPageListAsync`：排序列的值相同时数据库不保证先后，翻页会重复或漏行，它在最后补上主键排序，前面的排序里不用再写主键。联表投影后取页用不上它，自己在最后按主键排（`PagingOrderTests` 守护）。
- 直接用客户端写入（`Insertable` 等）之前要先调 `SqlSugarUnitOfWork.EnsureTransactionAsync`，写入才在本次调用的事务里。
:::

只读操作跑在只读工作单元里，没有数据库事务，写入即 500 `PERSISTENCE_UNEXPECTED_001`（这是代码缺陷，不是调用方的错）。要补建的行放到写操作里建，读路径缺行按缺省值读。

## 建表策略

| 环境 | 方式 |
| --- | --- |
| 开发 | `XiHan:Persistence:SqlSugar:InitTables` 为 `true`（`appsettings.Development.json` 已打开）：启动时按已登记的实体建缺表、加缺列，再补建部分唯一索引 |
| 正式 | 表结构升级器在启动时执行：新库按实体建全部表；已有库先执行比台账新的升级脚本，再按实体补缺的表与列，见[表结构升级](./upgrade) |

两条路径都只建缺表、加缺列，不删、不改已有的列。给已有行的表新增非可空列时：数值、枚举、布尔、`Guid` 列在 PostgreSQL 上按 CLR 缺省值回填；非可空的字符串与日期时间列不受支持，应在实体里声明成可空，或写升级脚本先加列并回填。

只登记了仓储的实体才建表：可选模块关掉时它的表不建，见[可选模块开关](./introduction#可选模块开关)。

## 测试库

| 用例 | 库 |
| --- | --- |
| 绝大多数集成测试 | SQLite 临时库（WAL 日志模式，提交时不挡住读取），经 `BasicAppTestServer` 走完整管道 |
| PostgreSQL 用例（两库冒烟、从库读主库、并发发号、Provider 一致性、表结构升级等） | 读环境变量 `XIHAN_TEST_POSTGRES`（服务器级连接串，不含库名），测试自建临时库；没设置即跳过 |
| 整套换一种库跑 | 环境变量 `XIHAN_TEST_DB` 设为 `postgresql`、`mysql`、`sqlserver` 或 `oracle`，每个用例在 `XIHAN_TEST_POSTGRES`、`XIHAN_TEST_MYSQL`、`XIHAN_TEST_SQLSERVER`、`XIHAN_TEST_ORACLE` 指向的服务器上建临时库（Oracle 是临时用户，连接账号要能建用户）；选了库却没配服务器即失败，不悄悄退回 SQLite。直接用 SQLite 语句准备数据的用例固定在 SQLite 上 |

CI（`.github/workflows/ci.yml`）的主作业起 `postgres:19-alpine` 服务并设置 `XIHAN_TEST_POSTGRES`；另有一组作业按库各跑一遍集成测试（PostgreSQL 19、MySQL 9.7、SQL Server 2025），测试库关掉刷盘以缩短建表时间。每种库分 3 片并行：`.github/scripts/test-shard.mjs` 按 `test-weights.json` 里这种库上各测试类的实测耗时把类均衡分到各片（没测过的类按平均单例耗时估），每片自己起库，只跑分到的类（`--filter-class`）。

::: details 各片耗时不均时重算权重、本机复现某一片
- 重算权重：用 `gh run download` 下载一轮全绿 CI 的各片结果，交给 `.github/scripts/test-weights.mjs` 重新生成 `test-weights.json`。
- 复现某一片：先用测试程序的 `-list methods/json -noColor` 列出方法，再用 `test-shard.mjs` 算出这一片的类，从失败的类开始用 `pwsh -File backend/scripts/Test-Project.ps1 Integration -Class <类名>` 跑，本机不整片跑。
:::

## 进阶与大型项目建议

- **连接池与实例数**：每个实例各有自己的连接池，上限写在连接串里：开发配置、正式环境模板与 `docker-compose.yml` 是 `Maximum Pool Size=200`，不写即驱动的缺省 100。实例数乘以上限，要留在数据库的最大连接数以内；PostgreSQL 的 `max_connections` 缺省只有 100，不跟着调大，并发高时不是排队等连接，而是报 `53300: sorry, too many clients already`。`docker-compose.yml` 已设为 300；自己装的数据库用 `ALTER SYSTEM SET max_connections = 300` 改，重启数据库后生效。独立库租户多时，连接数按库累加。
- **慢查询先治**：`LogSlowSql` 缺省开着，先按慢 SQL 补索引、改查询（列表的筛选与排序列应有索引，见[数据模型](./data-model#索引与唯一性)），再考虑从库。
- **把重读分到从库**：列表、报表写成只读操作（`get` / `list` 或 `ReadOnly = true`），才会分到从库；写操作里的读一律在主库。
- **独立库的运维**：每个独立库都要纳入备份与升级。升级时某个库失败只让这个租户暂不可用，管理员在维护页里预览与重试，见[表结构升级](./upgrade#租户独立库)。
- **把一部分表放到别的库**：框架支持命名连接（`XiHan:Persistence:SqlSugar:Connections:<名>`，实体用 `[Tenant(configId)]` 或登记时指定连接），BasicApp 自带的实体没有用到。用之前要想清楚：跨连接的写入同样是顺序提交，不是两阶段提交。

## 常见问题

**启动报 `RUNTIME_VALIDATION_001`。** 没有配 `XiHan:Bindings:db` 或值为空。本机开发确认用的是 `Development` 环境，部署确认环境变量名是双下划线 `XiHan__Bindings__db__value`。

**SQL Server 上请求偶尔一直等到超时。** 库没有打开 `READ_COMMITTED_SNAPSHOT`，在调用事务之外另开连接的读被写锁挡住。按[支持的数据库](#支持的数据库)里的语句打开。

**保存之后马上刷新列表，看到的还是旧值。** 配了从库，列表读的是还没复制到的从库。这是读写分离的固有代价；需要立刻看到的读，放在写操作里返回，或让这个读操作不声明只读。

**某个独立库租户的调用全部失败。** 看错误码：`RUNTIME_UNAVAILABLE_004` 是连接串解不开（检查数据保护密钥是否在各实例间一致），`RUNTIME_UNAVAILABLE_007` 是这个库没有升级到当前结构版本，`RUNTIME_UNAVAILABLE_008` 是这个库还没初始化。

**自己写的查询读到了别的租户的行。** 没有以 `TenantScopedQuery.ForAsync` 起手，见[数据访问](#数据访问)。

## 延伸阅读

- [数据模型](./data-model) · [实体基类](./entity) · [表结构升级](./upgrade) · [多租户 SaaS](./multi-tenancy)
- [多实例集群](/deployment/cluster) · [配置参考](/configuration)
- 框架：[持久化总览](https://framework.docs.xihanfun.com/persistence/overview) · [SqlSugar 持久化](https://framework.docs.xihanfun.com/persistence/sqlsugar) · [租户分片](https://framework.docs.xihanfun.com/multi-tenancy/sharding)
