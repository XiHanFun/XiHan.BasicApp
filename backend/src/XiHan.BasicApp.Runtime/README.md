# XiHan.BasicApp.Runtime

Tier 0 基座：把框架的持久化、租户与管道接到 BasicApp 的约定上。提供能力 `basicapp.runtime@1`，各能力包在清单里依赖它。

| 类型 | 用途 |
| --- | --- |
| `SqlSugarRuntime.Configure` | SqlSugar 方式一回调：`XiHan:Bindings:db` 的连接串与 `provider`（缺省 PostgreSQL）、`AopEvents.DataExecuting` 填操作人、框架数据库记录的表名与列名 snake_case（BasicApp 的实体都显式写 `[SugarTable]` / `[SugarColumn]`）；协议约定由框架随后施加。租户分片的绑定由框架按租户属性 `ConnectionString` / `DatabaseProvider` 推出后交到同一回调 |
| `AuditorStampMiddleware` + `AuditorStamp` | Transaction 阶段把当前主体 ID 放进异步本地值，回调据此填 `CreatedBy` / `ModifiedBy` / `DeletedBy`。方式一的 `ConnectionConfig` 在装配时只建一份、没有作用域，回调拿不到作用域服务，异步本地值是能读到当前主体的方式（N0 冒烟结论） |
| `CacheInvalidationMiddleware` + `CacheInvalidation` | 读穿缓存的失效推到工作单元之后：Transaction 阶段开头、排在框架工作单元中间件之前开一段范围，调用里经 `CacheInvalidation.RemoveAsync` / `RemoveManyAsync` 的失效只记下，工作单元提交或回滚之后才删键（回滚了照样删，同一缓存的键一次往返）。缓存未命中时经 `StoreScope` 在独立工作单元里读库、看不到未提交的写入，提交前失效会让同一请求或并发请求把旧数据写回缓存；管道之外（种子、作业）即刻删除。Access 的授权类缓存、Identity 的会话门禁与 Tenancy 的套餐门控都经它失效 |
| `DemoReadOnlyMiddleware` + `DemoModeOptions` | 只读演示环境（`BasicApp:Demo:ReadOnly`）：Authorize 阶段开头、排在授权之前，来源是 HTTP、gRPC、MCP 的非只读操作一律 403（`RUNTIME_DENIED_001`），`SessionOperations` 里的会话操作（登录、刷新、退出、切换租户、模仿登录等）照常；没有来源的内部调用与作业、消息派发、工作流不受影响。宿主写入类普通端点（上传）由审计过滤器同样拒绝，站点解析把开关带给前端 |
| `TenantScopedQuery.ForAsync<T>` | 包内 `Queries/` 的起手式：按实体落点取连接（`SqlSugarUnitOfWork.ConnectionFor`），补软删除、租户与实体过滤器（数据范围维度等）的条件；`OwnedByCurrentTenantOrPlatform` / `OwnedByCurrentTenant` 给 `IOwnedByTenant` 实体用 |
| `FilterEnums` / `FilterTimes` | 列表筛选值的解析：多选枚举 `FilterEnums.Of`、单选枚举 `FilterEnums.One`、时刻 `FilterTimes.Of`；认不出为空，由调用方报筛选不支持 |
| `OwnOrPlatform` | 按编码取一份定义（打印模板、报表）：租户先用自己的，没有再用平台开放的；平台一侧只取平台的 |
| `DataScopeQuery` | 数据范围：取当前主体的判定（没装 Access 即不受限），`ApplyDataScope` 按归属人列 / 部门列、`ApplyDataScopeByCreator` 按审计列 `CreatedBy` 套到查询上 |
| `TransactionLocks` | 事务级的按键锁（PostgreSQL 咨询锁）：保护「先查重再写入」中间的空档，提交或回滚时释放；其他库不加锁 |
| `DatabaseProviders` / `SnakeCaseNaming` | 库类型名映射；框架数据库记录的命名约定 |
| `ISecretProtector` | 可逆加密（ASP.NET Core Data Protection）：按用途隔离，密文带 `dp:` 前缀，解不开即失败、不回退明文；多实例共享密钥时配 `BasicApp:DataProtection:KeysDirectory` |
| `RuntimePermissions` + `RuntimeMessages` | 宿主普通端点用到、不归哪个能力包的权限码，进权限目录：`runtime.cloud-events.deliver`（CloudEvents 入站端点 `/events`，平台侧，只授给服务账号或服务角色）；显示名在 `Localization/<区域>.json` |

## 配置

```json
{ "XiHan": { "Bindings": { "db": { "type": "connection:relational", "value": "Host=…;Database=…", "provider": "postgresql" } } } }
```

数据库是启动硬要求：绑定缺失以 `RUNTIME_VALIDATION_001` 中断启动，不回退到任何内存实现。

BasicApp 的实体显式写表名、列名、长度、可空与说明（`[SugarTable]` / `[SugarColumn]`，长文本另标 `[LongText]`），架构测试 `EntityMappingTests` 守住。框架的数据库记录不带这些特性，表名与列名按 snake_case 推出，没写长度与类型的字符串列一律 `varchar(512)`（`SqlSugarRuntime.DefaultStringLength`）；写了 `[LongText]` / `[StringLength]` / `[MaxLength]` 的列交给框架约定（长文本或声明的长度），集成测试 `PersistenceMappingTests` 守住。
