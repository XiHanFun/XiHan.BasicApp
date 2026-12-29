# 后端开发参考

真源顺序：代码与架构测试 → `docs/` 里对应的文章（清单在 `docs/.vitepress/sidebar.ts`）。两者不一致时以代码为准，并把文档改正。

## 包的组成

```text
src/XiHan.BasicApp.<包>/
├─ <包>Feature.cs          IFeature：清单（Id = xihan.basicapp.<包>、Provides basicapp.<包>@1、Requires 能力而不是包名）+ Configure 显式登记
├─ <包>Permissions.cs      权限码常量与 All（PermissionDescriptor：码、显示名、作用侧、audited、说明）
├─ <包>Pages.cs            页面登记（页面码、路由、标题键、图标、排序、读权限、缺省目录、固定标签与徽标）
├─ <包>Messages.cs         消息键常量与 Catalog
├─ <包>Errors.cs           错误码常量 <包大写>_<KIND>_<NNN>（与框架同前缀的从 101 起编）
├─ <包>JsonContext.cs      本包全部请求 / 响应 / 推送载荷的源生成上下文（枚举按字符串）
├─ Localization/<区域>.json × 10      # 有机器人回复的包另有 Localization/BotTemplates/<区域>.md × 10，邮件与短信的缺省模板同样 × 10，写在 Localization/EmailTemplates/、SmsTemplates/
├─ Domain/  Operations/<资源 Pascal>/  Queries/  Handlers/  Middleware/  Jobs/  Infrastructure/  Seeds/  Schema/
```

- 目录只许上面这些（`PackageStructureTests`，`Contracts`、`Runtime`、`Host` 例外）。新包要进 `XiHan.BasicApp.slnx`（联调框架另进 `XiHanFun.Local.slnx`）与宿主的工程引用，在宿主 `UseFeature`，并在 `<包>Feature.cs` 写 `[assembly: AppPackage(名称, AppPackageRanks.<层>)]` 声明层级：架构测试只引用宿主，从它引用到的程序集里收集包，不另设层级表；包前缀不限。Hub 用 `AddRealtimeHub<THub>(路径, 推送方法, 可调方法)` 登记，推送方法随登记导出进 `realtime.json`。
- Tier 3 可选模块照 Printing 的接法：`HostModules` 加开关、宿主 `if (modules.<名>) UseFeature`、OpenAPI 加分组、一条开关用例（关掉后页面与权限码不下发、操作 404、`/openapi.json` 照常、写错值启动即失败）。
- 审批接入：业务包实现 Contracts `Workflow/IWorkflowBusinessHandler`（描述、办理前校验、改动前校验、结论回写、中止回写、单据数据；改动前校验在转办、加签、撤回与管理员实例控制之前，批量里不过的那一项不交给引擎），`Configure` 里 `services.AddWorkflowBusiness<THandler>()`，业务码即流程定义名、重复即启动失败；发起、撤回与进度经 `IEnumerable<IWorkflowBusinessService>` 注入（Workflow 关掉时没有实现）。流程定义与实例在框架的引擎表里，列表交给框架查询（过滤、排序、分页都在存储里）：排序支持多列，请求的排序项按顺序把响应字段名映射到框架的排序白名单（第一项为主），别的列 400 `WORKFLOW_VALIDATION_104`，同一列两次或超过可排序列数由框架报 `WORKFLOW_VALIDATION_002`，不在 BasicApp 内存排序；我发起的与待办顺序固定。结论在结束节点经结果处理器同事务回写；只要「至少一次、按消息幂等」做不到状态核对的处理器（如通知），照 Workflow 的 `WorkflowNotifier` 在同一事务里先写回执表（租户 + 消息 ID 唯一）。
- 操作命名空间按资源名逐段转 Pascal：`oauth-apps` → `Operations/OauthApps`；共用 DTO 可放 `Operations/<主题>/XxxContracts.cs`。
- 跨包协作只经 `Contracts` 的接口（`IConfigValueReader`、`ITenantQuota`、`IRealtimePush`、`IMessageSender`、`IWorkbenchWidgetProvider`、`IEditionGate` 等），实现方在自己的 Feature 里登记，消费方 `IEnumerable<>` 注入时要处理没有实现的情形。
- 常驻的后台循环（轮询、发送、核对）：属于某个能力包、要随它的特性启停或参与特性健康的，由所在包的 Feature 实现 `IHostedFeature`，在 `StartAsync` 里开始、`StopAsync` 里取消并等它结束（照 `NotificationFeature`、`RuntimeFeature`），每一轮的意外异常记日志后继续。与特性无关的宿主级循环（含二开自己的）可以直接登记成 `BackgroundService`：框架 5.0.0-rc.8 起（框架 ADR-0353），宿主服务在内核启动核对通过、特性就绪之后才开始，核对失败时一个都不开始，停止时先于特性停下（`BackgroundServicesTests` 守护）。定时作业另走框架的作业调度（`AddJob`）。
- 产出给人下载的文件（导出结果、代码生成的产物包）经 Contracts `Files/ITemporaryFiles` 存成临时文件（存在调用方这一侧、带到期时间、读取不核对通用的文件权限）：业务先按自己的权限核对，再由宿主的普通端点（`Host/Endpoints`，可选模块按 `HostModules` 开关才映射，挂 `RequireXiHanPermission`、带元数据进 `openapi.json`）以附件下载，不把文件以 Base64 放进操作的响应。
- 异步解耦用领域事件（Organization → Chat 的部门群同步）：发出方的实体是聚合根、在方法里记事件，`Configure` 里 `AddDomainEvent(Topics.X, type, jsonTypeInfo, subject)`；主题常量在 `Contracts/Topics.cs`，事件记录放 `Contracts/<发出方>/`；订阅方 `AddMessageHandler<THandler>(topic)`。投递至少一次、可能乱序，处理器按处理时的当前状态核对，重复处理无副作用。

