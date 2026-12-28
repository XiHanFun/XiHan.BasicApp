来源：https://basicapp.docs.xihanfun.com/basics/seed

# 种子数据

系统一装好就得有的数据，如内置字典、缺省参数、初始账号，由种子写进数据库。种子可以反复执行，已经有的不会重复写，用户改过的也不会被盖回去。

## 多数情况不用写种子

下面这些只要在能力包里登记，框架自带的种子会替你写库：

| 要什么 | 怎么登记 |
| --- | --- |
| 菜单 | 登记页面，见[页面、菜单与路由](/basics/page) |
| 系统参数 | `context.Services.AddConfigCatalog(…)`，见[参数、字典与编号](/advanced/settings) |
| 内置字典 | `context.Services.AddDictCatalog(…)`，见下面的例子 |

```csharp [MyPackageFeature.cs]
context.Services.AddDictCatalog("mypackage",
[
    new DictDescriptor("mypackage.widget-color", "小部件颜色", "业务字典", "新建小部件时可选的颜色",
    [
        new DictItemDescriptor("red", "红色", IsDefault: true),
        new DictItemDescriptor("blue", "蓝色"),
    ]),
]);
```

编码要以包名开头，否则后端启动就报错。重启后端，在「平台管理 › 系统设置 › 字典管理」能看到它。以后改了登记里的名称，下次执行时会同步过去。

## 自己写一个

要往自己的表里写初始数据时，在 `Seeds/` 下实现 `ISeeder`。照 `XiHan.BasicApp.Files/Seeds/StorageConfigSeeder.cs` 写，它只有几十行：

```csharp [Seeds/WidgetTypeSeeder.cs]
/// <summary>
/// 写入平台缺省的小部件类型
/// </summary>
/// <param name="types">类型仓储</param>
/// <param name="ids">标识生成器</param>
public sealed class WidgetTypeSeeder(IRepository<WidgetType, Guid> types, IIdGenerator<Guid> ids) : ISeeder
{
    /// <inheritdoc />
    public string Name => "mypackage.widget-types";

    /// <inheritdoc />
    public int Order => SeedOrders.PlatformData + 40;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 写过就不再写；已删除的也算写过，否则用户删掉的下次又长回来
        var written = EntityQuery.All<WidgetType>().Where(new Specification<WidgetType>(t => t.Code == "default")) with { IncludeDeleted = true };
        if (await types.CountAsync(written, context.CancellationToken).ConfigureAwait(false) > 0)
        {
            return Result.Success();
        }

        var type = new WidgetType { Id = ids.NewId(), OwnerTenantId = TenantIds.Platform, Code = "default", Name = "缺省类型" };
        var added = await types.AddAsync(type, context.CancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : Result.Success();
    }
}
```

再登记：

```csharp [MyPackageFeature.cs]
context.Services.AddSeeder<WidgetTypeSeeder>();
```

`Order` 小的先跑。各阶段的起点在 `SeedOrders` 里：账号 100、菜单 400、套餐 500、平台数据 600，自己的包一般用平台数据段，再加一个没人用的偏移。

一次要比对很多行时，用 `ListAllAsync` 读出已有的，不用 `ListAsync`：后者最多返回 1000 条，没读到的会被当成没写过，再写一遍就报重复。连已删除的一起读，传 `EntityQuery.All<WidgetType>() with { IncludeDeleted = true }`。

::: warning 种子里没有当前租户
种子在平台一侧执行。写租户业务表（`TenantScoped…`）会报 `PERSISTENCE_VALIDATION_001`，能写的只有平台数据，如上面实现了 `IOwnedByTenant` 的类型表。
:::

## 该写什么，不该写什么

先想清楚用户能不能改这份数据：

- **用户会改的**（缺省存储、消息模板）：只在从没写过时写一次，之后归用户，上面的例子就是这种。
- **由程序决定的**（内置参数的名称、菜单的路由）：每次都和代码核对，不一致就改回来。先比较再更新，免得每次启动都写一遍，照 `CodeGenTemplateSeeder.cs`。

演示数据、测试数据和某个客户的数据都不放进种子。种子在每个环境都会执行，正式库里也会出现。

## 什么时候执行

开发环境每次启动后端都会执行一遍，由 `BasicApp:Seed:RunOnStartup` 打开。启动日志里每个种子一行：

```text
Seeder 'mypackage.widget-types' (order 640) completed.
```

正式环境缺省不随启动执行，部署后手工跑：

```bash
dotnet XiHan.BasicApp.Host.dll seed
```

开发时也可以单独跑：

```powershell
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- seed --only mypackage.widget-types
```

`--only` 只跑指定的，多个用逗号隔开；`--list` 只列出名字，不写数据，不过开发环境照样会先自动建表。每个种子是一次单独的事务，有一个失败，后面的就不再执行。

## 初始账号

第一次执行时会建超级管理员 `superadmin`，并放进内置角色 `admin`，这个角色拥有全部权限。

- 开发环境的密码在 `appsettings.Development.json` 的 `BasicApp:Seed:SuperAdminPassword`。
- 正式环境必须自己配这个值，没配时种子报 `IDENTITY_VALIDATION_026`，账号建不出来。
- 账号建好之后再改这个配置不起作用，改密码到界面上改。

## 执行了却没效果

| 现象 | 多半是 |
| --- | --- |
| 日志里没有这个种子 | 没写 `AddSeeder`，或包没装进宿主 |
| 执行了，数据没变 | 只首写的种子，数据已经存在；要重来就把那一行从库里真正删掉 |
| 后端启动不了 | 某个种子失败，看日志里 `failed with` 后面的错误码 |
| 菜单有了，普通账号看不到 | 种子不会给角色授权，见[权限码](/basics/permission) |

## 相关

- 改表结构、搬历史数据：[表结构升级](/engineering/schema)
- 所有命令：[命令行](/reference/cli)
