来源：https://basicapp.docs.xihanfun.com/concepts/config-center

# 配置中心与服务发现

同一份程序要跑在开发、测试、生产等多套环境里，连接串、密钥、开关各不相同；实例多了以后，还要考虑配置怎么统一下发、改了能不能不重启。本页讲配置的分层、热更新、配置中心与服务注册发现，以及本应用的配置从哪里来、哪些能在运行中改、为什么不需要服务发现。

## 是什么

### 配置分层

配置按「多久变一次、谁来改、是否机密」分层存放，后一层覆盖前一层：

| 层 | 放什么 | 谁来改 | 例子 |
| --- | --- | --- | --- |
| 配置文件（随代码入库） | 常用配置项与缺省值、按环境的差异 | 开发者，随版本发布 | `appsettings.json`、`appsettings.Production.json` |
| 环境变量 | 部署相关的值：地址、端口、开关 | 运维，随部署变 | `XiHan__Bindings__db__value` |
| Secret 与服务绑定 | 密码、密钥、连接信息 | 平台或密钥管理系统注入，不落进代码库 | Kubernetes 的 [Secret](https://kubernetes.io/zh-cn/docs/concepts/configuration/secret/)、[Service Binding](https://servicebinding.io) 目录 |
| 配置中心 | 多个服务、多套环境共用或需要集中维护的配置 | 运维或业务方在控制台上改，有版本与审计 | 远程配置服务 |

[十二要素应用](https://12factor.net/zh_cn/config)主张把随部署变化的配置放进环境变量，与代码严格分开。云原生平台在此基础上用 [ConfigMap](https://kubernetes.io/zh-cn/docs/concepts/configuration/configmap/) 与 Secret 管理配置文件和密钥，并以文件或环境变量的形式交给容器。[Service Binding 规范](https://servicebinding.io/spec/core/1.1.0/)约定了把数据库、缓存等后端服务的连接信息以目录形式挂进容器的格式。

### 热更新

- 配置源能感知变化（监听文件、配置中心长轮询或推送）只是第一步。应用代码还要每次使用时重新读取，或者订阅变化，新值才会生效。.NET 里前者对应 `IOptions`（启动时读一次），后者对应 `IOptionsMonitor`（见[选项模式](https://learn.microsoft.com/zh-cn/dotnet/core/extensions/options)）。
- 适合热更新的是开关、阈值、日志级别这类「换个值就行」的配置。连接串、监听端口、装配了哪些模块，牵涉到已经创建好的对象与连接，通常改了就要重启。
- 热更新的风险是一个错误的值同时推到所有实例。所以配置变更也需要校验、灰度与回滚，与代码发布一样对待。

### 配置中心

配置中心是集中存储配置的服务（见[外部配置存储模式](https://learn.microsoft.com/zh-cn/azure/architecture/patterns/external-configuration-store)）。应用启动时从它拉取配置，运行中订阅变化。它提供：

- 多个服务、多套环境的配置在一处维护，按命名空间、分组区分；
- 修改历史、回滚、权限与审计；
- 变更推送到运行中的实例，配合应用侧的热更新。

### 服务注册与发现

在微服务架构里，服务实例会动态增减，地址不固定。[服务发现](https://zh.wikipedia.org/wiki/服务发现)解决「调用方怎么知道现在有哪些实例可以调」：

- **注册**：实例启动时向注册中心登记自己的地址，定期发心跳，下线或失联时被摘除。
- **发现**：调用方向注册中心查询或订阅实例列表，自己挑一个调用（客户端发现）；或者统一经负载均衡、DNS 转发（服务端发现）。

Kubernetes 的 [Service](https://kubernetes.io/zh-cn/docs/concepts/services-networking/service/) 与集群内 DNS 本身就是一种服务端发现。部署在 Kubernetes 里的服务，多数不需要再单独引入注册中心。

## 解决什么问题

- 同一个镜像在不同环境用不同配置，不必为每套环境单独构建。
- 密钥不进代码库，由部署平台或密钥管理系统注入。
- 多环境、多实例的配置集中管理，改动有记录、可回滚。
- 运行中调整开关与阈值，不必重启。
- 在实例动态变化的拓扑里找到可用的服务地址。

## 优缺点

| | 优点 | 缺点 |
| --- | --- | --- |
| 配置文件 + 环境变量 | 简单、平台通用、不依赖额外服务 | 实例与环境多了以后分散在各处，改动难追溯；改了要重启 |
| 配置中心 | 集中维护、有版本与审计、可推送变更 | 多一个要高可用的组件，它不可用时新实例可能起不来；配置错误会一次推到所有实例 |
| 服务注册与发现 | 实例可以随时增减，调用方自动感知 | 只在服务多、拓扑动态时才划算；客户端发现还要每种语言都接入注册中心 |

## 适用场景

- 单体或少数几个服务、环境不多：配置文件 + 环境变量 + 平台的 Secret 就够了，不需要配置中心与服务发现。
- 服务多、环境多，或者有很多运行期要调的开关：引入配置中心。
- 服务实例动态变化，又不在 Kubernetes 这类自带服务发现的平台上：引入注册中心。

## 怎么取舍

- **小型项目**：缺省值写在入库的配置文件里，按环境的值与密钥用环境变量或不入库的 `.env` 文件提供。运行中要改的业务开关放进数据库，在管理界面上改。不引入配置中心与注册中心。
- **大型项目**：配置用平台的 ConfigMap，密钥用 Secret 或外部密钥服务；服务多、环境多时引入配置中心，并把配置变更纳入评审与灰度；服务发现优先用平台自带的 Service 与 DNS；区分哪些配置真的需要热更新，其余仍按「改了滚动重启」处理。

## 本应用怎么落地

<ConceptConfigLayersDiagram />

### 配置来源与优先级

后端宿主是标准的 ASP.NET Core 应用（见 [ASP.NET Core 中的配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)）。宿主按下面的顺序读取配置，同一个键以后读到的为准：

1. `appsettings.json`：常用配置项、注释与缺省值，所有环境共用；全部的键见[配置参考](../configuration)。
2. `appsettings.{环境}.json`：本机开发是 `appsettings.Development.json`；正式环境可以放一个不入库的 `appsettings.Production.json`。
3. 配置目录：环境变量 `XIHAN_CONFIG_PATH` 指向的目录（如 ConfigMap 的挂载点）里的 JSON 文件，由框架在 `AddXiHan` 时加入；没设即没有这一层。宿主有几项读得比它早（Nacos 连接、模块开关、Redis 与消息代理、转发头与跨域等），写在这一层不起作用，见[配置目录读不到的项](../configuration#配置目录读不到的项)。
4. 用户机密：只在 Development 读取，本机的密钥可以放这里。
5. 环境变量：容器与服务器部署的主要方式，节之间用双下划线，如 `XiHan__Security__Jwt__Secret`。
6. 命令行参数：`--键=值`。

配置分框架节 `XiHan:*` 与应用节 `BasicApp:*`。`XiHan:Security:Jwt:Secret` 与 `XiHan:ObjectStorage:SignedUrls:Secret` 这类密钥不写进文件，用环境变量或用户机密提供，缺失或太短时启动即失败。各项的键、缺省值与写法见[配置参考](/configuration)。

### 服务绑定

数据库、Redis、消息代理的连接写在服务绑定 `XiHan:Bindings:db`、`cache`、`queue` 下（类型、提供方与连接值）。其中 `db` 是启动的硬要求；`cache` 与 `queue` 配了才装 Redis 与消息代理，不配就用进程内实现。

绑定还可以来自环境变量 `SERVICE_BINDING_ROOT` 指向的目录，即 Kubernetes Service Binding 的挂载格式，每个绑定一个子目录。配置里有同名绑定时以配置为准，目录里的那份整个不读。

### 多数配置在启动时读一次

宿主与各能力包在启动装配时就把选项读进单例，框架节也在装配时读取，所以改了 `appsettings`、环境变量或配置目录，都要**重启实例**才生效（多实例时逐个滚动重启）。能在运行中跟着配置源变化的，是 ASP.NET Core 自己监听变化的部分，最常用的是日志级别 `Logging:LogLevel:*`。

### 运行中要改的放在系统设置里

运营要在运行中调整的业务参数不放配置文件，而是存在平台库里，在管理界面上修改：

- **系统参数**：如登录方式 `identity.login-methods`，敏感的值加密保存；
- **字典**与**业务编号规则**。

租户可以有自己的值，读取时先看租户自己的，再看平台的。读取经共享缓存，写入即让缓存失效，改了马上生效。多实例时要配 Redis，否则别的实例要等本地缓存过期才读到新值。见[系统设置](/backend/settings)。

所以判断一个值放在哪里：部署时定下、改了可以重启的，放配置；运营在运行中要改、或者要按租户区分的，放系统设置。

### 配置中心是可选接入

宿主缺省只读上面这些本地来源。它内置了 Nacos 配置源（只读取配置、感知变化后重载，不做服务注册），缺省关闭：配了 Nacos 地址才接入，叠在全部本地来源之上，不改代码。因为多数选项启动时只读一次，在本应用里配置中心带来的主要是集中管理与修改记录，而不是即改即生效。开启方法、能在运行中生效的范围与故障时的表现，见[配置中心 Nacos](/deployment/nacos)。

### 不需要服务发现

本应用是单体式部署：

- 所有能力包都在同一个后端进程里，彼此经接口直接调用，不走网络；
- 多个实例是同一个镜像的副本，彼此不互相调用，只共享数据库、缓存与消息代理；
- 前端经反向代理按固定地址访问后端，多实例由负载均衡或 Kubernetes 的 Service 分发；
- 进程外插件由宿主按插件包里的入口在本机拉起，也不经过注册中心。

因此不需要服务注册与发现。多实例部署要补的是共享状态，见[集群与水平扩展](./cluster)。

### 详细说明

- [配置参考](/configuration) · [系统设置](/backend/settings) · [配置中心 Nacos](/deployment/nacos) · [部署前准备](/deployment/prerequisites)
- 容器里怎么传配置见[容器与编排](./containers)

## 延伸阅读

- [十二要素应用：配置](https://12factor.net/zh_cn/config)
- Microsoft Learn：[ASP.NET Core 中的配置](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/configuration/)、[.NET 中的配置](https://learn.microsoft.com/zh-cn/dotnet/core/extensions/configuration)、[选项模式](https://learn.microsoft.com/zh-cn/dotnet/core/extensions/options)、[开发中安全存储应用机密](https://learn.microsoft.com/zh-cn/aspnet/core/security/app-secrets)、[外部配置存储模式](https://learn.microsoft.com/zh-cn/azure/architecture/patterns/external-configuration-store)
- Kubernetes：[ConfigMap](https://kubernetes.io/zh-cn/docs/concepts/configuration/configmap/)、[Secret](https://kubernetes.io/zh-cn/docs/concepts/configuration/secret/)、[Service](https://kubernetes.io/zh-cn/docs/concepts/services-networking/service/)（kubernetes.io）
- [Service Binding 规范](https://servicebinding.io/spec/core/1.1.0/)（servicebinding.io）
- [服务发现](https://zh.wikipedia.org/wiki/服务发现)（维基百科）