## 操作

- 操作 ID `<资源>.<动词>`（资源复数 kebab）；标准动词 `create / get / list / update / delete`，写动作用动词原形，`get` / `list` 以外的只读查询一律 `ReadOnly = true`。
- 对已有对象按标识的写入（删除、启停、授权、撤销）只给批量形态，返回 `BatchResult`，逐项 `Result`。失败项要带文案：有 `Error` 用 `BatchFailure.From(id, error)`，只有错误码用 `new BatchFailure(id, XErrors.Y, XMessages.Y.L(("id", id)))`；`key.L()` 按这次调用的区域解析，不用传上下文。
- 授权：`Permission = <包>Permissions.X`；自助操作 `Policy = "authenticated"`；匿名操作两者都不写，并登记进 `OperationContractTests` 的匿名白名单。
- 请求 / 响应是 `record`：有缺省值的属性用 `set` 不用 `init`（`ContractDtoTests`）；时间 `DateTimeOffset`（UTC）；主键 `Guid`；租户 ID `string`；`long` 保持 `long`。单字段约束用 DataAnnotations，跨字段规则实现 `IValidatableObject`。
- 文案：`<操作 ID>.title` / `.description`（资源段的 `-` 换 `_`），`openapi.tags.<资源>.name`（也是 `permissions.list` 的 `resourceName`，只给普通端点用的权限码也要登记它的资源），`permissions.<码>.name` / `.description`（`permissions.list` 按调用方区域取，界面不显示描述表里的英文）；10 个区域键集一致且与常量一一对应。
- 在同一个调用上下文里不能再调另一个操作（派生上下文共享 Items）；要改操作响应用框架的 `IOperationResponseFilter`。
- `Result` / `Result<T>` 是 struct：批量写入的逐项结果用 `FirstFailure()` 收成第一个失败，不写循环，也不用 `FirstOrDefault`；`Result<T>` 不许空成功值，可空用 `Result<Maybe<T>>`。
- 形状不定的 JSON（如零代码运行时的数据行）用 `JsonElement` / `IReadOnlyDictionary<string, JsonElement>`，框架的 Schema 生成器按「任意 JSON」写进契约；`JsonObject` 的值类型 `JsonNode?` 现在会被当成普通类型展开（已交框架会话）。

