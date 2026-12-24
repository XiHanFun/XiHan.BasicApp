来源：https://basicapp.docs.xihanfun.com/backend/package

# 新增能力包

当一块业务大到有自己的实体、权限与页面时，把它做成一个独立的能力包，而不是塞进现有的包里。本页以一个可选的「库存」模块（`XiHan.BasicApp.Inventory`，提供仓库列表）为例，从建工程一直走到接进宿主、前端出现菜单、测试通过。页面里的代码都在一份导出的副本里实际构建并跑过测试（结果见[验证](#验证)）。

阅读前建议先看[架构总览](./introduction)（能力包、分层与宿主装配）与[开发流程](./development)（单个操作怎么写）。

## 什么时候需要一个新包

| 情况 | 建议 |
| --- | --- |
| 现有业务域里多几个资源、几个操作 | 放进原包，不新建 |
| 新的业务域：有自己的实体、权限码与页面，别的包只需要通过少量接口知道它 | 新建能力包 |
| 部署方应当能整块关掉它 | 新建 Tier 3 可选模块，带 `BasicApp:Modules:<名>:Enabled` 开关 |
| 每个部署都离不开、别的平台能力要依赖它 | 新建 Tier 2 平台能力包，不带开关 |
| 由第三方开发、单独发布、运行期安装卸载 | 不改宿主，做成[插件](./plugins) |

新包的好处是边界清楚：它的实体、权限、页面与文案都在一个目录里，关掉一个开关就整块消失；架构测试会拦住它与同层包互相引用。代价是要在包外登记好几处（解决方案、宿主、配置、前端），这正是本页要列全的内容。

## 包的组成

<ArchPackageMapDiagram />

包内的顶层目录只能是 `Domain`、`Operations`、`Queries`、`Handlers`、`Middleware`、`Jobs`、`Infrastructure`、`Seeds`、`Schema`、`Localization`（`PackageStructureTests` 核对白名单），按需建，用不到的不建。命名规则：

| 项 | 规则 | 本例 |
| --- | --- | --- |
| 工程与程序集 | `XiHan.BasicApp.<包>` | `XiHan.BasicApp.Inventory` |
| 包名（`AppPackage`） | 程序集名去掉前缀 | `Inventory` |
| 清单 ID | `xihan.basicapp.` + 包名小写 | `xihan.basicapp.inventory` |
| 能力 ID | `basicapp.` + 包名小写，版本从 1 起 | `basicapp.inventory@1` |
| 操作 ID | `<资源>.<动词>` | `warehouses.list` |
| 权限码 | `<包名小写>.<资源>.<动作>`，资源段等于操作 ID 的资源段 | `inventory.warehouses.read` |
| 错误码 | `<包名大写>_<KIND>_<NNN>` | `INVENTORY_VALIDATION_001` |
| 消息目录 | `basicapp.` + 包名小写 | `basicapp.inventory` |
| 配置开关 | `BasicApp:Modules:<包名>:Enabled` | `BasicApp:Modules:Inventory:Enabled` |

### 扩展包的资源名

操作 ID、路由与资源标签都不带包名，整个部署共用一套资源名。会与别的扩展包装在一起，或资源名与内置包重名时，资源段写成 `<包名小写>-<资源>`，操作 ID、权限码与文案键用同一个资源段。例如 `Invoice` 包的开票动态：

| 项 | 写法 |
| --- | --- |
| 操作 ID | `invoice-activities.list` |
| 权限码 | `invoice.invoice-activities.read` |
| 资源标签 | `openapi.tags.invoice_activities.name` |
| 操作标题 | `invoice_activities.list.title` |
| 权限显示名 | `permissions.invoice.invoice_activities.read.name` |

- 权限码的包段已经写了包名，资源段的前缀也不能省。写成 `invoice.activities.read`，资源段就与操作 ID 对不上：架构测试不通过，权限目录按 `openapi.tags.activities.name` 找标题，找不到就显示资源段本身。
- 几个包登记了同一个标签键时先登记的生效，其余包的分组标题会显示成它的文案。
- 架构测试只查本仓库里的包，在别处编译的扩展包要自己核对这条规则。
- 部署里只有自己这一个业务包，资源名又不与内置包重名时可以不带前缀，本例的 `warehouses` 就是这样。
- 插件一律带短名前缀，安装时核对，见[安装前核对](./plugins#安装前核对)。

## 选层

`[assembly: AppPackage(名, 秩)]` 决定包在分层里的位置。秩取自 `AppPackageRanks`：平台能力 `Platform`（20）、可选模块 `Module`（30）。工程只能引用秩严格更小的包，所以：

- Tier 3 可选模块能引用 Contracts、Runtime 与 Tier 1、Tier 2 的包，不能引用别的可选模块；
- Tier 2 平台能力能引用 Tier 0、Tier 1，不能引用别的平台能力包；
- 同层协作一律经 `Contracts` 里的接口。

稳定级别也随层走：Tier 0 到 Tier 2 的清单写 `Stability.Stable`，Tier 3 写 `Stability.Preview`（`StabilityTests` 核对）。本例是 Tier 3。

## 建工程

`backend/src/XiHan.BasicApp.Inventory/XiHan.BasicApp.Inventory.csproj`。能力包都是类库，框架引用用 `XiHanFrameworkReference`（由 `backend/props/framework.props` 决定走 NuGet 包还是源码），源生成器用 `XiHanFrameworkAnalyzer`，区域文件作为嵌入资源：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <RootNamespace>XiHan.BasicApp.Inventory</RootNamespace>
    <Description>XiHan.BasicApp 库存模块（Tier 3，可选，BasicApp:Modules:Inventory:Enabled）：仓库目录。</Description>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="../XiHan.BasicApp.Contracts/XiHan.BasicApp.Contracts.csproj" />
    <ProjectReference Include="../XiHan.BasicApp.Runtime/XiHan.BasicApp.Runtime.csproj" />
  </ItemGroup>

  <ItemGroup>
    <XiHanFrameworkReference Include="XiHan.Framework.Kernel" />
    <XiHanFrameworkReference Include="XiHan.Framework.Domain" />
    <XiHanFrameworkReference Include="XiHan.Framework.Persistence.Abstractions" />
    <XiHanFrameworkReference Include="XiHan.Framework.Persistence.SqlSugar" />
    <XiHanFrameworkReference Include="XiHan.Framework.Security.Abstractions" />
    <XiHanFrameworkReference Include="XiHan.Framework.MultiTenancy.Abstractions" />
    <XiHanFrameworkReference Include="XiHan.Framework.Localization.Abstractions" />
    <XiHanFrameworkAnalyzer Include="XiHan.Framework.Kernel.Generators" />
    <XiHanFrameworkAnalyzer Include="XiHan.Framework.Persistence.Generators" />
  </ItemGroup>

  <ItemGroup>
    <EmbeddedResource Include="Localization/*.json" LogicalName="Localization/%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
```

不要用 `Microsoft.NET.Sdk.Web`：只有宿主是 Web 工程（`TierDependencyTests` 核对）。目标框架、可空引用、警告即错误等公共设置来自 `backend/Directory.Build.props`，工程里不用重复写。

## 能力、权限、页面、消息与错误码

这几个静态类是包的公开面，放在包的根目录。

::: code-group

```csharp [InventoryCapabilities.cs]
public static class InventoryCapabilities
{
    /// <summary>
    /// 库存能力：仓库目录
    /// </summary>
    public const string Inventory = AppInfo.CapabilityPrefix + "inventory";

    /// <summary>
    /// 能力版本
    /// </summary>
    public const int Version = 1;
}
```

```csharp [InventoryPermissions.cs]
public static class InventoryPermissions
{
    /// <summary>
    /// 查看仓库
    /// </summary>
    public const string WarehousesRead = "inventory.warehouses.read";

    /// <summary>
    /// 全部权限描述
    /// </summary>
    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(WarehousesRead, "Read warehouses", PermissionScope.Tenant, description: "List the warehouses of the caller's tenant."),
    ];
}
```

```csharp [InventoryPages.cs]
public static class InventoryPages
{
    /// <summary>
    /// 仓库页
    /// </summary>
    public static PageDescriptor Warehouses { get; } = new("inventory.warehouses", "/inventory/warehouses", "inventory.warehouses.title", "lucide:warehouse", 900, InventoryPermissions.WarehousesRead, directory: MenuDirectories.SystemManagement);

    /// <summary>
    /// 全部顶层页面
    /// </summary>
    public static IReadOnlyList<PageDescriptor> All { get; } = [Warehouses];
}
```

```csharp [InventoryMessages.cs]
public static class InventoryMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.inventory";

    /// <summary>
    /// 操作 <c>warehouses.list</c> 的说明
    /// </summary>
    public const string ListWarehousesDescription = "warehouses.list.description";

    /// <summary>
    /// 列表不支持该筛选
    /// </summary>
    public const string FilterUnsupported = "inventory.query.filter_unsupported";

    /// <summary>
    /// 列表不支持该排序
    /// </summary>
    public const string SortUnsupported = "inventory.query.sort_unsupported";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(InventoryMessages)));

    /// <summary>
    /// 本模块的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
