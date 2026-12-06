来源：https://basicapp.docs.xihanfun.com/deployment/prerequisites

# 部署前准备

本页列出部署前要定下来的事：机器与系统、运行环境、端口、要接哪些中间件，以及配置与密钥怎么提供。无论选哪种部署形态都先读这一页。

## 硬件与系统

后端宿主是一个 ASP.NET Core 进程。仓库给出的资源基线在宿主目录的应用清单 `backend/src/XiHan.BasicApp.Host/xihan.app.json` 里，框架的打包工具按它生成 Kubernetes 清单：

| 项 | 清单里的值 | 含义 |
| --- | --- | --- |
| `resources.requests` | CPU `250m`、内存 `256Mi` | 一个实例至少要预留的资源 |
| `resources.limits` | CPU `1`、内存 `512Mi` | 一个实例最多用到的资源 |
| `probes.startupSeconds` | `60` | 启动探针给的时间，表结构升级也在这段时间里 |
| `shutdown.graceSeconds` | `30` | 停机宽限，与 `XiHan:Kernel:StopTimeoutSeconds` 一致 |

这是一个实例的基线，不含数据库与其他中间件。实际用量随在线人数、启用的模块（AI、聊天、工作流等）与数据量变化，上线前用接近真实的数据压一遍再定规格。数据库的规格按所选数据库的官方建议与数据量估算。

::: details 本机实测的参考值
在一台开发机上用 Docker Compose 起整套（未开演示数据，空闲状态），后端容器的内存约 220 MiB（启动后登录一次），发布目录（框架依赖、含调试符号）约 164 MB，自包含发布（`linux-x64`）约 232 MB。只作数量级参考，不是规格承诺。
:::

操作系统：