## 数据

| 场景 | 用什么 |
| --- | --- |
| 按 ID、按条件、计数、增删改、批量 | `IRepository<TEntity, Guid>`（`AddGeneratedRepositories()` 登记），自动租户、软删除、并发戳、时间。`ListAsync` 一次至多取 1000 行，多出的不报错、只是读不到：条件没有把行数限死的（整表、按租户 / 角色 / 部门 / 状态 / 一批主键取）一律用 `ListAllAsync`，`ListAsync` 只用来取一个人、一张单名下的几条。条件直接写表达式，不包 `Specification`：取一条 `FirstAsync`，有没有 `AnyAsync`，按一批主键取 `FindMapAsync` |
| 按条件改一批、清一批 | `UpdateWhereAsync` / `PurgeWhereAsync`：租户、软删除照常限定，修改时间与并发戳照常维护；只记次数、最近使用时间的传 `AsModification = false`。按分月表名写、按指定一侧写、没有租户上下文却要写租户库的，才在工作单元的连接上直接用 SqlSugar |
| 锁住行再读改（发号、扣减） | `FindForUpdateAsync` / `FindManyForUpdateAsync`，不写「不改值的更新」来占锁 |
| 分页、投影、联表、聚合 | `Queries/` 注入 `ISqlSugarClient`，以 `TenantScopedQuery.ForAsync<T>(client, context)` 起手，数据范围用 `ApplyDataScope(...)`；取页用 `ToStablePageAsync(request.Page, total, ct)`（最后补主键排序，翻页不重不漏）；枚举筛选用 `Runtime.Queries.FilterEnums.Of<TEnum>(value)` 解析，`eq` 与 `in` 同一条，单选用 `FilterEnums.One`，时刻用 `FilterTimes.Of` |
| 独立于调用事务的读写 | `Runtime.Persistence.StoreScope.ReadAsync / WriteAsync` |
| 后台对租户库的工作 | 逐侧处理用 `StoreScope.InSideAsync`（分几步直接写库的先调 `EnsureTransactionAsync`），其余用 `TenantShardScope.BindTenantAsync`（框架 ADR-0057）或 `ITenantScopeRunner` |

