来源：https://basicapp.docs.xihanfun.com/backend/request-lifecycle

# 请求生命周期

一次调用从进入宿主到返回响应，要先过宿主的 ASP.NET Core 中间件，再过 XiHan 的内核管道，最后才执行操作。本页按实际顺序列出每一步由谁负责、做什么、失败时返回什么，适合排查认证、权限、租户与审计问题，或者要往管道里加自己的中间件时阅读。

## 两段处理

| 段 | 由谁提供 | 管什么 | 对哪些端点生效 |
| --- | --- | --- | --- |
| ASP.NET Core 段 | 宿主 `BasicAppHost.Map` | 与 HTTP 本身有关、要在读请求体之前做完的事：还原代理转发头、安全响应头、跨域、维护模式、入站 Webhook 限流、为验签留请求体原文 | 全部 HTTP 端点，包括绕过内核管道的 |
| 内核管道 | 框架内置加各能力包登记 | 与业务有关的横切逻辑：观测、限流熔断、认证、租户、授权、校验、幂等、事务、审计 | 全部操作（HTTP、gRPC、MCP、AI 工具、命令行），以及作业运行与消息投递 |

分成两段的理由：内核管道与协议无关，同一个操作从 HTTP、gRPC 还是 MCP 进来，租户、权限、事务、审计的行为完全一致，业务代码不用关心调用来自哪里；而转发头、跨域这类事情只存在于 HTTP，放在 ASP.NET Core 段做最直接。代价是排查问题时要分清是哪一段拦下的：ASP.NET Core 段的拒绝不经过审计日志，内核管道里的拒绝会记访问日志。

