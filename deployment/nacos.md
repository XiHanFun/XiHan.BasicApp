来源：https://basicapp.docs.xihanfun.com/deployment/nacos

# 配置中心 Nacos

[Nacos](https://nacos.io/docs/v2.5/what-is-nacos/) 是一个开源的配置中心与服务注册中心。BasicApp 的宿主内置了 Nacos 配置源，缺省关闭：配了 Nacos 地址才接入，没配时宿主只读本地配置，与不带这项功能时完全一样。本页讲三件事：用 Docker 部署 Nacos 服务；在 BasicApp 里开启接入；开启后哪些配置能在运行中生效、Nacos 出故障时应用会怎样。配置中心本身的概念与取舍见[配置中心与服务发现](../concepts/config-center)。

## 需不需要配置中心

BasicApp 的配置几乎都在启动时读一次：`BasicApp:*` 由宿主与各能力包在装配时读进单例，`XiHan:*` 由框架在 `AddXiHan` 时读取，改了都要重启。能在运行中跟着 Nacos 变化的，是 ASP.NET Core 自己监听配置变化的部分，最常用的是日志级别 `Logging:LogLevel:*`（实测）。所以在 BasicApp 里，配置中心带来的主要是**集中管理**：多套环境、多个实例在一处维护配置，改动有历史可查、可回滚；而不是「改了立即生效」。运行中要调整的业务开关（如登录方式 `identity.login-methods`）本来就是系统参数，存在数据库里、在界面上改，见[系统设置](../backend/settings)。

| 场景 | 建议 |
| --- | --- |
| 单机或一套 Docker Compose | `appsettings.json` 加环境变量（`.env`）就够了，不需要 Nacos，见[部署前准备](./prerequisites) |
| Kubernetes | 不敏感的配置做成 ConfigMap，挂载后用环境变量 `XIHAN_CONFIG_PATH` 指向它（框架的[配置目录](https://framework.docs.xihanfun.com/configuration/config-directory)）；连接与密钥用 Secret 按 Service Binding 挂载。同样不需要 Nacos。注意宿主在 `AddXiHan` 时才加入配置目录，Nacos 连接、模块开关、Redis 与消息代理的连接、转发头与跨域读得比它早，不能放进 ConfigMap，见[配置目录读不到的项](../configuration#配置目录读不到的项) |
| 已经在用 Nacos，多套环境、多个实例要在一处管理配置 | 按本页开启 |
| 想在运行中改业务开关 | 用系统参数，不用配置中心 |

## 开启后的样子

<DeployNacosTopologyDiagram />

开启之后，每个实例启动时按「命名空间 → 分组 → Data ID」从 Nacos 取一份文档，叠在本地配置之上；取不到就启动失败。运行中，实例一直留意文档有没有变化：Nacos 2.x 上挂着一个长轮询请求，内容一变就应答；3.x 没有 HTTP 的监听接口，实例每 30 秒取一次比较。有变化就取回整份文档、替换这一层配置并触发重载。数据库连接串、各类密钥与 Nacos 自己的账号仍由环境变量或 Service Binding 提供，不放进 Nacos。

## 部署 Nacos 服务

### 选版本

框架的 Nacos 客户端不依赖 Nacos SDK，直接调 Nacos 的 HTTP 接口，2.x 与 3.x 都能连：

| 服务端 | 客户端调用的接口 | 改了配置多久到 |
| --- | --- | --- |
| 2.x | v1 配置接口：取配置 `/v1/cs/configs`、监听 `/v1/cs/configs/listener`、登录 `/v1/auth/login` | 长轮询，几秒内 |
| 3.x | v3 客户端接口：取配置 `/v3/client/cs/config`、登录 `/v3/auth/user/login` | 3.x 只经 gRPC 推送变化，没有 HTTP 的监听接口，每 30 秒取一次比较，最晚约 30 秒 |

客户端第一次连某个地址时自动探测它是哪一种（[连接选项](#连接选项)的 `ApiVersion` 缺省为 `Auto`），不用配置。本页以 `nacos/nacos-server:v2.5.5` 与 `v3.3.1` 实测通过，下文命令有差别的地方分两个版本给出。

客户端只用 8848 端口，HTTP 接口在上下文路径 `/nacos` 下。控制台在 2.x 也是 8848 端口的 `/nacos`，3.x 另开 8080 端口、在根路径。9848 等 gRPC 端口是给 Nacos 官方 SDK 与集群节点之间用的，BasicApp 用不到。

### 单机部署

单机模式用 Nacos 内置的嵌入式数据库存配置与账号，数据在容器的 `/home/nacos/data`，必须挂卷：

::: code-group

```bash [2.x]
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

```bash [3.x]
# 比 2.x 多映射控制台的 8080 端口
docker run -d --name nacos --restart unless-stopped \
  -p 127.0.0.1:8848:8848 -p 127.0.0.1:8080:8080 \
  -e MODE=standalone \
  -e NACOS_AUTH_ENABLE=true \
  -e NACOS_AUTH_TOKEN='<Base64 编码的随机密钥>' \
  -e NACOS_AUTH_IDENTITY_KEY='<自定义的键>' \
  -e NACOS_AUTH_IDENTITY_VALUE='<自定义的值>' \
  -e JVM_XMS=512m -e JVM_XMX=512m -e JVM_XMN=256m \
  -v nacos-data:/home/nacos/data \
  nacos/nacos-server:v3.3.1
```

:::

| 环境变量 | 作用 |
| --- | --- |
| `MODE=standalone` | 单机模式。镜像缺省是 `cluster`，不写会按集群启动 |
| `NACOS_AUTH_ENABLE=true` | 开鉴权。不开时，能连上 8848 的任何人都能读写全部配置 |
| `NACOS_AUTH_TOKEN` | 签发登录令牌的密钥：Base64 字符串，原文不少于 32 字节，可以用 `openssl rand -base64 48` 生成 |
| `NACOS_AUTH_IDENTITY_KEY` / `NACOS_AUTH_IDENTITY_VALUE` | 节点之间识别身份的键值，不能为空 |
| `JVM_XMS` / `JVM_XMX` / `JVM_XMN` | JVM 堆。镜像缺省 1g / 1g / 512m，机器小时调低 |

端口只绑本机（`127.0.0.1:8848`，3.x 的控制台 `127.0.0.1:8080`）：BasicApp 在同一台机器上原生运行时用 `http://127.0.0.1:8848` 访问（回环地址，带账号走 `http` 也允许）；在同一个 Docker 网络里则用服务名访问，见下文的 Compose 写法；控制台经 SSH 隧道或内网打开，不对公网开放。

起来之后先等就绪，再给管理员 `nacos` 设密码。全新的数据卷里管理员没有预设密码，这一步只能做一次：

::: code-group

```bash [2.x]
curl -fsS http://127.0.0.1:8848/nacos/v1/console/health/readiness
curl -X POST http://127.0.0.1:8848/nacos/v1/auth/users/admin --data-urlencode 'password=<管理员密码>'
```

```bash [3.x]
# 没就绪时也答 HTTP 200，应答里的 code 为 0 才是就绪
curl -sS http://127.0.0.1:8848/nacos/v3/admin/core/state/readiness
curl -X POST http://127.0.0.1:8848/nacos/v3/auth/user/admin --data-urlencode 'password=<管理员密码>'
```

:::

之后用 `nacos` 和这个密码登录控制台：2.x 是 `http://127.0.0.1:8848/nacos`，3.x 是 `http://127.0.0.1:8080`。鉴权的完整说明见 Nacos 官方的[权限校验](https://nacos.io/docs/v2.5/guide/user/auth/)。

::: tip 数据卷要备份
卷 `nacos-data` 里是全部配置、历史版本与账号。删掉卷就全没了；把它和数据库一起纳入[备份](./backup)。
:::

### 加进 Docker Compose

用[一体部署](./docker-compose)时，可以另写一个覆盖文件 `docker-compose.nacos.yml`，与仓库里的 `docker-compose.yml` 一起使用。`init`（执行 `schema upgrade` 与 `seed`）和 `backend` 都经同一个宿主启动，都要读 Nacos，所以两者都等 Nacos 就绪再启动：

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

用 3.x 时把镜像换成 `nacos/nacos-server:v3.3.1`，健康检查改看应答里的 `code`（3.x 没就绪时也答 HTTP 200），要用控制台再映射 `127.0.0.1:8080:8080`：

```yaml
    healthcheck:
      test: ["CMD-SHELL", "curl -fsS http://localhost:8848/nacos/v3/admin/core/state/readiness | grep -q '\"code\":0'"]
```

`.env` 里补上 `NACOS_AUTH_TOKEN`、`NACOS_AUTH_IDENTITY_KEY`、`NACOS_AUTH_IDENTITY_VALUE` 与应用账号的 `NACOS_APP_PASSWORD`。第一次启动时先只起 Nacos，设好管理员密码、建好命名空间与账号、发布配置（见下一节），再起全部服务：

```bash
docker compose -f docker-compose.yml -f docker-compose.nacos.yml up -d nacos
# 设管理员密码、建命名空间与账号、发布配置
docker compose -f docker-compose.yml -f docker-compose.nacos.yml up -d --build
```

只用 `docker-compose.yml` 时不起 Nacos，后端也不接入。

### 生产集群

单机 Nacos 是单点：它停了，新实例起不来（已经在跑的实例不受影响，见[故障时的行为](#故障时的行为)）。生产环境按 Nacos 官方的[集群部署说明](https://nacos.io/docs/v2.5/guide/admin/cluster-mode-quick-start/)部署三个以上节点并改用外部 MySQL，各节点的 `NACOS_AUTH_TOKEN` 与身份键值保持一致。BasicApp 这边把各节点或前面的负载均衡地址写进 `ServerAddresses`（逗号分隔），客户端按顺序尝试，连不上或单次请求超时（`RequestTimeoutSeconds`）才换下一个。首次加载另有 10 秒的总时限，各地址的尝试共用它：缺省设置下第一个节点不回应，等满 10 秒的单次超时就到了总时限，轮不到第二个，启动失败。要让后面的节点兜底，把 `RequestTimeoutSeconds` 调小，让前面各节点的超时之和小于 10 秒；自动探测接口版本时，每个节点第一次连还多一次探测请求，见[故障时的行为](#故障时的行为)。

## 规划命名空间、分组与 Data ID

Nacos 用三级定位一份配置，与 BasicApp 的对应关系如下：

| Nacos | BasicApp 里的写法 | 建议 |
| --- | --- | --- |
| 命名空间 | `XiHan:Configuration:Nacos:Tenant`，填命名空间 **ID**，不是名称；留空是公共命名空间 | 一个环境一个：`basicapp-dev`、`basicapp-test`、`basicapp-prod` |
| 分组 | `XiHan:Configuration:Nacos:Group`，缺省 `DEFAULT_GROUP` | 一个系统一个，如 `XIHAN_BASICAPP` |
| Data ID | 宿主写定，随格式取：`Json` 是 `xihan-basicapp.json`，`Properties` 是 `xihan-basicapp.properties` | 一个应用一份 |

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

读法与 `appsettings.json` 相同：嵌套对象展平成 `A:B`，数组按下标展平成 `A:0`、`A:1`，与本地同名数组按下标合并；空对象与空数组不产生键。键不区分大小写，同一个键在文档里出现两次（含只差大小写）时整份文档不合法，一个也不取。也可以用 properties 格式（每行 `BasicApp.ApiDocs.Enabled=false`），这时把 `XiHan:Configuration:Nacos:Format` 设为 `Properties`，Data ID 随之换成 `xihan-basicapp.properties`。

### 账号与权限

管理员账号只给运维发布配置用；应用另建一个只读账号。应用账号要两条读权限：

- 目标命名空间：资源 `basicapp-prod:*:*`，读取配置要用；
- 公共命名空间：资源 `:*:*`，只有 2.x 要。2.x 的监听请求不带命名空间参数，Nacos 按公共命名空间鉴权。少了这条，启动时照常读到配置，但监听每次都被 403 拒绝，之后在 Nacos 上的改动不会生效（本页实测）。所以公共命名空间里不要放配置。3.x 每次都带着命名空间取配置，应用账号只有目标命名空间的读权限即可（本页实测）。

下面用 Open API 建命名空间、应用账号与权限，并发布配置（也可以在控制台里点）：

::: code-group

```bash [2.x]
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

```bash [3.x]
N=http://127.0.0.1:8848/nacos
TOKEN=$(curl -s -X POST $N/v3/auth/user/login -d username=nacos --data-urlencode 'password=<管理员密码>' | sed -E 's/.*"accessToken":"([^"]+)".*/\1/')
H="Authorization: Bearer $TOKEN"

curl -X POST -H "$H" $N/v3/admin/core/namespace -d namespaceId=basicapp-prod -d namespaceName=basicapp-prod -d namespaceDesc=BasicApp
curl -X POST -H "$H" $N/v3/auth/user -d username=basicapp --data-urlencode 'password=<应用账号密码>'
curl -X POST -H "$H" $N/v3/auth/role -d role=basicapp-reader -d username=basicapp
curl -X POST -H "$H" $N/v3/auth/permission -d role=basicapp-reader --data-urlencode 'resource=basicapp-prod:*:*' -d action=r

# 发布：内容取自本地文件 xihan-basicapp.json
curl -X POST -H "$H" $N/v3/admin/cs/config -d dataId=xihan-basicapp.json -d groupName=XIHAN_BASICAPP \
  -d namespaceId=basicapp-prod -d type=json --data-urlencode content@xihan-basicapp.json
```

:::

2.x 各接口的参数见 Nacos 官方的 [Open API 指南](https://nacos.io/docs/v2.5/guide/user/open-api/)；3.x 把参数名 `group`、`tenant` 换成了 `groupName`、`namespaceId`。

## 在 BasicApp 里开启

开启只要提供连接设置，不改代码。Nacos 地址给出即开启，地址可以来自配置节 `XiHan:Configuration:Nacos:ServerAddresses`，也可以来自资源绑定 `nacos`；两处都没有（或只有空白）就不接入。账号密码是密钥，部署时用环境变量给：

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

```bash [资源绑定]
# 与 db、cache 同样的写法：值是地址，username / password 属性是账号
XiHan__Bindings__nacos__type=configuration:remote
XiHan__Bindings__nacos__value=https://nacos.example.com
XiHan__Bindings__nacos__username=basicapp
XiHan__Bindings__nacos__password=<应用账号密码>
# 分组、命名空间与其余选项仍写在 XiHan:Configuration:Nacos 节
XiHan__Configuration__Nacos__Tenant=basicapp-prod
XiHan__Configuration__Nacos__Group=XIHAN_BASICAPP
```

:::

`appsettings.json` 里这一节缺省是注释掉的。宿主在 `BasicAppHost.Create` 里加入 Nacos 配置源，位置在读可选模块开关、选 Provider 与 `AddXiHan` 之前，所以 Nacos 文档里的模块开关与框架节在启动时就生效（集成测试 `HostConfigurationCenterTests` 用 Nacos 文档关掉聊天模块，聊天接口随之答 404）。接入逻辑在 `backend/src/XiHan.BasicApp.Host/HostConfigurationCenter.cs`。

验证接入是否生效，可以在 Nacos 的文档里临时写 `"BasicApp": { "ApiDocs": { "Enabled": true } }`：Production 环境缺省不映射接口文档，`/openapi.json` 答 404；读到 Nacos 之后答 200。看完记得改回去。Nacos 服务端的 `/home/nacos/logs/config-client-request.log` 也会记下每次取配置的请求。

### 连接选项

`XiHan:Configuration:Nacos` 节的读法与框架的 `NacosOptions.FromConfiguration` 相同：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `ServerAddresses` | 无 | 绝对的 `http` / `https` 地址，逗号或分号分隔，按顺序尝试。地址里的路径是 Nacos 的上下文路径，不写时用 `/nacos`，`http://host:8848` 与 `http://host:8848/nacos` 等价。绑定 `nacos` 的值优先；两处都没有即不开启 |
| `Group` | `DEFAULT_GROUP` | 分组 |
| `Tenant` | 空（公共命名空间） | 命名空间 ID |
| `UserName` / `Password` | 无 | 两个都给出时先登录取令牌，到期前一分钟续期；令牌放在 `Authorization` 请求头里。绑定 `nacos` 的 `username` / `password` 属性各自优先 |
| `AllowInsecureHttp` | `false` | 配了账号时，非本机的 `http` 地址会让启动失败（口令与令牌是明文）；链路另有保护时才设为 `true` |
| `Format` | `Json` | `Json` 或 `Properties`，Data ID 随之取 `xihan-basicapp.json` 或 `xihan-basicapp.properties` |
| `ApiVersion` | `Auto` | 调用的接口版本。`Auto` 第一次连某个地址时探测：2.x 走 `V1`，3.x 走 `V3`，结果按地址记住，服务端换了大版本要重启应用。地址经网关只放行部分路径、探测不出时，写死 `V1`（2.x）或 `V3`（3.x） |
| `LongPollTimeoutSeconds` | `30` | 长轮询的等待窗口，只对 2.x 起作用 |
| `RequestTimeoutSeconds` | `10` | 取配置与登录的单次超时 |

`Format`、`ApiVersion`、两个超时与 `AllowInsecureHttp` 写了值就必须合法，写错启动即失败。下面几项由宿主固定，不经配置调整：

| 项 | 取值 | 说明 |
| --- | --- | --- |
| Data ID | `xihan-basicapp.json` / `xihan-basicapp.properties` | 随 `Format` |
| 挂载位置 | 配置根 | 文档与 `appsettings.json` 同结构，不加前缀 |
| 轮询周期 | 30 秒 | 2.x 每次轮询带着已知版本发长轮询；3.x 每次取一次文档，与已知版本比较 |
| 首次加载超时 | 10 秒 | 首次加载的总时限，各地址的尝试共用。到时没取到即启动失败，Nacos 接受连接却一直不回应也一样，见[故障时的行为](#故障时的行为) |
| 首次加载失败 | 启动失败 | 不提供「Nacos 不可用也照样启动」的开关 |
| 失败报告 | 标准错误 | 加载与轮询失败的唯一报告渠道，见[故障时的行为](#故障时的行为) |

`ConfigurationSchema.json` 里登记了这一节与绑定 `nacos`，编辑 `appsettings*.json` 时有提示与校验。

## 配置的加载顺序

<DeployConfigSourcesDiagram />

宿主的配置来源从低到高是：`DOTNET_` / `ASPNETCORE_` 前缀的主机环境变量 → `appsettings.json` → `appsettings.{环境}.json` → `XIHAN_CONFIG_PATH` 目录里的 JSON 文件（框架在 `AddXiHan` 时插在 appsettings 之后，没设这个变量就没有）→ 用户机密（只在 Development）→ 环境变量 → 命令行参数 → Nacos（配了才有）。同一个键，后面的覆盖前面的。

由此有四点要注意：

- Nacos 在 `AddXiHan` 之前加入，而 `XIHAN_CONFIG_PATH` 目录到 `AddXiHan` 时才加入。`XiHan:Configuration:Nacos` 写在配置目录（ConfigMap）里不会接入，要用 `appsettings*.json`、环境变量或绑定 `nacos` 提供，见[配置目录读不到的项](../configuration#配置目录读不到的项)。
- Nacos 排在环境变量之后，同一个键两处都写时 Nacos 赢。部署时用环境变量临时改的值会被 Nacos 盖住，所以一个键只在一处维护。
- 资源绑定（`db`、`cache`、`queue`）不是配置源。框架先读 `SERVICE_BINDING_ROOT` 目录，再从合成后的配置里读 `XiHan:Bindings:<名>`，同名时配置整个盖掉目录里的那一份。在 Nacos 里写 `XiHan:Bindings` 会盖掉 Kubernetes 挂进来的 Secret，不要这样做。绑定 `nacos` 本身在加入 Nacos 之前就读完了，写进 Nacos 也不起作用。
- 用户机密只在 Development 读，部署环境不受它影响。

框架这一侧的规则见[远程配置与密钥](https://framework.docs.xihanfun.com/configuration/remote)与[资源绑定](https://framework.docs.xihanfun.com/configuration/bindings)，ASP.NET Core 的缺省顺序见 [ASP.NET Core 中的配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)。

## 哪些配置改了立即生效

Nacos 2.x 上的文档一变，正挂着的长轮询立即应答，实例取回整份文档、替换这一层配置并触发 `IConfiguration` 的重载；两次轮询之间改的，下一个周期（最多约 30 秒）取到。3.x 没有长轮询，实例每 30 秒取一次比较，改动最晚约 30 秒取到。值替换了，但应用里的某项设置会不会跟着变，取决于读它的代码是不是每次都重新读：

| 配置 | 改了之后 | 原因 |
| --- | --- | --- |
| `Logging:LogLevel:*` | 运行中生效。在 2.x 上实测把 `Microsoft.AspNetCore` 从 `Warning` 改成 `Information`，不重启，十几秒后请求日志出现 | ASP.NET Core 的日志筛选随配置重载 |
| `BasicApp:*` | 重启后生效。实测把 `BasicApp:Modules:Chat:Enabled` 从 `false` 改成 `true`，不重启时接口文档里没有聊天模块的操作，重启后才出现 | 宿主在启动时按它装配模块、映射端点，各能力包在装配时把选项读进单例 |
| `XiHan:*` | 重启后生效 | 框架在 `AddXiHan` 时读取选项，登记为单例 |
| `XiHan:Bindings:*`、`XiHan:Configuration:Nacos`、`Kestrel` | 不放进 Nacos | 连接、密钥、Nacos 自己的连接设置与监听地址属于部署，见上一节 |

多个实例各自监听、各自重载。要重启才生效的改动，发布后按[多实例集群](./cluster)滚动重启各实例；滚动期间新旧实例的取值不同，模块开关这类影响接口与菜单的改动放在低峰期做。

## 安全建议

- **密钥不进 Nacos**。Nacos 里的内容对有读权限的账号、控制台与历史版本都是明文。下面这些用环境变量、Service Binding 或 Kubernetes Secret 提供：`XiHan:Bindings:*`（连接串与口令）、`XiHan:Security:Jwt:Secret`、`XiHan:ObjectStorage:SignedUrls:Secret`、`BasicApp:Seed:SuperAdminPassword`、`BasicApp:Auth:OAuth:Providers` 各项的 `ClientSecret`、`BasicApp:Chat:Calls:TurnSecret`、`BasicApp:AI:Qdrant:ApiKey`。密钥的生成与保管见[部署前准备](./prerequisites)。
- **Nacos 账号本身也是密钥**：`XiHan__Configuration__Nacos__Password` 用环境变量给，不写进 `appsettings*.json` 与镜像。框架打印选项时把 `UserName` 与 `Password` 遮蔽成 `***`。
- **一定开鉴权**，8848 端口只开给应用所在的网络；跨机器访问用 `https`，`AllowInsecureHttp` 只在 Compose 内部网络、服务网格双向 TLS 这类另有保护的链路上打开。
- **最小权限**：应用账号只读；发布用的账号按人分配，不与应用共用；公共命名空间保持为空（2.x 上应用账号对它有读权限）。
- 其余加固项见[安全加固](./security)。

## 故障时的行为

配置在日志系统之前构建，Nacos 相关的失败只写到**标准错误**，不进应用日志：容器里用 `docker logs` 看，systemd 下在 journal 里。

| 情形 | 结果 |
| --- | --- |
| 启动时连不上 Nacos（地址写错、服务没起、端口没开） | 标准错误一行 `Nacos: [CONFIGURATION_UNAVAILABLE_001] …`，随后 `FrameworkException` 让进程退出；`schema upgrade`、`seed` 等命令同样失败。实测如此，集成测试也覆盖了 |
| 启动时 Nacos 接受连接却一直不回应（进程卡住、中间设备吞掉了响应） | 首次加载的 10 秒总时限到期，标准错误一行 `Nacos: [CONFIGURATION_UNAVAILABLE_001] … reason=load timeout`，启动失败。配了多个地址时，前面的地址要等满 `RequestTimeoutSeconds` 才换下一个：缺省的 10 秒轮不到第二个；设成 3 时，3 秒后换到第二个。实测如此 |
| 地址经网关只放行部分路径，或把未知路径都答成首页 | 探测不出接口版本，`CONFIGURATION_UNAVAILABLE_001`，原因是 `Could not tell the Nacos API version at …`，启动失败。把 `ApiVersion` 写死成 `V1`（2.x）或 `V3`（3.x）。实测如此 |
| 启动时该命名空间与分组下没有这个 Data ID | `CONFIGURATION_NOTFOUND_001`，启动失败。实测如此 |
| 文档不是合法的 JSON，或有重复的键 | `CONFIGURATION_VALIDATION_001`：启动时遇到即启动失败；运行中发布了坏文档，保留上一份，每个周期报告一次 |
| 运行中 Nacos 停了 | 继续用最后一份成功取到的配置，标准错误每个周期一条 `CONFIGURATION_UNAVAILABLE_001`；Nacos 恢复后自动接上。实测如此 |
| 2.x 上应用账号缺公共命名空间的读权限 | 启动正常，之后每个周期一条 `Nacos listen failed with status 403`，改动不生效。实测如此 |
| 配了账号，地址却是非本机的 `http` | 启动时抛出 `ArgumentException: Nacos credentials would be sent in clear text to …`。实测如此 |

宿主不提供「Nacos 不可用也照样启动」的开关：那样应用会带着本地配置运行，与 Nacos 上的期望值不一致，而且应用日志里没有任何提示。问题在启动时暴露，比带着错误的配置跑起来更容易处理。

## 进阶与大型项目

- **一个命名空间与分组下只放一套 BasicApp**：Data ID 由宿主写定，同一个环境要跑多套 BasicApp 时，用不同的分组（或命名空间）把它们分开。
- **公共配置与应用配置分开**：宿主只挂一份文档。多个应用要共用一部分配置（如日志级别）时，属于二次开发：在 `HostConfigurationCenter.AddNacos` 里于应用文档之前再调用一次 `AddXiHanNacos` 挂上公共 Data ID，后加入的覆盖先加入的。
- **回滚**：Nacos 控制台保留每份配置的历史版本，可以直接回滚到某一版；回滚同样会触发各实例重载，要重启才生效的项照旧要重启。
- **Nacos 本身的高可用**：见上文[生产集群](#生产集群)。BasicApp 实例只在启动时强依赖 Nacos，所以 Nacos 集群维护期间不要同时重启应用实例。

## 常见问题

::: details 怎么确认应用读到了 Nacos？
看 `XiHan:Configuration:Nacos:ServerAddresses`（或绑定 `nacos` 的值）是否真的传进了进程：环境变量里的分节用双下划线，写成单下划线或冒号不会生效。然后用上文[在 BasicApp 里开启](#在-basicapp-里开启)最后的办法，临时在 Nacos 里打开接口文档，看 `/openapi.json` 是否从 404 变成 200。
:::

::: details 改了 Nacos 里的值，应用没有变化？
依次排查：这个键是不是要重启才生效（见[哪些配置改了立即生效](#哪些配置改了立即生效)）；3.x 上是不是还没到 30 秒的轮询周期；标准错误里有没有 `listen failed with status 403`（2.x 上应用账号缺公共命名空间的读权限）；`Tenant` 填的是不是命名空间 ID 而不是名称；`Group` 与发布时的分组是否一致；发布的 Data ID 与 `Format` 是否对应；同一个键是不是在环境变量里也写了（Nacos 排在环境变量之后，此时以 Nacos 为准，反过来就不是这个原因）。
:::

::: details 启动报 Nacos credentials would be sent in clear text
配了账号，而 `ServerAddresses` 是非本机的 `http` 地址。改用 `https`；或在链路另有保护时把 `XiHan:Configuration:Nacos:AllowInsecureHttp` 设为 `true`。本机回环地址（`127.0.0.1`、`localhost`）不受这条限制。
:::

::: details 用 Nacos 2.x 还是 3.x？
都能连，客户端自动探测，不用配置。差别在改动多久到：2.x 有长轮询，几秒内；3.x 没有 HTTP 的监听接口，最晚约 30 秒。部署命令的差别见[部署 Nacos 服务](#部署-nacos-服务)，已经在用的照用即可。从 2.x 升到 3.x 后滚动重启应用实例，让它们重新探测接口版本。
:::

::: details 启动报 Could not tell the Nacos API version
地址上的探测请求既没答 404（2.x），也没答 3.x 的应答格式，常见于网关只放行了部分路径，或地址指到了 3.x 的控制台端口 8080。先确认地址是 8848 端口、上下文路径写对了，再把 `XiHan:Configuration:Nacos:ApiVersion` 写死成 `V1`（2.x）或 `V3`（3.x）。
:::

::: details 应用日志里为什么看不到 Nacos 的报错？
配置在日志系统建好之前加载，宿主把失败写到标准错误。看容器或服务管理器收集的标准错误输出。
:::

## 延伸阅读

- [配置中心与服务发现](../concepts/config-center)：配置中心解决什么问题、怎么取舍
- [部署前准备](./prerequisites)：配置项、密钥与 Service Binding
- [配置参考](../configuration#xihan-configuration-nacos)：这一节每个键的含义
- [Docker Compose 一体部署](./docker-compose)、[多实例集群](./cluster)、[安全加固](./security)
- 框架文档：[远程配置与密钥](https://framework.docs.xihanfun.com/configuration/remote)、[配置目录与热更新](https://framework.docs.xihanfun.com/configuration/config-directory)、[资源绑定](https://framework.docs.xihanfun.com/configuration/bindings)
- Nacos 官方：[Docker 快速开始](https://nacos.io/docs/v2.5/quickstart/quick-start-docker/)、[权限校验](https://nacos.io/docs/v2.5/guide/user/auth/)、[集群部署说明](https://nacos.io/docs/v2.5/guide/admin/cluster-mode-quick-start/)、[Open API 指南](https://nacos.io/docs/v2.5/guide/user/open-api/)
- [ASP.NET Core 中的配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)、[ASP.NET Core 中的日志记录](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/logging/)