- 小工具用现成的，不在包里另写：选填文本 `Texts.Trimmed`、超长截断 `Texts.Clip`、平台侧判断 `TenantIds.IsPlatform`、当前一侧 `SideRows.SideOf(context)`、生效区间 `EffectivePeriod.Covers`、清理作业的保留天数 `RetentionDays.ReadAsync`、先租户后平台取定义 `OwnOrPlatform.FindAsync`。前四个与 `Covers` 都只用在内存里的值上，SqlSugar 的查询条件照旧写成列的比较。
- 库决定协议：平台库实体（租户、用户与账号、角色与授权、菜单、参数、字典、模板、存储配置……）不实现 `IMultiTenant`，用 `OwnerTenantId`（平台 = `TenantIds.Platform`）分侧；租户库实体（部门、文件、日志、通知投递……）用 `TenantScoped*` 基类，没有租户上下文时什么都查不到。
- 基类：`AppEntity` / `AppRecord` / `AppAuditedEntity` / `AppAggregateRoot` 及 `TenantScoped*` 变体。软删除实体的唯一约束写 `[EntityIndex(…, IsUnique = true, Name = "ux_<表>_<列>…")]`（框架建成部分唯一索引，并发撞上返回 `PERSISTENCE_CONFLICT_003`），不软删除的用唯一 `[SugarIndex]`。
- 映射全部显式写，不靠命名约定（缩写会被拆错）：实体 `[SugarTable(TableName = "sys_xxx", TableDescription = "<summary> 那一句")]`，每个映射属性 `[SugarColumn(ColumnName = "xxx_yyy", Length = n, IsNullable = …, ColumnDescription = "…")]`，名字小写下划线，可空与属性类型一致，字符串写 `Length`、长文本不写长度另标 `[LongText]`，不用 `[StringLength]` / `[MaxLength]`；索引名 `ix_` / `ux_` + 表名 + 列（按月分表用 `{split_table}`）。`EntityMappingTests` 守护。
- 实体字段用的枚举：只被一个实体用到的，写在那个实体的文件里（实体类之后，同一命名空间，照 OpenPlatform 的 `SysOAuthApp.cs`）；两个以上实体共用的才单独成文件（如 `SettingStatus.cs`、`DataScope.cs`），一个包几个共用枚举可以合在 `<主题>Enums.cs`。
- 条件里可空值类型判空写 `!x.HasValue`；查询 `Take` 只收 1–1000，读全量用 `ListAllAsync`，不自己翻页。
- 没有实体的原始表（代码生成导入的表、外部数据源）用 `client.Queryable<object>().AS(表名)` 读：表名只取配置里的、不接受请求给的；列名逐个经 `QueryBuilder.Builder.GetTranslationColumnName` 加引号（大小写混合的照原样），不写 `*`（Oracle 的分页不接受 `*` 与行号并列）；主库的表不经实体过滤，租户与软删的条件显式补；库报错（`SqlSugarException` / `DbException`）转成本包的 `Unavailable` 错误、带原因，不原样抛出。
- 只读操作（动词 `get` / `list` 或声明 `ReadOnly`）跑在只读工作单元里，写入即 500 `PERSISTENCE_UNEXPECTED_001`（按缺陷处理，计入熔断）：要补建的行放到写操作里建，读路径缺行按缺省值读（参照 `UserAccountService.SecurityOfAsync`）。
- 授予存储、权限检查器与收窄过滤器返回 `Result`：判定本身失败要原样向上返回（框架给 503），不能当作没有权限或悄悄隐藏东西。
- 常规短文本列写 `Length = 512`，更长或更短按内容定，长文本 `[LongText]`；给已有行的表加列，非可空的字符串与日期列声明成可空。
- 高频写入的实体标 `[DiffLogIgnored]`；读操作别标 `audited`。

## 缓存、消息与宿主 Provider

- 共享缓存用 `ISharedCache`，键前缀在包里 `AddCacheNamespace` 登记。宿主配了 Redis（绑定 `cache`）就是 Redis，值要能按 JSON 往返；Access 等包把缓存值存成字符串，新写的缓存照此做。
- 读穿缓存的失效写 `CacheInvalidation.RemoveAsync(cache, key, ct)`（批量 `RemoveManyAsync`，Runtime）：调用里只记下，`CacheInvalidationMiddleware` 在工作单元提交或回滚之后才删键。直接 `cache.RemoveAsync` / `RemoveManyAsync` 会在提交前删，同一请求或并发请求未命中时经 `StoreScope` 读不到未提交的行、把旧数据写回缓存，变更要等缓存过期才生效；进程内缓存的测试若靠 `ManualClock` 拨钟让条目过期会掩盖它，要写不拨钟、改完立刻请求的用例。只有并发窗口、同一请求里没有再读的，用 `server.InvokeAsync` 在一次调用里执行真实操作、提交前插一次读（`AuthFlowTests.Sessions_Revoke_IsNotUndoneByACheckBeforeCommit`）。
- 宿主的分布式 Provider 由 `HostProviders` 按配置装配（Redis + Hybrid、RabbitMQ），`DatabaseLocalizationFeature` 常装；Realtime 由宿主按是否配了 Redis 以 `scaleOut` 装配（SignalR Redis 背板、在线状态存共享缓存、断开连接广播）。各包的 Hub 继承 `RealtimeHub` 并 `AddRealtimeHub<THub>(路径)` 登记，推送 `IRealtimePush.SendAsync(hub, …)` 随提交发出，瞬时事件用 `SendNowAsync`（事务里调用即抛出）。
- 同阶段中间件按清单 ID 字典序排，跨包依赖要 `context.Pipeline.After<Mine, Theirs>()` 并在清单 `PipelineContribution.After` 同步声明。
- 能力包的后台循环（`IHostedFeature`）开平台调用前等 `app.State.IsServing()`：特性启动时内核还没进入服务状态。宿主的 `BackgroundService` 开始时内核已在服务，不用等。

