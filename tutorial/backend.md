来源：https://basicapp.docs.xihanfun.com/tutorial/backend

# 第一个功能：后端

从零做一个「仓库管理」：能新增、编辑、删除、搜索仓库，每个租户只看得到自己的。这一篇写后端，做完能在接口文档里看到五个接口；[下一篇](/tutorial/frontend)接着做页面。

开始前先照[快速上手](/start/quick-start)把项目跑起来，并开好一个租户。要动到的文件都在这张图里：

<GuideFeatureFileMapDiagram />

代码可以原样复制。为了好读，这里省掉了版权头和 XML 文档注释，而仓库要求每个公开的类和成员都写，缺了编译报 `CS1591`。第 1 步的工程文件里有一行临时放行，补注释的事留到[提交之前](#提交之前)。

## 1. 建工程

业务代码放进自己的包，包名换成你公司的前缀，这里用 `Acme.Wms`。以后合并上游更新时，自己的包不会和内置代码冲突。

```xml [backend/src/Acme.Wms/Acme.Wms.csproj]
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <RootNamespace>Acme.Wms</RootNamespace>
    <!-- 跟着教程做时先放行缺少的注释，提交前删掉这一行 -->
    <NoWarn>$(NoWarn);CS1591</NoWarn>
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
    <XiHanFrameworkReference Include="XiHan.Framework.Localization.Abstractions" />
    <!-- 编译时生成操作与仓储的登记代码 -->
    <XiHanFrameworkAnalyzer Include="XiHan.Framework.Kernel.Generators" />
    <XiHanFrameworkAnalyzer Include="XiHan.Framework.Persistence.Generators" />
  </ItemGroup>

  <ItemGroup>
    <EmbeddedResource Include="Localization/*.json" LogicalName="Localization/%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
```

先编译一次，确认工程建对了：

```powershell
dotnet build backend/src/Acme.Wms
```

**应该看到**「已成功生成」。做完第 2 到第 5 步，每步都可以再编译一次，都应该成功，出错时就只用查刚写的那几行。

下面各步的文件路径都从 `backend/src/Acme.Wms/` 算起。

## 2. 定义表

一个实体就是一张表。继承 `TenantScopedAuditedEntity`，主键、租户、创建与修改人、软删除这些列都自带，只写业务列：

```csharp [Domain/Entities/Warehouse.cs]
using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace Acme.Wms.Domain.Entities;

[SugarTable(TableName = "wms_warehouse", TableDescription = "仓库")]
[EntityIndex(nameof(TenantId), nameof(Code), IsUnique = true, Name = "ux_wms_warehouse_tenant_id_code")]
public sealed class Warehouse : TenantScopedAuditedEntity
{
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false, ColumnDescription = "仓库编码")]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false, ColumnDescription = "名称")]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "address", Length = 256, IsNullable = true, ColumnDescription = "地址")]
    public string? Address { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public WarehouseStatus Status { get; set; } = WarehouseStatus.Active;
}

public enum WarehouseStatus
{
    Active = 0,
    Disabled = 1,
}
```

`EntityIndex` 保证同一个租户里编码不重复，删掉的仓库不占编码。不用写建表语句，开发环境启动时会照实体建表。

## 3. 声明权限码、页面、错误码和文案键

包根目录放四个文件，文件名都以包名 `Wms` 开头：

::: code-group

```csharp [WmsPermissions.cs]
using XiHan.BasicApp.Contracts.Security;

namespace Acme.Wms;

public static class WmsPermissions
{
    public const string WarehousesRead = "wms.warehouses.read";
    public const string WarehousesCreate = "wms.warehouses.create";
    public const string WarehousesUpdate = "wms.warehouses.update";
    public const string WarehousesDelete = "wms.warehouses.delete";

    // Tenant：租户才有的权限；audited：记进操作日志
    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(WarehousesRead, "Read warehouses", PermissionScope.Tenant, description: "View warehouses."),
        new(WarehousesCreate, "Create warehouses", PermissionScope.Tenant, audited: true, description: "Create warehouses."),
        new(WarehousesUpdate, "Update warehouses", PermissionScope.Tenant, audited: true, description: "Edit, enable or disable warehouses."),
        new(WarehousesDelete, "Delete warehouses", PermissionScope.Tenant, audited: true, description: "Delete warehouses."),
    ];
}
```

```csharp [WmsPages.cs]
using XiHan.BasicApp.Contracts.Pages;

namespace Acme.Wms;

public static class WmsPages
{
    // 依次是：页面码、路由、标题键、图标、排序、看这个页面要的权限
    public static PageDescriptor Warehouses { get; } = new("wms.warehouses", "/wms/warehouses", "wms.warehouses.title", "lucide:warehouse", 100, WmsPermissions.WarehousesRead);

    public static IReadOnlyList<PageDescriptor> All { get; } = [Warehouses];
}
```

```csharp [WmsErrors.cs]
namespace Acme.Wms;

public static class WmsErrors
{
    public const string QueryUnsupported = "WMS_VALIDATION_001";
    public const string WarehouseNotFound = "WMS_NOTFOUND_001";
    public const string WarehouseCodeTaken = "WMS_CONFLICT_001";
}
```

```csharp [WmsMessages.cs]
using XiHan.Framework.Localization.Abstractions.Messages;

namespace Acme.Wms;

public static class WmsMessages
{
    public const string CatalogName = "basicapp.wms";

    public const string ListDescription = "warehouses.list.description";
    public const string GetDescription = "warehouses.get.description";
    public const string CreateDescription = "warehouses.create.description";
    public const string UpdateDescription = "warehouses.update.description";
    public const string DeleteDescription = "warehouses.delete.description";

    public const string WarehouseNotFound = "wms.warehouse.not_found";
    public const string WarehouseCodeTaken = "wms.warehouse.code_taken";
    public const string FilterUnsupported = "wms.query.filter_unsupported";
    public const string SortUnsupported = "wms.query.sort_unsupported";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(WmsMessages)));

    public static MessageCatalog Catalog => _catalog.Value;
}
```

:::

权限码第一段是包名，第二段是资源名。资源名 `warehouses` 接下来会一直用到：操作 ID、接口地址和目录都跟着它。

## 4. 写请求和响应

一个资源的请求、响应放在一个文件里。长度、必填这些规则写成注解，进操作之前就会检查：

```csharp [Operations/Warehouses/WarehouseContracts.cs]
using System.ComponentModel.DataAnnotations;
using Acme.Wms.Domain.Entities;

namespace Acme.Wms.Operations.Warehouses;

public sealed record WarehouseResponse(Guid Id, string Code, string Name, string? Address, WarehouseStatus Status, DateTimeOffset CreatedAt)
{
    public static WarehouseResponse From(Warehouse warehouse)
        => new(warehouse.Id, warehouse.Code, warehouse.Name, warehouse.Address, warehouse.Status, warehouse.CreatedAt);
}

public sealed record CreateWarehouseRequest(
    [Required, RegularExpression("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")] string Code,
    [Required, StringLength(128, MinimumLength = 1)] string Name,
    [StringLength(256)] string? Address = null);

public sealed record GetWarehouseRequest(Guid Id);

// 编码定了就不改，所以这里没有它
public sealed record UpdateWarehouseRequest(
    Guid Id,
    [Required, StringLength(128, MinimumLength = 1)] string Name,
    [StringLength(256)] string? Address = null,
    WarehouseStatus Status = WarehouseStatus.Active);

public sealed record WarehouseIdsRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);
```

## 5. 写列表查询

分页、筛选、排序放在 `Queries/`。能筛选和排序的字段一个个写明，前端传了别的就返回 400：

```csharp [Queries/WarehouseQueries.cs]
using Acme.Wms.Domain.Entities;
using Acme.Wms.Operations.Warehouses;
using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace Acme.Wms.Queries;

public sealed class WarehouseQueries(SqlSugarUnitOfWork unitOfWork)
{
    public async ValueTask<Result<PageResult<WarehouseResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        // 从这里起手的查询，已经只剩本租户、没删除的行
        var query = await TenantScopedQuery.ForAsync<Warehouse>(unitOfWork.ConnectionFor(typeof(Warehouse)), context).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(w => w.Code.Contains(keyword) || w.Name.Contains(keyword));
        }

        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没指定排序时按编码
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(w => w.Code, OrderByType.Asc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                "code" => query.OrderBy(w => w.Code, direction),
                "name" => query.OrderBy(w => w.Name, direction),
                "createdAt" => query.OrderBy(w => w.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(WmsErrors.QueryUnsupported, WmsMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<WarehouseResponse>(rows.Select(WarehouseResponse.From).ToList(), total.Value, request.Page);
    }

    private static Result<ISugarQueryable<Warehouse>> Apply(ISugarQueryable<Warehouse> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            ("name", "contains") => Result.Success(query.Where(w => w.Name.Contains(value))),
            ("status", "eq") when FilterEnums.One<WarehouseStatus>(value) is { } status => Result.Success(query.Where(w => w.Status == status)),
            _ => Error.Validation(WmsErrors.QueryUnsupported, WmsMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
```

## 6. 写五个操作

一个操作是一个类，对应一个接口。`Permission` 写它要的权限码，没有权限的人进不到这里：

::: code-group

```csharp [Operations/Warehouses/CreateWarehouse.cs]
using Acme.Wms.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace Acme.Wms.Operations.Warehouses;

[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WmsPermissions.WarehousesCreate)]
public sealed class CreateWarehouse(IRepository<Warehouse, Guid> warehouses, IIdGenerator<Guid> ids) : IOperation<CreateWarehouseRequest, WarehouseResponse>
{
    public const string Id = "warehouses.create";

    public async ValueTask<Result<WarehouseResponse>> HandleAsync(CreateWarehouseRequest request, InvocationContext context)
    {
        // 编码在本租户内不能重复；仓储只查本租户，不用自己写租户条件
        var code = request.Code.Trim();
        var sameCode = EntityQuery.All<Warehouse>().Where(new Specification<Warehouse>(w => w.Code == code));
        if (await warehouses.CountAsync(sameCode, context.CancellationToken).ConfigureAwait(false) > 0)
        {
            return Error.Conflict(WmsErrors.WarehouseCodeTaken, WmsMessages.WarehouseCodeTaken, MessageArguments.Of(("code", code)));
        }

        var warehouse = new Warehouse
        {
            Id = ids.NewId(),
            Code = code,
            Name = request.Name.Trim(),
            Address = Texts.Trimmed(request.Address),
        };
        var added = await warehouses.AddAsync(warehouse, context.CancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : WarehouseResponse.From(warehouse);
    }
}
```

```csharp [Operations/Warehouses/UpdateWarehouse.cs]
using Acme.Wms.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace Acme.Wms.Operations.Warehouses;

[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WmsPermissions.WarehousesUpdate)]
public sealed class UpdateWarehouse(IRepository<Warehouse, Guid> warehouses) : IOperation<UpdateWarehouseRequest, WarehouseResponse>
{
    public const string Id = "warehouses.update";

    public async ValueTask<Result<WarehouseResponse>> HandleAsync(UpdateWarehouseRequest request, InvocationContext context)
    {
        if (!(await warehouses.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var warehouse))
        {
            return Error.NotFound(WmsErrors.WarehouseNotFound, WmsMessages.WarehouseNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 按请求整份覆盖：地址没填就是清空
        warehouse.Name = request.Name.Trim();
        warehouse.Address = Texts.Trimmed(request.Address);
        warehouse.Status = request.Status;
        var updated = await warehouses.UpdateAsync(warehouse, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : WarehouseResponse.From(warehouse);
    }
}
```

```csharp [Operations/Warehouses/DeleteWarehouses.cs]
using Acme.Wms.Domain.Entities;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace Acme.Wms.Operations.Warehouses;

[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WmsPermissions.WarehousesDelete)]
public sealed class DeleteWarehouses(IRepository<Warehouse, Guid> warehouses) : IOperation<WarehouseIdsRequest, BatchResult>
{
    public const string Id = "warehouses.delete";

    public async ValueTask<Result<BatchResult>> HandleAsync(WarehouseIdsRequest request, InvocationContext context)
    {
        var found = (await warehouses.FindManyAsync(request.Ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static w => w.Id);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in request.Ids.Distinct())
        {
            // 找不到的记进失败清单，不影响其余的
            if (!found.TryGetValue(id, out var warehouse))
            {
                failed.Add(new BatchFailure(id, WmsErrors.WarehouseNotFound, WmsMessages.WarehouseNotFound.L(("id", id))));
                continue;
            }

            // 写库失败就整批返回失败，已删的会回滚
            var removed = await warehouses.RemoveAsync(warehouse, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
```

```csharp [Operations/Warehouses/GetWarehouse.cs]
using Acme.Wms.Domain.Entities;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace Acme.Wms.Operations.Warehouses;

[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WmsPermissions.WarehousesRead)]
public sealed class GetWarehouse(IRepository<Warehouse, Guid> warehouses) : IOperation<GetWarehouseRequest, WarehouseResponse>
{
    public const string Id = "warehouses.get";

    public async ValueTask<Result<WarehouseResponse>> HandleAsync(GetWarehouseRequest request, InvocationContext context)
        => (await warehouses.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var warehouse)
            ? WarehouseResponse.From(warehouse)
            : Error.NotFound(WmsErrors.WarehouseNotFound, WmsMessages.WarehouseNotFound, MessageArguments.Of(("id", request.Id)));
}
```

```csharp [Operations/Warehouses/ListWarehouses.cs]
using Acme.Wms.Queries;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace Acme.Wms.Operations.Warehouses;

[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WmsPermissions.WarehousesRead)]
public sealed class ListWarehouses(WarehouseQueries queries) : IOperation<PageRequest, PageResult<WarehouseResponse>>
{
    public const string Id = "warehouses.list";

    public ValueTask<Result<PageResult<WarehouseResponse>>> HandleAsync(PageRequest request, InvocationContext context)
        => queries.ListAsync(request, context);
}
```

:::

- 失败用返回值表达，写 `return Error.NotFound(…)`，不抛异常。
- 不用开事务。返回失败时，这次调用里写的东西全部回滚。

这时编译会报 5 个 `XHG002`，说请求类型没有登记，**是正常的**，第 8 步补上就好。报的是 `XHG004` 才要改：有个操作漏写了 `Expose`。

接口地址由操作 ID 得出，这五个分别是：

| 操作 ID | 接口 |
| --- | --- |
| `warehouses.list` | `POST /api/warehouses:list` |
| `warehouses.get` | `GET /api/warehouses/{id}` |
| `warehouses.create` | `POST /api/warehouses` |
| `warehouses.update` | `PUT /api/warehouses/{id}` |
| `warehouses.delete` | `DELETE /api/warehouses?ids=…` |

## 7. 写文案

错误提示、接口说明和权限名都从文案文件里取。先写中文：

```json [Localization/zh-CN.json]
{
  "warehouses.list.title": "查询仓库",
  "warehouses.list.description": "分页列出仓库，支持关键字、筛选与排序。",
  "warehouses.get.title": "获取仓库详情",
  "warehouses.get.description": "取仓库详情。",
  "warehouses.create.title": "新增仓库",
  "warehouses.create.description": "新增仓库（编码租户内唯一）。",
  "warehouses.update.title": "修改仓库",
  "warehouses.update.description": "修改仓库的名称、地址与状态。",
  "warehouses.delete.title": "删除仓库",
  "warehouses.delete.description": "批量删除仓库，不存在的逐项返回失败。",
  "wms.warehouse.not_found": "仓库 '{id}' 不存在。",
  "wms.warehouse.code_taken": "仓库编码 '{code}' 已被占用。",
  "wms.query.filter_unsupported": "不支持筛选 '{field} {operator}'。",
  "wms.query.sort_unsupported": "不支持按 '{field}' 排序。",
  "openapi.groups.wms.name": "仓储",
  "openapi.groups.wms.description": "仓库与库存。",
  "openapi.tags.warehouses.name": "仓库",
  "openapi.tags.warehouses.description": "仓库的增删改查。",
  "permissions.wms.warehouses.read.name": "查看仓库",
  "permissions.wms.warehouses.read.description": "查看仓库。",
  "permissions.wms.warehouses.create.name": "新增仓库",
  "permissions.wms.warehouses.create.description": "新增仓库。",
  "permissions.wms.warehouses.update.name": "修改仓库",
  "permissions.wms.warehouses.update.description": "修改、启用或停用仓库。",
  "permissions.wms.warehouses.delete.name": "删除仓库",
  "permissions.wms.warehouses.delete.description": "删除仓库。"
}
```

系统有 10 种语言，10 个文件的键要完全一样。先复制出另外九份，之后再逐个翻译：

```powershell
cd backend/src/Acme.Wms/Localization; 'en-US','zh-TW','ja-JP','ko-KR','de-DE','fr-FR','es-ES','pt-BR','ru-RU' | ForEach-Object { Copy-Item zh-CN.json "$_.json" }; cd ../../../..
```

## 8. 登记到 Feature

没有自动扫描，包里有什么都在 `WmsFeature.cs` 里登记；请求和响应的类型列进 `WmsJsonContext.cs`：

::: code-group

```csharp [WmsFeature.cs]
using Acme.Wms.Queries;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Runtime;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Security.Abstractions;

[assembly: AppPackage("Wms", AppPackageRanks.Module)]

namespace Acme.Wms;

public sealed class WmsFeature : IFeature
{
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "wms",
        Package = "Acme.Wms",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Preview,
        Kind = ManifestKind.Capability,
        Requires =
        [
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
        ],
        Contributes = new Contributions { Permissions = WmsPermissions.All.Select(static p => p.Code).ToList() },
        Entry = typeof(WmsFeature).FullName,
    };

    public void Configure(FeatureContext context)
    {
        context.Services.AddMessageCatalog(WmsMessages.Catalog);
        context.Services.AddGeneratedRepositories();        // 每个实体的 IRepository
        context.Services.AddScoped<WarehouseQueries>();     // 自己写的服务逐个登记
        context.Services.AddPermissionCatalog("wms", WmsPermissions.All);
        context.Services.AddPageCatalog("wms", WmsPages.All);
        foreach (var permission in WmsPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddGeneratedOperations();                   // 本包全部操作
    }
}
```

```csharp [WmsJsonContext.cs]
using System.Text.Json.Serialization;
using Acme.Wms.Operations.Warehouses;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;

namespace Acme.Wms;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(PageResult<WarehouseResponse>))]
[JsonSerializable(typeof(WarehouseResponse))]
[JsonSerializable(typeof(GetWarehouseRequest))]
[JsonSerializable(typeof(CreateWarehouseRequest))]
[JsonSerializable(typeof(UpdateWarehouseRequest))]
[JsonSerializable(typeof(WarehouseIdsRequest))]
[JsonSerializable(typeof(BatchResult))]
public sealed partial class WmsJsonContext : JsonSerializerContext;
```

:::

再编译一次 `backend/src/Acme.Wms`，**应该看到**「已成功生成」，`XHG002` 没有了。

- 还有 `XHG002`：报错里点名的类型没列进 `WmsJsonContext`。
- 报 `IDE0005`，说 `using` 是不需要的：先别删 `using`，多半是 `Configure` 里漏抄了用到它的那一行。

## 9. 装进宿主

包写好了，还要告诉宿主装上它。先停掉正在运行的后端，再加进解决方案：

```powershell
dotnet sln backend/XiHan.BasicApp.slnx add --solution-folder 3.Optional backend/src/Acme.Wms
```

再改 `backend/src/XiHan.BasicApp.Host/` 下的三个文件，各加一行：

::: code-group

```xml [XiHan.BasicApp.Host.csproj]
<!-- 和其他 ProjectReference 放在一起 -->
<ProjectReference Include="../Acme.Wms/Acme.Wms.csproj" />
```

```csharp [BasicAppHost.cs]
// AddXiHan 那一段的末尾，AI 模块的判断之后
xihan.UseFeature<Acme.Wms.WmsFeature>();
```

```csharp [BasicAppOpenApi.cs]
// Groups 列表的最后，接口文档里单独成一组
Group("wms", 160),
```

:::

## 10. 跑起来看

先列一遍操作：

```powershell
dotnet run --project backend/src/XiHan.BasicApp.Host -- operations
```

**应该看到**：输出里有五行 `warehouses.*`，说明装上了。再启动后端：

```powershell
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development
```

**应该看到**：<http://localhost:9710/scalar> 里多了「仓储」一组，下面有五个接口；数据库里多了 `wms_warehouse` 表。

不对的时候照现象找，这些都是漏掉一行时真实的报错：

| 现象 | 原因 |
| --- | --- |
| 编译报 `MSB3027`，说文件被占用 | 后端还开着，先停掉 |
| 编译报 `CS0246`，找不到 `Acme` | `XiHan.BasicApp.Host.csproj` 没引用这个工程 |
| 不报错，但没有 `warehouses.*` | `BasicAppHost.cs` 没写 `UseFeature`，或 `Configure` 里没有 `AddGeneratedOperations()` |
| 启动就退出，`Unable to resolve service … IRepository` | 没有 `AddGeneratedRepositories()` |
| 启动就退出，`Unable to resolve service … WarehouseQueries` | 没有 `AddScoped<WarehouseQueries>()` |
| 启动就退出，`Operations reference unregistered permission codes` | 没有写 `AddPermission` 的那段循环 |
| 接口跑到了「其他」一组 | `BasicAppOpenApi.cs` 没加 `Group` |
| 错误提示变成 `wms.warehouse.code_taken (code=SH-01)` | 没有 `AddMessageCatalog()` |
| 接口返回 401 | 正常，还没登录 |

## 提交之前

1. 删掉工程文件里 `NoWarn` 那一行，给公开的类和成员补上 XML 文档注释，源文件开头补上版权头。写法照抄 `backend/src/XiHan.BasicApp.Printing`。
2. 把另外九种语言翻译好。
3. 跑架构测试，它会查出漏掉的文案键、放错的目录和不合格式的注释：

   ```powershell
   pwsh -File backend/scripts/Test-Project.ps1 Architecture
   ```

   报 `LocalizationFiles_CoverAllTenLocales…`，就是 10 个语言文件少了一个，或者键没对上。

给接口写测试的方法见[测试](/engineering/testing)。

## 相关

- 接着做页面：[第一个功能：前端](/tutorial/frontend)
- 批量、事务、只读这些写法：[操作](/basics/operation)
- 平台一侧的表、更多索引写法：[实体与建表](/basics/entity)
