来源：https://basicapp.docs.xihanfun.com/backend/introduction

# 架构总览

BasicApp 后端是一个按业务域拆成能力包的 .NET 10 单体应用：每个包用一个 `Feature` 类显式登记自己的一切，宿主 `XiHan.BasicApp.Host` 把它们装到一起，所有业务都以「操作」的形式经同一条内核管道执行。本页讲清这套结构是什么、为什么这样分、一次调用怎么走，以及宿主怎样装配，适合开始阅读或修改后端代码之前先看一遍。

解决方案是 `backend/XiHan.BasicApp.slnx`：`src/` 下是 `Contracts`、各能力包与宿主，`test/` 下是架构测试与集成测试两个工程，全部建立在 XiHan.Framework 之上。框架本身的内核、特性、管道等通用概念见框架站的[核心概念](https://framework.docs.xihanfun.com/getting-started/concepts)，本页只讲 BasicApp 怎么用它们。

## 设计思路

### 三个基本单位

| 单位 | 是什么 | 在代码里 |
| --- | --- | --- |
| 能力包 | 一个业务域的全部代码：实体、操作、查询、种子、后台作业、消息处理器、多语言文案 | 一个类库工程，如 `XiHan.BasicApp.Settings` |
| `Feature` | 包的入口：一份手写清单（提供什么能力、依赖什么能力），加一个 `Configure` 方法登记包里的全部服务 | `SettingsFeature : IFeature` |
| 操作 | 一个业务动作：一个请求类型、一个响应类型、一个处理方法，带操作 ID、权限码与暴露协议 | `[Operation("configs.list", …)]` 加 `IOperation<TRequest, TResponse>` |

能力包之间只经 `Contracts` 里的接口与消息主题协作，不直接引用同层的包；宿主按配置决定装哪些包。操作是业务的唯一入口：HTTP、gRPC、MCP、AI 工具、命令行看到的都是同一批操作，校验、认证、租户、授权、事务、审计由内核管道统一处理，操作里只写业务本身。特性与清单的机制见框架站的[特性与清单](https://framework.docs.xihanfun.com/startup/features)，操作的写法见[操作契约](https://framework.docs.xihanfun.com/web/operations)。

### 为什么这样分

| 选择 | 带来的好处 | 付出的代价 |
| --- | --- | --- |
| 按业务域拆包，而不是按技术层（控制器、服务、仓储）拆 | 一个功能的改动集中在一个包里；关掉一个可选模块就是少装一个包 | 跨包协作要先在 `Contracts` 定义接口，比直接调用多一步 |
| 显式登记，不做约定扫描 | 打开 `Feature` 类就能看到这个包往容器里放了什么；没有「实现了某个标记接口就被自动注册」的隐式规则，装配顺序确定 | 每加一个服务、作业、中间件都要写一行登记；漏写时运行期才发现（架构测试与集成测试兜住一部分） |
| 单体进程，多实例横向扩展 | 一次部署、一个库、事务内一致，调试时断点能从入口一路跟到数据库 | 某个包要单独伸缩或单独发布时，BasicApp 没有现成的拆分方案；包的边界只是让将来拆分有清晰的切口 |
| 业务只写成操作 | 同一份校验、权限、审计、事务对所有协议生效；契约（OpenAPI、`.proto`、前端类型）从操作导出 | 不能像写控制器那样随意处理 HTTP 细节；上传下载这类不适合操作的端点要在宿主里另写普通端点 |

### 适用场景与取舍建议

- 典型的中后台：业务都放进能力包、写成操作，按[开发流程](./development)加功能即可，不需要改宿主。
- 现有包里扩一个功能：在那个包的 `Operations/` 里加操作。一个包里的资源彼此关联、共享领域服务时，放在一起比拆开好维护。
- 出现了新的业务域（比如库存、合同）：新建一个能力包，见[新增能力包](./package)。判断标准是它有自己的实体与权限、别的包只需要通过少量接口知道它的存在。
- 想把某块业务独立部署：先确认它与别的包只经 `Contracts` 协作、实体不与别的包共表，再考虑拆分；拆分本身（独立宿主、独立数据库、进程间通信）需要自己设计，不在 BasicApp 的范围内。

## 一次调用怎么走

<ArchCallPathDiagram />

以前端调用 `POST /api/configs:list` 为例：

1. 请求先过宿主在 `BasicAppHost.Map` 里接的 ASP.NET Core 中间件：转发头还原、安全响应头、跨域（配了来源才启用）、维护模式、入站 Webhook 限流、ASP.NET Core 认证与授权（只对实时 Hub 生效）、开放接口的请求体缓冲。中间件的概念见 [ASP.NET Core 中间件](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/middleware/)。
2. `UseXiHan()` 把之后的处理放进内核管道：路由命中的端点带着操作描述，框架把请求头转成调用上下文、绑定载荷。
3. 内核管道按固定的阶段顺序执行：入口、观测、弹性、认证、租户、授权、校验、幂等、事务、处理、出口。各包往这些阶段里插自己的中间件（会话校验、访问策略、字段安全等），完整顺序见[请求生命周期](./request-lifecycle)。
4. 到「处理」阶段执行操作的 `HandleAsync`：操作经仓储或 `Queries/` 读写数据库，需要别的包的数据时经 `Contracts` 接口取。
5. 失败统一转成 Problem Details 返回；成功的响应按操作声明的类型序列化。

gRPC 与 MCP 走的是同一条管道，只是入口与载荷格式不同。作业运行与消息投递是进程内发起的调用，同样经完整管道执行（新作用域、新调用上下文）。探针、接口文档、OAuth 服务端、第三方登录、实时 Hub 与入站 Webhook 这些端点标了绕过管道，它们自己处理认证与限流。

## 能力包

每个能力包有一个实现 `IFeature` 的类：清单（`Manifest`）手写，`Configure` 里显式登记包里的全部内容。以 Settings 为例：

```csharp
[assembly: AppPackage("Settings", AppPackageRanks.Platform)]

public sealed class SettingsFeature : IFeature
{
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "settings",          // xihan.basicapp.settings
        Package = "XiHan.BasicApp.Settings",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Stable,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(SettingsCapabilities.Settings, SettingsCapabilities.Version)],  // basicapp.settings@1
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(MultiTenancyCapabilities.Context, MultiTenancyCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = SettingsPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(SettingsFeature).FullName,
    };

    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(SettingsMessages.Catalog);          // 10 种区域的文案
        context.Services.AddGeneratedRepositories();                           // 源生成的仓储登记
        context.Services.AddCacheNamespace("settings", CacheValueAccess.ReadOnly);
        context.Services.AddScoped<IConfigValueReader, ConfigValueReader>();   // 对其他包公开的 Contracts 接口
        context.Services.AddScoped<INumberGenerator, NumberGenerator>();
        context.Services.AddScoped<ConfigQueries>();                           // 列表与分页查询
        // … 其余领域服务与 Queries
        context.Services.AddConfigCatalog("settings", [SiteSettings.Config, BusinessClock.Config]);
        context.Services.AddSeeder<ConfigCatalogSeeder>();                     // 种子
        context.Services.AddPermissionCatalog("settings", SettingsPermissions.All);
        SettingsFieldSecurity.Register(context.Services);                      // 字段安全绑定
        context.Services.AddPageCatalog("settings", SettingsPages.All);        // 菜单页面
        foreach (var permission in SettingsPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddGeneratedOperations();                                      // 源生成的操作登记
    }
}
```

清单里各项的含义：

| 字段 | 写什么 | 谁来核对 |
| --- | --- | --- |
| `Id` | `xihan.basicapp.` 加包名小写 | 架构测试 `Features_FollowManifestNaming_AndDeclareTheirPermissions` |
| `Package` / `Version` / `Entry` | 程序集名、`AppInfo.Version`、`Feature` 类全名 | 同上 |
| `Stability` | 包的稳定级别：核心包 `Stable`，可选模块 `Preview` | 架构测试 `StabilityTests` |
| `Provides` | 本包提供的能力，形如 `basicapp.settings@1` | 框架启动时解析依赖 |
| `Requires` | 依赖的能力。写能力 ID，不写包名：谁提供由框架按清单找 | 框架启动时解析，缺了启动失败 |
| `Contributes.Permissions` | 本包声明的全部权限码 | 架构测试核对与权限目录一致 |

`[assembly: AppPackage(名, 秩)]` 声明包在分层里的位置，架构测试按它检查依赖方向与目录结构（见下一节）。

BasicApp 不用约定扫描、`IScopedDependency` 一类标记接口或拦截器：一个包提供的仓储、服务、权限、页面、消息目录、中间件、作业、消息处理器与操作都登记在它的 `Feature` 类里。仓储与操作的登记代码由源生成器生成（`AddGeneratedRepositories`、`AddGeneratedOperations`），写了实体或操作就有，不需要手写。

## 分层

<ArchTierDiagram />

```text
Tier 0 基座       Contracts → Runtime
Tier 1 身份租户    Identity → Tenancy → Organization → Access
Tier 2 平台能力    Settings | Notification | Files | Auditing | Maintenance | OpenPlatform | Realtime
Tier 3 可选模块    Workbench | Workflow | Forms | Printing | Reporting | CodeGeneration | Chat | AI | Plugins
Host              XiHan.BasicApp.Host
```

层级由 `AppPackageRanks` 的秩表示：Contracts `0`、Runtime `1`、Identity `10`、Tenancy `11`、Organization `12`、Access `13`、平台能力 `20`、可选模块 `30`、宿主 `100`。

| 规则 | 说明 |
| --- | --- |
| 只能依赖秩更小的包 | 工程引用只能指向秩严格更小的包：Tier 1 内部按 Identity → Tenancy → Organization → Access 单向，Tier 2 可以引用 Tier 0、1 |
| 同层不互相引用 | 秩相同的包（Tier 2 之间、Tier 3 之间）不能互相引用，经 `Contracts` 的接口与消息主题协作 |
| 跨包协作经 `Contracts` | 如 `IConfigValueReader`、`INumberGenerator`、`ITenantQuota`、`IEditionGate`、`IFieldSecurity`、`IRecipientSource`、`IOrganizationDirectory`、`IMessageSender`、`IRealtimePush`、`ITemporaryFiles`、`IWorkbenchWidgetProvider`、`IWorkflowBusinessHandler`。实现方在自己的 `Feature` 里登记，消费方以 `IEnumerable<>` 注入，要处理没有实现的情形（提供方是可选模块、被关掉时） |
| 能力依赖写能力 ID | 清单的 `Requires` 写 `basicapp.identity@1` 这类能力，不写包名 |
| 只有宿主是 Web 工程 | 能力包都是类库，只有 `XiHan.BasicApp.Host` 用 `Microsoft.NET.Sdk.Web` |

这些规则由 `Architecture.Tests` 守护：`TierDependencyTests` 查依赖方向、包与工程一一对应、只有宿主是 Web 工程；`PackageStructureTests` 查包内目录白名单、10 个区域文件、错误码前缀与清单命名。违反任何一条，测试即失败。

::: tip 为什么 Tier 1 也要分先后
Identity、Tenancy、Organization、Access 彼此关系紧密，但依赖仍是单向的：Access 要知道用户、租户与部门，反过来不行。这样做的结果是「用户」可以脱离授权单独理解与测试，授权规则的变化也不会倒逼身份模型改动。
:::

## 宿主装配

`XiHan.BasicApp.Host` 的 `BasicAppHost.Create` 显式列出每一个 `Feature`（节选）：

```csharp
builder.AddXiHan(xihan =>
{
    xihan
    .UseFullProfile()
    .UseFeature(new SqlSugarPersistenceFeature(SqlSugarRuntime.ConfigureWith(builder.Configuration)) { DiffLog = DiffLogBuffer.IsLogged })
    .UseFeature<JwtSecurityFeature>()
    .UseFeature<Ip2RegionSecurityFeature>()        // IP 归属地
    .UseFeature<DatabaseMultiTenancyFeature>()     // 租户目录落库
    .UseFeature<DatabaseSecurityFeature>()         // 权限授予落库
    .UseFeature<DatabaseAuditingFeature>()         // 操作审计落库
    .UseFeature<DatabaseSchedulingFeature>()       // 作业、触发器与运行记录落库
    .UseFeature<DatabaseWorkflowFeature>()         // 工作流引擎的表，Workflow 模块关掉也装
    .UseFeature<DatabaseLocalizationFeature>()     // 运营覆盖的译文落库
    .UseFeature<HostedBlobUrlFeature>()            // 本地存储的签名地址
    .UseFeature<OutboxFeature>()                   // 领域事件与业务写入同事务派发
    .UseFeature<RuntimeFeature>()
    .UseFeature<IdentityFeature>()
    .UseFeature<TenancyFeature>()
    .UseFeature<OrganizationFeature>()
    .UseFeature<AccessFeature>()
    .UseFeature<SettingsFeature>()
    .UseFeature<FilesFeature>()
    .UseFeature<NotificationFeature>()
    .UseFeature<AuditingFeature>()
    .UseFeature(new RealtimeFeature(scaleOut: providers.Redis))
    .UseFeature<MaintenanceFeature>()
    .UseFeature<WebhooksProtocolFeature>()         // 入站 Webhook，报文存进开放平台的表
    .UseFeature<OpenPlatformFeature>();
    if (providers.Redis)
    {
        xihan.UseFeature<RedisCachingFeature>().UseFeature<HybridCachingFeature>();
    }

    if (providers.WebAuthn)
    {
        xihan.UseFeature<WebAuthnSecurityFeature>();
    }

    if (providers.RabbitMQ)
    {
        xihan.UseFeature<RabbitMQMessagingFeature>();
    }

    if (providers.RedisMessaging)
    {
        xihan.UseFeature<RedisMessagingFeature>();
    }

    if (modules.Workbench)
    {
        xihan.UseFeature<WorkbenchFeature>();
    }

    // Printing、Reporting、Chat、Forms、Workflow、CodeGeneration 同理；
    // Plugins 另装进程外插件宿主 OutOfProcessPluginsFeature；
    // AI 另装 OpenAIFeature，有向量库时再装知识库 VectorDataKnowledgeFeature
});
```

### 缺省实现与显式 Provider

`UseFullProfile()` 是框架的「全量组合」：进程内的持久化、缓存、多租户、安全与消息，文件系统对象存储，进程内的调度、审计与工作流，AI 工具桥，OpenTelemetry，以及 HTTP、gRPC、MCP、CloudEvents 协议适配器。之后每 `UseFeature` 一个显式 Provider，就顶替对应的缺省实现：上面的 SqlSugar、数据库多租户、数据库审计等都是这样把「进程内」换成「落库」。

分布式组件由 `HostProviders` 按配置决定装不装，没配即用进程内实现，单机部署不依赖任何外部服务：

| 组件 | 什么时候装 | 装了之后 |
| --- | --- | --- |
| Redis 缓存 | 配了 `XiHan:Caching:Redis:Configuration` 或绑定 `cache` | 共享缓存、分布式锁走 Redis，本机缓存作一级；实时推送跨实例 |
| RabbitMQ | 配了 `XiHan:Messaging:RabbitMQ:Configuration`，或绑定 `queue`（类型不是 `cache:distributed`） | 发件箱派发与消息处理经 RabbitMQ，各实例竞争消费 |
| Redis Streams | 配了 `XiHan:Messaging:Redis:Configuration`，或绑定 `queue` 的类型是 `cache:distributed` | 同上，换成 Redis 的流与消费组 |
| 通行密钥 | `XiHan:Security:WebAuthn:RelyingPartyId` 不是空白 | 开放 WebAuthn 登录 |

RabbitMQ 与 Redis Streams 只能二选一，两个都配了启动即报错。各配置项的写法见[配置参考](../configuration)，多实例部署见[多实例集群](../deployment/cluster)。

### 可选模块开关

Tier 3 的模块由 `HostModules` 读 `BasicApp:Modules:<名>:Enabled` 决定装不装：没写即开，写了必须是 `true` 或 `false`，写错启动即报错。关掉一个模块，它的操作、权限、页面、作业与端点都不会出现，表也不会建；工作流引擎自己的表由 `DatabaseWorkflowFeature` 恒装，与 Workflow 模块开关无关。

```json
{
  "BasicApp": {
    "Modules": {
      "Chat": { "Enabled": false },
      "AI": { "Enabled": false }
    }
  }
}
```

### 中间件与端点

`BasicAppHost.Map` 按固定顺序接入 ASP.NET Core 中间件：

```csharp
app.UseForwardedHeaders();                                  // 还原反向代理后的客户端地址与协议
app.UseMiddleware<ResponseSecurityHeadersMiddleware>();
app.UseCors();                                              // 配了 BasicApp:Cors 才接
app.UseMiddleware<MaintenanceModeMiddleware>();             // 别的节点升级共享库期间一律 503
app.UseMiddleware<InboundWebhookRateLimitMiddleware>();     // 入站 Webhook 按来源限流，缺省关
app.UseAuthentication();                                    // 只对实时 Hub 生效
app.UseAuthorization();
app.UseOpenApiRequestBuffer();                              // 开放接口验签要留请求体原文
app.UseXiHan();                                             // 之后的处理进内核管道
```

随后映射端点：

| 调用 | 端点 |
| --- | --- |
| `MapXiHanHealth()` | `/health/startup`、`/health/ready`、`/health/live` |
| `MapXiHanOperations()` | `/api/**`：全部 `Expose.Http` 的操作 |
| `MapXiHanOpenApi()` + Scalar | `/openapi.json`、`/openapi/<组>.json`、`/scalar`（`BasicApp:ApiDocs:Enabled`，缺省只在 Development 开） |
| `MapXiHanMcp()` | `/mcp` |
| `MapXiHanGrpc()` / `MapXiHanProto()` | gRPC 服务与 `/operations.proto` |
| `MapXiHanBlobs()` | `/blobs`：本地存储的签名地址 |
| `MapXiHanWebhooks()` | `/webhooks/{kind}`：第三方回调，身份只由接收方验签确定 |
| `MapXiHanCloudEvents("/events")` | 内部服务投递的 CloudEvents（`BasicApp:CloudEvents:Enabled`，缺省关），只收持有 `runtime.cloud-events.deliver` 的调用方 |
| `MapBasicAppEndpoints()` | 根路径自述 `/`、文件上传与下载、头像与站点图片、实时 Hub、聊天附件与代码生成产物包（对应模块开着时）、插件的前端资源（插件模块开着时）、OAuth 2.0 / OIDC 服务端、第三方登录的跳转与回调 |

宿主启动的顺序（命令行解析、表结构升级、启动、种子）见[命令行](./cli)与[表结构升级](./upgrade)。

## 协议暴露

同一个操作按 `Expose` 决定发布到哪些协议，每个操作都必须显式写（漏写即编译错误 `XHG004`）：

| 协议 | 谁用 | 发布哪些 |
| --- | --- | --- |
| HTTP | 前端、第三方 | 全部操作 |
| gRPC | 内部服务 | `users.get`、`users.list` |
| MCP、AI 工具 | AI 客户端、智能体、AI 助手 | 只读的目录类：用户、部门（详情与树）、岗位、部门成员、权限目录、字典、字典项与选项、知识检索 `knowledge-documents.search`、我的待办 `tasks.list` |

管理类的写操作一律只走 HTTP。超出 HTTP 的每一个操作都登记在架构测试 `OperationExposureTests` 的表里，且必须只读（动词是 `get` / `list`，或声明了 `ReadOnly = true`）；新加一个要暴露给 MCP 的操作，先改这张表。

## 包清单

| 包 | 层 | 提供能力 | 职责 | 详见 |
| --- | --- | --- | --- | --- |
| Contracts | 0 | — | 跨包契约：实体基类与审计协议、分页与批量结果、权限与页面描述、各包对外接口 | [实体基类](./entity) |
| Runtime | 0 | `basicapp.runtime@1` | SqlSugar 回调（库类型、连接串、操作人、snake_case）、租户作用域查询、表结构升级与种子、操作人与缓存失效中间件、数据保护 | [数据库配置](./database) |
| Identity | 1 | `basicapp.identity@1` | 用户、登录与会话、个人中心、API 凭证、通行密钥、第三方账号、模仿登录 | [统一认证](./authentication) |
| Tenancy | 1 | `basicapp.tenancy@1` | 租户与开通、套餐与订阅、租户成员；同步写框架的租户目录 | [多租户 SaaS](./multi-tenancy) |
| Organization | 1 | `basicapp.organization@1` | 部门树、岗位、用户部门归属（租户库实体） | [组织架构](./organization) |
| Access | 1 | `basicapp.access@1` | 角色与授予、权限目录、菜单、数据范围、字段安全、访问策略与权限条件、约束规则与授权申请 | [权限管理](./permission) |
| Settings | 2 | `basicapp.settings@1` | 系统参数、字典、业务编号 | [系统设置](./settings) |
| Files | 2 | `basicapp.files@1` | 存储配置、文件与副本、导出中心 | [文件与存储](./file) |
| Notification | 2 | `basicapp.notification@1` | 通知公告与收件箱、消息模板、邮件短信、群机器人与 Telegram 机器人 | [消息通知](./messaging) |
| Auditing | 2 | `basicapp.auditing@1` | 按月分表的各类日志、按链路聚合、保留清理 | [日志审计](./logging) |
| Maintenance | 2 | `basicapp.maintenance@1` | 作业与运行记录、缓存管理、服务监控、版本与升级记录（只在平台一侧） | [定时任务](./scheduling) |
| OpenPlatform | 2 | `basicapp.openplatform@1` | 签名开放接口、OAuth 应用、入站与出站 Webhook | [开放平台](./open-api) |
| Realtime | 2 | `basicapp.realtime@1` | SignalR Hub 的登记与映射、在线状态、提交后推送 | [实时推送](./realtime) |
| Workbench | 3 | `basicapp.workbench@1` | 工作台页面与各包登记的小组件 | [工作台](./workbench) |
| Workflow | 3 | `basicapp.workflow@1` | 流程定义与实例管理、组织类受理人、审批业务接入 | [工作流](./workflow) |
| Forms | 3 | `basicapp.forms@1` | 表单模板与版本、流程单据、提交数据的校验 | [表单与发起中心](./forms) |
| Printing | 3 | `basicapp.printing@1` | 打印模板与打印数据源目录 | [打印模板](./printing) |
| Reporting | 3 | `basicapp.reporting@1` | 报表定义与版本、报表中心与数据大屏、数据集取数 | [报表与数据大屏](./reporting) |
| CodeGeneration | 3 | `basicapp.codegeneration@1` | 数据源、表与列配置、模板、生成历史（只在平台一侧） | [代码生成](./code-generation) |
| Chat | 3 | `basicapp.chat@1` | 单聊、群聊、部门群与助手会话，通话，聊天审计 | [在线聊天](./chat) |
| AI | 3 | `basicapp.ai@1` | 模型提供商、助手、提示词、知识库 | [AI 能力](./ai) |
| Plugins | 3 | `basicapp.plugins@1` | 插件包的上传、核对、授权与安装，插件在进程外宿主里运行 | [插件](./plugins) |

各包往内核管道里插的中间件见[请求生命周期](./request-lifecycle#能力包的中间件)。

## 大型项目与二次开发建议

- **先在包内扩，再考虑新包**：一个新功能如果只是现有业务域里多一种资源，放进原包；有了自己的实体、权限与页面，且别的包只需要通过一两个接口知道它，才值得新建包。
- **跨包协作先写接口**：在 `Contracts` 按业务域建目录放接口与记录类型，实现放在提供方包里登记。不要为了省事让同层包互相引用，架构测试会拦下。
- **可选能力用可选模块的方式做**：新包放在 Tier 3，并在宿主加一个 `BasicApp:Modules:<名>:Enabled` 开关，部署方就能按需关掉它。
- **别绕过管道写业务**：普通端点（`MapBasicAppEndpoints` 里那些）只用于上传下载、回调这类操作表达不了的场景；能写成操作的都写成操作，才能复用权限、审计、事务与契约导出。
- **改动前先跑架构测试**：分层、目录、文案、错误码、清单与协议暴露的约定都在 `backend/test/XiHan.BasicApp.Architecture.Tests` 里，它们是这套结构的「可执行说明」。

## 常见问题

::: details 为什么不用约定扫描自动注册服务？
约定扫描省掉了登记代码，但「这个类为什么被注册、什么时候注册」变成了隐式知识，排查问题要去翻规则。BasicApp 选择让每个包的 `Feature` 成为它装进容器的完整清单：读一个文件就知道这个包有什么，删一个包也不会留下扫描漏掉的残余。重复的登记代码交给源生成器（仓储与操作）。
:::

::: details 同层的两个包确实要共享数据怎么办？
在 `Contracts` 定义一个接口（只读查询或命令），由拥有数据的包实现并登记，另一个包以 `IEnumerable<>` 注入使用。如果只需要「某件事发生了」的通知，用领域事件，见[实体基类](./entity#领域事件)。
:::

::: details 关掉一个可选模块，已有的数据会怎样？
关掉只是不装那个包：它的操作、页面、作业不再出现，表与数据原样留在库里，再打开即恢复。
:::

## 延伸阅读

- [请求生命周期](./request-lifecycle)：管道各阶段与 BasicApp 的中间件
- [开发流程](./development)：写一个操作的完整步骤
- [新增能力包](./package)：从零加一个包接进宿主
- [实体基类](./entity) · [数据库配置](./database) · [数据模型](./data-model)
- 框架站：[核心概念](https://framework.docs.xihanfun.com/getting-started/concepts) · [特性与清单](https://framework.docs.xihanfun.com/startup/features) · [执行管道](https://framework.docs.xihanfun.com/startup/pipeline)