## 种子与表结构

- 种子实现 `ISeeder`、`AddSeeder<T>()`，号段取 `Contracts.Seeding.SeedOrders`（身份 100、操作字典 200、权限目录 300、菜单 400、套餐 500、平台数据 600，模块偏移 +10）；目录类每次对齐，运营数据只首写。比对已有的行一律用 `ListAllAsync` 读全（连已删除的一起读传 `EntityQuery`），按编码查一条用 `FirstAsync`。只写系统基线，不写租户与业务数据；演示种子只在 `demo` 分支（见 `AGENTS.md`「分支与 worktree」）。
- 表结构由 ORM 按实体建出：开发库靠 Development 的 `InitTables`；正式库由 `SchemaUpgrader` 启动时执行（新库按实体建表；已有库先跑比台账新的脚本，再按实体补表补列；失败即中断）。Agent 不对任何库手工执行脚本。
- 加表、加列、加索引只改实体；改名、改类型或长度、可空改非空、删列、搬数据才写升级脚本：`Host/Schema/<新版本>/<库类型>/*.sql`，`postgresql`、`mysql`、`sqlserver`、`oracle` 各一份，租户库实体的另放各库类型目录的 `tenant/`；可重复执行，Oracle 语句以只有 `/` 的行分隔。`SchemaUpgradeTests` 守着升级器建的库与 InitTables 一致。

## 注释

注释要让第一次看这段代码的人只读注释就能跟上流程，同时简洁明了：写意图、条件的含义与结果、约束与理由，不逐行翻译代码，不写铺垫、版本对照或来源。

**XML 文档**：类型与方法都写，私有方法与公开方法同一标准，不拿 `//` 代替。

- `<summary>` 三行写法、正文一句、显示宽度不超过 40、不出现「；」与「。」；规则与理由进 `<remarks>`。DTO 的注释会成为 OpenAPI 字段说明。
- 逐个写 `<param>`（漏一个是 CS1573）：说清取值含义，尤其是为空、为真时代表什么，会被方法改动的集合写明改了什么；`cancellationToken` 写「取消令牌」，`context` 写「调用上下文」。
- 有返回值的写 `<returns>`：什么情况返回空、失败或真假各代表什么；`void`、`Task`、`ValueTask` 不写。
- 实现接口或重写的成员写 `/// <inheritdoc />`；本地函数不写 XML，上面一行 `//` 说明它做什么。

**方法体内**：下面这些地方写一行 `//`，放在代码上一行、同缩进，尽量一行，最多两行。

- 判断点：什么情况、走哪条路、为什么，不是把条件翻成中文；几个分支成一组时在第一个 `if` 上面一次说清。
- 状态流转：从什么状态到什么状态、谁触发、哪些状态不允许。
- 多步流程：每一步一句，连起来就是这个方法的流程。
- 提前返回、`continue`、跳过：为什么可以不往下走。
- 先后顺序有讲究的写入、独立事务（`StoreScope`）、缓存失效、加锁、并发与重试、吞掉的异常：为什么这样做。
- 成串的 `||` / `&&` 与长 LINQ：按组在行间说明每组在判什么、筛什么。