管道的阶段划分与排序规则是框架的通用机制，见框架站的[执行管道](https://framework.docs.xihanfun.com/startup/pipeline)；中间件本身的概念见 [ASP.NET Core 中间件](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/middleware/)。

## ASP.NET Core 段

`BasicAppHost.Map` 按下面的顺序接入：

| 顺序 | 中间件 | 作用 |
| --- | --- | --- |
| 1 | `UseForwardedHeaders` | 还原代理转发的客户端地址、协议与主机（`BasicApp:ForwardedHeaders`，缺省只信本机回环）；之后的日志、会话、限流与访问策略拿到的都是还原后的地址 |
| 2 | `ResponseSecurityHeadersMiddleware` | 一律加 `X-Content-Type-Options: nosniff`，不让浏览器猜内容类型 |
| 3 | `UseCors` | 只在 `BasicApp:Cors` 配了来源时接入；维护期间的 503 也带跨域头 |
| 4 | `MaintenanceModeMiddleware` | 别的节点升级共享库期间返回 503（`RUNTIME_UNAVAILABLE_003`，带 `Retry-After`）；放行健康检查与 `/.well-known/` |
| 5 | `InboundWebhookRateLimitMiddleware` | 入站 Webhook 在读请求体之前按来源地址限流，超出 429（`BasicApp:InboundWebhooks:RateLimit`，缺省关） |
| 6 | `UseAuthentication` / `UseAuthorization` | 只服务实时 Hub：框架的 `XiHan` 认证方案按同一套 JWT 参数校验，令牌只在 `/hubs` 下才从查询串读 |
| 7 | `UseOpenApiRequestBuffer` | 为签名开放接口留下请求体原文（验签要原文，加密的要先解密） |
| 8 | `UseXiHan()` | 之后的处理都在内核管道里执行 |

### 绕过内核管道的端点

标了绕过元数据（`PipelineBypassMetadata.BypassXiHanPipeline`）的端点不进内核管道，应用还没就绪时也能访问：健康检查 `/health/*`、接口文档 `/openapi.json` 与 `/scalar`、`/operations.proto`、根路径自述 `/`、实时 Hub、OAuth 2.0 / OIDC 服务端、第三方登录的跳转与回调、入站 Webhook `/webhooks/{kind}`。它们没有调用上下文，自己处理认证与错误。入站 Webhook 由接收方验签之后，在新作用域里以服务身份经完整管道调用内部操作（见[开放平台](./open-api)）。

框架在启动时会核对：绕过管道的端点上挂了 `RequireXiHan*` 一类的要求即启动失败，避免以为加了权限、实际从不判定。

## 内核管道

<ArchPipelineDiagram />

阶段的顺序是固定的，从入口到出口共十一个阶段；同一阶段里可以有多个中间件。下表是每个阶段做什么、框架内置了什么、BasicApp 加了什么：

| 阶段 | 做什么 | 框架内置 | BasicApp 登记 |
| --- | --- | --- | --- |
| 入口 Ingress | 协议消息归一化、大小限制、构造调用上下文与调用来源（协议、目标、远端地址、User-Agent） | 内核自身完成 | — |
| 观测 Observe | 链路、日志、指标；操作审计 | `ObserveMiddleware`、`AuditMiddleware`（`XiHan:Auditing:Selection` 设为 `None`，由 Auditing 显式声明要审计的操作） | `AuditLogMiddleware`（Auditing） |
| 弹性 Resilience | 截止时间（`xihan-deadline`）、按操作 ID 的限流、并发上限与熔断（`XiHan:Kernel:Resilience`） | `DeadlineMiddleware`、`ResilienceMiddleware` | — |
| 认证 Authenticate | 解析主体 | `AuthenticationMiddleware`（JWT，HS256 对称密钥） | `SessionGateMiddleware`（Identity）、`RequestSigningMiddleware`（OpenPlatform） |
| 租户 Tenant | 从令牌的 `tenant` 声明（内部调用从 Baggage）解析租户 | `TenantResolutionMiddleware` | `AccessPolicyMiddleware`（Access）、`TenantSchemaGateMiddleware`（Runtime） |
| 授权 Authorize | 按操作声明的权限码或策略判定：查授予存储与各授予来源，再经各权限过滤器收窄 | `AuthorizationMiddleware` | `ApiCredentialRateLimitMiddleware`（OpenPlatform）、`PermissionConditionMiddleware`、`StepUpRuleMiddleware`（Access）；另有 Access 登记的授予来源（角色继承、委托）与权限过滤器（Deny、有效期、作用侧、套餐门控） |
| 校验 Validate | 按操作请求的 JSON Schema 校验载荷，再执行 `IValidatableObject`；失败带字段级 `errors` | `ValidationMiddleware` | — |
| 幂等 Idempotency | 按幂等键去重（`XiHan:Caching:Idempotency`） | `IdempotencyMiddleware` | — |
| 事务 Transaction | 工作单元：成功提交、失败回滚；提交前把领域事件写进发件箱 | `UnitOfWorkMiddleware` | 工作单元之外的 `AiProviderCatalogMiddleware`、`PublishProgressMiddleware`、`PluginReconcileMiddleware`、`RealtimeDispatchMiddleware`、`CacheInvalidationMiddleware`、`AuditorStampMiddleware`、`AmbientInvocationMiddleware` |
| 处理 Handle | 调用操作的 `HandleAsync` | 内核自身完成 | `FieldSecurityMiddleware`（Access） |
| 出口 Egress | 结果与错误翻译：错误码映射成状态码，消息键按调用方区域翻译成 `detail`，写回传播字段 | 内核自身完成 | — |

中间件是「洋葱」式的：请求从外往里依次进入，响应从里往外依次退出。所以排在工作单元之外的中间件，能在事务提交或回滚之后再做事（发推送、删缓存）。

### 阶段内的顺序怎么定

同一阶段里的中间件，框架按下面的规则排出确定的顺序，与宿主 `UseFeature` 的先后无关：

1. 先按位置：登记时写了 `Placement.Beginning` 的排在前面，缺省是 `Placement.End`。
2. 位置相同的按登记它的清单 ID 的序数比较（`xihan.basicapp.*` 排在 `xihan.persistence.*` 之前，依此类推）。
3. 同一个清单登记的按登记顺序。
4. 最后按 `Before` / `After` 约束做稳定的拓扑排序；约束成环即启动失败。

所以跨包的先后不要靠清单 ID 的字母顺序碰运气，需要时显式声明。例如 Access 的写法：

```csharp
context.AddMiddleware<AccessPolicyMiddleware>(PipelineStage.Tenant);
context.Pipeline.After<AccessPolicyMiddleware, TenantResolutionMiddleware>();   // 先知道租户，再判访问策略
context.AddMiddleware<PermissionConditionMiddleware>(PipelineStage.Authorize);
context.Pipeline.After<PermissionConditionMiddleware, AuthorizationMiddleware>(); // 权限码通过之后再判条件
```

### 打印实际顺序

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host -- pipeline
```

每行一个中间件：阶段名与类型全名。命令模式会用同一套装配把应用启动起来（只是不监听端口），所以和正常启动一样要能连上数据库、配好 JWT 密钥；输出随可选模块开关变化，关掉 AI 或 Plugins 时它们的中间件就不在。上面的图就是全部模块开着时的输出。

## 能力包的中间件

BasicApp 各包登记的内核中间件，按管道顺序：

| 中间件 | 包 | 阶段与位置 | 作用 |
| --- | --- | --- | --- |
| `AuditLogMiddleware` | Auditing | Observe，排在框架 `AuditMiddleware` 里面 | 对标了审计的操作声明审计动作；调用结束后补耗时、登录名、会话、客户端地址与归属地；按最终结果写访问日志、异常日志、调用里登记的登录日志与开放接口日志；权限变更日志与数据变更只在成功时写 |
| `SessionGateMiddleware` | Identity | Authenticate，排在框架认证之后 | 令牌带 `sid` 时核对会话仍有效：已吊销、已过期或用户状态不正常即 `IDENTITY_DENIED_001`。锁定的会话（`IDENTITY_DENIED_002`）只放行解锁与登出，强制改密锁另放行改密，强制双因素锁另放行读个人资料与开启双因素的几步 |
| `RequestSigningMiddleware` | OpenPlatform | Authenticate，排在框架认证之后 | 只对 `open.*` 操作：验签、时间窗、IP 白名单、防重放、解密请求与加密响应；无论成败都登记一条开放接口日志 |
| `AccessPolicyMiddleware` | Access | Tenant，排在租户解析之后 | 只管外部协议（HTTP、gRPC、MCP）：先看登录失败自动封禁（503 `ACCESS_UNAVAILABLE_001`），再求平台层、租户层访问策略，拒绝即 403 `ACCESS_DENIED_004`，限流策略超出即 429 `KERNEL_UNAVAILABLE_002`；每条命中记一条条件命中；判定本身出错时放行并记警告 |
| `TenantSchemaGateMiddleware` | Runtime | Tenant，排在租户解析之后 | 租户的独立库还没初始化（503 `RUNTIME_UNAVAILABLE_008`）或还没升级到当前结构版本（503 `RUNTIME_UNAVAILABLE_007`）时，该租户的调用一律拒绝，平台一侧不受影响 |
| `ApiCredentialRateLimitMiddleware` | OpenPlatform | Authorize 开头 | 验签通过的开放接口调用按凭证计额度，超出 429 `KERNEL_UNAVAILABLE_002`；放在授权之前，没有权限的调用同样占额度 |
| `PermissionConditionMiddleware` | Access | Authorize，排在框架授权之后 | 持有的权限码挂了条件时，按调用来源、主体与时刻精确判定；强制模式拒绝、仅记录模式放行，都记条件命中 |
| `StepUpRuleMiddleware` | Access | Authorize，排在框架授权之后 | 运营配置的二次验证规则比代码声明更严时按规则判定，失败与框架同码：`SECURITY_DENIED_007`（401，带质询）、`SECURITY_DENIED_008`（代为操作的身份，403） |
| `AiProviderCatalogMiddleware` | AI | Transaction 开头，工作单元之外 | 提供商写入提交之后重载本实例的提供商目录，并通知其他实例 |
| `PublishProgressMiddleware` | Notification | Transaction 开头，工作单元之外 | 通知发布的「开始」与「失败」不随事务，立即推给发布人 |
| `PluginReconcileMiddleware` | Plugins | Transaction 开头，工作单元之外 | 插件改动提交之后，本节点先对齐、再广播给其他节点，然后才应答 |
| `RealtimeDispatchMiddleware` | Realtime | Transaction 开头，工作单元之外 | 调用里的实时推送先暂存，提交且成功之后才发出，失败即丢弃 |
| `CacheInvalidationMiddleware` | Runtime | Transaction 开头，工作单元之外 | 调用里记下的缓存失效在提交或回滚之后才删键，避免提交前被旧数据回填 |
| `AuditorStampMiddleware` | Runtime | Transaction | 把当前主体 ID 放进异步本地值，SqlSugar 回调据此填 `CreatedBy` / `ModifiedBy` / `DeletedBy` |
| `AmbientInvocationMiddleware` | Runtime | Transaction | 把当前调用放进异步本地值，供不在调用作用域里的代码（如 `HttpClient` 的消息处理器）取用 |
| `FieldSecurityMiddleware` | Access | Handle，工作单元之内 | 对绑定了字段安全的操作：受保护的字段不能筛选、排序（`ACCESS_DENIED_006`），只读字段不能填、不能改（`ACCESS_DENIED_007`）；成功响应编码前再打码。数据范围不在这里，由各包的查询显式套用 |

## 典型路径

### 拒绝与不可用

| 情况 | 在哪里拦下 | 错误码与状态码 | 客户端动作 |
| --- | --- | --- | --- |
| 共享库升级中 | ASP.NET Core 段（维护模式） | `RUNTIME_UNAVAILABLE_003`，503 | 提示稍后重试 |
| 令牌过期或签名不符 | Authenticate | `SECURITY_DENIED_003`，401 | 刷新一次并重放 |
| 会话被吊销或已过期 | Authenticate（会话门禁） | `IDENTITY_DENIED_001`，403 | 回登录页 |
| 会话被锁定 | Authenticate（会话门禁） | `IDENTITY_DENIED_002`，403 | 按 `details.reason` 显示锁屏、强制改密或强制开启双因素 |
| 来源地址不在账号的登录 IP 白名单里 | Authenticate（会话门禁） | `IDENTITY_DENIED_030`，403 | 提示原因并回登录页 |
| 来源地址被自动封禁 | Tenant（访问策略） | `ACCESS_UNAVAILABLE_001`，503 | 按重试秒数提示 |
| 访问策略拒绝 | Tenant（访问策略） | `ACCESS_DENIED_004`，403 | 提示无权访问 |
| 租户独立库未初始化 | Tenant（结构门禁） | `RUNTIME_UNAVAILABLE_008`，503 | 提示稍后重试，由平台管理员处理 |
| 租户独立库未升级 | Tenant（结构门禁） | `RUNTIME_UNAVAILABLE_007`，503 | 提示稍后重试，由平台管理员处理 |
| 限流 | Resilience、Tenant（访问策略）或 Authorize（凭证额度） | `KERNEL_UNAVAILABLE_002`，429 | 按 `Retry-After` 重试 |
| 未携带令牌而操作需要登录 | Authorize | `SECURITY_DENIED_001`，401 | 刷新一次，失败回登录页 |
| 没有权限码、被 Deny 或套餐不含 | Authorize | `SECURITY_DENIED_004`，403 | 提示无权限 |
| 需要二次验证 | Authorize | `SECURITY_DENIED_007`，401 | 让用户重新验证后重放 |
| 载荷不合约束 | Validate | `KERNEL_VALIDATION_003`（不合 JSON Schema）或 `KERNEL_VALIDATION_004`（`IValidatableObject` 不通过），400，带 `errors` | 用 toast 提示 `detail`（前端先在字段下方拦下自己能查的问题） |

状态码由错误码的 KIND 段决定：`VALIDATION` 400、`NOTFOUND` 404、`CONFLICT` 409、`DENIED` 403（其中未认证、凭据无效与需要二次验证是 401）、`UNAVAILABLE` 503（其中限流是 429）、`TIMEOUT` 504、`CANCELLED` 408，其余 500。

### 失败调用的副作用

调用失败时，事务回滚，仓储写入随之撤销；暂存的实时推送丢弃，记下的缓存失效照常执行。访问日志与异常日志照常记录，标了审计的操作在操作日志里记一条失败；权限变更日志与数据变更只在成功时记录。登录相关的事件（密码错误、验证码错误、节流拒绝、第二步验证码错误）无论成败都记入登录日志。

### 日志写入

各类日志只进一个有界队列（`BasicApp:Auditing:QueueCapacity`，缺省 10000），由后台攒批落库；写日志不阻塞调用、不加入调用的事务，也不改变调用结果。队列满时新到的日志丢弃并计数，丢的是日志，不是调用。

## 普通端点

上传、下载、头像这类普通端点不是操作，但没有标绕过，所以仍在内核管道里执行：端点上用 `RequireXiHanPermission(...)` / `RequireXiHanAuthentication()` 声明的要求由内核的认证与授权判定。宿主的 `AuditedEndpointFilter` 在端点执行时登记端点身份与实际状态码，访问日志与数据变更按 `files.upload` 这类名字记录，写入类端点另进操作日志。

## 扩展：加一个自己的中间件

需要对一批操作做同一件事（额外的门禁、上下文补充、提交后的动作）时，在自己的包里写一个内核中间件，而不是在每个操作里重复：

```csharp
public sealed class MaintenanceWindowMiddleware(MaintenanceWindows windows) : IPipelineMiddleware
{
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        if (context.GetSecurity().Tenant?.Id is { } tenant && windows.IsClosed(tenant))
        {
            // 设置结果后直接返回，不再调用后面的中间件
            context.SetOutcome(Error.Unavailable(MyErrors.WindowClosed, MyMessages.WindowClosed));
            return;
        }

        await nextStep(context).ConfigureAwait(false);
    }
}
```

在包的 `Feature.Configure` 里登记，并写清它与别的中间件的先后：

```csharp
context.AddMiddleware<MaintenanceWindowMiddleware>(PipelineStage.Tenant);
context.Pipeline.After<MaintenanceWindowMiddleware, TenantResolutionMiddleware>();
```

选阶段的原则：要用主体就放在 Authenticate 之后，要用租户就放在 Tenant 之后；要在事务提交之后做事就放在 Transaction 开头（`Placement.Beginning`）并 `Before<…, UnitOfWorkMiddleware>()`；要与业务写入同一个事务就放在 Handle。写好之后用 `pipeline` 命令确认位置。上面的 `MaintenanceWindows`、`MyErrors` 是示意的类型名，按自己的包命名。

## 常见问题

::: details 接口返回 403，怎么知道是哪一步拒绝的？
看响应里的错误码：`IDENTITY_DENIED_*` 是会话门禁，`ACCESS_DENIED_004` 是访问策略，`SECURITY_DENIED_004` 是缺权限码，`ACCESS_DENIED_006` / `007` 是字段安全。再按响应的 `traceId` 到「链路追踪」页看同一条链路上的访问日志与条件命中。
:::

::: details 为什么实时 Hub 要用 ASP.NET Core 的认证，而不是内核管道？
SignalR 的长连接不是一次次的操作调用，没法套进内核管道，所以 Hub 端点绕过管道、用 ASP.NET Core 的认证与授权。认证方案用的是框架的 `XiHan` 方案，和内核认证同一套 JWT 参数，令牌只在 `/hubs` 下才从查询串读。
:::

::: details 作业与消息处理器也会被访问策略拦下吗？
不会。访问策略只管外部协议（HTTP、gRPC、MCP）；作业、消息处理、工作流与命令行是应用自己发起的调用，不经它判定。它们仍会经过事务、审计等其余阶段。
:::

## 延伸阅读

- [架构总览](./introduction)：一次调用的全貌与宿主装配
- [统一认证](./authentication) · [权限管理](./permission) · [访问策略与权限条件](./access-policy) · [数据权限与字段安全](./data-permission) · [日志审计](./logging)
- 框架站：[执行管道](https://framework.docs.xihanfun.com/startup/pipeline)