```

```csharp [InventoryErrors.cs]
public static class InventoryErrors
{
    /// <summary>
    /// 列表不支持该筛选或排序
    /// </summary>
    public const string QueryUnsupported = "INVENTORY_VALIDATION_001";
}
```

:::

- 权限的作用侧：仓库是租户的数据，写 `PermissionScope.Tenant`；平台与租户两侧都有的写 `Both`。写操作的权限再加 `audited: true`。
- 页面的标题键 `inventory.warehouses.title` 是前端模块的文案键（见[前端模块](#前端模块)）；`MenuDirectories` 里选一个已有的菜单目录。
- 错误码的领域段与框架某个领域同名（如 `AI`、`AUDITING`）时要从 101 起编；`INVENTORY` 不与框架重名，从 001 起。

## 实体

租户各自的数据用 `TenantScoped*` 基类，落租户库（独立库的租户随租户分库，共库的按 `tenant_id` 过滤）；平台统一维护、按属主分侧的数据用 `App*` 基类加 `IOwnedByTenant`，落平台库。怎么选见[实体基类](./entity)。表名、列名、索引名都显式写出，名字小写下划线：

```csharp
/// <summary>
/// 仓库（租户库实体）
/// </summary>
[SugarTable(TableName = "sys_warehouse", TableDescription = "仓库（租户库实体）")]
[EntityIndex(nameof(TenantId), nameof(Code), IsUnique = true, Name = "ux_sys_warehouse_tenant_id_code")]
public sealed class SysWarehouse : TenantScopedAuditedEntity
{
    /// <summary>
    /// 仓库编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false, ColumnDescription = "仓库编码")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 512, IsNullable = false, ColumnDescription = "名称")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 排序号
    /// </summary>
    [SugarColumn(ColumnName = "order", IsNullable = false, ColumnDescription = "排序号")]
    public int Order { get; set; }
}
```

`TenantScopedAuditedEntity` 带软删除，所以编码的唯一约束用 `[EntityIndex(…, IsUnique = true, Name = …)]`：框架建成只覆盖未删除行的部分唯一索引，删掉之后同编码可以重建（见[数据模型](./data-model#索引与唯一性)）。仓储不用手写，`AddGeneratedRepositories()` 会为包里的实体登记 `IRepository<SysWarehouse, Guid>`；表由开发库的 `InitTables` 或表结构升级器按实体建出。

## 操作与查询

列表操作只做转发，分页、关键字、排序放进 `Queries/`，以 `TenantScopedQuery.ForAsync<T>` 起手（它先套租户过滤与软删除过滤）：

::: code-group

```csharp [Operations/Warehouses/ListWarehouses.cs]
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = InventoryPermissions.WarehousesRead)]
public sealed class ListWarehouses(WarehouseQueries queries) : IOperation<PageRequest, PageResult<WarehouseResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "warehouses.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<WarehouseResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 一个仓库
/// </summary>
public sealed record WarehouseResponse(Guid Id, string Code, string Name, int Order, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    public static WarehouseResponse From(SysWarehouse warehouse)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        return new WarehouseResponse(warehouse.Id, warehouse.Code, warehouse.Name, warehouse.Order, warehouse.CreatedAt);
    }
}
```

```csharp [Queries/WarehouseQueries.cs]
public sealed class WarehouseQueries(SqlSugarUnitOfWork unitOfWork)
{
    /// <summary>
    /// 分页列出当前租户的仓库
    /// </summary>
    public async ValueTask<Result<PageResult<WarehouseResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (request.Filters.Count > 0)
        {
            var filter = request.Filters[0];
            return Error.Validation(InventoryErrors.QueryUnsupported, InventoryMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
        }

        var query = await TenantScopedQuery.ForAsync<SysWarehouse>(unitOfWork.ConnectionFor(typeof(SysWarehouse)), context).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(w => w.Code.Contains(keyword) || w.Name.Contains(keyword));
        }

        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(w => w.Order, OrderByType.Asc).OrderBy(w => w.Code, OrderByType.Asc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                "code" => query.OrderBy(w => w.Code, direction),
                "name" => query.OrderBy(w => w.Name, direction),
                "order" => query.OrderBy(w => w.Order, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(InventoryErrors.QueryUnsupported, InventoryMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<WarehouseResponse>([.. rows.Select(WarehouseResponse.From)], total.Value, request.Page);
    }
}
```

:::

几点说明：

- 操作写 `Stability = Stability.Preview`：可选模块的操作不能比包更稳定。
- `WarehouseQueries` 注入 `SqlSugarUnitOfWork` 取连接：实体可能落在平台库、租户共库或租户独立库，由工作单元按实体类型给出正确的连接。不认识的筛选与排序字段明确返回 400，不悄悄忽略。
- 请求是 `PageRequest`（带嵌套对象），所以路由是 `POST /api/warehouses:list`。

## 序列化上下文

操作的请求与响应走源生成的序列化，每个包一个 `JsonSerializerContext`，把用到的类型都列上：

```csharp
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(PageResult<WarehouseResponse>))]
public sealed partial class InventoryJsonContext : JsonSerializerContext;
```

## 区域文件

`Localization/` 下 10 个文件：`zh-CN`、`zh-TW`、`en-US`、`ja-JP`、`ko-KR`、`de-DE`、`es-ES`、`fr-FR`、`pt-BR`、`ru-RU`，键集必须完全一致，并与 `InventoryMessages` 的常量对应。除了操作说明与错误文案，还要有接口文档的分组名、资源标签与权限显示名：

```json
{
  "warehouses.list.title": "查询仓库",
  "warehouses.list.description": "分页列出当前租户的仓库。",
  "inventory.query.filter_unsupported": "不支持筛选 '{field} {operator}'。",
  "inventory.query.sort_unsupported": "不支持按 '{field}' 排序。",
  "openapi.groups.inventory.name": "库存",
  "openapi.groups.inventory.description": "租户的仓库目录。",
  "openapi.tags.warehouses.name": "仓库",
  "openapi.tags.warehouses.description": "当前租户的仓库。",
  "permissions.inventory.warehouses.read.name": "查看仓库",
  "permissions.inventory.warehouses.read.description": "查看当前租户的仓库。"
}
```

每个操作资源的标签 `openapi.tags.<资源>.name` 只能由一个包登记（`EveryOperationResource_HasItsTagRegisteredByExactlyOnePackage`），资源名别与已有包撞上，写法见[扩展包的资源名](#扩展包的资源名)。

## Feature

包的入口。清单手写，`Configure` 里登记包里的一切：

```csharp
[assembly: AppPackage("Inventory", AppPackageRanks.Module)]