不写的：`ArgumentNullException.ThrowIfNull`、`IsFailure` 原样往上返回、一眼就懂的赋值与字段映射；已有注释说过的不重复。拿不准就去看被调用的方法，不猜。样例 `Access/Domain/Services/MenuAligner.cs`：

```csharp
/// <summary>
/// 对齐同一层的页面节点，再逐层对齐子页面
/// </summary>
/// <param name="parentId">父页面节点的主键，顶层页面为空</param>
/// <param name="existing">现有节点，按编码索引；新建的节点补进来</param>
/// <returns>哪个节点写入失败就返回那个失败</returns>
private async Task<Result> AlignAsync(…)
{
    // 已有节点：与登记有出入才写库，避免每次启动都更新一遍；没有的节点：按登记新建
    if (existing.TryGetValue(page.Code, out var row))
```

实体类的 `<remarks>` 讲这个实体在整个系统里为什么这样设计（样例 `Auditing/Domain/Entities/SysAccessLog.cs`）：每行一个决定和它的理由，挑实体真正有的写——为什么单独成表、落平台库还是租户库、结构取舍（存散列、快照、闭包表、按编码引用）、唯一性与删除方式、一致性与缓存、已知限制。不罗列操作 ID、错误码与每个索引的用途，不套固定分段；简单的实体一两行，复杂的可按它自身的主题加小标题。

所有注释（`///`、`//`、`/* */`）句末不加「。」，结束标签之前的也不加（`…</param>`）；一行里有多句时句间照常用「。」。`XmlDocumentationTests.Comments_DoNotEndWithAFullStop` 守护 src 与 test。生成的代码同样：代码生成的模板（`Seeds/Templates/**/*.sbn`，`CodeGenerationPreviewTests` 核对产物）、渲染器拼进注释的文案（用 `CodeGenItems.PhraseOf` 去掉消息文案的句号）与前端 `gen-contracts.mjs` 写出的注释都不带。消息目录、本地化文案与异常信息不是注释，照常带标点。提交前：

```bash
grep -rn --include=*.cs '/// <summary>.*</summary>' backend | grep -v /obj/   # 应为空
```

## 构建与测试

`XiHan.BasicApp.slnx` 用框架的 NuGet 包，不需要框架检出：

```bash
dotnet restore backend/XiHan.BasicApp.slnx
pwsh -File backend/scripts/Test-Project.ps1 Integration -Class <类名>,<类名>   # 受影响的测试类，会先构建
pwsh -File backend/scripts/Test-Project.ps1 Architecture -NoBuild
dotnet build backend/XiHan.BasicApp.slnx -c Release --no-restore   # 测试通过后再跑
```

本机跑测试必须分开，一次一个测试项目，集成测试必须写测试类；绝对禁止全量单测（见 `AGENTS.md`「分开跑，禁止全量」）。

以源码联调框架时打开 `XiHanFun.Local.slnx`（同级 `XiHan.Framework` 要停在锁定提交）。同级检出前进了（别的会话在框架上提交）又要以源码验证，就按锁定提交做快照，产物放在 `backend/artifacts/pin`（已 gitignore；放别处时基线测试与架构测试找不到 `XiHan.BasicApp.slnx`）：

```bash
git -C <XiHan.Framework> archive <锁定提交> global.json framework/src framework/Directory.Build.props framework/Directory.Packages.props framework/.editorconfig framework/spec | tar -x -C <scratchpad>/fw-<短号>
# framework/spec 是子模块，上一步只建出空目录；按锁定提交记下的子模块提交另导出（缺了会报 plugin.proto 找不到）
git -C <XiHan.Framework>/framework/spec archive $(git -C <XiHan.Framework> rev-parse <锁定提交>:framework/spec) | tar -x -C <scratchpad>/fw-<短号>/framework/spec
cd backend
dotnet build XiHan.BasicApp.slnx -c Release -p:XiHanFrameworkSrc=<快照>\framework\src\ --artifacts-path artifacts/pin
artifacts/pin/bin/XiHan.BasicApp.Architecture.Tests/release/XiHan.BasicApp.Architecture.Tests.exe
artifacts/pin/bin/XiHan.BasicApp.Integration.Tests/release/XiHan.BasicApp.Integration.Tests.exe -maxThreads 4 -class <受影响的测试类全名>
```