- **Linux x64**：首选。发布的后端镜像 `ghcr.io/xihanfun/xihan-basicapp` 只有 `linux/amd64`。
- **Windows Server**：可以用 IIS 托管，限制见 [Windows 部署](./windows)。
- 其他架构（如 ARM64）没有发布的镜像，要自己用 `backend/Dockerfile` 或 `dotnet publish` 构建，项目没有在这些架构上验证过。
- 具体发行版与版本以 .NET 10 的[支持的操作系统](https://learn.microsoft.com/zh-cn/dotnet/core/install/linux)为准。

磁盘要留出三块：程序目录（几百 MB）、数据目录（上传的文件、数据保护密钥，随使用增长）、数据库与日志。数据目录与数据库都要放在持久存储上并纳入[备份](./backup)。

## 运行环境

| 项 | 要求 | 说明 |
| --- | --- | --- |
| 后端运行时 | ASP.NET Core 10 运行时 | 框架依赖发布需要；自包含发布（`-r linux-x64 --self-contained`）不需要，见 [Linux 原生部署](./linux#发布) |
| 构建后端 | .NET 10 SDK | 只在构建机上要；用 Docker 构建时由 `mcr.microsoft.com/dotnet/sdk:10.0` 提供 |
| 构建前端 | Node 24+、pnpm 11+ | 只在构建机上要；前端没有锁文件，安装用 `pnpm install --no-frozen-lockfile` |
| 关系库 | PostgreSQL 14+（缺省） | 也支持 MySQL 与 SQL Server；Oracle 还不能用于部署，见下文 |
| Web 服务器 | 能托管单页应用并做反向代理的服务器 | 本章以 Nginx 为例，Caddy、IIS 等同理 |

构建后端时按 `backend/props/framework.props` 的版本从 NuGet 还原 XiHan.Framework，构建环境要能访问 nuget.org 或配好的 NuGet 镜像源；发布目录与运行环境不需要框架源码。

## 端口规划

| 端口 | 谁在听 | 来自哪里的配置 | 是否对外 |
| --- | --- | --- | --- |
| 80 / 443 | Nginx | Nginx 配置 | 对公网；80 只做跳转到 HTTPS |
| 9710 | 宿主 HTTP | `Kestrel:Endpoints:Http:Url`，缺省 `http://localhost:9710`；后端镜像里改成 `http://+:9710` | 只给 Nginx 访问 |
| 9711 | 宿主 gRPC（HTTP/2） | `Kestrel:Endpoints:Grpc`，缺省 `http://127.0.0.1:9711` | 只给内网服务，不经反向代理 |
| 回环随机端口 | 插件回调 | 插件模块开着时由框架自动分配，另在本机的命名管道或 Unix 套接字上监听 | 不对外，不用放行 |
| 8080、9710 | Compose 映射到宿主机的端口 | `.env` 的 `FRONTEND_PORT`、`BACKEND_PORT` | 见 [Docker Compose 一体部署](./docker-compose) |
| 9100 | 前端开发服务器 | `pnpm dev` | 只在开发时用，部署不需要 |
| 5432、6379、5672、6334 | PostgreSQL、Redis、RabbitMQ、Qdrant（gRPC） | 各中间件 | 只在内网 |
| 3478 与中继端口段 | TURN 中继 | coturn 配置 | 用语音视频通话时对公网，见[语音视频通话中继](./turn) |

<DeploySinglePortsDiagram />

::: warning 9710 不要直接对公网
宿主不处理 TLS，也只信本机回环与配置里列出的代理发来的转发头。让浏览器绕过 Nginx 直连 9710，既没有 HTTPS，访问日志与访问策略拿到的客户端地址也不准。
:::

## 所需中间件

| 中间件 | 是否必需 | 用途 | 怎么配 | 不配时 |
| --- | --- | --- | --- | --- |
| 关系库 | 必需 | 平台库（独立库租户另有自己的库） | 绑定 `db`：`XiHan:Bindings:db:value` 写连接串，`provider` 写库类型 | 启动即失败 |
| Redis | 可选 | 共享缓存与两级缓存、分布式锁、SignalR 背板 | 绑定 `cache`（类型 `cache:distributed`），或 `XiHan:Caching:Redis:Configuration` | 进程内缓存，只能单实例 |
| 消息代理 | 可选 | 发件箱派发、CloudEvents 的发布模式 | 绑定 `queue`：类型 `queue` 是 RabbitMQ，类型 `cache:distributed` 是 Redis Streams | 进程内代理 |
| Qdrant | 可选 | AI 知识库的向量 | `BasicApp:AI:Qdrant:Host`（端口缺省 6334，另有 `Https`、`ApiKey`） | 知识库不可用（`AI_UNAVAILABLE_002`），AI 其余功能照常 |
| S3 兼容存储 | 可选 | 文件存储 | 登录后在文件模块的存储配置页里配，不在配置文件里 | 文件落本地目录 `BasicApp:Files:LocalRootPath` |
| 邮件、短信、机器人 | 可选 | 通知与验证码 | 在后台对应的配置页里配 | 对应通道不可用 |
| TURN 中继 | 可选 | 语音视频通话穿透 NAT | `BasicApp:Chat:Calls`，见[语音视频通话中继](./turn) | 两端不能直连时通话连不上 |

配了 Redis 或 RabbitMQ 而连不上，启动即失败；运行中断开只让健康项降级。RabbitMQ 与 Redis Streams 只能二选一，两个都配启动即报错。

### 数据库种类

库类型由绑定的 `provider` 决定，可写的值见下表；不写即 PostgreSQL。

| `provider` | 库 | 说明 |
| --- | --- | --- |
| `postgresql`（也认 `postgres`、`pgsql`、`npgsql`） | PostgreSQL | 缺省，编排与开发环境都用它 |
| `mysql` | MySQL | CI 上跑全量集成测试 |
| `sqlserver`（也认 `mssql`） | SQL Server | CI 上跑全量集成测试 |
| `oracle` | Oracle | 还不能用于部署：能建表，但空字符串的存取还没有改完（Oracle 把空字符串当 NULL）；不在 CI 的测试矩阵里，见[数据库](../backend/database) |

表结构由升级器按实体建出，ORM 做不了的改动由升级脚本 `Schema/<版本>/<库类型>/` 补。库类型目录按需建：一个版本只为需要脚本的库类型建目录，没有目录的库类型照样推进到这个版本（见[首次初始化与表结构升级](./initialization)）。独立库租户的库类型可以与平台库不同。

::: tip 连接要出内网时
宿主连用户在后台填的地址（S3 兼容存储、SMTP、AI 提供商、Webhook 等）缺省只放行公网。自建的 MinIO、内网 SMTP、本机模型端点要在 `XiHan:Security:Outbound` 里放行，见[安全加固](./security)。
:::

## 配置项与密钥

### 配置从哪里来

宿主按下面的顺序叠加配置，后面的覆盖前面的：

1. 发布目录里的 `appsettings.json`：写出了常用配置项与缺省值，全部的键与说明见[配置参考](../configuration)；
2. `appsettings.{环境}.json`：`ASPNETCORE_ENVIRONMENT=Production` 时读 `appsettings.Production.json`，这个文件不入库，部署时由宿主目录里的模板 `appsettings.ProductionExample.json` 复制一份、换上真实值，放进发布目录；
3. 配置目录：环境变量 `XIHAN_CONFIG_PATH` 指向一个目录时（Kubernetes 里通常是 ConfigMap 的挂载点），读其中顶层的 `*.json`，目录里的 `appsettings.json` 最先，其余按文件名排序依次叠加，以点开头的条目不读。这一层在 `AddXiHan` 时才加入，Nacos 连接、模块开关、Redis 与消息代理的连接、转发头与跨域读得比它早，写在这里不起作用，见[配置目录读不到的项](../configuration#配置目录读不到的项)；
4. 用户机密：只在 Development 环境读；
5. 环境变量：键名的 `:` 换成双下划线，如 `XiHan__Security__Jwt__Secret`，数组下标写成 `__0`、`__1`；
6. 命令行参数；
7. 配置中心：配了 Nacos 地址（`XiHan:Configuration:Nacos:ServerAddresses` 或绑定 `nacos`）才加入，叠在以上全部本地来源之上，见[配置中心 Nacos](./nacos)。

另外，三个连接（`db`、`cache`、`queue`）还可以经 Kubernetes Service Binding 提供，见下文。整条加载顺序的图见[配置中心 Nacos](./nacos)。

::: warning 环境必须是 Production
`ASPNETCORE_ENVIRONMENT` 不设时 ASP.NET Core 按 Production 处理；后端镜像与 Compose 都显式设为 `Production`。发布目录里也带着 `appsettings.Development.json`（开发库的连接串与只能开发用的密钥），环境一旦写成 Development 就会读到它，并打开自动建表、接口文档与演示数据。
:::

Production 环境下：`XiHan:Persistence:SqlSugar:InitTables` 关闭，表结构由升级器管；`/openapi.json` 与 `/scalar` 不映射（要看时用 `BasicApp:ApiDocs:Enabled` 显式打开）；演示数据不写。

### 必需的配置

| 键（环境变量写法） | 说明 |
| --- | --- |
| `XiHan__Bindings__db__value` | 平台库连接串。缺失即启动失败（`Binding 'db' … must provide the platform database connection string`） |
| `XiHan__Bindings__db__provider` | 库类型，不写即 `postgresql` |
| `XiHan__Security__Jwt__Secret` | 访问令牌的 HS256 密钥，UTF-8 至少 32 字节；缺失或太短启动即失败 |
| `XiHan__ObjectStorage__SignedUrls__Secret` | 本地存储签名地址的密钥，UTF-8 至少 32 字节；缺失或太短启动即失败 |
| `BasicApp__Seed__SuperAdminPassword` | `superadmin` 的初始密码，第一次执行 `seed` 时必需 |
| `BasicApp__DataProtection__KeysDirectory` | 数据保护密钥目录，放持久存储（见下文） |
| `BasicApp__Files__LocalRootPath` | 本地文件存储根目录，缺省 `App_Data/files`（相对内容根目录），放持久存储 |

### 按需配置

| 键（环境变量写法） | 什么时候要配 |
| --- | --- |
| `Kestrel__Endpoints__Http__Url` | 监听地址不是 `http://localhost:9710` 时，如容器里的 `http://+:9710` |
| `XiHan__ObjectStorage__FileSystem__RootPath` | 框架缺省文件系统存储的根目录，缺省是相对目录 `blobs`，正式环境放持久存储 |
| `BasicApp__ForwardedHeaders__KnownProxies__0` / `KnownNetworks__0` | 反向代理不在本机时，见[反向代理与 HTTPS](./nginx#真实客户端-ip) |
| `BasicApp__OpenPlatform__Issuer` | 对外提供 OAuth 2.0 / OIDC 时的签发者，如 `https://admin.example.com/api/oauth2`；不配即取请求的来源加 `/api/oauth2` |
| `BasicApp__Auth__OAuth__CallbackBaseUrl` | 第三方登录的回调地址前缀（后端对外地址）；不配即取请求的来源 |
| `BasicApp__Cors__AllowedOrigins__0` | 前端与后端不同源时列出前端的来源；同源部署不用配 |
| `XiHan__Bindings__cache__value` | Redis 连接，多实例时配 |
| `XiHan__Bindings__queue__value` | RabbitMQ 的 AMQP URI；用 Redis Streams 时写 Redis 连接并把 `XiHan__Bindings__queue__type` 设为 `cache:distributed` |
| `BasicApp__Plugins__CacheDirectory` | 插件包的解压目录，缺省 `App_Data/plugins`（相对内容根目录）；运行账号对程序目录没有写权限时改到数据目录下 |

签发者与回调地址都能从请求推出来，但前提是反向代理把原始的主机名、端口与协议传了过来、宿主也信这些转发头。站点不在 80 / 443 上，或前面有多层代理时，显式配置更稳。

### 数据保护密钥

宿主用 ASP.NET Core Data Protection 加密落库的敏感值：存储配置的访问密钥、AI 提供商的 API 密钥、代码生成的外部数据源连接串、用户的 API 凭证与双因素密钥、机器人配置等。密钥环就放在 `BasicApp:DataProtection:KeysDirectory` 指向的目录里：

- **必须持久化**：不配时用 ASP.NET Core 的缺省位置，容器重建或换机器后密钥环就没了，库里这些密文再也解不开。
- **执行种子的进程与运行的进程要用同一个目录**：种子也会加密写入，Compose 里 `init` 与 `backend` 因此共用一个数据卷。
- **多实例共享同一个目录**，见[多实例集群](./cluster)。
- **和数据库一起备份**，只还原数据库而没有对应的密钥环，密文同样解不开。

### 密钥的生成与保管

两把密钥各取一个足够长的随机串，例如：

```bash
openssl rand -base64 48
```

- 不要写进镜像、仓库或 `appsettings.json`；用环境变量、`EnvironmentFile`（systemd）、IIS 应用池的环境变量，或 Kubernetes Secret 提供。
- 多实例时各实例必须一致。
- 换 `Jwt:Secret` 后已签发的访问令牌立即失效，前端会用刷新令牌（存在库里，不受这把密钥影响）换新的；换 `SignedUrls:Secret` 会让已发出的签名地址失效。

### Kubernetes Service Binding

`db`、`cache`、`queue` 三个连接也可以按 Service Binding 规范挂进来：环境变量 `SERVICE_BINDING_ROOT` 指向一个目录，其下每个绑定一个子目录，目录名即绑定名，每个文件是一个属性：

```text
$SERVICE_BINDING_ROOT/
├─ db/
│  ├─ type        # connection:relational
│  ├─ uri         # 连接串
│  └─ provider    # 可选，库类型
└─ cache/
   ├─ type        # cache:distributed
   └─ uri         # Redis 连接
```

`uri` 是绑定的主值。配置里有同名绑定（`XiHan:Bindings:db`）时整体覆盖目录里的那一份，不逐项合并；`appsettings.json` 因此不写任何绑定，挂进来的 Secret 不会被配置文件盖掉。

## 常见问题

**启动报 `The JWT secret must be at least 32 bytes`**：`XiHan__Security__Jwt__Secret` 没配或太短。`SignedUrls:Secret` 同理，报 `XiHan:ObjectStorage:SignedUrls:Secret is required and must be at least 32 bytes`。

**环境变量里的数组怎么写**：用下标，如 `BasicApp__ForwardedHeaders__KnownNetworks__0=10.0.0.0/8`、`__1=…`。框架节（`XiHan:*`）里的列表与字典没有内容时整项不写，写成空的 `[]` / `{}` 会让启动失败。

**能不能只用环境变量、不放 `appsettings.Production.json`**：能。发布目录里的 `appsettings.json` 已经带着全部缺省值，生产只需覆盖上面「必需的配置」与用到的「按需配置」。

## 延伸阅读

- [配置参考](../configuration) · [Docker Compose 一体部署](./docker-compose) · [Linux 原生部署](./linux) · [Windows 部署](./windows)
- [ASP.NET Core 中的配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)
- [ASP.NET Core 数据保护](https://learn.microsoft.com/zh-cn/aspnet/core/security/data-protection/introduction)
