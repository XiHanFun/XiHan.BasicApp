来源：https://basicapp.docs.xihanfun.com/basics/configuration

# 配置

后端的配置都在 `backend/src/XiHan.BasicApp.Host/appsettings.json`，前端的在 `frontend/.env`。这篇讲改哪个文件、几处都写了听谁的，以及怎么给自己的功能加一个配置项。

## 改哪个文件

| 想改什么 | 改哪里 |
| --- | --- |
| 所有环境都一样的缺省值 | `appsettings.json` |
| 本机开发用的数据库、Redis | `appsettings.Development.json` |
| 自己的密钥，不想提交 | 用户机密，见下文 |
| 正式环境的地址与密钥 | 环境变量，见[部署总览](/engineering/deploy) |
| 前端的标题、端口、首页 | `frontend/.env*`，见本文末尾 |

`appsettings.json` 分两大节：`XiHan` 是框架的，`BasicApp` 是本项目的。编辑器里把鼠标停在键上就有说明，来自同目录的 `ConfigurationSchema.json`。全部配置项的表见[配置项](/reference/configuration)。

改完要重启后端才生效。希望在界面上随时改的值，不要放这里，用[系统参数](/advanced/settings)。

## 连上你的数据库

数据库、Redis 这类外部服务写在 `XiHan:Bindings` 下，开发时改 `appsettings.Development.json`：

```json [appsettings.Development.json]
{
  "XiHan": {
    "Bindings": {
      "db": {
        "type": "connection:relational",
        "value": "Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=postgres;Password=<密码>",
        "provider": "postgresql"
      }
    }
  }
}
```

`db` 必须有，其余按需：

| 名字 | 用途 | 不配会怎样 |
| --- | --- | --- |
| `cache` | Redis 缓存 | 缓存放在进程内存，只能跑一个实例 |
| `queue` | 消息队列，Redis 或 RabbitMQ | 事件在进程内处理，只能跑一个实例 |

::: warning 本机没装 Redis 就把两段都删掉
`cache` 和 `queue` 写了却连不上，后端会直接启动失败，不会自动退回内存。开发配置里缺省写了这两段。
:::

换成 MySQL 或 SQL Server 时 `provider` 怎么写，见[数据库](/mastery/database)。

## 几处都写了听谁的

后读的盖住先读的，同一个键以最后一次为准：

<ConceptConfigLayersDiagram />

环境变量用两个下划线分节，如 `XiHan:Bindings:db:value` 写成：

```powershell
$env:XiHan__Bindings__db__value = "Host=<主机>;Port=5432;Database=<库名>;Username=<用户>;Password=<密码>"
```

不想把自己的密码提交上去，用 .NET 的用户机密，它只在开发环境读取：

```powershell
dotnet user-secrets set "BasicApp:Seed:SuperAdminPassword" "<密码>" --project backend/src/XiHan.BasicApp.Host
```

部署到 Kubernetes 时可以把配置文件挂成目录，用 `XIHAN_CONFIG_PATH` 指过去；集中管理多个环境用[配置中心 Nacos](/engineering/nacos)。

## 正式环境必须自己填的

这几个缺省是空的，开发环境的值是公开的，不能照搬：

- `XiHan:Bindings:db`：数据库连接。
- `XiHan:Security:Jwt:Secret`：登录令牌的签名密钥，至少 32 个字节，多个实例要用同一个。
- `XiHan:ObjectStorage:SignedUrls:Secret`：文件临时链接的签名密钥。
- `BasicApp:Seed:SuperAdminPassword`：初始管理员的密码。

::: danger 密钥不要写进提交到仓库的文件
`appsettings.json`、`appsettings.Development.json` 和 `frontend/.env` 都会提交。`appsettings.Production.json` 已在 `.gitignore` 里，正式环境的值放那里，或用环境变量。
:::

## 给自己的功能加配置项

例如给小部件加一个「每人最多建几个」，真实例子是 `ReportingOptions.cs`。先写选项类，写错的值直接抛异常，让后端启动时就报出来：

```csharp [MyPackageOptions.cs]
/// <summary>
/// 小部件的配置（配置节 <c>BasicApp:MyPackage</c>）
/// </summary>
public sealed record MyPackageOptions
{
    /// <summary>
    /// 配置节名
    /// </summary>
    public const string ConfigurationSection = "BasicApp:MyPackage";

    /// <summary>
    /// 每人最多建几个
    /// </summary>
    public int MaxPerUser { get; init; } = 20;

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <param name="configuration">应用配置</param>
    /// <returns>没写的键取缺省值</returns>
    public static MyPackageOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration[$"{ConfigurationSection}:MaxPerUser"] is not { } value)
        {
            return new MyPackageOptions();
        }

        return int.TryParse(value, CultureInfo.InvariantCulture, out var max) && max > 0
            ? new MyPackageOptions { MaxPerUser = max }
            : throw new ArgumentException($"'{ConfigurationSection}:MaxPerUser' must be a positive integer, but was '{value}'.");
    }
}
```

然后做三件事：

1. 在 `MyPackageFeature.Configure` 里登记：`context.Services.AddSingleton(MyPackageOptions.FromConfiguration(context.Configuration));`
2. 用到的地方在构造函数里注入 `MyPackageOptions`。
3. 在 `appsettings.json` 写上这个键和缺省值，在 `ConfigurationSchema.json` 补一条说明。

第 3 步漏了说明，架构测试会报 `has keys that ConfigurationSchema.json does not describe`。

开关整个模块用 `BasicApp:Modules:<名>:Enabled`，见[能力包](/basics/package)。

## 前端的配置

前端用 `VITE_` 开头的变量，全部说明在 `frontend/src/types/env.d.ts`：

| 文件 | 什么时候用 |
| --- | --- |
| `.env` | 各环境共用，如系统名、Logo |
| `.env.development` | `pnpm dev`，如端口 `VITE_PORT`、后端地址 `VITE_DEV_PROXY_TARGET` |
| `.env.production` | `pnpm build`，照 `.env.example` 新建，不提交 |
| `.env.development.local` | 只在你本机的 `pnpm dev` 生效，盖过上面两个，不提交 |

改完 `.env` 要重启 `pnpm dev`；正式环境的值在构建时写进页面，改了要重新 `pnpm build`。它们最终都能在浏览器里看到，不要放密钥。

## 配置写了不起作用

- 启动报 `Binding 'db' (XiHan:Bindings:db) must provide the platform database connection string.`：没读到数据库连接，多半是没用 `Development` 环境启动，或环境变量名写错。
- 键名拼错不会报错，只是没人读。看编辑器里有没有提示说明。
- 被后面的来源盖住了。先查环境变量，再查是否接了 Nacos。
- 看启动时用的是哪个环境：`--launch-profile Development` 才会读 `appsettings.Development.json`。
- `XiHan` 节下有的列表（如 `XiHan:Auditing:Exclude`）写成空的 `[]` 会让启动失败，没有内容就把整项删掉。
