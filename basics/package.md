来源：https://basicapp.docs.xihanfun.com/basics/package

# 新建能力包

后端由能力包拼成：一个包管一块业务，自己带着实体、操作、权限和页面，宿主决定装不装。你的业务代码放进自己的包，跟进上游时就不会和内置代码冲突。

已有的包里能放下的功能直接加，出现一块新业务再建包。照抄对象是打印包 `backend/src/XiHan.BasicApp.Printing`：文件少，该有的都有。

## 建工程

目录名、工程名、根命名空间三者相同，放在 `backend/src/` 下：

```xml [backend/src/Acme.MyPackage/Acme.MyPackage.csproj]
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <RootNamespace>Acme.MyPackage</RootNamespace>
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
    <!-- 生成操作与仓储的登记代码 -->
    <XiHanFrameworkAnalyzer Include="XiHan.Framework.Kernel.Generators" />
    <XiHanFrameworkAnalyzer Include="XiHan.Framework.Persistence.Generators" />
  </ItemGroup>

  <ItemGroup>
    <EmbeddedResource Include="Localization/*.json" LogicalName="Localization/%(Filename)%(Extension)" />
  </ItemGroup>
</Project>
```

框架程序集用 `XiHanFrameworkReference` 引用，不写版本。

## 写 Feature

`<包>Feature.cs` 是包的入口。没有约定扫描，用到的东西都在 `Configure` 里登记：

```csharp [MyPackageFeature.cs]
[assembly: AppPackage("MyPackage", AppPackageRanks.Module)]

namespace Acme.MyPackage;

public sealed class MyPackageFeature : IFeature
{
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "mypackage",
        Package = "Acme.MyPackage",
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
        Contributes = new Contributions { Permissions = MyPackagePermissions.All.Select(static p => p.Code).ToList() },
        Entry = typeof(MyPackageFeature).FullName,
    };

    public void Configure(FeatureContext context)
    {
        context.Services.AddMessageCatalog(MyPackageMessages.Catalog);   // 10 种语言的文案
        context.Services.AddGeneratedRepositories();                     // 每个实体的 IRepository
        context.Services.AddScoped<WidgetQueries>();                     // 自己写的服务逐个登记
        context.Services.AddPermissionCatalog("mypackage", MyPackagePermissions.All);
        context.Services.AddPageCatalog("mypackage", MyPackagePages.All);
        foreach (var permission in MyPackagePermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddGeneratedOperations();                                // 本包全部操作
    }
}
```

- `AppPackage` 的名字决定包内各文件的前缀（`MyPackagePermissions`、`MyPackagePages` 等），小写后就是权限码与页面码的首段。
- 业务包一律用 `AppPackageRanks.Module`，稳定级写 `Preview`，包里的操作也写 `Stability = Stability.Preview`。
- 清单 ID 固定是 `AppInfo.ManifestIdPrefix` 加小写包名，架构测试会核对。
- 需要的 `using` 照 `PrintingFeature.cs` 抄。

::: warning 注释少写一处就编译不过
后端把警告当错误：公开的类和成员没有 XML 文档注释（`CS1591`）、多出一个没用到的 `using`，构建都会失败。文档站的示例为了好读省掉了注释，写进仓库时要补上。
:::

## 装进宿主

1. 把工程加进解决方案（用框架源码联调的话，`backend/XiHanFun.Local.slnx` 也加一份）：

   ```powershell
   dotnet sln backend/XiHan.BasicApp.slnx add backend/src/Acme.MyPackage
   ```

2. 在 `backend/src/XiHan.BasicApp.Host/XiHan.BasicApp.Host.csproj` 里加上对它的 `ProjectReference`。
3. 在 `BasicAppHost.cs` 的 `UseFeature<…>()` 链末尾装上它：`.UseFeature<MyPackageFeature>()`。
4. 在 `BasicAppOpenApi.cs` 的 `Groups` 里加一组 `Group("mypackage", 160)`，接口文档才会给它单独分组。

列出全部操作，能看到自己的就装上了：

```powershell
dotnet run --project backend/src/XiHan.BasicApp.Host -- operations
```

## 文件放哪

根目录放 `<包>` 开头的几个文件：`Feature`、`Permissions`、`Pages`、`Errors`、`Messages`、`JsonContext`，需要配置时再加 `Options`。其余进子目录，只能用下面这些目录名，用了别的架构测试就失败：

| 目录 | 放什么 |
| --- | --- |
| `Domain/Entities`、`Domain/Services` | 实体与业务规则 |
| `Operations/<资源>` | 操作和它的请求、响应 |
| `Queries` | 分页、联表、投影 |
| `Handlers`、`Jobs`、`Middleware` | 事件处理、定时任务、管道中间件 |
| `Infrastructure` | 缓存、对外部系统的封装 |
| `Seeds`、`Localization` | 初始数据、10 种语言的文案 |

## 能引用谁

只能向下引用，同一层互不引用：

<ArchTierDiagram />

需要别的包的能力时，注入它在 `Contracts` 里的接口，例如读系统参数用 `IConfigValueReader`，发消息用 `IMessageSender`，生成单号用 `INumberGenerator`。反过来要给别的包用，也把接口放进 `Contracts`，在自己的 `Feature` 里登记实现。

## 加一个开关

内置的可选模块都能用 `BasicApp:Modules:<名>:Enabled` 关掉，关了之后操作返回 404，页面与权限码也不再下发。想让自己的包也能关：在 `HostModules.cs` 加一个属性并在 `FromConfiguration` 里读它，宿主里改成 `if (modules.MyPackage) { xihan.UseFeature<MyPackageFeature>(); }`，再把键补进 `appsettings.json` 与 `ConfigurationSchema.json`。

## 漏了一步会看到什么

| 现象 | 漏了哪步 |
| --- | --- |
| 操作 404，`operations` 命令里没有 | 宿主没有 `UseFeature`，或没有调用 `AddGeneratedOperations()` |
| 架构测试报 `Projects that are not packages the Host references` | 没写 `[assembly: AppPackage(…)]`，或宿主没有引用工程 |
| 架构测试报 `directories not in the whitelist` | 用了上表之外的目录名 |
| 启动时报 `Unable to resolve service` | 自己写的服务没有在 `Configure` 里登记 |
| 编译报 `XHG002` | 请求或响应类型没有写进 `JsonContext` |

## 相关

- 从零做完一个功能：[后端教程](/tutorial/backend)
- 接着写接口：[操作](/basics/operation)
