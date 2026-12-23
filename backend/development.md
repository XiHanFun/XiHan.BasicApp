来源：https://basicapp.docs.xihanfun.com/backend/development

# 开发流程

本页以 Settings 包的「新建参数」（`configs.create`）为例，走一遍在后端新增一个接口的完整步骤：从定契约到导出给前端。阅读前建议先看[架构总览](./introduction)，知道能力包、`Feature` 与操作是什么。

<ArchDevFlowDiagram />

## 先想清楚放在哪里

| 要做的事 | 放在哪里 |
| --- | --- |
| 现有业务域里多一个动作（新建、导出、审批） | 那个能力包的 `Operations/<资源>/` 下加一个操作 |
| 一个新的业务域，有自己的实体、权限与页面 | 新建能力包，见[新增能力包](./package) |
| 上传下载、第三方回调这类操作表达不了的 HTTP 端点 | 宿主 `XiHan.BasicApp.Host/Endpoints/` 下的普通端点 |
| 需要别的包的数据 | 先看 `Contracts` 里有没有现成接口；没有就由数据所在的包实现一个新接口 |

业务接口一律写成操作，不写 Controller 或 Minimal API。操作的好处是一份代码同时得到权限、审计、事务、校验、契约导出与多协议暴露；普通端点要自己声明权限、自己登记审计，只在确实无法用操作表达时才用。操作契约在框架里的定义见框架站的[操作契约](https://framework.docs.xihanfun.com/web/operations)。

## 确定契约

先写清楚下面几项，它们是包的公开面，定下来之后前后端可以并行：

| 项 | 文法 | 例 |
| --- | --- | --- |
| 操作 ID | `<资源>.<动词>`，资源用复数 kebab-case | `configs.create`、`users.reset-password` |
| 权限码 | `<包>.<资源>.<动作>`，资源段与操作 ID 的资源段相同 | `settings.configs.create` |
| 错误码 | `<包大写>_<KIND>_<NNN>`；与框架同一个前缀的包（`AI`、`AUDITING`、`WORKFLOW`）从 101 起编，001 段留给框架 | `SETTINGS_CONFLICT_001`、`AUDITING_VALIDATION_101` |
| 消息键 | `<操作 ID>.title` / `.description`（资源段与动词段的 `-` 换成 `_`），以及包内的错误文案键 | `configs.create.title` |

动词约定：

- 标准动词 `create`、`get`、`list`、`update`、`delete`；其余写动作用动词原形（`lock`、`reset-password`、`transfer-owner`）。
- 查询变体用 `list-<限定>`（如 `approvals.list-done`）或独立资源；`get` / `list` 以外的只读动词一律声明 `ReadOnly = true`。
- 对已有对象按标识的写操作（删除、启停、授权、撤销）只提供批量形态，返回 `BatchResult`；逐条执行用 Contracts 的 `Batches.EachAsync`，一条失败不影响别的，一次至多 `Batches.MaxSize`（100）条。

HTTP 路由由框架按约定推出，前缀 `/api`：

| 动词 | 路由 |
| --- | --- |
| `create` | `POST /<资源>`，成功 201 |
| `list` | `GET /<资源>`；请求带嵌套对象（如 `PageRequest`）时 `POST /<资源>:list` |
| `get` | 请求带 `Id` 时 `GET /<资源>/{id}` |
| `update` | 请求带 `Id` 时 `PUT /<资源>/{id}` |
| `delete` | 批量删除的请求只有 `Ids`，即 `DELETE /<资源>?ids=…` |
| 其他写动词 | `POST /<资源>:<动词>`；请求带 `Id` 时 `POST /<资源>/{id}:<动词>` |
| `ReadOnly = true` 的查询动词 | 请求没有嵌套对象时 `GET /<资源>:<动词>`，字段走查询串；有嵌套对象时照常 `POST` |

请求里不是本资源 ID 的字段别叫 `Id`，否则会被放进路径。地址是对外契约的操作（如按版本分路径段的开放接口），在 `[Operation]` 上用 `HttpRoute` 写出来：`HttpRoute = "POST /open/v1/orders"`，前缀 `/api` 照加；写法不对编译期报 `XHG008`，没有暴露给 HTTP 报 `XHG009`。改过之后重新导出契约，生成的前端调用跟着变。`XiHan:Protocols:Http:Routes:<操作 ID>` 在部署时再覆盖它，不进契约导出，前端不会跟着变，一般不要用。

## 定义请求与响应

请求、响应是 `record`，放在 `Operations/<资源 Pascal>/` 下。单字段约束用 DataAnnotations，它们会被源生成器折进操作的 JSON Schema，同时进入 OpenAPI 与前端生成的类型：

```csharp
public sealed record CreateConfigRequest(
    [Required, StringLength(128, MinimumLength = 3), RegularExpression(ConfigKeys.Pattern)] string Key,
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    ConfigDataType DataType = ConfigDataType.Text,
    [StringLength(100)] string? Group = null,
    [StringLength(65536)] string? Value = null,
    [StringLength(65536)] string? DefaultValue = null,
    bool IsEncrypted = false,
    bool AllowTenantOverride = true,
    [Range(0, 100_000)] int Order = 0,
    [StringLength(500)] string? Description = null);
```

- 跨字段规则实现 `IValidatableObject`，文案用 `key.L()` 按调用方语言取。
- 用属性写的请求 DTO，有缺省值的属性用 `set` 而不是 `init`：源生成的序列化把 `init` 属性当构造参数，JSON 里没写的成员会以 `null` 覆盖缺省值（`ContractDtoTests` 守护）。位置记录（主构造函数）不受影响。
- 时间字段用 `DateTimeOffset`（UTC）；主键 `Guid`；租户 ID `string`；`long` 保持 `long`。
- 分页列表收 `PageRequest`、返回 `PageResult<T>`；还要给出整个查询结果合计的自己定义响应，见[后端返回合计](../frontend/schema-page#后端返回合计)。
- 请求与响应类型登记进本包的 `<包>JsonContext`（源生成的 `JsonSerializerContext`），枚举按字符串序列化。
- XML 文档注释的 `<summary>` 三行写法、正文只写一句，显示宽度不超过 40（中日韩字符算 1，其余算 0.5），不出现「；」与「。」，细节写进 `<remarks>` / `<param>`；DTO 的注释会成为 OpenAPI 的字段说明。
- 每个方法都写 XML 文档，私有方法也一样：`<summary>`、逐个 `<param>`、有返回值的 `<returns>`；方法体内的判断点、状态流转与多步流程的每一步写一行简要的 `//`，让人只读注释就能跟上流程。
- 注释句末不加「。」，一行里有多句时句间照常用「。」。`XmlDocumentationTests` 守护 `src` 与 `test`；消息目录与本地化文案不是注释，照常带标点。

## 实现操作

```csharp
[Operation(Id, Expose = Expose.Http, Permission = SettingsPermissions.ConfigsCreate)]
public sealed class CreateConfig(IRepository<SysConfig, Guid> configs, ConfigValues values, IIdGenerator<Guid> ids, ConfigEntries entries)
    : IOperation<CreateConfigRequest, ConfigResponse>
{
    public const string Id = "configs.create";

    public async ValueTask<Result<ConfigResponse>> HandleAsync(CreateConfigRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SettingsScope.OwnerOf(context);
        var key = request.Key.Trim();
        if (await configs.CountAsync(EntityQuery.All<SysConfig>()
                .Where(new Specification<SysConfig>(c => c.OwnerTenantId == owner && c.Key == key)), context.CancellationToken).ConfigureAwait(false) > 0)
        {
            return Error.Conflict(SettingsErrors.ConfigKeyTaken, SettingsMessages.ConfigKeyTaken, MessageArguments.Of(("key", key)));
        }

        // … 校验租户能否覆盖平台参数、按数据类型校验值
        var config = new SysConfig { Id = ids.NewId(), OwnerTenantId = owner, Key = key, /* … */ };
        var added = await configs.AddAsync(config, context.CancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        await entries.InvalidateAsync(owner, key, context.CancellationToken).ConfigureAwait(false);
        return ConfigResponse.From(config);
    }
}
```

要点：

- 一个类一个操作，类名是动词短语（`CreateConfig`、`DeleteConfigs`），操作 ID 写成 `const string Id`，命名空间是 `<包>.Operations.<资源 Pascal>`（架构测试核对）。
- 稳定级别：Tier 0 到 Tier 2 的包清单与操作是 `Stable`（缺省值，操作上不写），同一个大版本内操作 ID、路由、请求与响应字段、权限码与错误码不破坏，要去掉先标 `Deprecated`、下个大版本再删；Tier 3 可选模块的清单与操作写 `Stability = Stability.Preview`，小版本里可以破坏。Stable 包里的新操作可以先以 `Preview` 发布，但操作不能比所在的包更稳定（`StabilityTests` 守护）。非 Stable 的操作在 `openapi.json` 里带 `x-xihan-stability`。
- `Expose` 必须显式写：没写即编译错误（框架诊断 `XHG004` 在 `backend/.editorconfig` 里设为 error）。管理操作只 `Expose.Http`；超出 HTTP 的（MCP、AI 工具、gRPC）必须只读，并逐个登记到 `OperationExposureTests`。
- 授权：`Permission = <包>Permissions.Xxx`；只要求登录的自助操作写 `Policy = Policies.Authenticated`（`Contracts.Security.Policies`，值为 `"authenticated"`）；匿名操作两者都不写，并登记到 `OperationContractTests` 的匿名白名单。
- 失败是值：可恢复的失败返回 `Error.Validation / NotFound / Conflict / Denied / Unavailable(...)`，不抛业务异常；异常只用于编程错误与基础设施故障。批量操作的失败项用 `BatchFailure.From(id, error)` 带上文案。
- 不写事务代码：管道的 Transaction 阶段为每次调用开工作单元，成功提交、失败回滚。直接用 SqlSugar 客户端写入之前先调 `SqlSugarUnitOfWork.EnsureTransactionAsync`；要独立于调用事务的读写走 `StoreScope`（见[数据库配置](./database)）。
- 取消：`context.CancellationToken` 一路传下去。
- 租户与软删除：仓储（`IRepository<TEntity, Guid>`）自动处理；分页、投影、联表放进 `Queries/`，以 `TenantScopedQuery.ForAsync<T>(client, context)` 起手，见[数据访问](./database#数据访问)。
- 状态、类型这类枚举筛选：`eq` 与 `in` 走同一条，用 `Runtime` 的 `FilterEnums.Of<TEnum>(value)` 解析，查询写成 `Contains`；有一项不认识即按筛选不支持返回。取值有三个及以上的，页面字段配 `searchMultiple`（见[Schema 驱动页面](../frontend/schema-page)）。只能单选的用 `FilterEnums.One<TEnum>(value)`，时刻用 `FilterTimes.Of(value)`，认不出都为空。
- 各包共用的小工具不再各写一份：

| 要做的事 | 用什么 |
| --- | --- |
| 选填文本落库前去首尾空白，没填与只填了空格都存空 | `Texts.Trimmed(value)`，要同时限长用 `Texts.Trimmed(value, maxLength)` |
| 外部来的长文本截到列宽 | `Texts.Clip(value, maxLength)` |
| 判断一行归平台还是归租户 | `TenantIds.IsPlatform(owner)`；查询条件里照旧写 `== TenantIds.Platform` |
| 取当前调用所在的一侧 | `SideRows.SideOf(context)` |
| 内存里判断某一刻是否在生效时间与失效时间之间 | `EffectivePeriod.Covers(effectiveAt, expiresAt, now)` |
| 清理作业从系统参数读保留天数，没填用缺省、填错即失败 | `RetentionDays.ReadAsync(reader, key, fallback, invalid, context)` |
| 按编码取一份定义：租户先用自己的，没有再用平台开放的 | `OwnOrPlatform.FindAsync(side, own, platform, find, isOpen)` |

- 同一个调用上下文里不能再调另一个操作（派生上下文共享 `Items`）；要改别的操作的响应用框架的 `IOperationResponseFilter`。

操作由 `Feature` 里的 `context.AddGeneratedOperations()` 统一登记，不需要逐个注册。操作用到的服务、查询类要在 `Configure` 里显式登记：

```csharp
context.Services.AddMessageCatalog(SettingsMessages.Catalog);
context.Services.AddGeneratedRepositories();
context.Services.AddScoped<ConfigValues>();
context.Services.AddSingleton<ConfigEntries>();
context.Services.AddScoped<ConfigQueries>();
context.Services.AddPermissionCatalog("settings", SettingsPermissions.All);
context.Services.AddPageCatalog("settings", SettingsPages.All);
foreach (var permission in SettingsPermissions.All)
{
    context.AddPermission(permission.ToDefinition());
}

context.AddGeneratedOperations();
```

## 权限、错误与文案

```csharp
// SettingsPermissions.cs
public const string ConfigsCreate = "settings.configs.create";
public static IReadOnlyList<PermissionDescriptor> All { get; } =
[
    new(ConfigsCreate, "Create configuration", PermissionScope.Both, audited: true,
        description: "Create configuration entries on the caller's side, including tenant overrides of platform entries."),
    // …
];
```

- `PermissionScope`：`Platform` / `Tenant` / `Both`，平台主体与租户主体只能命中各自作用侧；`audited: true` 的操作写操作日志，读操作不标。
- 权限目录、菜单的权限门控、套餐白名单都从这份登记派生；前端的权限码表由契约生成，按钮按操作的权限码门控。
- 错误码常量写在 `<包>Errors.cs`，文案键写在 `<包>Messages.cs`，译文写在 `Localization/<区域>.json`：

```json
{
  "configs.create.title": "新建参数",
  "configs.create.description": "在本侧新建参数：键在本侧唯一，值按数据类型校验……",
  "permissions.settings.configs.create.name": "新建参数配置",
  "permissions.settings.configs.create.description": "在本侧新建参数，包括租户对平台参数的覆盖。",
  "openapi.tags.configs.name": "参数配置"
}
```

10 个区域文件（`en-US`、`zh-CN`、`zh-TW`、`ja-JP`、`ko-KR`、`de-DE`、`es-ES`、`fr-FR`、`pt-BR`、`ru-RU`）的键集必须一致，且与消息常量一一对应（`PackageStructureTests`）。`<操作 ID>.title` / `.description` 同时是 OpenAPI 的摘要与说明和 MCP 工具说明；OpenAPI 生成器会在说明末尾按区域追加一行授权要求，不要手写。资源标签 `openapi.tags.<资源>.name` 同时是权限目录里的资源显示名（授权穿梭框的段名），只给普通端点用的权限码也要给它的资源登记标签。

## 登记页面

需要菜单入口时，在 `<包>Pages.cs` 登记页面并加进 `All`：

```csharp
public static PageDescriptor Configs { get; } =
    new("settings.configs", "/settings/configs", "settings.configs.title", "lucide:sliders-horizontal", 400,
        SettingsPermissions.ConfigsRead, directory: MenuDirectories.SystemSettings);
```

参数依次是页面码、路由、标题键、图标、排序、读权限与所属菜单目录。组件路径 = 路由去掉前导斜杠再加 `/index`，前端对应 `frontend/src/modules/settings/views/configs/index.vue`。执行 `seed` 后 `access.menus` 种子把页面对齐成菜单。没有页面的纯接口（只给别的页面调用）可以跳过这一步。

## 测试

| 项目 | 放什么 |
| --- | --- |
| `XiHan.BasicApp.Architecture.Tests` | 不用为单个操作写；新增操作后跑一次，检查层级依赖、`Expose`、权限码文法与资源段、匿名白名单、目录结构、文案键集、DTO 写法与 XML 文档格式 |
| `XiHan.BasicApp.Integration.Tests` | 端到端用例：经 `BasicAppTestServer` 走真实 HTTP 与完整管道（认证、租户、权限、事务、校验），缺省用 SQLite；PostgreSQL 用例读 `XIHAN_TEST_POSTGRES`，没设即跳过 |

一个操作至少覆盖：成功路径、权限不足、租户隔离（另一个租户看不到、改不了）、校验失败的字段级 `errors`、冲突与找不到的错误码。写法参照 `SettingsConfigsTests`：

```csharp
public sealed class SettingsConfigsTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Configs_OverrideEncryptAndResolve_AcrossPlatformAndTenant()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;

        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/configs", """{"key":"demo.greeting","name":"Greeting","value":"hello"}""", platform));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var (duplicate, duplicateBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/configs", """{"key":"demo.greeting","name":"Again"}""", platform));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_001", duplicateBody.GetProperty("code").GetString());
        // …
    }
}
```

构建与测试：

```bash
dotnet build backend/XiHan.BasicApp.slnx -c Release --no-restore
# 集成测试写明跑哪几个测试类，多个用逗号隔开
pwsh -File backend/scripts/Test-Project.ps1 Integration -Class SettingsConfigsTests
# 架构测试可以整个项目跑
pwsh -File backend/scripts/Test-Project.ps1 Architecture
```

本机没有全量测试的入口：集成测试每个用例都起一次宿主，一起跑会占满开发机，直接 `dotnet test` 会被拦下。只跑改动影响到的测试类，通过后再跑整个解决方案的 Release 构建；全部测试由 CI 跑。

Release 构建要 0 警告（`TreatWarningsAsErrors`）。测试工程是 xUnit v3 的进程内运行器，也可以直接运行构建出的测试程序，用 `-class <全名>` / `-method <全名>` 写明跑哪几个。

## 导出契约

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
cd frontend && pnpm gen:contracts
```

`contracts export` 不启动应用、不连数据库，输出 `openapi.json`、`realtime.json` 与 `events.json`；`pnpm gen:contracts` 生成 `packages/contracts/*`（操作客户端、类型、权限码）。后端、契约文件、生成物与前端页面放在同一个提交里，CI 的契约漂移门禁会重新导出并比对。前端这一侧的步骤见[前端开发流程](../frontend/development)，契约文件的结构见[契约导出与生成](./contracts)。

## 提交

- Conventional Commits，只写一行标题 `<type>(<scope>): <中文说明>`，说明不超过 40 个字，不写正文；
- 提交前跑 `git diff --check`、相关测试与构建；
- 改了实体的字段，开发库由 `InitTables` 自动补列；ORM 做不了的改动（改名、改类型、删列、搬数据）按[表结构升级](./upgrade)在 `Host/Schema/` 下写脚本。

## 常用命令

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host -- operations   # 每行：ID、稳定性、暴露、权限或策略
dotnet run --project backend/src/XiHan.BasicApp.Host -- pipeline     # 管道各阶段的中间件次序
dotnet run --project backend/src/XiHan.BasicApp.Host -- graph        # Feature 与能力依赖图
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- seed --list
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- schema plan
```

框架内建的命令有 `help`、`graph`、`pipeline`、`operations`、`invoke`、`mcp`，BasicApp 自己加了 `seed`、`schema`、`contracts export` 与插件签名相关的命令。命令模式用同一套装配把应用启动起来但不监听端口，所以除 `contracts export` 外都要能连上数据库。每条命令的参数、输出格式与退出码见[命令行](./cli)。

## 大型项目建议

- **契约先行**：多人协作时先把操作 ID、请求响应、权限码与错误码写进 PR 描述或设计文档，前后端各自按它开工，最后以 `contracts export` 的结果对齐。
- **一个功能一个提交**：同一契约所需的后端、前端、测试、种子和文档放在一个提交里，回滚与审查都容易。
- **别为了复用调用另一个操作**：要复用的逻辑抽成领域服务或 `Queries/` 里的查询类，多个操作注入同一个服务。
- **读写分开想**：列表、详情的查询放 `Queries/`，可以做投影与联表；写操作走仓储，让审计字段、软删除与差异日志自动生效。

## 常见问题

::: details 新加的操作在 `/api` 下 404？
先跑 `operations` 命令看它在不在列表里。不在时检查：包的 `Feature` 有没有 `context.AddGeneratedOperations()`、宿主有没有 `UseFeature` 这个包、可选模块的开关是不是关着。在列表里但 404，多半是路由与预期不同（请求带不带 `Id`、有没有嵌套对象），看 `/scalar` 或 `openapi.json` 里的实际路由。
:::

::: details 本地能过，CI 上架构测试失败？
最常见的是：少了某个区域文件里的键、错误码没带包前缀、权限码资源段与操作 ID 不一致、`<summary>` 写成了一行或超过 40 宽。错误信息会指出具体类型与位置，按提示改即可。
:::

::: details 为什么校验失败返回 400 而没进操作？
DataAnnotations 与 `IValidatableObject` 在管道的 Validate 阶段执行，失败即返回带字段级 `errors` 的 400，不进 Handle。操作里只需要处理需要查库才能判断的规则（如键重复）。
:::

## 延伸阅读

- [请求生命周期](./request-lifecycle) · [新增能力包](./package) · [权限管理](./permission)
- [实体基类](./entity) · [数据库配置](./database) · [数据模型](./data-model)
- [前端开发流程](../frontend/development) · [契约导出与生成](./contracts) · [命令行](./cli)