- 新 worktree 直接 `dotnet restore backend/XiHan.BasicApp.slnx`，用包、不需要框架检出。
- 测试 exe 是 xUnit v3 进程内运行器：`-class <全名>`、`-method <全名>`；快照构建只能直接跑 exe，同样必须带 `-class`，不整个项目跑。
- 直接 `dotnet test` 会报「运行 ComputeRunArguments 目标失败」：`backend/test/Directory.Build.targets` 只放行 `Test-Project.ps1` 点名的那一个项目。
- `FrameworkPinTests` 在用包构建时只核对包版本是确切版本；以源码构建（`XiHanFun.Local.slnx` 或 `-p:XiHanFrameworkSrc`）时读同级检出的 HEAD，快照构建下失败属预期；其余必须全过。
- 外部服务用例读环境变量，没设即跳过：`XIHAN_TEST_POSTGRES`（如 `Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres`）、`XIHAN_TEST_REDIS`、`XIHAN_TEST_RABBITMQ`、`XIHAN_TEST_S3`，代码生成读外部库另有 `XIHAN_TEST_MYSQL`、`XIHAN_TEST_SQLSERVER`、`XIHAN_TEST_ORACLE`。
- 集成测试经 `BasicAppTestServer.StartAsync(connectionString, settings: [...], configure: ..., configureApp: ..., args: ...)` 起宿主（SQLite 临时库）；要开发环境的行为传 `args: ["--environment", Environments.Development]`（建好宿主再改环境名不生效），开发配置把框架日志开到 Debug，用例里配 `Logging:LogLevel:XiHan=Warning` 压回去；要租户里的成员、组织、角色与流程用 `SampleTenant.CreateAsync`；可选模块用 `BasicApp:Modules:<名>:Enabled=false` 关；空的临时库起宿主前换成 `SchemaTemplates` 模板库的克隆（每个进程每种库只按实体建一次表），要测启动建表本身的用例在 `settings` 里写明 `XiHan:Persistence:SqlSugar:InitTables`；拨钟用 `ManualClock`，只对进程内调用有效（JWT 用真实时间）。
- 后端测试别与构建、前端测试或门禁并行跑，负载高时宿主启动会超时。

## 代码生成的模板

CodeGeneration 的内置模板（`Seeds/Templates/**/*.sbn`，执行 `seed` 时对齐到模板表）按当前包的写法生成后端包与前端模块：Feature、Permissions、Pages、Errors、Messages、JsonContext、操作、Queries、SchemaPage 页面与 10 种区域文案。改了这些写法（新的架构规则、基类、登记方式、页面组件）要同时改模板，再跑退出验证：

```bash
XIHAN_TEST_CODEGEN_COMPILE=<框架 src 目录> artifacts/pin/bin/XiHan.BasicApp.Integration.Tests/release/XiHan.BasicApp.Integration.Tests.exe -class XiHan.BasicApp.Integration.Tests.CodeGenerationCompileTests
```

它把当前提交导出到临时目录，四个演示新包按「生成到项目」写进去、照生成的登记片段登记，宿主 Release 构建不许有警告，导出契约之后前端 `pnpm check` 十项通过；前端要先在本检出装好依赖。不设变量即跳过，不进缺省 CI。

## 命令

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host -- operations          # ID、稳定性、暴露、权限
dotnet run --project backend/src/XiHan.BasicApp.Host -- pipeline            # 各阶段中间件次序
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- seed --list
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- schema upgrade
```

`dotnet run` 以工程目录为工作目录，路径参数一律给绝对路径。用户在 IDE 里调试宿主时 Debug bin 被锁，构建与测试走 `-c Release`。
