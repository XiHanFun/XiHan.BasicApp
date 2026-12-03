# 配置中心 Nacos

[Nacos](https://nacos.io/docs/v2.5/what-is-nacos/) 是一个开源的配置中心与服务注册中心。本页讲两件事：用 Docker 部署 Nacos 服务；让 BasicApp 从 Nacos 读配置要改什么、改了之后哪些配置能在运行中生效、Nacos 出故障时应用会怎样。配置中心本身的概念与取舍见[配置中心与服务发现](../concepts/config-center)。

::: warning BasicApp 没有内置 Nacos 接入
宿主工程没有引用框架的 Nacos 包，`BasicAppHost.Create` 里也没有加入 Nacos 配置源。只在宿主工程加一行包引用、再写 `XiHan:Configuration:Nacos` 配置节**不会生效**：框架不会因为引用了包就自动加配置源，应用照常启动，Nacos 一次请求也收不到（本页实测如此）。要用 Nacos，按下文[接入 BasicApp](#接入-basicapp)在宿主里加十几行代码。这是二次开发改动，不是开箱即用的功能，升级 BasicApp 时要自己合并。
:::

## 需不需要配置中心

BasicApp 的配置几乎都在启动时读一次：`BasicApp:*` 由宿主与各能力包在装配时读进单例，`XiHan:*` 由框架在 `AddXiHan` 时读取，改了都要重启。能在运行中跟着 Nacos 变化的，是 ASP.NET Core 自己监听配置变化的部分，最常用的是日志级别 `Logging:LogLevel:*`（实测）。所以在 BasicApp 里，配置中心带来的主要是**集中管理**：多套环境、多个实例在一处维护配置，改动有历史可查、可回滚；而不是「改了立即生效」。运行中要调整的业务开关（如登录方式 `identity.login-methods`）本来就是系统参数，存在数据库里、在界面上改，见[系统设置](../backend/settings)。

| 场景 | 建议 |
| --- | --- |
| 单机或一套 Docker Compose | `appsettings.json` 加环境变量（`.env`）就够了，不需要 Nacos，见[部署前准备](./prerequisites) |
| Kubernetes | 不敏感的配置做成 ConfigMap，挂载后用环境变量 `XIHAN_CONFIG_PATH` 指向它（框架的[配置目录](https://framework.docs.xihanfun.com/configuration/config-directory)）；连接与密钥用 Secret 按 Service Binding 挂载。同样不需要 Nacos |
| 已经在用 Nacos，多套环境、多个实例要在一处管理配置 | 按本页接入 |
| 想在运行中改业务开关 | 用系统参数，不用配置中心 |

## 接入后的样子

<DeployNacosTopologyDiagram />

接入之后，每个实例启动时按「命名空间 → 分组 → Data ID」从 Nacos 取一份 JSON 文档，叠在本地配置之上；取不到就启动失败。运行中，实例一直挂着一个长轮询请求，Nacos 上的内容一变就应答，实例随即取回整份文档、替换这一层配置并触发重载。数据库连接串、各类密钥与 Nacos 自己的账号仍由环境变量或 Service Binding 提供，不放进 Nacos。

## 部署 Nacos 服务

### 选版本

BasicApp 当前使用的框架 Nacos 客户端不依赖 Nacos SDK，直接调 Nacos 的 HTTP 配置接口 v1：取配置 `/v1/cs/configs`、监听 `/v1/cs/configs/listener`、登录 `/v1/auth/login`。所以服务端要用 **Nacos 2.x**，本页以 `nacos/nacos-server:v2.5.5` 实测通过。较新的 Nacos 3.x 不再提供这组 v1 接口（实测 `v3.3.1` 对它们答 404），连不上。

客户端只用 8848 端口，HTTP 接口与控制台都在上下文路径 `/nacos` 下。9848 等 gRPC 端口是给 Nacos 官方 SDK 与集群节点之间用的，BasicApp 用不到。

### 单机部署

单机模式用 Nacos 内置的嵌入式数据库存配置与账号，数据在容器的 `/home/nacos/data`，必须挂卷：

```bash
docker run -d --name nacos --restart unless-stopped \
  -p 127.0.0.1:8848:8848 \
  -e MODE=standalone \
  -e NACOS_AUTH_ENABLE=true \
  -e NACOS_AUTH_TOKEN='<Base64 编码的随机密钥>' \
  -e NACOS_AUTH_IDENTITY_KEY='<自定义的键>' \
  -e NACOS_AUTH_IDENTITY_VALUE='<自定义的值>' \
  -e JVM_XMS=512m -e JVM_XMX=512m -e JVM_XMN=256m \
  -v nacos-data:/home/nacos/data \
  nacos/nacos-server:v2.5.5
```

| 环境变量 | 作用 |
| --- | --- |
| `MODE=standalone` | 单机模式。镜像缺省是 `cluster`，不写会按集群启动 |
| `NACOS_AUTH_ENABLE=true` | 开鉴权。不开时，能连上 8848 的任何人都能读写全部配置 |
| `NACOS_AUTH_TOKEN` | 签发登录令牌的密钥：Base64 字符串，原文不少于 32 字节，可以用 `openssl rand -base64 48` 生成 |
| `NACOS_AUTH_IDENTITY_KEY` / `NACOS_AUTH_IDENTITY_VALUE` | 节点之间识别身份的键值，不能为空 |
| `JVM_XMS` / `JVM_XMX` / `JVM_XMN` | JVM 堆。镜像缺省 1g / 1g / 512m，机器小时调低 |

端口只绑本机（`127.0.0.1:8848`）：BasicApp 在同一台机器上原生运行时用 `http://127.0.0.1:8848` 访问（回环地址，带账号走 `http` 也允许）；在同一个 Docker 网络里则用服务名访问，见下文的 Compose 写法；控制台经 SSH 隧道或内网打开，不对公网开放。

起来之后先等就绪，再给管理员 `nacos` 设密码。全新的数据卷里管理员没有预设密码，这一步只能做一次：

```bash
curl -fsS http://127.0.0.1:8848/nacos/v1/console/health/readiness
curl -X POST http://127.0.0.1:8848/nacos/v1/auth/users/admin --data-urlencode 'password=<管理员密码>'
```

之后用 `nacos` 和这个密码登录控制台 `http://127.0.0.1:8848/nacos`。鉴权的完整说明见 Nacos 官方的[权限校验](https://nacos.io/docs/v2.5/guide/user/auth/)。

::: tip 数据卷要备份
卷 `nacos-data` 里是全部配置、历史版本与账号。删掉卷就全没了；把它和数据库一起纳入[备份](./backup)。
:::

### 加进 Docker Compose

用[一体部署](./docker-compose)时，可以另写一个覆盖文件 `docker-compose.nacos.yml`，与仓库里的 `docker-compose.yml` 一起使用。`init`（执行 `schema upgrade` 与 `seed`）和 `backend` 都经 `BasicAppHost.Create` 构建宿主，都要读 Nacos，所以两者都等 Nacos 就绪再启动：

```yaml
x-nacos-env: &nacos-env
  XiHan__Configuration__Nacos__ServerAddresses: http://nacos:8848
  XiHan__Configuration__Nacos__Tenant: basicapp-prod
  XiHan__Configuration__Nacos__Group: XIHAN_BASICAPP
  XiHan__Configuration__Nacos__UserName: basicapp
  XiHan__Configuration__Nacos__Password: ${NACOS_APP_PASSWORD}
  # 账号与令牌只在 Compose 内部网络里明文传输
  XiHan__Configuration__Nacos__AllowInsecureHttp: "true"

services:
  nacos:
    image: nacos/nacos-server:v2.5.5
    environment:
      MODE: standalone
      NACOS_AUTH_ENABLE: "true"
      NACOS_AUTH_TOKEN: ${NACOS_AUTH_TOKEN}
      NACOS_AUTH_IDENTITY_KEY: ${NACOS_AUTH_IDENTITY_KEY}
      NACOS_AUTH_IDENTITY_VALUE: ${NACOS_AUTH_IDENTITY_VALUE}
      JVM_XMS: 512m
      JVM_XMX: 512m
      JVM_XMN: 256m
    volumes:
      - nacos-data:/home/nacos/data
    ports:
      - "127.0.0.1:8848:8848"
    healthcheck:
      test: ["CMD-SHELL", "curl -fsS http://localhost:8848/nacos/v1/console/health/readiness"]
      interval: 10s
      timeout: 3s
      retries: 30
    restart: unless-stopped
    networks:
      - basicapp

  init:
    environment: *nacos-env
    depends_on:
      nacos:
        condition: service_healthy

  backend:
    environment: *nacos-env
    depends_on:
      nacos:
        condition: service_healthy

volumes:
  nacos-data:
```

`.env` 里补上 `NACOS_AUTH_TOKEN`、`NACOS_AUTH_IDENTITY_KEY`、`NACOS_AUTH_IDENTITY_VALUE` 与应用账号的 `NACOS_APP_PASSWORD`。第一次启动时先只起 Nacos，设好管理员密码、建好命名空间与账号、发布配置（见下一节），再起全部服务：

```bash
docker compose -f docker-compose.yml -f docker-compose.nacos.yml up -d nacos
# 设管理员密码、建命名空间与账号、发布配置
docker compose -f docker-compose.yml -f docker-compose.nacos.yml up -d --build
```

后端镜像要用改过的源码重新构建（`--build`），发布的 `ghcr.io/xihanfun/xihan-basicapp` 镜像里没有这段接入代码。

### 生产集群

单机 Nacos 是单点：它停了，新实例起不来（已经在跑的实例不受影响，见[故障时的行为](#故障时的行为)）。生产环境按 Nacos 官方的[集群部署说明](https://nacos.io/docs/v2.5/guide/admin/cluster-mode-quick-start/)部署三个以上节点并改用外部 MySQL，各节点的 `NACOS_AUTH_TOKEN` 与身份键值保持一致。BasicApp 这边把各节点或前面的负载均衡地址写进 `ServerAddresses`（逗号分隔），客户端按顺序尝试，连不上或超时才换下一个。

## 规划命名空间、分组与 Data ID

Nacos 用三级定位一份配置，与 BasicApp 的对应关系如下：

| Nacos | BasicApp 里的写法 | 建议 |
| --- | --- | --- |
| 命名空间 | `XiHan:Configuration:Nacos:Tenant`，填命名空间 **ID**，不是名称；留空是公共命名空间 | 一个环境一个：`basicapp-dev`、`basicapp-test`、`basicapp-prod` |
| 分组 | `XiHan:Configuration:Nacos:Group`，缺省 `DEFAULT_GROUP` | 一个系统一个，如 `XIHAN_BASICAPP` |
| Data ID | 接入代码里写定的 `xihan-basicapp.json` | 一个应用一份 |

文档内容与 `appsettings.json` 同一个结构，只放随环境变化、又不敏感的值：

```jsonc
{
  // 与 appsettings.json 同样的结构；照收注释与尾逗号
  "BasicApp": {
    "ApiDocs": { "Enabled": false },
    "Modules": { "AI": { "Enabled": false } },
    "Cors": { "AllowedOrigins": [ "https://admin.example.com" ] }
  },
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" }
  }
}
```

读法与 `appsettings.json` 相同：嵌套对象展平成 `A:B`，数组按下标展平成 `A:0`、`A:1`，与本地同名数组按下标合并；空对象与空数组不产生键。键不区分大小写，同一个键在文档里出现两次（含只差大小写）时整份文档不合法，一个也不取。也可以用 properties 格式（每行 `BasicApp.ApiDocs.Enabled=false`），在 BasicApp 里把 `XiHan:Configuration:Nacos:Format` 设为 `Properties`。

### 账号与权限

管理员账号只给运维发布配置用；应用另建一个只读账号。应用账号要两条读权限：

- 目标命名空间：资源 `basicapp-prod:*:*`，读取配置要用；
- 公共命名空间：资源 `:*:*`。客户端的监听请求不带命名空间参数，Nacos 按公共命名空间鉴权。少了这条，启动时照常读到配置，但监听每次都被 403 拒绝，之后在 Nacos 上的改动不会生效（本页实测）。所以公共命名空间里不要放配置。

下面用 Open API 建命名空间、应用账号与权限，并发布配置（也可以在控制台里点）：

```bash
N=http://127.0.0.1:8848/nacos
TOKEN=$(curl -s -X POST $N/v1/auth/login -d username=nacos --data-urlencode 'password=<管理员密码>' | sed -E 's/.*"accessToken":"([^"]+)".*/\1/')
H="Authorization: Bearer $TOKEN"

curl -X POST -H "$H" $N/v1/console/namespaces -d customNamespaceId=basicapp-prod -d namespaceName=basicapp-prod -d namespaceDesc=BasicApp
curl -X POST -H "$H" $N/v1/auth/users -d username=basicapp --data-urlencode 'password=<应用账号密码>'
curl -X POST -H "$H" $N/v1/auth/roles -d role=basicapp-reader -d username=basicapp
curl -X POST -H "$H" $N/v1/auth/permissions -d role=basicapp-reader --data-urlencode 'resource=basicapp-prod:*:*' -d action=r
curl -X POST -H "$H" $N/v1/auth/permissions -d role=basicapp-reader --data-urlencode 'resource=:*:*' -d action=r

# 发布：内容取自本地文件 xihan-basicapp.json
curl -X POST -H "$H" $N/v1/cs/configs -d dataId=xihan-basicapp.json -d group=XIHAN_BASICAPP \
  -d tenant=basicapp-prod -d type=json --data-urlencode content@xihan-basicapp.json
```

各接口的参数见 Nacos 官方的 [Open API 指南](https://nacos.io/docs/v2.5/guide/user/open-api/)。

## 接入 BasicApp

框架的 Nacos 包提供两样东西：配置源扩展 `AddXiHanNacos`，以及能力包 `NacosConfigurationFeature`。把 Nacos 的内容放进 `IConfiguration` 的是前者，它要在宿主构建配置时调用，而且要早于 `AddXiHan`，因为框架在 `AddXiHan` 里就读取选项与绑定；后者只往容器里登记一个 `IRemoteConfigurationClient`，不往配置里加任何东西，接配置源用不到它。BasicApp 的宿主两样都没用，所以要按下面的步骤改源码。

先在宿主工程 `backend/src/XiHan.BasicApp.Host/XiHan.BasicApp.Host.csproj` 的框架引用里加一行（`XiHanFrameworkReference` 由 `backend/Directory.Build.targets` 按解决方案翻译成 NuGet 包或源码引用，不写版本）：

```xml{3}
    <!-- 命令模式：help / graph / pipeline / operations / invoke 由框架提供，seed 由本宿主登记 -->
    <XiHanFrameworkReference Include="XiHan.Framework.Hosting.CommandLine" />
    <XiHanFrameworkReference Include="XiHan.Framework.Configuration.Nacos" />
  </ItemGroup>
```

再改 `backend/src/XiHan.BasicApp.Host/BasicAppHost.cs`：文件顶部加两个 `using`，`Create` 方法里在 `configure?.Invoke(builder);` 之后加入配置源：

```csharp
using XiHan.Framework.Configuration.Abstractions.Remote;
using XiHan.Framework.Configuration.Nacos;
```

```csharp{4-14}
        // 先让调用方改配置与服务：AddXiHan 在这一步就读配置、装配特性
        configure?.Invoke(builder);

        // 配了 Nacos 地址才接入配置中心：要在读模块开关与 AddXiHan 之前加入，宿主与框架的选项才读得到远端的值
        if (!string.IsNullOrWhiteSpace(builder.Configuration[$"{NacosOptions.ConfigurationSection}:ServerAddresses"]))
        {
            builder.Configuration.AddXiHanNacos(
                NacosOptions.FromConfiguration(builder.Configuration),
                new RemoteConfigurationOptions("xihan-basicapp.json")
                {
                    // 配置在日志之前构建，加载与轮询的失败只能从这里报告
                    OnError = static error => Console.Error.WriteLine($"Nacos: {error}"),
                });
        }

        // 可选模块的开关在调用方改完配置之后读（测试可以关掉模块）
        var modules = HostModules.FromConfiguration(builder.Configuration);
```

位置有讲究：紧随其后的 `HostModules.FromConfiguration` 与 `HostProviders.FromConfiguration` 决定装哪些模块与 Provider，再往后是 `AddXiHan`。配置源加在它们之后，Nacos 里的模块开关与框架节就都不起作用。没配 `ServerAddresses` 时这段什么都不做，开发机、集成测试与 `contracts export` 照旧。

然后提供连接设置。Nacos 的账号密码是密钥，部署时用环境变量给：

::: code-group

```bash [环境变量]
XiHan__Configuration__Nacos__ServerAddresses=http://nacos:8848
XiHan__Configuration__Nacos__Tenant=basicapp-prod
XiHan__Configuration__Nacos__Group=XIHAN_BASICAPP
XiHan__Configuration__Nacos__UserName=basicapp
XiHan__Configuration__Nacos__Password=<应用账号密码>
# 只在 Compose 内部网络、服务网格这类另有保护的链路上打开
XiHan__Configuration__Nacos__AllowInsecureHttp=true
```

```jsonc [appsettings.Production.json]
{
  "XiHan": {
    "Configuration": {
      "Nacos": {
        "ServerAddresses": "https://nacos-a.example.com,https://nacos-b.example.com",
        "Tenant": "basicapp-prod",
        "Group": "XIHAN_BASICAPP",
        "Format": "Json"
        // UserName、Password 用环境变量提供
      }
    }
  }
}
```

:::

最后重新构建、发布并启动。验证接入是否生效，可以在 Nacos 的文档里临时写 `"BasicApp": { "ApiDocs": { "Enabled": true } }`：Production 环境缺省不映射接口文档，`/openapi.json` 答 404；读到 Nacos 之后答 200。看完记得改回去。Nacos 服务端的 `/home/nacos/logs/config-client-request.log` 也会记下每次取配置的请求。

### 连接选项

`XiHan:Configuration:Nacos` 节由框架的 `NacosOptions.FromConfiguration` 读取：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `ServerAddresses` | 无，必填 | 绝对的 `http` / `https` 地址，逗号或分号分隔，按顺序尝试。地址里的路径是 Nacos 的上下文路径，不写时用 `/nacos`，`http://host:8848` 与 `http://host:8848/nacos` 等价 |
| `Group` | `DEFAULT_GROUP` | 分组 |
| `Tenant` | 空（公共命名空间） | 命名空间 ID |
| `UserName` / `Password` | 无 | 两个都给出时先登录取令牌，到期前一分钟续期；令牌放在 `Authorization` 请求头里 |
| `AllowInsecureHttp` | `false` | 配了账号时，非本机的 `http` 地址会让启动失败（口令与令牌是明文）；链路另有保护时才设为 `true` |
| `Format` | `Json` | `Json` 或 `Properties` |
| `LongPollTimeoutSeconds` | `30` | 长轮询的等待窗口 |
| `RequestTimeoutSeconds` | `10` | 取配置与登录的单次超时 |

`Format`、两个超时与 `AllowInsecureHttp` 写了值就必须合法，写错启动即失败。接入代码里的 `RemoteConfigurationOptions` 决定这一层配置源怎么加载：

| 属性 | 接入代码里的取值 | 说明 |
| --- | --- | --- |
| 命名空间（构造参数） | `xihan-basicapp.json` | 即 Nacos 的 Data ID |
| `PollInterval` | 缺省 30 秒 | 轮询周期；每次轮询带着已知版本发长轮询 |
| `LoadTimeout` | 缺省 10 秒 | 启动时首次加载的超时 |
| `Optional` | 缺省 `false` | 首次加载失败即启动失败 |
| `Prefix` | 不设 | 文档挂在配置根上，与 `appsettings.json` 同结构 |
| `OnError` | 写到标准错误 | 加载与轮询失败的唯一报告渠道 |

框架的 `NacosConfigurationFeature` 还声明了一个可选的资源绑定 `nacos`（地址与账号可来自 Service Binding），但那只作用于容器里的客户端；上面的配置源只读 `XiHan:Configuration:Nacos` 节。

## 配置的加载顺序

<DeployConfigSourcesDiagram />

宿主的配置来源从低到高是：`DOTNET_` / `ASPNETCORE_` 前缀的主机环境变量 → `appsettings.json` → `appsettings.{环境}.json` → `XIHAN_CONFIG_PATH` 目录里的 JSON 文件（框架在 `AddXiHan` 时插在 appsettings 之后，没设这个变量就没有）→ 用户机密（只在 Development）→ 环境变量 → 命令行参数 → Nacos（按上面的改动追加在最后）。同一个键，后面的覆盖前面的。

由此有三点要注意：

- Nacos 排在环境变量之后，同一个键两处都写时 Nacos 赢。部署时用环境变量临时改的值会被 Nacos 盖住，所以一个键只在一处维护。
- 资源绑定（`db`、`cache`、`queue`）不是配置源。框架先读 `SERVICE_BINDING_ROOT` 目录，再从合成后的配置里读 `XiHan:Bindings:<名>`，同名时配置整个盖掉目录里的那一份。在 Nacos 里写 `XiHan:Bindings` 会盖掉 Kubernetes 挂进来的 Secret，不要这样做。
- 用户机密只在 Development 读，部署环境不受它影响。

框架这一侧的规则见[远程配置与密钥](https://framework.docs.xihanfun.com/configuration/remote)与[资源绑定](https://framework.docs.xihanfun.com/configuration/bindings)，ASP.NET Core 的缺省顺序见 [ASP.NET Core 中的配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)。

## 哪些配置改了立即生效

Nacos 上的文档一变，正挂着的长轮询立即应答，实例取回整份文档、替换这一层配置并触发 `IConfiguration` 的重载；两次轮询之间改的，下一个周期（最多约 30 秒）取到。值替换了，但应用里的某项设置会不会跟着变，取决于读它的代码是不是每次都重新读：

| 配置 | 改了之后 | 原因 |
| --- | --- | --- |
| `Logging:LogLevel:*` | 运行中生效。实测把 `Microsoft.AspNetCore` 从 `Warning` 改成 `Information`，不重启，请求日志随即出现 | ASP.NET Core 的日志筛选随配置重载 |
| `BasicApp:*` | 重启后生效。实测把 `BasicApp:Modules:Chat:Enabled` 从 `false` 改成 `true`，不重启时接口文档里没有聊天模块的操作，重启后才出现 | 宿主在启动时按它装配模块、映射端点，各能力包在装配时把选项读进单例 |
| `XiHan:*` | 重启后生效 | 框架在 `AddXiHan` 时读取选项，登记为单例 |
| `XiHan:Bindings:*`、`Kestrel` | 不放进 Nacos | 连接、密钥与监听地址属于部署，见上一节 |

多个实例各自监听、各自重载。要重启才生效的改动，发布后按[多实例集群](./cluster)滚动重启各实例；滚动期间新旧实例的取值不同，模块开关这类影响接口与菜单的改动放在低峰期做。

## 安全建议

- **密钥不进 Nacos**。Nacos 里的内容对有读权限的账号、控制台与历史版本都是明文。下面这些用环境变量、Service Binding 或 Kubernetes Secret 提供：`XiHan:Bindings:*`（连接串与口令）、`XiHan:Security:Jwt:Secret`、`XiHan:ObjectStorage:SignedUrls:Secret`、`BasicApp:Seed:SuperAdminPassword`、`BasicApp:Auth:OAuth:Providers` 各项的 `ClientSecret`、`BasicApp:Chat:Calls:TurnSecret`、`BasicApp:AI:Qdrant:ApiKey`。密钥的生成与保管见[部署前准备](./prerequisites)。
- **Nacos 账号本身也是密钥**：`XiHan__Configuration__Nacos__Password` 用环境变量给，不写进 `appsettings*.json` 与镜像。框架打印选项时把 `UserName` 与 `Password` 遮蔽成 `***`。
- **一定开鉴权**，8848 端口只开给应用所在的网络；跨机器访问用 `https`，`AllowInsecureHttp` 只在 Compose 内部网络、服务网格双向 TLS 这类另有保护的链路上打开。
- **最小权限**：应用账号只读；发布用的账号按人分配，不与应用共用；公共命名空间保持为空（应用账号对它有读权限）。
- 其余加固项见[安全加固](./security)。

## 故障时的行为

配置在日志系统之前构建，Nacos 相关的失败只写到**标准错误**，不进应用日志：容器里用 `docker logs` 看，systemd 下在 journal 里。

| 情形 | 结果 |
| --- | --- |
| 启动时连不上 Nacos（地址错、服务没起、超过 10 秒） | 标准错误一行 `Nacos: [CONFIGURATION_UNAVAILABLE_001] …`，随后 `FrameworkException` 让进程退出；`schema upgrade`、`seed` 等命令同样失败。实测如此 |
| 启动时该命名空间与分组下没有这个 Data ID | `CONFIGURATION_NOTFOUND_001`，启动失败。实测如此 |
| 文档不是合法的 JSON，或有重复的键 | `CONFIGURATION_VALIDATION_001`：启动时遇到即启动失败；运行中发布了坏文档，保留上一份，每个周期报告一次 |
| 运行中 Nacos 停了 | 继续用最后一份成功取到的配置，标准错误每个周期一条 `CONFIGURATION_UNAVAILABLE_001`；Nacos 恢复后自动接上。实测如此 |
| 应用账号缺公共命名空间的读权限 | 启动正常，之后每个周期一条 `Nacos listen failed with status 403`，改动不生效。实测如此 |
| 配了账号，地址却是非本机的 `http` | 启动时抛出 `ArgumentException: Nacos credentials would be sent in clear text to …`。实测如此 |

把 `RemoteConfigurationOptions.Optional` 设为 `true` 可以让 Nacos 不可用时照样启动，但那时应用用的是本地配置，与 Nacos 上的期望值不一致，而且不会有任何提示进入应用日志。建议保持缺省，让问题在启动时暴露。

## 进阶与大型项目

- **公共配置与应用配置分开**：多个应用共用的一部分（如日志级别）放一个公共 Data ID，在 `xihan-basicapp.json` 之前再调用一次 `AddXiHanNacos` 挂上它，后加入的覆盖先加入的。
- **Data ID 做成可配置**：接入代码里写定了 `xihan-basicapp.json`；同一个命名空间与分组下要跑多套 BasicApp 时，改成从某个配置键或环境变量读。这是你自己维护的代码，键名自定。
- **回滚**：Nacos 控制台保留每份配置的历史版本，可以直接回滚到某一版；回滚同样会触发各实例重载，要重启才生效的项照旧要重启。
- **Nacos 本身的高可用**：见上文[生产集群](#生产集群)。BasicApp 实例只在启动时强依赖 Nacos，所以 Nacos 集群维护期间不要同时重启应用实例。

## 常见问题

::: details 只在宿主加了包引用和配置节，为什么没有效果？
框架不会因为引用了包就把 Nacos 加成配置源，`NacosConfigurationFeature` 也只登记客户端、不加配置源。必须在 `BasicAppHost.Create` 里调用 `AddXiHanNacos`，见[接入 BasicApp](#接入-basicapp)。
:::

::: details 改了 Nacos 里的值，应用没有变化？
依次排查：这个键是不是要重启才生效（见[哪些配置改了立即生效](#哪些配置改了立即生效)）；标准错误里有没有 `listen failed with status 403`（应用账号缺公共命名空间的读权限）；`Tenant` 填的是不是命名空间 ID 而不是名称；`Group` 与发布时的分组是否一致；同一个键是不是在环境变量里也写了（Nacos 排在环境变量之后，此时以 Nacos 为准，反过来就不是这个原因）。
:::

::: details 启动报 Nacos credentials would be sent in clear text
配了账号，而 `ServerAddresses` 是非本机的 `http` 地址。改用 `https`；或在链路另有保护时把 `XiHan:Configuration:Nacos:AllowInsecureHttp` 设为 `true`。本机回环地址（`127.0.0.1`、`localhost`）不受这条限制。
:::

::: details 能用 Nacos 3.x 吗？
不能。BasicApp 当前使用的框架 Nacos 客户端只走 v1 接口，较新的 Nacos 3.x 不再提供这组接口（实测 `v3.3.1` 取配置答 404）。请用 Nacos 2.x。
:::

::: details 应用日志里为什么看不到 Nacos 的报错？
配置在日志系统建好之前加载，接入代码把失败写到标准错误。看容器或服务管理器收集的标准错误输出。
:::

## 延伸阅读

- [配置中心与服务发现](../concepts/config-center)：配置中心解决什么问题、怎么取舍
- [部署前准备](./prerequisites)：配置项、密钥与 Service Binding
- [配置参考](../configuration)：每个配置项的含义
- [Docker Compose 一体部署](./docker-compose)、[多实例集群](./cluster)、[安全加固](./security)
- 框架文档：[远程配置与密钥](https://framework.docs.xihanfun.com/configuration/remote)、[配置目录与热更新](https://framework.docs.xihanfun.com/configuration/config-directory)、[资源绑定](https://framework.docs.xihanfun.com/configuration/bindings)
- Nacos 官方：[Docker 快速开始](https://nacos.io/docs/v2.5/quickstart/quick-start-docker/)、[权限校验](https://nacos.io/docs/v2.5/guide/user/auth/)、[集群部署说明](https://nacos.io/docs/v2.5/guide/admin/cluster-mode-quick-start/)、[Open API 指南](https://nacos.io/docs/v2.5/guide/user/open-api/)
- [ASP.NET Core 中的配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)、[ASP.NET Core 中的日志记录](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/logging/)