namespace XiHan.BasicApp.Inventory;

/// <summary>
/// 库存模块（Tier 3，可选）
/// </summary>
public sealed class InventoryFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "inventory",
        Package = "XiHan.BasicApp.Inventory",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Preview,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(InventoryCapabilities.Inventory, InventoryCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = InventoryPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(InventoryFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(InventoryMessages.Catalog);
        context.Services.AddGeneratedRepositories();
        context.Services.AddScoped<WarehouseQueries>();
        context.Services.AddPermissionCatalog("inventory", InventoryPermissions.All);
        context.Services.AddPageCatalog("inventory", InventoryPages.All);
        foreach (var permission in InventoryPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddGeneratedOperations();
    }
}
```

包里以后加了别的东西，也都在这里登记：领域服务 `AddScoped`、种子 `AddSeeder<T>()`、后台作业、内核中间件 `context.AddMiddleware<T>(stage)`（见[请求生命周期](./request-lifecycle#扩展-加一个自己的中间件)）、对别的包公开的 `Contracts` 接口实现、字段安全与打印数据源等登记。

## 加进解决方案

两个解决方案都要加：`XiHan.BasicApp.slnx` 用框架的 NuGet 包构建，`XiHanFun.Local.slnx` 联调框架源码时用。

```xml
<!-- backend/XiHan.BasicApp.slnx：src 文件夹里 -->
<Project Path="src/XiHan.BasicApp.Inventory/XiHan.BasicApp.Inventory.csproj" />

<!-- backend/XiHanFun.Local.slnx：同样一行 -->
<Project Path="src/XiHan.BasicApp.Inventory/XiHan.BasicApp.Inventory.csproj" />
```

## 接进宿主

宿主要改五处：工程引用、`UseFeature`、模块开关、配置与它的 Schema、接口文档分组。

::: code-group

```xml [XiHan.BasicApp.Host.csproj]
<ProjectReference Include="../XiHan.BasicApp.Inventory/XiHan.BasicApp.Inventory.csproj" />
```

```csharp [BasicAppHost.cs]
using XiHan.BasicApp.Inventory;

// Create 里，与其他可选模块放在一起
if (modules.Inventory)
{
    xihan.UseFeature<InventoryFeature>();
}
```

```csharp [HostModules.cs]
/// <summary>
/// 库存模块
/// </summary>
public bool Inventory { get; init; } = true;

// FromConfiguration 里补一项
return new HostModules { /* …已有模块… */ Plugins = Enabled(configuration, "Plugins"), Inventory = Enabled(configuration, "Inventory") };
```

```json [appsettings.json]
"Modules": {
  "Plugins": { "Enabled": true },
  "Inventory": { "Enabled": true }
}
```

```json [ConfigurationSchema.json]
"Inventory": {
  "type": "object",
  "description": "库存：仓库目录",
  "properties": {
    "Enabled": { "type": "boolean", "description": "是否开启；不写即开启", "default": true }
  }
}
```

```csharp [BasicAppOpenApi.cs]
Group("plugins", 150),
Group("inventory", 160),
```

:::

- `ConfigurationSchema.json` 的这一项放在 `BasicApp` → `Modules` 的 `properties` 里。`appsettings.json` 写出的每个键都要在 Schema 里，漏了 `ConfigurationSchemaTests` 失败。
- 接口文档分组按清单 ID `xihan.basicapp.<组名>` 收操作，分组名与说明取区域文件里的 `openapi.groups.<组名>.*`。不加分组时操作仍在全量的 `/openapi.json` 里，只是没有单独的 `/openapi/inventory.json`。
- 做 Tier 2 平台能力包时不加开关：在 `BasicAppHost.Create` 的主链里直接 `.UseFeature<…>()`，`HostModules`、配置与 Schema 都不用改。

## 前端模块

后端登记了页面，前端就必须有对应的视图（`PageViewsTests` 双向核对：登记的组件都有视图，视图都有登记）。在 `frontend/src/modules/inventory/` 下建：

```text
frontend/src/modules/inventory/
├─ setup.ts                    # 启动钩子：登记本模块文案
├─ locales/                    # 10 个区域：zh-CN.ts、en-US.ts …，键集对称
└─ views/warehouses/index.vue  # 组件路径 = 页面路由 /inventory/warehouses 去掉前导斜杠再加 /index
```

```ts
// setup.ts
import { registerModuleLocales } from '~/locales'

/** 库存模块的启动钩子：登记本模块文案 */
export default function setup(): void {
  registerModuleLocales(import.meta.glob<{ default: Record<string, unknown> }>('./locales/*.ts'))
}
```

`main.ts` 会自动装配 `src/modules/*/setup.ts`，不用改别的文件。页面标题键 `inventory.warehouses.title` 写在 `locales/*.ts` 的 `inventory.warehouses.title` 下。列表页的写法（`SchemaPage`、资源适配器、编辑弹窗）见[前端开发流程](../frontend/development)。改完先导出契约再生成前端类型：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
cd frontend && pnpm gen:contracts && pnpm check
```

## 集成测试

在 `backend/test/XiHan.BasicApp.Integration.Tests/` 加一个测试类，至少覆盖：有权限能查到本租户的数据、看不到别的租户的、没权限 403、不支持的排序返回本包的错误码、模块关掉后操作 404：

```csharp
public sealed class InventoryTests : IDisposable
{
    private const string Stock = "stock";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Warehouses_List_ShowsOnlyTheCallersTenant_AndNeedsThePermission()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.SeedAsync([], [TestGrants.AnyTenant(GrantSubject.ForRole(Stock), InventoryPermissions.WarehousesRead)]);
        var acme = TestTokens.Issue("alice", "acme", Stock);
        var added = await server.InvokeAsync(async ctx => await ctx.Services.GetRequiredService<IRepository<SysWarehouse, Guid>>().AddAsync(new SysWarehouse { Id = Guid.NewGuid(), Code = "wh-01", Name = "Main" }, ctx.CancellationToken), acme);
        Assert.True(added.IsSuccess);

        var (list, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/warehouses:list", """{"page":{"index":1,"size":20}}""", acme));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(1, body.GetProperty("total").GetInt64());

        var (other, otherBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/warehouses:list", """{"page":{"index":1,"size":20}}""", TestTokens.Issue("gary", "globex", Stock)));
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Equal(0, otherBody.GetProperty("total").GetInt64());

        var (denied, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/warehouses:list", """{"page":{"index":1,"size":20}}""", TestTokens.Issue("vera", "acme", "viewer")));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var (sorted, sortedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/warehouses:list", """{"page":{"index":1,"size":20},"sorts":[{"field":"createdAt"}]}""", acme));
        Assert.Equal(HttpStatusCode.BadRequest, sorted.StatusCode);
        Assert.Equal(InventoryErrors.QueryUnsupported, sortedBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task InventoryModule_CanBeSwitchedOff()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Inventory:Enabled", "false")]);
        await server.SeedDefaultsAsync();
        var (list, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/warehouses:list", """{"page":{"index":1,"size":20}}""", TestTokens.Issue("alice", "acme", "admin")));
        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);

        await Assert.ThrowsAsync<ArgumentException>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Inventory:Enabled", "maybe")]));
    }
}
```

`SeedDefaultsAsync()` 准备好租户 `acme`、`globex` 与角色 `admin`、`viewer`；`SeedAsync` 再给自定义角色授权。测试缺省用 SQLite 文件库，经真实 HTTP 走完整管道。

## 验证

按下面的顺序验证，每一步的命令与本例在副本里的实际结果：

| 步骤 | 命令 | 本例结果 |
| --- | --- | --- |
| 还原与构建 | `dotnet restore backend/XiHan.BasicApp.slnx`，再 `dotnet build backend/XiHan.BasicApp.slnx -c Release --no-restore` | 0 个警告、0 个错误 |
| 架构测试 | `pwsh -File backend/scripts/Test-Project.ps1 Architecture`，`-Class <类名>` 只跑几个测试类 | 全部通过，只跳过一条源码模式专用的 `FrameworkCheckout_IsAtThePinnedCommit` |
| 操作清单 | `dotnet run --project backend/src/XiHan.BasicApp.Host -- operations` | 多出一行 `warehouses.list	Preview	Http	permission=inventory.warehouses.read` |
| 能力图 | `… -- graph` | `xihan.basicapp.inventory` 提供 `basicapp.inventory@1`，依赖逐条解析到提供方 |
| 模块开关 | 配 `BasicApp__Modules__Inventory__Enabled=false` 再跑 `operations` | 不再有 `warehouses.*` |
| 契约导出 | `… -- contracts export --out <目录>` | `openapi.json` 里有 `/api/warehouses:list`，`x-tagGroups` 多出一组，含标签 `warehouses` |
| 集成测试 | `pwsh -File backend/scripts/Test-Project.ps1 Integration -Class InventoryTests,PageViewsTests` | 通过；前端缺视图时 `PageViewsTests` 失败 |

`operations`、`graph` 这类命令会按正常启动的要求连数据库、读 JWT 密钥；本地开发配置齐全时直接用 `--launch-profile Development` 即可。

## 架构测试查什么

新包最容易漏的地方都有架构测试兜着。失败信息会写明是哪个类型、哪个文件：

| 测试 | 查什么 | 新包常见的失败原因 |
| --- | --- | --- |
| `TierDependencyTests` | 每个 `src` 工程都是声明了 `AppPackage` 且被宿主引用的包；依赖只指向秩更小的包；只有宿主是 Web 工程 | 宿主没引用新工程；可选模块引用了另一个可选模块 |
| `PackageStructureTests` | 目录白名单；10 个区域文件键集一致并与消息常量对应；错误码前缀、KIND、唯一与起编；清单 ID、包名、版本、入口与权限声明；资源标签只由一个包登记 | 少翻译了一个区域；建了白名单外的目录（如 `Services/`）；清单的 `Contributes.Permissions` 与权限目录不一致 |
| `OperationContractTests` | `Expose` 显式写出；操作在 `Operations.<资源>` 命名空间；权限码三段式或在匿名白名单，资源段等于操作 ID 的资源段；权限码只属于本包且不重复 | 操作文件放错目录；权限码前缀写成别的包；权限码的资源段少了前缀，与操作 ID 对不上 |
| `OperationExposureTests` | 超出 HTTP 的操作都在表里且只读 | 新操作想暴露给 MCP 却没登记 |
| `StabilityTests` | Tier 0 到 Tier 2 的清单 `Stable`、Tier 3 `Preview`；操作不比包更稳定 | 可选模块的操作忘了写 `Stability = Stability.Preview` |
| `EntityMappingTests` | 实体显式写表名、列名，索引名合规 | 漏了 `[SugarColumn(ColumnName = …)]`；索引名没以 `ix_` / `ux_` 加表名开头 |
| `ConfigurationSchemaTests` | 宿主配置里的每个键都在 Schema 里 | 加了开关没补 Schema |
| `ContractDtoTests`、`XmlDocumentationTests` | DTO 不用 `init`；`<summary>` 三行一句、注释句末不加句号 | 注释写成一行或带了「。」 |

## 进阶与大型项目建议

- **先定边界再写代码**：列出新包要的 `Contracts` 接口（谁提供、谁消费），确认不需要引用同层包。需要同层数据时，在 `Contracts` 加接口，由数据所在的包实现。
- **给别的包留扩展点**：如果新包要让别的包往里登记东西（像工作台的小组件、打印的数据源），在 `Contracts` 定义接口与登记扩展方法，消费方 `IEnumerable<>` 注入，新包关掉时登记方照常工作。
- **表结构的演进**：实体加字段由升级器按实体补列；改名、改类型、删列要在 `Host/Schema/<版本>/<库类型>/` 写脚本，见[表结构升级](./upgrade)。
- **种子只写系统基线**：系统必需的数据（内建参数、字典）用种子登记（`context.Services.AddSeeder<T>()`），种子可重复执行，见[命令行](./cli)的 `seed`。
- **与插件的取舍**：能力包随宿主一起编译、一起发布，能用全部内部接口；插件独立发布、在进程外运行，只能用宿主公开的接口。自有业务用能力包，给第三方扩展用插件。

## 常见问题

::: details 构建通过，但启动时报能力依赖解析不了？
清单的 `Requires` 写了某个能力，但没有装提供它的包。比如可选模块依赖了另一个可选模块的能力，而那个模块被开关关掉了。可选模块之间不要有硬依赖，改用 `Contracts` 接口并处理没有实现的情形。
:::

::: details 页面登记了，菜单里却没有？
菜单由种子按页面登记对齐：执行一次 `seed` 命令后才出现（`BasicApp:Seed:RunOnStartup` 打开时每次启动也会执行）。还要确认当前账号有页面的读权限码，且页面的作用侧与当前是平台还是租户一致。
:::

::: details 一定要做成可选模块吗？
不一定。业务离不开它、别的平台能力要依赖它时做成 Tier 2，不加开关。可选模块的好处是部署方能关掉，代价是别的包不能依赖它。
:::

## 延伸阅读

- [架构总览](./introduction) · [开发流程](./development) · [请求生命周期](./request-lifecycle)
- [实体基类](./entity) · [数据库配置](./database) · [数据模型](./data-model)
- [前端开发流程](../frontend/development) · [插件](./plugins)
- 框架站：[特性与清单](https://framework.docs.xihanfun.com/startup/features)
