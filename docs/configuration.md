# 配置参考

本页列出宿主与前端的全部配置项：键、缺省值与含义，供开发、部署与运维时查阅。键与缺省值以 `backend/src/XiHan.BasicApp.Host/appsettings.json`、各能力包的 Options 与 XiHan.Framework 的配置索引为准。

## 配置怎么生效 {#文件与优先级}

### 来源与优先级

宿主是标准的 ASP.NET Core 应用，由 `WebApplication.CreateBuilder` 装配配置。下表按读取顺序排列，同一个键以后读到的为准：

| 顺序 | 来源 | 说明 |
| --- | --- | --- |
| 1 | `appsettings.json` | 常用配置项与缺省值，所有环境共用 |
| 2 | `appsettings.{环境}.json` | 本机开发是 `appsettings.Development.json`；正式环境可以放一个不入库的 `appsettings.Production.json` |
| 3 | 配置目录 | 环境变量 `XIHAN_CONFIG_PATH` 指向的目录（Kubernetes 里是 ConfigMap 的挂载点）顶层的 `*.json`：`appsettings.json` 先读，其余按文件名排序；没设这个变量即没有这一层。宿主在 `AddXiHan` 时才加入这一层，有几项读得比它早，不能放在这里，见[配置目录读不到的项](#配置目录读不到的项) |
| 4 | 用户机密 | 只在 Development 读取；宿主工程登记了 `UserSecretsId`，本机的密钥可以放这里，不写进文件 |
| 5 | 环境变量 | 容器与服务器部署的主要方式，写法见下一节 |
| 6 | 命令行参数 | `--键=值`，如 `dotnet XiHan.BasicApp.Host.dll --BasicApp:Seed:RunOnStartup=true` |
| 7 | Nacos | 配了 Nacos 地址才有：从配置中心取一份与 `appsettings.json` 同结构的文档，叠在以上全部来源之上，见 [`XiHan:Configuration:Nacos`](#xihan-configuration-nacos) |

叠加规则与各来源的细节见 ASP.NET Core 文档的[配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)与[机密管理](https://learn.microsoft.com/zh-cn/aspnet/core/security/app-secrets)；配置目录这一层由框架加进来，见框架文档的[配置目录](https://framework.docs.xihanfun.com/configuration/config-directory)。

环境由 `ASPNETCORE_ENVIRONMENT` 决定：本机开发是 `Development`（`launchSettings.json` 已设，`dotnet run` 时监听 `http://localhost:9710`），不设时是 `Production`，后端镜像里也显式设成 `Production`。

服务绑定 `XiHan:Bindings:*` 另有一个来源：环境变量 `SERVICE_BINDING_ROOT` 指向的目录（Kubernetes Service Binding）。配置里有同名绑定时，以配置为准，目录里的那份整个不读，见 [`XiHan:Bindings:db`](#xihan-bindings-db)。

### 配置目录读不到的项

宿主在 `BasicAppHost.Create` 里先读下面几项，再调 `AddXiHan`，配置目录到 `AddXiHan` 时才加入。所以这几项写在配置目录（ConfigMap）里不起作用，要放在 `appsettings*.json`、环境变量或命令行里：

| 项 | 写在配置目录里的结果 |
| --- | --- |
| `XiHan:Configuration:Nacos` 与绑定 `nacos` | 不接入 Nacos |
| `BasicApp:Modules:*:Enabled` | 只生效一半：能力包按其他来源的值装配，宿主自己的几个普通端点（如聊天附件上传）却按目录里的值映射。例如在目录里关掉聊天，聊天的操作照常可调，附件上传端点却没了 |
| `XiHan:Bindings:cache`、`XiHan:Bindings:queue`，以及 Redis、RabbitMQ 的连接配置 | 宿主不装 Redis 与消息代理，退回进程内实现 |
| `BasicApp:Database`（从库、SQL 日志与慢查询阈值） | 不生效；连接本身来自绑定 `db`，在 `AddXiHan` 之后读，写在目录里照常生效 |
| `BasicApp:ForwardedHeaders` | 不生效，仍按其他来源的值还原转发头 |
| `BasicApp:Cors` | 来源只写在目录里时启动失败：跨域服务按其他来源判定为不启用、没有注册，跨域中间件却按合成后的配置启用；其他来源已开启跨域时，目录里的来源不生效 |
| `BasicApp:InboundWebhooks:RateLimit` | 不生效 |

其余配置由框架与各能力包在 `AddXiHan` 及之后读取，放在配置目录里照常生效。

没配 Nacos 时宿主只读前六层本地来源。宿主目录下的 `xihan.app.json` 是框架打包工具读的应用清单，宿主运行时不读它。部署 Nacos 与开启接入见 [配置中心 Nacos](./deployment/nacos)。

### 环境变量的写法

- 节之间用双下划线：`XiHan:Security:Jwt:Secret` 写成 `XiHan__Security__Jwt__Secret`。
- 列表的每一项写下标：`BasicApp__Cors__AllowedOrigins__0`、`BasicApp__Cors__AllowedOrigins__1`。
- 字典的键照写：`XiHan__Kernel__Resilience__Operations__auth.login__PermitLimit`。
- 键名不区分大小写；绑定名与绑定的属性名约定一律小写，如 `XiHan__Bindings__db__value`。

```bash
export XiHan__Bindings__db__value='Host=<主机>;Port=5432;Database=<库名>;Username=<用户>;Password=<密码>'
export XiHan__Security__Jwt__Secret='<至少 32 字节的随机串>'
export XiHan__ObjectStorage__SignedUrls__Secret='<至少 32 字节的随机串>'
```

仓库根目录的 `docker-compose.yml` 与 `.env.example` 就是按这种写法把数据库、密钥与种子密码交给后端容器的，见 [Docker Compose 部署](./deployment/docker-compose)。

### 列表与字典

框架节 `XiHan:*` 的列表与字典（如 `XiHan:Auditing:Exclude`、`XiHan:Protocols:Http:Routes`、`XiHan:Security:Outbound:AllowedHosts`）没有内容时**整项不写**。JSON 里空的 `[]` 或 `{}` 会被 ASP.NET Core 读成一个空字符串，框架按「写了但不合法」处理，启动即失败；[JSON Schema](#json-schema) 也把它们标为错误。

应用节 `BasicApp:*` 的列表按子项读取，写成 `[]` 等于没写，`appsettings.json` 里的 `KnownProxies: []` 等就是这么写的。

### 开发值与密钥

- 只给本机开发用的值（开发库连接、开发用密钥、启动时建库建表与执行种子）写在 `appsettings.Development.json`，`appsettings.json` 里保持部署用的缺省值。
- `appsettings.json` 里的 JWT 密钥、签名地址密钥留空，也不写数据库连接；它们缺失时启动即失败，不会带着空密钥跑起来。

::: danger 不提交密钥
`appsettings.Development.json` 里的连接串与密钥只用于本机开发，部署时一律换掉。正式环境的真实值写进不入库的 `appsettings.Production.json`（已在 `.gitignore`），或由环境变量、密钥存储提供；本机想另用一套密钥时放进用户机密（`dotnet user-secrets set "XiHan:Security:Jwt:Secret" "<密钥>" --project backend/src/XiHan.BasicApp.Host`）。本页示例一律用占位符。
:::

### 什么时候读、写错会怎样

- 框架节 `XiHan:*` 由 XiHan.Framework 的各个特性在装配时读一次。写了就校验，类型、范围或枚举值不合法时启动即失败，不退回缺省值。框架这一侧的配置模型见框架文档的[配置模型与选项](https://framework.docs.xihanfun.com/configuration/options)。
- 应用节 `BasicApp:*` 由宿主与各能力包的 Options 读取。多数节写错同样启动即失败；少数节宽松处理（不合法的值按缺省值或夹到范围内），在对应小节里写明。
- 两组都只在启动时读：改了配置要重启进程。`Logging` 的日志级别例外，它随配置重载：改了配置文件或 Nacos 上的文档即时生效。
- 运行中要调的参数不放配置文件，而是后台「参数配置」里的系统参数，改了即时生效：密码策略 `identity.password`、登录方式 `identity.login-methods`、聊天策略 `chat.policy`、Telegram 机器人 `notification.telegram`、日志保留天数 `auditing.retention-days` 等，见[系统设置](./backend/settings)。

| 文件 | 入库 | 用途 |
| --- | --- | --- |
| `appsettings.json` | 是 | 常用配置项与缺省值，所有环境共用 |
| `appsettings.Development.json` | 是 | 本机开发：开发库连接、开发用密钥，启动时建库、建表并执行种子 |
| `appsettings.ProductionExample.json` | 是 | 正式环境的配置模板：复制成 `appsettings.Production.json`，把 `----正式环境密钥----`、`----正式环境前端域名----` 等占位值换成真实值；宿主不读它 |
| `appsettings.Production.json` | 否（`.gitignore`） | 正式环境的真实值：数据库、密钥、对外地址等；也可以全部改用环境变量 |
| `ConfigurationSchema.json` | 是 | `XiHan` 与 `BasicApp` 两节的 JSON Schema，见 [JSON Schema](#json-schema) |

`appsettings.json` 写出了全部配置项；只有不该写进文件的没写（如 Nacos 的账号密码只用环境变量提供），全部的键以本页为准。写出来的值就是缺省值（个别是 BasicApp 的推荐值，下文写明），注释掉的是可选项，去掉 `//`、填上真实值即生效。文件里不逐项注释，每一项的说明在下文与 JSON Schema（编辑器里悬停可见）。

## 配置节点总览

宿主的配置分三块：ASP.NET Core 自带的键、框架节 `XiHan:*` 与应用节 `BasicApp:*`。

<RefConfigOverviewDiagram />

各节的键、缺省值与说明见下文对应小节，顺序与上图一致：先 ASP.NET Core，再框架节，最后应用节与前端。

## JSON Schema

`backend/src/XiHan.BasicApp.Host/ConfigurationSchema.json` 描述 `XiHan` 与 `BasicApp` 两节的键：类型、枚举值、取值范围、缺省值与说明（框架的键取自 XiHan.Framework 的配置索引）。框架节的列表与字典要求非空，写成空的 `[]` / `{}` 即报错。Schema 不拒绝它没登记的键：这类键照样生效，只是编辑器里没有补全与说明。`Kestrel`、`Logging` 等 ASP.NET Core 自带的键由编辑器内置的 appsettings Schema 描述。

- **Visual Studio**：宿主工程把它登记为 `JsonSchemaSegment`，打开任一 `appsettings*.json` 即有补全、悬停说明与类型校验，不用另外配置。
- **VS Code**：在 `.vscode/settings.json` 里映射（可以和 ASP.NET Core 的 Schema 一起用）：

```json
{
  "json.schemas": [
    {
      "fileMatch": ["backend/src/XiHan.BasicApp.Host/appsettings*.json"],
      "url": "./backend/src/XiHan.BasicApp.Host/ConfigurationSchema.json"
    },
    {
      "fileMatch": ["backend/src/XiHan.BasicApp.Host/appsettings*.json"],
      "url": "https://json.schemastore.org/appsettings.json"
    }
  ]
}
```

- **Rider**：在「JSON Schema Mappings」里把同样的文件指向 `ConfigurationSchema.json`。

加配置项时同步补 Schema：架构测试 `ConfigurationSchemaTests` 核对 `appsettings.json` 与 `appsettings.Development.json` 里 `XiHan`、`BasicApp` 下写出的每个键都在 Schema 里，漏了即失败。注释掉的键不在核对范围内。

## ASP.NET Core

### `Kestrel`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Kestrel:Endpoints:Http:Url` | `http://localhost:9710` | 操作接口、OpenAPI、MCP、SignalR Hub 与文件端点。后端镜像用环境变量把它改成 `http://+:9710`（监听全部地址）；HTTPS 由反向代理终止 |
| `Kestrel:Endpoints:Grpc:Url` | `http://127.0.0.1:9711` | gRPC（`Protocols: Http2`），只供内部服务调用，缺省只监听本机回环地址 `127.0.0.1`，别的机器连不到。镜像里没有改它，容器外也连不到；要给别的机器用时以 `Kestrel__Endpoints__Grpc__Url` 改成内网地址 |

### `Logging` 与 `AllowedHosts`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Logging:LogLevel:Default` | `Information` | 键是日志类别前缀（取最长匹配） |
| `Logging:LogLevel:Microsoft.AspNetCore` | `Warning` | ASP.NET Core 的请求日志只记警告以上 |
| `Logging:LogLevel:XiHan` | 不写（Development 为 `Debug`） | 框架日志 |
| `AllowedHosts` | `*` | 允许的 `Host` 请求头，分号分隔 |

日志同时经 OpenTelemetry 导出，见 [`XiHan:Observability`](#xihan-observability)。

## `XiHan:Kernel`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `StartTimeoutSeconds` | `60` | 单个特性的启动超时；框架缺省 30，BasicApp 取 60，因为表结构升级与开发环境建表都在启动阶段 |
| `StopTimeoutSeconds` | `30` | 单个特性的停止超时 |
| `FailurePolicy` | `TerminateStartup` | 特性启动失败时终止启动；`IsolateFeature` 隔离该特性继续启动 |
| `UseBuiltInMiddleware` | `true` | 内核内置的观测、截止时间、韧性与输入校验中间件；不要关 |
| `Banner:Enabled` | `true` | 启动时打印 Banner（框架与应用版本、环境、运行时）；命令模式缺省不打印，打开时写到标准错误 |

### `XiHan:Kernel:Resilience`

按操作 ID 的固定窗口限流、并发上限与熔断。根上的键是全部操作的缺省策略，`Operations:<操作 ID>` 按操作覆盖（子键相同，不写的沿用缺省策略）。缺省不限流、不限并发、不熔断。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `PermitLimit` | 不写（不限流） | 固定窗口内允许的调用数 |
| `WindowSeconds` | `1` | 限流窗口 |
| `QueueLimit` | `0` | 窗口用尽时排队的调用数，0 为直接拒绝 |
| `ConcurrencyLimit` | 不写（不限） | 同时执行的调用数上限 |
| `ConcurrencyQueueLimit` | `0` | 并发用尽时排队的调用数 |
| `FailureThreshold` | 不写（不熔断） | 连续失败多少次后熔断 |
| `BreakSeconds` | `30` | 熔断后拒绝调用的时长，到期放一次试探 |

```json
{
  "XiHan": {
    "Kernel": {
      "Resilience": {
        "Operations": { "auth.login": { "PermitLimit": 20, "WindowSeconds": 1 } }
      }
    }
  }
}
```

这里的计数在每个进程里各算各的；要按来源地址、租户或主体分区、多实例共用额度的限流用 [`XiHan:Caching:RateLimiting`](#xihan-caching-ratelimiting)。操作 ID 用 `dotnet run --project backend/src/XiHan.BasicApp.Host -- operations` 列出。

## `XiHan:Hosting`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Roles` | 不写（全部角色） | 本节点承担的角色，列表。框架认识 `http` 与 `worker` |

只有框架自己的部分按角色启停：没有 `http` 的节点不映射操作端点、OpenAPI、gRPC、MCP、CloudEvents、入站 Webhook 与签名下载端点；没有 `worker` 的节点不消费消息、不跑调度引擎与工作流的到期书签轮询。BasicApp 自己映射的端点（文件上传、SignalR Hub、OAuth 授权服务与第三方登录等）与各包的后台循环不看角色，每个节点都运行。多实例怎么分工见[多实例集群](./deployment/cluster)。

## `XiHan:Bindings:db`

平台库连接，启动硬要求：缺失即 `RUNTIME_VALIDATION_001` 中断启动，不退回内存实现；`provider` 不写即 `postgresql`。

框架先读 `SERVICE_BINDING_ROOT` 目录（Kubernetes Service Binding），再读配置节；配置节里的同名绑定会整个盖掉目录里挂进来的（值为空也一样），所以 `appsettings.json` 不写任何绑定。本机开发写在 `appsettings.Development.json`，部署用环境变量 `XiHan__Bindings__db__value` 或 Service Binding（`db` 目录下放 `type`、`uri`，可选 `provider`）。绑定名与属性名一律小写。绑定的解析规则见框架文档的[资源绑定](https://framework.docs.xihanfun.com/configuration/bindings)。

```json
{
  "XiHan": {
    "Bindings": {
      "db": {
        "type": "connection:relational",
        "value": "Host=<主机>;Port=5432;Database=<库名>;Username=<用户>;Password=<密码>",
        "provider": "postgresql"
      }
    }
  }
}
```

独立库租户的连接串不写在配置里：由 `tenants.configure-database` 写进租户目录，以 `ISecretProtector` 密文存放。

## `XiHan:Configuration:Nacos`

Nacos 配置中心，缺省不接入：`ServerAddresses` 或绑定 `nacos` 的值给出（不是空白）才接入，`appsettings.json` 里这一节是注释掉的。接入后宿主在读可选模块开关与 `AddXiHan` 之前加入 Nacos 配置源，Data ID 随 `Format` 取 `xihan-basicapp.json` 或 `xihan-basicapp.properties`，文档挂在配置根上；首次加载连不上、取不到、10 秒内没有取到或文档不合法即启动失败，加载与轮询的失败写到标准错误，见[故障时的行为](./deployment/nacos#故障时的行为)。服务端 2.x、3.x 都能连。这一节要写在 `appsettings*.json`、环境变量或命令行里，写在配置目录里不接入（见[配置目录读不到的项](#配置目录读不到的项)）。部署与开启步骤、哪些配置能在运行中生效见[配置中心 Nacos](./deployment/nacos)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `ServerAddresses` | 不写（不接入） | 绝对的 `http` / `https` 地址，逗号或分号分隔，按顺序尝试；路径是 Nacos 的上下文路径，不写即 `/nacos`。绑定 `nacos` 的值优先 |
| `Group` | `DEFAULT_GROUP` | 分组 |
| `Tenant` | 空（公共命名空间） | 命名空间 ID，不是名称 |
| `UserName` / `Password` | 不写 | 两个都给出时先登录取令牌；绑定 `nacos` 的 `username` / `password` 属性优先。部署时用环境变量提供 |
| `AllowInsecureHttp` | `false` | 配了账号时，非本机的 `http` 地址启动即失败；只在链路另有保护时打开 |
| `Format` | `Json` | `Json` 或 `Properties` |
| `ApiVersion` | `Auto` | 调用的接口版本：`Auto` 第一次连某个地址时探测，2.x 走 `V1`、3.x 走 `V3`；地址经网关只放行部分路径、探测不出时写死 `V1` 或 `V3` |
| `LongPollTimeoutSeconds` | `30` | 监听变化的长轮询窗口，只对 2.x 起作用 |
| `RequestTimeoutSeconds` | `10` | 取文档与登录的单次超时，到了即换下一个地址。首次加载另有 10 秒的总时限，各地址共用；要让后面的地址替不回应的地址兜底，前面各地址的超时之和要小于 10 秒 |

用绑定提供时写法与 `db` 相同：`XiHan__Bindings__nacos__type=configuration:remote`、`XiHan__Bindings__nacos__value=<地址>`，账号放在属性 `username`、`password` 里；分组、命名空间与其余选项仍写在本节。

## 分布式缓存与消息

不配即单机：缓存与消息走框架的进程内实现，零外部依赖。配了连接，宿主就装上对应的 Provider，多个实例共享缓存与消息；配了而连不上，启动即失败，不退回内存实现。

| 连接（任选一处） | 装上的 Provider | 健康项 |
| --- | --- | --- |
| 绑定 `XiHan:Bindings:cache`（类型 `cache:distributed`）或 `XiHan:Caching:Redis:Configuration` | `Caching.Redis`：`ISharedCache`、字节存储、分布式锁、幂等去重与限流额度；`Caching.Hybrid`：`ICache` 成为本机 L1 + Redis L2，写入经 Redis 频道失效各实例的 L1 | `caching.redis.connection` |
| 绑定 `XiHan:Bindings:queue`（类型 `queue`）或 `XiHan:Messaging:RabbitMQ:Configuration` | `Messaging.RabbitMQ`：发件箱派发、CloudEvents 发布模式与广播订阅经它，各实例按主题竞争消费 | `messaging.rabbitmq.connection` |
| 绑定 `XiHan:Bindings:queue`（类型 `cache:distributed`）或 `XiHan:Messaging:Redis:Configuration` | `Messaging.Redis`：同上，换成 Redis Streams，每个主题一条流、订阅方按消费组竞争消费，未确认的条目到期由别的实例接手，投递次数用完进死信流；与 RabbitMQ 只能二选一，两个都配了启动即失败 | `messaging.redis.connection` |

```json
{
  "XiHan": {
    "Bindings": {
      "cache": { "type": "cache:distributed", "value": "<主机>:6379", "password": "<密码>" },
      "queue": { "type": "queue", "value": "amqp://<主机>:5672", "username": "<用户>", "password": "<密码>" }
    }
  }
}
```

部署时用环境变量 `XiHan__Bindings__cache__value`、`XiHan__Bindings__queue__value` 或 Service Binding（`SERVICE_BINDING_ROOT` 下的 `cache` / `queue` 目录）提供。绑定与 `Configuration` 键都配了时绑定优先，绑定的值为空才读 `Configuration`。口令可以写进连接串，也可以放在绑定的 `username` / `password` 属性里（Service Binding 目录里的同名文件），各自覆盖连接串里的用户名与密码。

### `XiHan:Caching`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `InMemory:MaxEntries` | `10000` | 进程内缓存每张表（字节存储、对象缓存各一张）的条目上限；没配 Redis 时生效 |
| `InMemory:DefaultTimeToLiveSeconds` | `300` | 进程内缓存未指定过期时的存活时间 |
| `InMemory:RateLimitPartitions` | `100000` | 进程内限流存储的分区数上限，满了淘汰最久没取过许可的分区；与缓存条目分开计 |
| `Idempotency:TimeToLiveSeconds` | `86400` | 幂等去重：已完成结果的保留时间 |
| `Idempotency:InProgressTimeToLiveSeconds` | `60` | 处理中标记的保留时间，即处理器崩溃时的最长封锁 |
| `Redis:Configuration` | 不写 | StackExchange.Redis 连接串；绑定 `cache` 优先 |
| `Redis:KeyPrefix` | `xihan:` | 键前缀；同一个 Redis 给几套环境用时各取一个 |
| `Redis:PublishChanges` | `true` | 写入与删除后向频道 `<前缀>__changes` 发通知，各实例据此失效 L1 |
| `Redis:DefaultTimeToLiveSeconds` | `300` | 未指定过期时的存活时间 |
| `Redis:HealthProbeIntervalSeconds` | `15` | 健康项的重探间隔与单次探测超时 |
| `Hybrid:LocalCapacity` / `Hybrid:LocalTimeToLiveSeconds` | `10000` / `30` | 本机 L1 的条目上限与存活上限；收不到变更通知时，别的实例的写入最迟这么久后可见 |

`Redis:*` 与 `Hybrid:*` 只在配了 Redis 时生效。

### `XiHan:Caching:RateLimiting`

按规则限流：令牌桶，额度放在缓存的限流存储里，配了 Redis 即多实例共用一份。缺省没有规则，不进管道。每条规则写在 `Rules:<规则名>` 下（规则名小写字母开头，由小写字母、数字与单个连字符组成）：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `PartitionBy` | 不写（规则下全部调用共用一个分区） | 分区维度，列表：`operation`（操作 ID）、`address`（来源地址，IPv6 按前 64 位）、`tenant`、`principal`（已认证主体） |
| `Operations` | 不写（全部操作） | 只作用于这些操作 ID，列表 |
| `Protocols` | 不写（`http`、`grpc`、`mcp`） | 只作用于从这些协议进来的调用，列表 |
| `PermitLimit` | 必填 | 每个周期补充的许可数 |
| `PeriodSeconds` | 必填 | 补充许可的周期（秒，最长 86400） |
| `Burst` | 等于 `PermitLimit` | 最多攒下的许可数，即一次突发的上限（1 到 `PermitLimit`） |

```json
{
  "XiHan": {
    "Caching": {
      "RateLimiting": {
        "Rules": {
          "login-by-address": {
            "PartitionBy": ["address"],
            "Operations": ["auth.login"],
            "PermitLimit": 30,
            "PeriodSeconds": 60
          }
        }
      }
    }
  }
}
```

超出即拒绝，错误码 `KERNEL_UNAVAILABLE_002`，HTTP 上是 429 并带 `Retry-After`。只用操作与地址分区的规则在认证之前判定，用到租户或主体的在认证之后判定。来源地址取 [`BasicApp:ForwardedHeaders`](#basicapp-forwardedheaders) 还原后的，经反向代理时要先配好受信代理。规则写错（未知的键、非法的维度或数值）启动即失败。

### `XiHan:Messaging`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `MaxAttempts` | `3` | 消息代理把一条消息投递给处理器的最多次数（含首次），超过进入死信 |
| `DeadLetterSuffix` | `.dlq` | 死信主题后缀 |
| `InstanceId` | 每次启动随机 | 本实例在消息代理上的标识：1–64 个字母、数字或 `._-`，字母或数字开头。配了就必须每个同时在线的实例各不相同（多副本可设成 Pod 名），RabbitMQ 上重复时后启动的实例启动失败；不配即可 |
| `DataSchemas:<序号>:Type` / `DataSchema` | 不写 | 给某个 CloudEvents 类型的消息带上 `dataschema`，两项成对出现 |
| `InMemory:MaxQueuedMessages` | `10000` | 进程内消息每个主题（含死信）的条目上限；没配消息代理时生效 |
| `InMemory:MaxScheduledMessages` | `10000` | 进程内延迟投递的排期上限（全部主题共用），排满时整批 `MESSAGING_UNAVAILABLE_006` |
| `Outbox:PollIntervalSeconds` | `1` | 发件箱轮询间隔 |
| `Outbox:BatchSize` | `100` | 每轮最多投递的条数（1–1000），也是每轮最多清理的已投递行数 |
| `Outbox:MaxAttempts` | `10` | 发件箱投递到消息代理的最多次数（含首次），用尽进死信；与上面的 `MaxAttempts` 是两层 |
| `Outbox:RetryDelaySeconds` / `Outbox:MaxRetryDelaySeconds` | `5` / `300` | 首次失败后的重试间隔（之后每次翻倍）与上限 |
| `Outbox:DispatchedRetentionSeconds` | `86400` | 投递成功的行保留多久，0 为成功即删除；死信行不自动删 |
| `Outbox:IncludeShards` | `false`（框架缺省 `true`） | 是否也逐个轮询租户独立库里的发件箱；SqlSugar 把发件箱行留在平台库，BasicApp 关掉以省去每个独立库一轮的多余查询 |
| `Outbox:ShardRefreshIntervalSeconds` | `60` | 独立库清单多久从租户目录重读一次，`IncludeShards` 打开时才用到 |
| `Outbox:HealthProbeIntervalSeconds` | `15` | 健康项 `messaging.outbox.backlog` 的重探间隔与单次探测超时 |
| `Outbox:HealthMaxPending` / `Outbox:HealthMaxPendingAgeSeconds` | `1000` / `300` | 未投递的行数、最老一条未投递的行等待的秒数超过它时健康项降级 |
| `Outbox:HealthMaxDeadLettered` | `0` | 死信行数超过它时健康项降级；0 即有死信就降级，直到重投或删除 |
| `RabbitMQ:Configuration` | 不写 | AMQP URI（`amqp://` 或 `amqps://`）；绑定 `queue` 优先 |
| `RabbitMQ:Exchange` | `xihan` | 发布用的持久 direct 交换机；不能为空、不能以 `amq.` 开头，已有同名但不是持久 direct 的交换机即启动失败 |
| `RabbitMQ:QueuePrefix` | `xihan.` | 订阅方声明持久队列 `<前缀><主题>`；没人订阅的主题发布即丢弃，不堆积 |
| `RabbitMQ:PrefetchCount` | `16` | 每个消费者的预取数（1–65535） |
| `RabbitMQ:HealthProbeIntervalSeconds` | `15` | 健康项的重探间隔与单次探测超时 |
| `RabbitMQ:DelayTiersSeconds` | 不写（1、5、10、30 秒，1、5、10、30 分钟，1、2、6、12 小时，1 天） | 延迟投递的档位，整秒列表（1 到 32 个，各不相同）；每个档位一个 TTL 队列 |
| `Redis:Configuration` | 不写 | 用 Redis Streams 做消息代理时的连接串（Redis 6.2 及以上）；绑定 `queue`（类型 `cache:distributed`）优先 |
| `Redis:KeyPrefix` | `xihan:messaging:` | 流键前缀：主题的流是前缀加主题，死信流再加 `DeadLetterSuffix` |
| `Redis:ConsumerGroup` | `xihan` | 竞争订阅的消费组名；广播订阅的组是它加 `@` 与实例标识 |
| `Redis:BatchSize` / `Redis:PollIntervalSeconds` | `10` / `0.2` | 每次从流里最多取的条目数；没取到新条目时再取之前的等待（消息最多晚这么久被取到） |
| `Redis:ClaimIdleTimeSeconds` | `60` | 待确认条目空闲多久后由别的消费者接手，必须大于一批条目的最长处理时间 |
| `Redis:MaxLength` | `100000` | 每条流的近似长度上限；消费者落后超过它时最旧的条目在投递前被裁掉 |
| `Redis:MaxScheduledMessages` | `100000` | 每个主题延迟集合的条目上限，超出时整批 `MESSAGING_UNAVAILABLE_006` |
| `Redis:HealthProbeIntervalSeconds` | `15` | 健康项的重探间隔与单次探测超时 |

`RabbitMQ:*` 与 `Redis:*` 只在配了对应的消息代理时生效。

目前订阅消息的处理器：

- Realtime：断开连接，广播订阅，每个实例各收一份（RabbitMQ 上按 `InstanceId` 给每个实例建自己的队列）。
- Chat：Organization 的部门归属变更、部门改名与换负责人（部门群同步）与 Realtime 的上线、离线（在线状态推送），见[实体基类](./backend/entity)里的领域事件。
- Workflow：引擎的任务创建、转办、实例故障（发待办与故障通知），以及实例完成（审批业务的结论转成公开事件）。
- OpenPlatform：出站 Webhook 的投递，以及每个公开事件（为订阅了它的 Webhook 入队）。
- Plugins：插件变更，广播订阅，各节点各自对齐；每个公开事件也为进程外插件订阅一份。

邮件、短信与机器人消息的发送记录是应用表，不经消息代理。

## `XiHan:Persistence:SqlSugar`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `InitTables` | `false`（Development 为 `true`） | 启动时按实体建缺表、加缺列；只用于开发，正式环境由 `Schema/` 脚本管理 |
| `CommandTimeoutSeconds` | `300` | 语句超时，正整数 |
| `HealthProbeIntervalSeconds` | `15` | 健康项 `persistence.sqlsugar.database` 的重探间隔与单次探测超时 |
| `Connections:<名>` | 不写 | 命名连接，值是连接串；名字合 `^[a-z0-9][a-z0-9-]{0,63}$`，不能是 `default` 或 `shard`。目前只有 SQLite 上的工作流租约表需要 |
| `Replicas:DefaultHitRate` | `10` | 没写权重的从库的读权重 |
| `Replicas:HealthCheck` | `true` | 周期探测从库：连不上的自动摘除、恢复后加回；关掉后宕机的从库照常接读流量 |
| `Replicas:HealthCheckIntervalSeconds` | `30` | 探测间隔 |
| `Replicas:FailureCooldownSeconds` | `120` | 从库最后一次失败后，过了这么久并且探通才恢复读流量 |

从库本身在 [`BasicApp:Database`](#basicapp-database) 配，健康快照看 `persistence.sqlsugar.replicas`。

### `XiHan:Persistence:DataSources`

运行时数据源，即代码生成登记的外部数据库。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `MaxCount` | `64` | 登记数上限（1–1024）；满了再登记新名字即失败，不淘汰已有的 |
| `HealthProbeIntervalSeconds` | `15` | 健康项 `persistence.datasource.<名>` 的重探间隔，也是连接测试的单次上限 |

## `XiHan:ObjectStorage`

BasicApp 的存储（本地目录、S3 兼容）在后台「存储配置」页面维护，本地根目录见 [`BasicApp:Files`](#basicapp-files)。框架的 `XiHan:ObjectStorage:S3` 节在 BasicApp 里不起作用，不用写。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `StoreHealthProbeIntervalSeconds` | `15` | 各存储实例健康项 `objectstorage.store.<名>` 的探测间隔 |
| `StoreMaxCount` | `64` | 存储实例数的上限（1–1024）：本地存储共用一个实例，每条 S3 兼容存储配置各占一个，`Stores:<名>` 也计入；满了再建新实例即 `OBJECTSTORAGE_UNAVAILABLE_005` |
| `SignedUrls:Secret` | 空 | 本地存储签名下载地址（宿主 `/blobs` 端点）的 HMAC-SHA256 密钥，UTF-8 至少 32 字节，多实例必须一致；缺失或太短启动即失败。S3 兼容存储由存储自己签名，不用它 |
| `SignedUrls:BaseUrl` | `/blobs` | 地址前缀：以 `/` 开头的路径，或不带查询串的绝对 http(s) 地址 |
| `FileSystem:RootPath` | 程序目录下的 `blobs` | 框架缺省的文件系统存储；业务不用它，只是启动时会建出这个目录。相对路径按进程的当前目录解析；后端镜像设成 `/app/data/blobs` |
| `FileSystem:MaxTotalBytes` / `MaxBlobBytes` / `MultipartExpiryHours` / `MaxMultipartUploads` | 1 GiB / 256 MiB / `168` / `1000` | 同上，总字节（暂存的分片也计入）、单个对象字节、未完成分片的保留时长（过期即拒绝）与未完成分片上传数的上限 |
| `Stores:<名>` | 不写 | 命名存储实例（`Provider` 为 `filesystem` 或 `s3`，加该 Provider 的设置）；业务不按名取用，不要用 `local` 与 `storage-*` 这两类名字 |

## `XiHan:Security`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `RequireAuthentication` | `false` | 为 `true` 时匿名调用一律拒绝；BasicApp 由各操作的权限与策略决定，保持 `false` |
| `RoleClaim` | `role` | 令牌里承载角色的声明 |
| `Jwt:Secret` | 空 | HS256 对称密钥，UTF-8 至少 32 字节，缺失或太短启动即失败；Identity 签发与框架校验共用，Hub 的认证也用它；多实例必须一致 |
| `Jwt:Issuer` / `Jwt:Audience` | `xihan.basicapp` | 写了就按它校验，整项不写才不校验；写成空串不等于不写 |
| `Jwt:ClockSkewSeconds` | `60` | 校验有效期时允许的时钟偏移 |
| `Jwt:NameClaim` | `sub` | 作为主体 ID 的声明 |
| `Database:CacheTimeToLiveSeconds` | `30` | 授予缓存的兜底存活时间，必须为正；授予与撤销经失效在所有实例立即生效，缓存容量由 `XiHan:Caching` 的本机缓存管 |
| `Ip2Region:V4Database` / `V6Database` | `IpDatabases/ip2region_v4.xdb` / `IpDatabases/ip2region_v6.xdb` | IP 归属地离线库（随发布目录分发），相对路径按程序目录；文件缺失不影响启动，首次查询记一条警告，之后该类地址没有归属地；写成空白启动即失败 |

## `XiHan:Security:Outbound`

出站地址策略：向用户填的地址发请求时能连哪些 IP。缺省只能连公网地址，回环、私网、链路本地和云元数据地址都拒绝。检查放在建立连接时，按解析出的实际 IP 判，重定向也一样，DNS 重绑定绕不过去。

受这道策略约束的：工作流 `Http` 活动、群机器人 Webhook、SMTP 服务器、AI 提供商地址、第三方登录、S3 兼容存储、代码生成的外部数据源、开放平台与 CloudEvents 的出站 Webhook、Telegram（配了代理时不受约束，代理地址只有平台管理员能配）。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AllowLoopback` | `false`（Development 为 `true`） | 放行回环地址（`127.0.0.0/8`、`::1`）；生产环境不要打开 |
| `AllowPrivateNetwork` | `false` | 放行私网地址（`10/8`、`172.16/12`、`192.168/16`、`fc00::/7`），不含链路本地、运营商级 NAT 与云元数据地址 |
| `AllowedNetworks` | 不写 | 放行的网段（CIDR，主机位为 0），列表，优先于全部拒绝规则 |
| `AllowedHosts` | 不写 | 放行的主机名（整名相等、不区分大小写、不带协议和端口），列表；只看请求里写的名字，不看它解析到哪里 |

自建 MinIO、内网 Webhook、内网 SMTP 中继、内网业务库、流程调内网服务、本机模型端点都要在这里放行，否则连接被拒。

## `XiHan:Security:WebAuthn`

通行密钥（见[统一认证](./backend/authentication)）。`RelyingPartyId` 不是空白才装框架的 WebAuthn，之后还要在系统参数 `identity.login-methods` 列出 `passkey`。通行密钥绑定在依赖方 ID 上，换了域名已登记的全部失效。认证器上显示的名称不在这里配，取当前一侧[站点设置](./backend/settings#站点设置与租户品牌)的系统名。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `RelyingPartyId` | 空（Development 为 `localhost`） | 依赖方 ID：前端页面所在的可注册域名，不带协议、端口与路径；留空即不启用。IP 地址用不了通行密钥 |
| `Origins` | 不写（Development 为 9100 与 9130 的 `http://localhost`） | 允许的来源 `scheme://host[:port]`，即前端页面的地址，启用时至少一个；主机须等于依赖方 ID 或是它的子域，https 之外只允许 localhost 的 http；写错启动即失败 |
| `UserVerification` | `Required` | 用户验证（指纹、面容或设备密码）：`Required`、`Preferred` 或 `Discouraged`；做了用户验证的通行密钥登录顶替双因素 |
| `ResidentKey` | `Required` | 可发现凭据：`Required` 时登录页不用填账号 |
| `TimeoutSeconds` | `300` | 一次登记或登录的超时，票据随它过期 |
| `ChallengeSize` | `32` | 挑战的字节数（16 至 64） |

## `XiHan:MultiTenancy`

租户只从令牌声明解析，不支持查询串与 `X-Tenant-Id` 头。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `RequireTenant` | `false` | 调用必须带租户；平台主体没有租户声明，必须为 `false` |
| `ValidateAgainstStore` | `true` | 解析出的租户必须在租户目录里存在且启用；关掉后只校验格式 |
| `TenantClaim` | `tenant` | 令牌里承载租户 ID 的声明 |
| `DefaultTenant` | 不写 | BasicApp 不用：配了会把平台调用落到这个租户上 |
| `Database:CacheTimeToLiveSeconds` | `30` | 租户目录缓存的兜底存活时间，必须为正；停用、改独立库连接与删除经失效在所有实例立即生效，分库解析每次读租户目录、不另缓存 |

## `XiHan:Localization`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Locales` | `en-US,zh-CN,zh-TW,ja-JP,ko-KR,de-DE,es-ES,fr-FR,pt-BR,ru-RU` | 启用的区域，逗号分隔、按优先级排列；是一个字符串，写成数组会被当成没写 |
| `DefaultLocale` | `en-US` | 协商不到时用的区域，必须在 `Locales` 里 |
| `Database:ChangeCheckIntervalSeconds` | `1` | 核对译文版本戳的间隔，别的实例写入的译文最迟这么久后重新加载；0 不核对，只靠周期刷新 |
| `Database:RefreshIntervalSeconds` | `300` | 数据库译文快照的刷新间隔，兜住直接改表；0 只在启动时加载 |
| `Database:MaxTranslations` | `100000` | 快照最多加载的译文条数，超出记警告 |

请求按 `Accept-Language` 在启用的区域里协商。文案有两个来源：

- 各包与框架嵌在程序集里的语言文件，即消息目录。同名目录合并为一份：区域与键取并集，同一键同一区域的模板不同即启动失败（`LOCALIZATION_CONFLICT_001`）。
- 平台库表 `message_translation`（键、区域、模板）是运营覆盖的译文：同键同区域时数据库优先，没有的键照旧走嵌入目录与回退链。快照在宿主进入服务状态后加载，按刷新间隔重载，多实例各自刷新；健康项 `localization.database.translations`，加载失败为 Degraded 并保留上一份快照。这张表没有后台维护页面。

## `XiHan:Auditing`

框架的操作审计，与 [`BasicApp:Auditing`](#basicapp-auditing) 的应用日志分开。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Selection` | `None`（框架缺省 `Protected`） | 没有显式动作时记哪些操作：`Protected`（声明了权限的）、`All`、`None`；BasicApp 由 Auditing 包按「是否标了审计」显式声明，保持 `None` |
| `IncludeSuccesses` | `true` | 成功的调用也记；`false` 只记失败 |
| `Exclude` | 不写 | 按操作排除：操作 ID，或以 `*` 结尾的前缀；必须写成列表，写成单个值启动即失败 |
| `Database:QueueCapacity` | `10000` | 等待落库的事件数上限，满了丢弃新事件并计数 |
| `Database:BatchSize` / `Database:FlushIntervalSeconds` | `100` / `1` | 每批落库的事件数与刷写间隔 |
| `Database:LogEvents` | `true` | 每条事件同时写进日志（Information 级） |

## `XiHan:Scheduling`

后台作业调度的数据库实现，多节点选主。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `PollIntervalSeconds` | `1` | 引擎轮询周期 |
| `MaxConcurrentRuns` | `32` | 本节点同时运行的作业上限 |
| `AcquireBatchSize` | `16` | 一个轮询周期最多抢占的触发器数 |
| `MisfireThresholdSeconds` | `60` | 到期时刻落后超过它才算 misfire |
| `LeaseResource` / `LeaseTimeToLiveSeconds` | `scheduling.jobs` / `30` | 领导租约的资源名与存活时间 |
| `NodeTimeoutSeconds` | `90` | 节点心跳超过它即视为失联 |
| `HousekeepingIntervalSeconds` | `60` | 领导者维护（失联恢复、历史清理）的周期 |
| `HistoryRetentionDays` | `7` | 运行历史保留天数（可带小数），0 为不删 |
| `NodeId` | 机器名:进程 ID:随机串 | 本节点 ID |
| `Database:HealthProbeIntervalSeconds` | `15` | 健康项 `scheduling.database.leader` 的重探间隔 |

## `XiHan:Workflow`

宿主恒装框架的数据库工作流（Workflow 模块关掉也装）：定义、实例、节点实例与书签按分区落表（租户四张随租户分库、平台四张在平台库），另有一张租约表做实例锁与轮询领导权。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `MaxNodeExecutionsPerBurst` | `1000` | 一个波次最多执行的节点数，超过即实例故障（防死循环） |
| `MaxSubWorkflowDepth` | `16` | 子流程最大深度 |
| `LockTimeoutSeconds` | `10` | 等实例锁的上限，超过即 `WORKFLOW_TIMEOUT_001` |
| `NotResumableBackoffSeconds` | `300` | 到期书签因实例不在运行中而不能恢复时，到期时间后推的秒数 |
| `ExpressionCacheSize` | `10000` | 表达式缓存上限 |
| `RetentionDays` | `0` | 已结束实例的保留天数（可带小数），0 为不自动清理 |
| `HousekeepingIntervalSeconds` | `3600` | 按保留期清理的周期 |
| `HttpTimeoutSeconds` | `30` | `Http` 活动的缺省超时 |
| `MaxHttpTimeoutSeconds` | `300` | 流程定义里 `Http` 活动 `TimeoutSeconds` 的上限 |
| `MaxForEachItems` | `1000` | `ForEach` 一次最多处理的项数（每项一个子实例），超过即节点故障 |
| `MaxVariablesBytes` | `8388608`（8 MiB） | 一个实例的变量序列化后的字节数上限 |
| `Database:PollIntervalSeconds` | `1` | 到期书签（延时、超时、重试）的轮询周期 |
| `Database:BatchSize` | `100` | 每次轮询最多恢复的书签数 |
| `Database:LockLeaseSeconds` | `60` | 实例锁与轮询领导权的租约时长，每三分之一续约一次 |
| `Database:HealthProbeIntervalSeconds` | `15` | 健康项 `workflow.database.poller` 的重探间隔 |
| `Database:HolderId` | 机器名:进程 ID:随机串 | 本节点写进租约行的标识 |
| `Database:LockConnection` | 不写（租约表在平台库） | 租约表所在的命名连接。**SQLite 必须配**：在 `XiHan:Persistence:SqlSugar:Connections:<名>` 声明另一个库文件，再把这里写成 `<名>`，否则业务事务与租约互相等到 `WORKFLOW_TIMEOUT_001`；PostgreSQL 不用配 |

## `XiHan:AI`

框架的工具目录常装，这一节总会被读取校验：写错时关了 AI 模块也启动失败。模型提供商在后台「AI 提供商」页面维护，框架的 `Providers`、`DefaultProvider`、`DefaultEmbeddingProvider` 在 BasicApp 里不生效，不要写。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Knowledge:EmbeddingProvider` | 不写（标为缺省的提供商） | 嵌入用的提供商（后台「AI 提供商」里的名称） |
| `Knowledge:PromptName` | 不写（内置模板） | 检索增强的提示词模板名，只能引用 `Prompts` 里的模板；模板只能用 `{context}`、`{question}`，找不到或用了别的占位符启动即失败 |
| `Knowledge:Dimensions` | `1536` | 嵌入维度，要与嵌入模型一致 |
| `Knowledge:ChunkSize` / `Knowledge:ChunkOverlap` | `1000` / `100` | 切块大小与相邻块重叠（字符） |
| `Knowledge:Top` | `5` | 缺省检索条数 |
| `Knowledge:Collection` | `knowledge` | 缺省集合名，合 `^[a-z0-9][a-z0-9._-]{0,63}$` |
| `Guardrails:Enabled` | `false` | 是否登记内置关键词护栏 |
| `Guardrails:UseBuiltInInjectionHeuristics` | `true` | 启用内置的中英文提示注入模式 |
| `Guardrails:BlockedKeywords` / `Guardrails:InjectionPatterns` | 不写 | 禁止的关键词（不区分大小写的子串）与提示注入正则，列表 |
| `Tools:<操作 ID>` | 不写 | 操作暴露成 AI 工具时的名字覆盖（字母、数字、`_`、`-`，1–64 个字符） |
| `Prompts:<名>` | 不写 | 配置里的提示词模板（给 `Knowledge:PromptName` 用），值是模板文本或 `{ "Template": …, "Description": … }`；后台「提示词」页面的模板不在这里 |
| `VectorData:HealthProbeIntervalSeconds` | `15` | 健康项 `ai.vectordata.store` 的重探间隔；配了 [`BasicApp:AI:Qdrant`](#basicapp-ai-qdrant) 才有 |

## `XiHan:Observability`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Host:SampleIntervalSeconds` | `5` | 主机运行信息（CPU、内存、网卡）的采样间隔，最大 3600 |
| `OpenTelemetry:ServiceName` / `ServiceVersion` | 入口程序集的名称与版本 | 资源属性 `service.name` / `service.version` |
| `OpenTelemetry:Tracing` / `Metrics` / `Logging` | `true` | 是否导出追踪、指标与日志 |
| `OpenTelemetry:Console` | `false` | 同时写到控制台导出器（排查用） |
| `OpenTelemetry:SamplingRatio` | `1` | 根 Span 的采样比例（0–1），有上游决定的沿用上游 |
| `OpenTelemetry:Sources` / `Meters` | 不写 | 额外订阅的 Activity 源与 Meter，逗号分隔的字符串 |
| `OpenTelemetry:Otlp:Enabled` | 不写（自动） | 是否用 OTLP 导出；不写时配了端点（键或标准环境变量 `OTEL_EXPORTER_OTLP_ENDPOINT`）即启用 |
| `OpenTelemetry:Otlp:Endpoint` | 不写 | OTLP 端点（绝对地址） |
| `OpenTelemetry:Otlp:Protocol` | `Grpc` | `Grpc` 或 `HttpProtobuf`，须与 `Endpoint` 同时配置 |

## `XiHan:Protocols`

同一个操作按 `Expose` 发布到 HTTP、gRPC、MCP 与 CloudEvents；第三方回调走入站 Webhook（`Webhooks:*`）。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Http:RoutePrefix` | `/api` | 操作路由前缀；前端与开放接口都按它调用，不要改 |
| `Http:Routes:<操作 ID>` | 不写 | 覆盖操作声明或推导出的路由（`METHOD /模板`）；前端按契约里的路由调用，改了要同步，长期的改动写在 `[Operation]` 的 `HttpRoute` 上 |
| `Http:MaxRequestBodyBytes` | `4194304`（4 MiB） | 操作请求体的上限，超过为 `PROTOCOLS_VALIDATION_011`；只管操作端点，文件上传等普通端点照 Kestrel 的限制。开放接口同样受它限制，`BasicApp:OpenPlatform:MaxRequestBodyBytes` 调到 4 MiB 以上时这里要一起调 |
| `Grpc:Package` | `xihan.basicapp` | protobuf 包名，也是服务路径前缀（`/xihan.basicapp.Users/Get`） |
| `Grpc:Methods:<操作 ID>` | 不写 | 覆盖 gRPC 方法名（`Service/Method`） |
| `Mcp:ServerName` | `XiHan.BasicApp` | MCP `initialize` 答复里的服务端名；框架缺省取应用名 |
| `Mcp:ServerVersion` | 不写（应用的版本） | `initialize` 答复里的服务端版本，不写时取宿主程序集的版本 |
| `Mcp:Instructions` | 不写 | 给客户端模型的使用说明 |
| `Mcp:Tools:<操作 ID>` | 不写 | 覆盖 MCP 工具名 |
| `Mcp:AllowedOrigins` | 不写 | HTTP 入口允许的浏览器源（`scheme://host[:port]`），列表；请求带的 `Origin` 不在其中即 403 `PROTOCOLS_DENIED_001`，不带 `Origin` 的客户端不受影响，浏览器里的 MCP 客户端要把它的源配进来 |
| `Mcp:MaxRequestBodyBytes` | `4194304`（4 MiB） | HTTP 入口的请求体上限，超过即 413；另外只收 `application/json`，否则 415 |
| `Mcp:MaxStdioLineBytes` | `4194304`（4 MiB） | 命令模式 `mcp`（stdio 传输）一行的上限，超过的一行丢弃并答复解析错误 |
| `CloudEvents:Inbound` | `Dispatch` | `Dispatch` 在请求内派发给主题的处理器、处理器的结果即响应；`Publish` 发布到消息代理后立即 202 |
| `CloudEvents:Outbound` | `Binary` | 框架出站 Webhook 的内容模式：`Binary` 或 `Structured` |
| `CloudEvents:PropagateTraceContext` | `false` | 框架出站 Webhook 是否在 HTTP 头里写追踪上下文 |
| `CloudEvents:Topics:<事件类型>` | 不写 | 入站事件类型到主题的映射；`AcceptUnmappedTypes` 为 `false` 时没映射的类型一律 400 `PROTOCOLS_VALIDATION_009` |
| `CloudEvents:AcceptUnmappedTypes` | `false` | 入站是否接受没映射的事件类型（以类型本身为主题）；缺省只收映射过的，发送方不能投进任意有订阅的主题 |
| `CloudEvents:MaxRequestBodyBytes` / `CloudEvents:MaxBatchSize` | `1048576`（1 MiB）/ `100` | 入站请求体的字节上限（`PROTOCOLS_VALIDATION_013`）与 batch 的事件数上限（`PROTOCOLS_VALIDATION_014`） |
| `CloudEvents:Webhooks:<主题>` | 不写 | 主题对应的框架出站 Webhook 地址；开放平台的 Webhook 订阅在后台维护，不在这里 |
| `Webhooks:DeferredCapacity` | `1000` | 先存后应答方式的接收方用的后台队列容量（条）；满了按失败应答（`PROTOCOLS_UNAVAILABLE_004`），对方稍后重试 |
| `Webhooks:MaxReplayBatchSize` | `100` | 一次重放的报文数上限（`PROTOCOLS_VALIDATION_018`）；重放操作本身一次最多 100 条 |
| `Webhooks:StoreCapacity` | `1000` | 框架缺省内存存储的容量；本应用把报文存进平台库，这一项不起作用 |

入站端点是否映射由 [`BasicApp:CloudEvents`](#basicapp-cloudevents) 决定。MCP 端点与工具见 [MCP Server](./ai/mcp)。

## `BasicApp:Database`

平台库的从库（读写分离）与 SQL 诊断日志。主库连接在 [`XiHan:Bindings:db`](#xihan-bindings-db)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Replicas` | 空（单库） | 从库列表，每项 `ConnectionString` 必填，`HitRate` 是读权重（正整数，不写取 `XiHan:Persistence:SqlSugar:Replicas:DefaultHitRate`） |
| `LogSql` | `false` | 记录每条 SQL（只记语句，不记参数值）；日志量大，只在排查时打开 |
| `LogSqlErrors` | `true` | 记录执行出错的 SQL |
| `LogSlowSql` | `true` | 记录慢 SQL |
| `SlowSqlThresholdMilliseconds` | `1000` | 慢 SQL 的阈值，正整数；只影响记录，不影响语句执行 |

配了从库之后，只读工作单元的读走从库，会写的工作单元走主库。从库只给平台库，独立库租户读写都走它自己的主库。要注意的见[多实例集群](./deployment/cluster)。

## `BasicApp:Schema`

表结构升级：按实体建表补列，并执行 `Schema/<版本>/<库类型>/*.sql` 里比台账新的升级脚本，平台库与各独立库租户都升。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AutoUpgrade` | `true` | 启动时自动升级，平台库失败即中断启动（租户独立库失败时照常启动，这个租户暂不可用）；关掉时由运维先执行 `XiHan.BasicApp.Host schema upgrade` 再启动 |
| `CreateDatabase` | `false`（Development 为 `true`） | 升级前平台库不存在时先建库（经各库的维护库，连接账号要有建库权限；Oracle 的库是 DBA 事先建好的用户，不建）；缺省关，库名写错时不悄悄建一个空库 |
| `Directory` | 程序目录下的 `Schema` | 升级脚本目录；相对路径按程序目录（不是当前目录）解析，没有脚本时可以不存在 |
| `LockExpiryMinutes` | `30` | 升级锁的失效时间（1–1440）：持锁节点中途退出时，过了这么久别的节点才能接手 |
| `LockWaitMinutes` | `10` | 等别的节点升级完的最长时间（1–1440）；等不到即升级失败、中断启动 |

## `BasicApp:Seed`

种子在执行 `seed` 命令时写入；打开 `RunOnStartup` 时也随启动执行。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `RunOnStartup` | `false`（Development 为 `true`） | 应用启动后执行一遍全部种子（种子可重复执行），失败即中断启动，跑完记一条 `Startup seeding completed.` 日志；关着时由 `seed` 命令或部署流程执行 |
| `EnableDemoData` | `false`（Development 为 `true`） | 是否写演示数据：六个演示租户及其成员、组织、角色与授权，各页面的业务数据（覆盖各种状态）与日志；演示账号的密码都是 `Demo@123456`，覆盖范围见[公开演示站点](./deployment/demo-site) |
| `SuperAdminPassword` | 空（Development 有开发用的值） | `superadmin` 的初始密码，只在账号不存在、首次写入时用；首次执行 `seed` 时没配即失败（`IDENTITY_VALIDATION_026`） |

`RunOnStartup` 与 `EnableDemoData` 写了必须是 `true` / `false`。

## `BasicApp:Demo`

公开的演示站点用：打开演示数据（`BasicApp:Seed:EnableDemoData`）让每个页面都有数据，再打开只读，访客怎么点都改不了数据；账号与注意事项见[公开演示站点](./deployment/demo-site)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `ReadOnly` | `false` | 只读演示环境：经 HTTP、gRPC、MCP 进来的写入操作与上传端点一律 403（`RUNTIME_DENIED_001`）；读取、查询照常 |

只读时照常放行的只有改访客自己会话的操作：登录、刷新、退出、图形验证码、双因素与通行密钥登录、二次验证、锁屏与解锁、切换租户、激活会话角色、模仿登录与结束模仿。注册、找回密码、发送验证码与改密都被拒绝，所以演示站点要让 `identity.password` 的 `forceChange` 保持关闭（缺省即关），否则演示账号首次登录要先改密、改不了就进不去。

种子、后台作业、消息派发与工作流推进不经协议适配器，不受影响：`seed` 命令与 `RunOnStartup` 照常写入，定时作业照常运行。前端经站点解析（`site.resolve` 的 `demoReadOnly`）得知，登录相关页面顶部挂一条常驻提示（与取不到登录配置的提示同一种），进入系统后顶栏显示只读标识，偏好、收藏、表格设置等用户设置只存本机、不同步到服务端；欢迎页与页面引导记不上「看过」，每次登录会再出现。

写了必须是 `true` / `false`。

## `BasicApp:Modules`

可选模块开关 `BasicApp:Modules:<名>:Enabled`：没写即开启，写了必须是 `true` / `false`。关掉的模块宿主不装配：它的页面与权限码不下发，前端模块随菜单不再出现，操作返回 404；它的表也不建（开发库的 `InitTables` 与正式库的表结构升级器都只按装配了的包的实体建表补列），关掉之前建好的表与数据留着，不删也不再补列。

| 名 | 模块 | 关掉之后 |
| --- | --- | --- |
| `Workbench` | 工作台 | 登录后落到第一个有权限的页面，前端把 `VITE_HOME_PATH` 留空 |
| `Printing` | 打印模板 | 其他包登记的打印数据源没有消费方，见[打印模板](./backend/printing) |
| `Reporting` | 报表设计、报表中心与数据大屏 | 其他包登记的报表数据集没有消费方，见[报表与数据大屏](./backend/reporting) |
| `Chat` | 在线聊天与聊天审计 | 聊天 Hub 与附件上传端点不映射，Organization 的部门归属事件没有订阅方，见[在线聊天](./backend/chat) |
| `Forms` | 表单模板与流程单据 | 流程不能绑定表单，已绑定的流程不能发起，发起中心显示未启用，见[表单与发起中心](./backend/forms) |
| `Workflow` | 流程定义、流程实例与审批中心 | 引擎与它的表照旧（宿主恒装数据库工作流）；其他包登记的审批业务没有消费方，见[工作流](./backend/workflow) |
| `CodeGeneration` | 代码生成（只在平台一侧） | 已登记的外部数据源连接不再建立，产物包下载端点不映射，见[代码生成](./backend/code-generation) |
| `AI` | AI 提供商、提示词、知识库与助手 | 框架的工具目录与 MCP 工具照常，聊天照常、助手入口隐藏，见[AI 能力](./backend/ai) |
| `Plugins` | 插件（只在平台一侧） | 进程外插件宿主不装，见[插件](./backend/plugins) |

## `BasicApp:ApiDocs`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Enabled` | 不写时 Development 为 `true`、其余为 `false` | 是否映射 `/openapi.json`、`/openapi/<组>.json` 与 `/scalar`（不鉴权）；生产环境确需开放时显式写 `true`。写了必须是 `true` / `false` |

## `BasicApp:ForwardedHeaders`

反向代理的转发头：宿主在管道最前面还原 `X-Forwarded-For` / `-Proto` / `-Host`，访问日志、会话与登录地点、登录节流与自动封禁、访问策略的地址与地区条件、按地址的限流拿到的是客户端地址。只信本机回环与下面列出的代理。写错启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `KnownProxies` | `[]` | 受信代理的单个地址，如 `10.0.0.5` |
| `KnownNetworks` | `[]` | 受信代理的网段（CIDR，主机位必须为 0，如 `10.0.0.0/8`） |
| `ForwardLimit` | `1` | 从右往左认几层转发（正整数） |
| `ClientIpHeader` | 空 | 经 CDN 回源时写 CDN 写入客户端地址的头名，随服务商（见[经 CDN 回源](./deployment/nginx#经-cdn-回源)）：改读它、不再读 `X-Forwarded-For`，同样只认来自受信代理的请求；头名只许字母、数字与 `-`，最长 64 个字符 |

仓库的 `docker-compose.yml` 用 `BasicApp__ForwardedHeaders__KnownNetworks__0` 把编排网络登记为受信网段。

## `BasicApp:Cors`

前端与后端不同源部署时打开。`AllowedOrigins` 与 `AllowAnyOrigin` 都没写即不启用跨域，只能同源访问。写错启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AllowedOrigins` | `[]` | 允许的来源：协议 + 主机 + 可选端口，不带路径与结尾斜杠 |
| `AllowAnyOrigin` | `false` | 放开全部来源；不能与 `AllowedOrigins` 同时写，也不能与 `AllowCredentials: true` 同时用 |
| `AllowAnyMethod` / `AllowedMethods` | `true` / `[]` | 为 `false` 时必须写 `AllowedMethods` |
| `AllowAnyHeader` / `AllowedHeaders` | `true` / `[]` | 为 `false` 时必须写 `AllowedHeaders` |
| `AllowCredentials` | `true` | 是否允许携带凭据（Cookie、`Authorization` 头） |
| `ExposedHeaders` | `[]` | 暴露给前端脚本读取的响应头，如 `Content-Disposition` |
| `PreflightMaxAgeSeconds` | `0` | 预检结果的缓存秒数，0 为不设置，不能为负 |

## `BasicApp:CloudEvents`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Enabled` | `false` | 是否映射 CloudEvents 入站端点 `POST /events`，供内部服务投递事件；写了必须是 `true` / `false` |

端点只收持有权限码 `runtime.cloud-events.deliver`（「投递 CloudEvents 事件」，只在平台一侧）的调用方，认证用同一套 JWT。这个码只授给平台的服务账号或服务角色：在角色管理里给平台侧的服务角色授予它，再把服务账号指派进去；普通用户投递即 403 `SECURITY_DENIED_004`，持 `*` 的租户管理员也调不了。端点与 gRPC 一样只开放给内网，不要经反向代理暴露到公网。

入站只收在 `XiHan:Protocols:CloudEvents:Topics` 映射过的事件类型，没映射的是 400 `PROTOCOLS_VALIDATION_009`。登记了处理器的主题见 [`XiHan:Messaging`](#xihan-messaging) 末尾的处理器清单，映射到其余主题的事件在派发模式下是 404 `PROTOCOLS_NOTFOUND_003`。主题映射、入站方式与出站 Webhook 见 [`XiHan:Protocols`](#xihan-protocols) 的 `CloudEvents:*`。

## `BasicApp:InboundWebhooks`

入站 Webhook 端点 `/webhooks/{kind}` 的来源限流在子节 `RateLimit`，缺省关闭，不配置即不限流，由部署方按回调来源的实际流量打开。打开后宿主在读请求体之前按客户端地址取许可，超出即 429 带 `Retry-After`（错误码 `KERNEL_UNAVAILABLE_002`），不读请求体、不写报文。IPv6 按前 64 位算一个来源；额度在框架的限流存储里，配了 Redis 即多实例共用一份。地址取 [`BasicApp:ForwardedHeaders`](#basicapp-forwardedheaders) 还原后的，经反向代理时要配好受信代理。写错即启动失败（见[开放平台](./backend/open-api)）。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `RateLimit:Enabled` | `false` | 是否限流 |
| `RateLimit:PermitLimit` | `300` | 每个来源每个周期补充的许可数（正整数） |
| `RateLimit:PeriodSeconds` | `60` | 补充许可的周期（秒，1–86400） |
| `RateLimit:Burst` | 等于 `PermitLimit` | 最多攒下的许可数，即一次突发的上限（1 到 `PermitLimit`） |

## `BasicApp:DataProtection`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `KeysDirectory` | 不写（ASP.NET Core 的缺省位置） | 数据保护密钥环目录；后端镜像设成 `/app/data/keys` |

`ISecretProtector`（加密参数、存储密钥、租户连接串、认证器密钥、通道密钥与机器人 Webhook 地址）用 ASP.NET Core Data Protection 加密。单机开发用缺省位置即可；多实例部署必须指向各实例都能读写的同一个目录，否则各实例互相解不开密文。密钥环丢了，已有的密文都解不开，备份时要连目录一起备份。缺省位置与密钥环的说明见 [ASP.NET Core 文档](https://learn.microsoft.com/zh-cn/aspnet/core/security/data-protection/configuration/overview)。

## `BasicApp:Auth`

身份认证：令牌、登录失败锁定、图形验证码、登录节流、双因素、验证码与自助注册。数字须为正数，次数须为正整数，写错启动即失败。密码策略（长度、复杂度、历史与有效期）在系统参数 `identity.password`，见[统一认证](./backend/authentication)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AccessTokenMinutes` | `120` | 访问令牌有效期（分钟） |
| `RefreshTokenDays` | `7` | 刷新令牌（会话）有效期（天），每次刷新顺延 |
| `SessionMaxDays` | `30` | 会话从登录起算最长存活几天，刷新顺延不超过它，到了即须重新登录 |
| `MaxFailedAccessAttempts` / `LockoutMinutes` | `5` / `15` | 连续登录失败多少次锁定账号、锁定多久 |
| `SessionCacheSeconds` | `30` | 会话门禁的缓存秒数；吊销会话最迟在这么久后对其他实例生效 |
| `LoginIpAllowListEnabled` | `true` | 是否核对账号的登录 IP 白名单；关掉即全部账号暂停核对、名单保留，用于把自己锁在外面时应急（见[身份认证](./backend/authentication#登录-ip-白名单)） |
| `RefreshReuseGraceSeconds` | `30` | 刷新令牌轮换后的宽限秒数：刚作废的上一枚在这段时间内再来（两处同时刷新、响应丢了重发）只拒绝；过了宽限期或更早的令牌再来，即当令牌被复制，吊销那个会话并提醒本人 |
| `CaptchaEnabled` / `CaptchaSeconds` | `true` / `300` | 密码登录是否要求图形验证码、验证码有效期 |
| `LoginThrottleWindowSeconds` | `60` | 登录节流的固定窗口 |
| `LoginThrottleAccountLimit` / `LoginThrottleIpLimit` | `5` / `30` | 每个窗口同一账号在同一地址、同一地址跨账号累计的失败上限 |
| `TwoFactorTicketMinutes` | `10` | 两步验证票据有效期，从签发起算、不顺延 |
| `TwoFactorTicketMaxFailures` | `5` | 一张票据允许输错的次数，用完即作废、须重新登录 |
| `SelfRegistrationEnabled` | `false`（Development 为 `true`） | 开放自助注册（`auth.register`，注册的是平台账号） |
| `VerificationCodeMinutes` | `10` | 邮件 / 短信验证码有效期 |
| `VerificationCodeIntervalSeconds` | `60` | 同一用途、同一目标两次发码的最短间隔 |
| `VerificationCodeDailyPerTarget` / `VerificationCodeDailyPerAddress` | `10` / `50` | 一个邮箱或手机号、一个客户端地址每天（UTC）最多收发几次，不分用途 |
| `VerificationCodeMaxFailures` / `VerificationCodeLockoutMinutes` | `5` / `10` | 一个验证码允许输错的次数；用完后同一用途、同一主体不能再发码与校验的时长 |

登录页开放哪些方式不在这里，而是系统参数 `identity.login-methods`（JSON 数组：`password`、`email`、`phone`、`passkey`），见[系统设置](./backend/settings)。

### `BasicApp:Auth:OAuth`（第三方登录）

第三方登录不分租户、不存库；启用且填了 `ClientId` 的提供方才出现在登录页。第三方账号要先在个人中心绑定本地账号才能登录，不自动建号。这一节宽松处理：停用的、没填 `ClientId` 的、类型认不出的与重名的提供方直接跳过，不报错；只有微软的 `Audience` 与 GitLab 的 `BaseUrl` 写错启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Enabled` | `true` | 总开关；没有可用的提供方时等于关 |
| `FrontendCallbackUrl` | `/#/auth/oauth-callback` | 回调后带着一次性票据跳去的前端页面 |
| `CallbackBaseUrl` | 不写（取请求的来源；Development 为 `http://localhost:9100`） | 回调地址的来源（协议 + 主机 + 端口）；经反向代理时要么写它，要么保证转发头配置正确 |
| `Providers` | `[]` | 提供方列表，按顺序显示，同名只取第一个 |

在第三方后台登记的回调地址是 `<CallbackBaseUrl>/api/oauth/<Name>/callback`。

```json
{
  "BasicApp": {
    "Auth": {
      "OAuth": {
        "CallbackBaseUrl": "https://<后端对外地址>",
        "Providers": [
          { "Name": "github", "ClientId": "<客户端 ID>", "ClientSecret": "<客户端密钥>" },
          { "Name": "wecom", "ClientId": "<corpid>", "ClientSecret": "<应用 secret>", "AgentId": "<AgentId>", "Mode": "QrCode", "LoadMemberProfile": true }
        ]
      }
    }
  }
}
```

提供方的字段：

| 字段 | 说明 |
| --- | --- |
| `Name` | 路由与登录页用的名称（小写） |
| `Provider` | 类型，不写即按 `Name` 判定：`github`、`gitee`、`gitlab`、`google`、`microsoft`（别名 `microsoftaccount`）、`qq`、`wechat`（别名 `weixin`）、`wecom`（别名 `workweixin`）、`lark`（别名 `feishu`）、`dingtalk` |
| `ClientId` / `ClientSecret` | 应用凭据（微信为 appid / secret，企业微信为 corpid / 应用的 corpsecret） |
| `Enabled` / `DisplayName` | 缺省 `true`；登录页上的显示名，缺省同 `Name` |
| `Mode` | `QrCode`（扫码，缺省）或 `Account`（账号授权：微信公众号网页授权、企业微信网页授权、飞书、钉钉账号登录） |
| `Audience` | 微软收哪类账号：`common`（缺省，工作或学校账号与个人账号）、`organizations`（只收工作或学校账号）、`consumers`（只收个人账号）；限定某一个组织的目录属于企业单点登录，不在这里配 |
| `BaseUrl` | GitLab 实例的地址，缺省 `https://gitlab.com`；自建实例写绝对的 http(s) 地址，不带查询串 |
| `AgentId` / `CorpId` / `LoadMemberProfile` | 企业微信的应用 AgentId；钉钉限定组织；企业微信再取成员资料（姓名通常只在这里有） |
| `Scopes` / `AuthorizationEndpoint` | 额外的授权范围（微信、企业微信整体替换缺省，其余追加）；授权页地址覆盖 |

## `BasicApp:Access`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `PermissionConditionMode` | `Enforce` | 权限条件的生效模式：`Enforce`（判定）、`LogOnly`（只记日志不拦截）、`Disabled`（不判定） |
| `AccessPolicyEnabled` | `true` | 访问策略总开关；策略把自己锁在外面时由运维在这里关掉 |
| `ConditionTimeZone` | `Asia/Shanghai` | 条件里时刻、小时、星期与日期所按的时区（IANA 或 Windows 写法）；认不出的时区启动即失败 |

## `BasicApp:Auditing`

BasicApp 自己的访问、异常、登录与变更日志，按月分表。写错启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `QueueCapacity` | `10000` | 等待落库的日志条数上限；满了新到的丢弃并计数，不阻塞调用 |
| `BatchSize` / `FlushIntervalSeconds` | `200` / `1` | 每批落库的条数与刷写间隔（秒，可带小数） |
| `AccessLog:Enabled` | `true` | 是否记访问日志 |
| `AccessLog:Exclude` | `[]` | 不记访问日志的操作 ID，如 `auth.me`；异常、登录与变更日志不受影响 |
| `DefaultRetentionDays` | `180` | 系统参数 `auditing.retention-days` 的值为空时的保留天数 |
| `RetentionCron` | `0 3 * * *` | 保留清理作业的计划（cron，按 UTC） |

## `BasicApp:Files`

上传、分片、类型白名单与签名下载地址；存储本身在后台「存储配置」里维护。数值写错不报错：不合法或不是正数的值按缺省值处理；上传白名单写错（不是 `.` 加 1–19 个字母或数字，或含禁止的类型）启动失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `LocalRootPath` | `App_Data/files` | 本地存储根目录，相对路径按内容根目录；各本地存储配置的桶是它下面的子目录。后端镜像设成 `/app/data/files` |
| `MaxUploadBytes` | `104857600`（100 MiB） | 单个文件的大小上限 |
| `UploadPartBytes` | `8388608`（8 MiB） | 分片上传每片的大小；小于 5 MiB 时按 5 MiB，文件大到超过 10000 片时自动放大 |
| `UploadLifetime` | `1.00:00:00` | 分片上传从发起到完成的时限 |
| `LinkLifetime` / `MaxLinkLifetime` | `00:30:00` / `7.00:00:00` | 签名下载地址的缺省与最长有效期 |
| `Upload:AllowedExtensions` | 空 | 文件库与业务表单的文件引用允许的扩展名（带点，不区分大小写）；空即内置的缺省白名单（常见图片、文档、表格、压缩包与音视频，不含 SVG、HTML 与宏文档）。可执行文件、脚本、网页与 SVG 写不进来 |
| `Upload:AttachmentExtensions:<来源>` | 空 | 业务附件按来源另设的白名单，如 `chat`；没设的来源按 `AllowedExtensions` |

头像、站点图片、导入源文件与插件包的类型是固定的，不受白名单影响；导出、导入结果等系统写的文件不核对。核对规则见[文件与存储](./backend/file#类型核对)。

## `BasicApp:Notification`

邮件、短信、机器人发件箱与 Telegram 交互；通道与机器人在后台页面配置。这一节写错不报错：不合法或低于下限的值都按缺省值处理。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `DispatchInterval` | `00:00:05` | 发送循环的轮询间隔；有新记录时提前唤醒 |
| `RetryDelay` | `00:00:30` | 失败后重试的基础间隔，第 n 次失败后等 n 倍 |
| `MaxAttempts` | `3` | 每条记录最多尝试的次数 |
| `StuckAfter` | `00:10:00` | 发送中超过这么久没有结果即视为进程中断，改回排队中 |
| `Telegram:MaxDispatchConcurrency` | `16` | 全部机器人共用的同时处理上限 |
| `Telegram:DedupLifetime` | `00:30:00` | 消息去重标记的保留时长 |
| `Telegram:PollingTimeoutSeconds` | `50` | 长轮询每次等待的秒数（不配 Webhook 时用长轮询） |
| `Telegram:PollingLeaseTimeToLive` | `00:00:30` | 长轮询领导租约的存活时长（至少 3 秒）：多实例只有持有租约的那个轮询，每三分之一个时长续约，持有者挂了别的实例最迟一个时长后接手 |
| `Telegram:Retry:MaxRetries` | `3` | 出站调用 Bot API 失败后最多再试的次数 |
| `Telegram:Retry:BaseDelayMs` / `MaxDelayMs` | `500` / `10000` | 退避：第 n 次等 min(`MaxDelayMs`, `BaseDelayMs` × 2^(n-1)) |
| `Telegram:Retry:MaxRetryAfterSeconds` | `60` | 429 的 `retry_after` 最多等多少秒，超过即按失败处理 |
| `Telegram:Retry:NotifyAdminOnFinalFailure` | `true` | 最终失败时私发管理员告警 |

机器人、Webhook 与代理在系统参数 `notification.telegram` 里配。

## `BasicApp:Realtime:SignalR`

SignalR 的 Hub 参数，对全部 Hub 生效；缺省即 ASP.NET Core 的缺省值，不配即可。配置写错启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `EnableDetailedErrors` | `false` | 把详细错误发给客户端，生产环境不要打开 |
| `KeepAliveInterval` | `00:00:15` | 服务端发保活消息的间隔 |
| `ClientTimeoutInterval` | `00:00:30` | 多久没收到客户端的消息算断开，一般设成客户端保活间隔的两倍 |
| `HandshakeTimeout` | `00:00:15` | 握手的超时 |
| `MaximumReceiveMessageSize` | `32768` | 单条入站消息的大小上限（字节） |
| `StreamBufferCapacity` | `10` | 流式调用的缓冲容量 |
| `MaximumParallelInvocationsPerClient` | `1` | 每个客户端的最大并行调用数 |

时长写 `hh:mm:ss`（可带天数 `d.hh:mm:ss`），必须大于零；只写 `15` 或 `00:15` 都算写错。数字必须是正整数。前端用 SignalR 客户端的缺省超时（30 秒没收到服务端消息即断开），把 `KeepAliveInterval` 调到 30 秒以上会让浏览器不断掉线重连。

## `BasicApp:Realtime:Presence`

用户上线与离线的发布参数（见[实时推送](./backend/realtime)）。配置写错启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `OfflineGrace` | `00:00:08` | 最后一条连接断开之后多久才算离线；宽限之内又连上（刷新页面、断线重连）不发布离线 |

时长的写法同上一节。

## `BasicApp:Reporting`

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `MaxRows` | `20000` | 一次取数交回的明细行上限（1–200000）：超过即 `REPORTING_VALIDATION_007`、不截断；数据集可以声明更小的上限，导出中心逐页取、不受它限制。写错启动即失败，见[报表与数据大屏](./backend/reporting) |

## `BasicApp:Chat:Calls`

语音与视频通话的穿透服务器（见[在线聊天](./backend/chat)）。媒体在两端的浏览器之间直连，直连不通时经 TURN 中继；都不配也能用，只是只有同一网段或能直连的两端打得通。配置写错启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `StunUrls` | 不写 | STUN 地址列表，每项 `stun:` 或 `stuns:` 开头，如 `stun:turn.example.com:3478` |
| `TurnUrls` | 不写 | TURN 地址列表，每项 `turn:` 或 `turns:` 开头，如 `turn:turn.example.com:3478?transport=udp`；配了它就必须配 `TurnSecret` |
| `TurnSecret` | 空 | TURN 的共享密钥，与 TURN 服务器上配的同一个值（coturn 的 `static-auth-secret`）；只留在服务端，按它给每个用户现签限时凭据 |
| `TurnCredentialLifetime` | `01:00:00` | TURN 凭据的有效期；凭据只在建立连接时核对，过期不影响已经接通的通话 |

时长的写法同 `BasicApp:Realtime:SignalR`。响铃秒数与通话的人数上限不在这里，在系统参数 `chat.policy`（`callRingSeconds`、`callMaxVoiceParticipants`、`callMaxVideoParticipants`）。TURN 服务器的部署见[部署 TURN](./deployment/turn)。

## `BasicApp:OpenPlatform`

签名开放接口与 OAuth 2.0 / OIDC 授权服务。这一节的数字超出范围时夹到范围内，不报错；写成不是数字的值时，开放平台第一次用到这些选项时报错，而不是在启动时。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `TimestampToleranceSeconds` | `300` | 签名请求的时间戳与服务端时间的最大偏差（30–3600）；随机串保留它的两倍 |
| `MaxRequestBodyBytes` | `2097152`（2 MiB） | 开放接口请求体上限（1 KiB–64 MiB） |
| `Issuer` | 不写（请求来源 + `/api/oauth2`） | OIDC 签发者，不带结尾斜杠；经反向代理时要显式写 |
| `ConsentPageUrl` | `/#/oauth/authorize` | 授权同意页（前端路由），授权端点把查询串原样带过去 |
| `IdTokenLifetimeSeconds` | `600` | `id_token` 有效期（60–3600） |

出站 Webhook 的投递在子节 `Webhooks`，写错即启动失败（见[开放平台](./backend/open-api)）：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Webhooks:RetryDelaySeconds` | `60,300,1800,7200,21600` | 失败后的重试间隔，逗号分隔的秒数（每项 1–604800，至多 20 项）：第 n 次尝试失败后隔第 n 项再试，用完即放弃；空串即不重试 |
| `Webhooks:TimeoutSeconds` | `10` | 一次推送请求的超时（1–120） |

## `BasicApp:Workflow`

工作流模块自己的配置，启动时读取，写错的值启动即失败；引擎的配置见 [`XiHan:Workflow`](#xihan-workflow)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `UrgeCooldownMinutes` | `30` | 同一条待办两次催办之间至少隔多少分钟（≥ 1）；冷却中的待办这次不催，全部在冷却中时催办被拒并说明还要等多久 |

## `BasicApp:CodeGeneration`

在第一次用到代码生成时读取；开关写了必须是 `true` / `false`。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `TablePrefixes` | `sys_` | 导入表时推断类名去掉的表名前缀，逗号分隔（是一个字符串，不是数组），取最长的匹配 |
| `EnableGenerateToProject` | `false`（Development 为 `true`） | 允许「生成到项目」（直接写进后端与前端源码目录）；打开了也只在 Development 生效 |
| `AllowSqliteDataSource` | `false`（Development 为 `true`） | 是否开放 SQLite 数据源；SQLite 的地址是服务器上的文件路径，开放等于能读进程够得着的任意数据库文件 |
| `BackendRootPath` | 不写（Development 为 `../..`） | 生成到项目时后端的根目录（含 `src/` 的 `backend`），相对宿主的内容根目录 |
| `FrontendRootPath` | 不写（Development 为 `../../../frontend`） | 生成到项目时前端的根目录（含 `package.json` 的 `frontend`），相对宿主的内容根目录 |

## `BasicApp:AI:Qdrant`

知识库的向量库。写了 `Host` 宿主才登记 Qdrant 连接器并装框架的知识库 Provider，健康检查随之多一项 `ai.vectordata.store`；没写即知识库不可用，见[AI 能力](./backend/ai)。地址、密钥写错启动不报错，连不上时健康项是 Degraded，摄入的文档以失败保存；`Port` 与 `Https` 写成不合法的值启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Host` | 不写 | 主机名；空白即没配 |
| `Port` | `6334` | gRPC 端口（1–65535）；`6333` 是 REST 端口，连接器不用 |
| `Https` | `false` | 是否走 HTTPS，写了必须是 `true` / `false` |
| `ApiKey` | 不写 | API 密钥，不要提交到仓库 |

向量维度、检索条数与切块参数在 [`XiHan:AI`](#xihan-ai) 的 `Knowledge:*`。

## `BasicApp:Plugins`

插件的安装与加载，见[插件](./backend/plugins)。写错的值启动即失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Isolations` | `["out-of-process"]` | 允许安装的隔离级别：`out-of-process`、`wasm`；不在里面的包核对即拒（`PLUGINS_VALIDATION_103`）。宿主只装了进程外插件宿主，`wasm` 的包即使放行也加载不了（`PLUGINS_UNAVAILABLE_101`） |
| `MaxPackageSizeMegabytes` | `100` | 插件包上限（MB，正整数）；上传还受 [`BasicApp:Files`](#basicapp-files) 的 `MaxUploadBytes` 限制 |
| `CacheDirectory` | `App_Data/plugins` | 本机解包目录，相对路径相对内容根目录；每个版本解到 `<清单 ID>/<版本 ID>/`，插件进程从这里启动 |
| `ReconcileTimeoutSeconds` | `60` | 一次对齐的时限（秒，正整数）。启动时对齐完成或超时之前节点不就绪；超时没对齐成的插件记为加载失败，节点照常就绪，定时对齐不重试它们，等管理员重新启用或下一次变更 |
| `ReconcileIntervalSeconds` | `60` | 定时对齐的间隔（秒，正整数）；各节点每过这么久读一次库，要加载的样子变了才对齐，补上漏掉的广播 |
| `AllowUnsigned` | Development 为 `true`，其余 `false` | 是否放行没有签名或签名不受信任的包；写了必须是 `true` / `false`。签名与内容对不上的包照样拒绝；关掉后已装的这类版本不再加载 |
| `TrustedPublishers` | `[]` | 受信任的发布者：每项 `Name`（与旁挂清单的 `publisher` 一致）与 `PublicKey`（P-256 公钥 SubjectPublicKeyInfo DER 的 Base64，`plugins keygen` 打出）；缺名字或公钥读不出即启动失败 |

### `XiHan:Plugins:OutOfProcess`

进程外插件宿主是框架的，进程的时限与自动重启在框架节里配，缺省即可。插件从哪里装、授予什么权限由 `BasicApp:Plugins` 与后台管理决定，框架节里的 `Directories`、`Grants` 在 BasicApp 里不用写。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `HandshakeTimeoutSeconds` | `10` | 插件进程启动后完成握手的时限 |
| `StartTimeoutSeconds` | `30` | 插件配置与启动各自的时限 |
| `StopGraceSeconds` | 不写（取 `XiHan:Kernel:StopTimeoutSeconds`） | 停止插件进程的宽限 |
| `HealthIntervalSeconds` | `10` | 插件不推送健康状态时的轮询间隔 |
| `HealthFailures` | `3` | 连续多少次健康探测失败视为进程失效 |
| `RestartWindowSeconds` / `RestartLimit` | `600` / `5` | 统计自动重启次数的时间窗与窗内最多重启次数，超过后保持失败 |
| `WorkDirectory` | 不写（系统临时目录下的 `xihan-plugins-<当前用户名>`，只有本用户能读写） | 插件工作目录的根，每个插件一个子目录 |

## 前端 `.env`

Vite 按模式叠加读取，后者覆盖前者（见 [Vite 文档](https://cn.vite.dev/guide/env-and-mode)）：

| 文件 | 入库 | 用途 |
| --- | --- | --- |
| `.env` | 是 | 各环境共用：缺省的系统名、图标、登录页标语与说明，首页与通知 Hub |
| `.env.development` | 是 | `pnpm dev`：开发服务器端口、代理目标、系统名、图标、登录页标语与说明、路由模式与部署子路径，并关掉欢迎页与页面引导 |
| `.env.production` | 否 | `pnpm build`：各部署自己的系统名、图标、登录页标语与说明、接口地址、路由模式与部署子路径，照 `.env.example` 自建；不建即同源、`hash` 路由、站点根 |
| `.env.local` / `.env.<模式>.local` | 否 | 本机改动 |
| `.env.example` | 是 | `.env.production` 的模板；全部变量见下表 |

系统名、图标、登录页标语与说明在 `.env` 与 `.env.development` 里都有，`pnpm dev` 用后者，要换就两处一起改。

这些变量在构建时写进产物，改了要重新构建；只放公开的值，不放密钥。前后端不同源部署时，在 `.env.production` 写后端地址（`VITE_API_BASE_URL`），并在后端 [`BasicApp:Cors`](#basicapp-cors) 的 `AllowedOrigins` 列出前端的来源。

| 变量 | 缺省 | 说明 |
| --- | --- | --- |
| `VITE_PORT` | `9100` | 开发服务器端口 |
| `VITE_DEV_PROXY_TARGET` | `http://localhost:9710` | 开发代理目标，即后端的 `Kestrel:Endpoints:Http`；代理 `/api`、`/openapi.json`、`/mcp`、`/health`、`/blobs` 与 `/hubs`（WebSocket） |
| `VITE_API_BASE_URL` | 空（同源） | 构建期 API 源，如 `https://api.example.com`；文件直链与实时 Hub 也按它拼后端地址 |
| `VITE_API_PREFIX` | `/api` | 只用于从 `VITE_API_BASE_URL` 去掉接口前缀、得到实时 Hub 的后端地址；与后端 `XiHan:Protocols:Http:RoutePrefix` 一致即可 |
| `VITE_APP_TITLE` | `XiHan.BasicApp` | 缺省的系统名：页面刚打开时的标题，[站点设置](./backend/settings#站点设置与租户品牌)取不到或没有系统名时也用它；平时改名去站点设置页 |
| `VITE_APP_META_DESCRIPTION` | 本项目的一句话介绍 | 页面描述（`index.html` 的 `description`），搜索引擎的结果摘要取它，界面上不显示；换成自己产品的介绍 |
| `VITE_APP_LOGO` | `/favicon.png` | 缺省的 Logo 与浏览器图标：`public/` 下文件的站内路径，或完整地址；站点设置里没传时用它 |
| `VITE_APP_SUBTITLE` | 空 | 登录页缺省的标语（左侧大标题），站点设置取不到或没填时用；留空即用界面自带的各语言文案，填了各语言都显示这一句 |
| `VITE_APP_DESCRIPTION` | 空 | 登录页缺省的说明（标语下面那句），取用规则与标语相同 |
| `VITE_APP_TENANT` | 空 | 登录、验证码登录与找回密码页缺省填进租户框的租户 ID；访问的域名绑定了租户时以那个租户为准。填了它，平台账号登录前要先清空租户框 |
| `VITE_HOME_PATH` | `/workbench/dashboard` | 首页（守卫兜底、标签栏缺省激活项）；关掉工作台模块时留空，登录后落到第一个有权限的页面 |
| `VITE_ROUTER_HISTORY` | `hash` | `history` 需要静态托管把未知路径回退到 `index.html` |
| `VITE_BASE` | `/` | 前端路由与登录、重新登录跳转用的基路径；构建产物的静态资源仍按站点根 `/` 引用，所以前端目前要部署在站点根路径 |
| `VITE_REALTIME_HUB` | `/hubs/notification` | 通知 Hub 路径；留空即不建实时连接（强制下线、站内通知、跨端设置同步都不再实时） |
| `VITE_APP_WELCOME` | 空（开启） | 登录后首次进入新版本时出现一次的欢迎与亮点导览；写 `false` 关闭，`.env.development` 已关 |
| `VITE_APP_GUIDE` | 空（开启） | 首次进入时介绍壳层、列表页与业务页的分步引导；写 `false` 关闭，`.env.development` 已关 |

## 下一步

- [部署](./deployment) · [数据库配置](./backend/database) · [统一认证](./backend/authentication) · [系统设置](./backend/settings)
