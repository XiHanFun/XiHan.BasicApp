来源：https://basicapp.docs.xihanfun.com/backend/open-api

# 开放平台

本页说明 OpenPlatform 包（Tier 2）提供的四种对外接入方式，适用于后端开发者与第三方对接方。

| 方式 | 适合 | 凭据 |
| --- | --- | --- |
| 签名开放接口 | 服务端到服务端，调用 `open.*` 操作 | 个人中心申请的 AppKey / 密钥，HMAC 签名，可加密请求与响应 |
| OAuth 2.0 / OIDC 服务端 | 第三方应用以用户身份登录、取用户信息 | OAuth 应用的客户端 ID / 密钥，授权码 + PKCE |
| 入站 Webhook | 第三方回调本系统（支付通知、短信回执、Telegram 等） | 各家自己的签名或密钥，由接收方核对 |
| 出站 Webhook | 本系统把事件推给订阅方 | 订阅自带的签名密钥，HMAC-SHA256 签名 |

本页的「开放接口」与接口文档的 `/openapi.json`（OpenAPI 规范文档）不是一回事。

## 签名开放接口

### 凭证

开放接口凭证由 Identity 的个人中心自助管理（`SysUserApiCredential`，密钥加密存储），只要求登录：

| 操作 | 说明 |
| --- | --- |
| `my-api-credentials.list` / `create` / `update` / `delete` | 申请与维护凭证 |
| `my-api-credentials.rotate-secret` | 轮换密钥 |
| `my-api-credentials.settings` / `update-settings` | 签名算法（`HmacSHA256` / `HmacSHA512`，缺省 `HmacSHA256`）与 IP 白名单，作用于本人全部凭证 |

凭证停用、或归属人账号不正常时验签一律失败；验签通过即记下凭证的最近使用时间。

管理员在「API 凭证」页（`identity.api-credentials`，开放接口目录下）看这一侧用户的凭证（平台看全部，租户侧再按数据范围收窄，不回显密钥），可以停用、启用，并设调用额度：

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `api-credentials.list` | `identity.api-credentials.read` | 带归属人、最近使用时间与额度 |
| `api-credentials.set-rate-limit` | `identity.api-credentials.update` | 批量：取系统参数、单独设（次数 1 到 1000000、周期 1 到 86400 秒）或不限 |
| `api-credentials.set-status` | `identity.api-credentials.update` | 批量启停 |

### 调用额度

验签通过后，`ApiCredentialRateLimitMiddleware` 在 Authorize 阶段按凭证计数：单独设了额度的用它，不限的放行，其余取系统参数 `openplatform.api-credential-rate-limit`（JSON `{"permits": 次数, "periodSeconds": 秒数}`，缺省 `permits` 为 0 即不限，租户可覆盖，按签名调用落在的那一侧读）。超出返回 429 `KERNEL_UNAVAILABLE_002` 并带 `Retry-After`。计数用框架的分区限流存储，多实例共用。

### 验签中间件

`RequestSigningMiddleware` 在 Authenticate 阶段、只对 `open.*` 操作生效，依次校验：请求头 → 时间窗（`BasicApp:OpenPlatform:TimestampToleranceSeconds`，缺省 300 秒，随机串保留它的两倍）→ 凭证 → IP 白名单 → 算法 → 请求体（超限 `MaxRequestBodyBytes`、解密）→ 内容签名 → 请求签名，最后才占用随机串防重放（伪造的请求不能把正常请求的随机串占掉）。签名用恒定时间比较；失败按类别给 400 / 403 / 409。

- 签名恒开，没有「允许不签名」的开关；
- 算法以凭证的设置为准，请求头只能与之一致；
- 明文请求不必带 `X-Encrypt-Algorithm: NONE`；
- 要求加密响应或请求本身加密时，成功的 JSON 响应换成信封 `{alg, data, iv, contentSign}`。

请求头、规范串与加密方式见[接口对接指南](../api-guide)。宿主在 `UseXiHan()` 之前经 `UseOpenApiRequestBuffer` 留下请求体原文，验签用原文、加密的先解密再重新绑定载荷。

### 开放操作

| 操作 | 说明 |
| --- | --- |
| `open.ping` | 验签自检：返回 AppKey、归属人与服务端时间 |
| `open.echo` | 回显（解密后的）请求，核对请求体、内容签名与加密 |

验签中间件只对 `open.*` 操作生效，需要开放给第三方的能力以 `open.*` 操作的形式新增。

### 开放接口日志

每次 `open.*` 调用无论成败都登记一条开放接口日志（凭证、结果、耗时、请求响应摘要），由 Auditing 落库，`open-api-logs.*` 查询（`auditing.open-api-logs.read`），日志落在凭证归属人的注册地一侧。

## OAuth 2.0 / OIDC 服务端

### 端点

前缀 `/api/oauth2`，宿主映射的普通端点，绕过内核管道，回原始 OAuth JSON（不是 Problem Details）：

| 端点 | 说明 |
| --- | --- |
| `GET /api/oauth2/authorize` | 把查询串原样带去前端同意页（`BasicApp:OpenPlatform:ConsentPageUrl`，缺省 `/#/oauth/authorize`） |
| `POST /api/oauth2/token` | 表单：`authorization_code` + PKCE、`refresh_token`；其他授权类型一律拒绝 |
| `POST /api/oauth2/revoke` | RFC 7009 |
| `GET` / `POST /api/oauth2/userinfo` | 用户信息 |
| `GET /api/oauth2/.well-known/openid-configuration` | OIDC 发现文档 |
| `GET /api/oauth2/jwks` | 全部在用的签名公钥（`SysOAuthSigningKey`） |

签发者取 `BasicApp:OpenPlatform:Issuer`，不配即请求来源加 `/api/oauth2`；反向代理后必须显式配置。ID 令牌有效期 `IdTokenLifetimeSeconds`（缺省 600 秒）。

### 同意

前端同意页（`packages/views/_core/oauth/authorize.vue`）用当前登录的用户调用，全部只要求登录：

| 操作 | 说明 |
| --- | --- |
| `oauth-consents.resolve` | 解析授权请求，展示应用与请求的范围 |
| `oauth-consents.approve` / `deny` | 同意或拒绝，同意即签发授权码并重定向 |
| `oauth-consents.list` / `revoke` | 个人中心「已授权的应用」 |

### 应用管理

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `oauth-apps.list` / `get` | `openplatform.oauth-apps.read` | 平台管理全部应用（含用户自助注册的），客户端密钥不回显 |
| `oauth-apps.create` / `update` / `delete` | `openplatform.oauth-apps.create` / `update` / `delete` | 类型 `Web` / `Mobile` / `Desktop` / `Service`，客户端 `Confidential` / `Public`，回调地址、范围；删除后发给它的令牌即失效 |
| `oauth-apps.reset-secret` | `openplatform.oauth-apps.update` | 重置客户端密钥 |
| `my-oauth-apps.list` / `get` / `create` / `update` / `reset-secret` / `delete` | 登录即可 | 个人中心「我的应用」：用户自助注册的应用 |

### 签名密钥

id_token 用 RS256 签名，私钥加密存平台库，第一次签发时自动生成一把。「应用管理」页的「签名密钥」抽屉：

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `oauth-signing-keys.list` | `openplatform.oauth-signing-keys.read` | 全部密钥与状态：签名中、待接替、仅验证、已停用 |
| `oauth-signing-keys.rotate` | `openplatform.oauth-signing-keys.rotate` | 生成新密钥：即刻在 JWKS 公布，15 分钟后接替签名（各实例十分钟重读一次、JWKS 响应缓存五分钟）；已有一把待接替的即拒绝 |
| `oauth-signing-keys.retire` | `openplatform.oauth-signing-keys.retire` | 停用不再签名的密钥：JWKS 不再公布，它签过的 id_token 随之验不过；正在签名的不能停用，停用待接替的即取消这次轮换 |

被接替的密钥至少留过 id_token 有效期（`IdTokenLifetimeSeconds`）再停用。

权限码只在平台一侧。作业 `openplatform.oauth-cleanup` 每天 03:30（UTC）物理删除过期一天的授权码与过期七天的令牌。

## 入站 Webhook

第三方回调常常是表单或原始文本，签名在报文里，还要按对方的格式应答（纯文本 `success`、对方规定的 JSON），进不了只收 JSON 的操作。它们一律走框架的入站 Webhook 适配器，不写绕过管道的普通端点：

- 端点 `GET` / `POST /webhooks/{kind}/{**subpath}`，宿主 `MapXiHanWebhooks()` 映射，不经内核管道：不认 `Authorization` 与 Cookie，发送方的身份只由接收方验签确定。`kind` 是接收方类型（小写字母、数字与连字符），子路径交给接收方区分同一类型下的来源（商户号、机器人名称）。
- 一次回调依次是：宿主按来源地址限流（超出 429，见下）→ 找接收方（没登记 404）→ 按接收方声明的上限有界地读请求体（超过 400，不进存储）→ 原始报文写进入站报文存储（写不下 503，让对方重试）→ 验签（不通过按接收方的格式应答，不进管道）→ 派发，以服务身份经完整管道调用内部操作（事务、审计、trace-id 照常）→ 按对方的格式应答。
- 反向代理要把 `/webhooks/` 转给后端，见[部署](../deployment)。

### 写一个接收方

接收方实现框架的 `IWebhookReceiver`，放在用到它的能力包里（工程加 `<XiHanFrameworkReference Include="XiHan.Framework.Protocols.Webhooks" />`，清单 `Requires` 加 `protocols.webhooks@1`），在 `<包>Feature.Configure` 里按类型登记，并声明它调用操作要用的权限码：

```csharp
context.Services
    .AddWebhookReceiver<PaymentNotifyReceiver>("payment")   // POST /webhooks/payment/{商户号}
    .AddWebhookReceiverPermissions("payment", PermissionScope.Tenant, PaymentPermissions.Confirm);
```

```csharp
public sealed class PaymentNotifyReceiver(PaymentKeys keys) : IWebhookReceiver
{
    public long MaxBodyBytes => 64 * 1024;
    public WebhookProcessing Processing => WebhookProcessing.Dispatch;

    // 按原始字节验签；时效以接收时刻为准，重放才能再次通过
    public ValueTask<Result> VerifyAsync(InboundWebhook webhook, CancellationToken cancellationToken)
        => ValueTask.FromResult(keys.Verify(webhook.Subpath, webhook.Body.Span, webhook.Header("X-Signature"), webhook.ReceivedAt)
            ? Result.Success()
            : Result.Failure(Error.Denied(WebhooksErrors.SignatureInvalid, WebhooksMessages.SignatureInvalid, MessageArguments.Of(("kind", webhook.Kind)))));

    // 决定以服务身份调用哪个操作；业务键存进报文，入站报文页按它查
    public ValueTask<Result<WebhookDispatch>> DispatchAsync(InboundWebhook webhook, CancellationToken cancellationToken)
    {
        var order = webhook.ReadForm().First(p => p.Key == "out_trade_no").Value;
        var dispatch = WebhookDispatch.Invoke("payments.confirm", new ConfirmPaymentRequest(order), PaymentJsonContext.Default.ConfirmPaymentRequest);
        return ValueTask.FromResult(Result.Success(dispatch with { BusinessKey = order }));
    }

    // 按对方的格式应答：失败写对方会重试的状态
    public async ValueTask WriteAckAsync(HttpResponse response, WebhookAck ack, CancellationToken cancellationToken)
    {
        response.StatusCode = ack.Verified ? StatusCodes.Status200OK : StatusCodes.Status401Unauthorized;
        await response.WriteAsync(ack.IsSuccess ? "success" : "fail", cancellationToken);
    }
}
```

- 接收方是作用域服务，验签可以查库里的密钥；验签与派发返回失败结果，不抛异常（抛出的记 Error 日志，结果是 `KERNEL_UNEXPECTED_001`）。读法有 `Header`、`ReadQuery`、`ReadForm`、`ReadText`，签名要按原始字节核对的用 `Body`。
- 派发返回 `WebhookDispatch.Invoke(操作 ID, 请求)` 调一个内部操作，给了 `Tenant` 即以那个租户调用、不给是平台调用；返回 `WebhookDispatch.Ignore` 不调用操作（握手、心跳、不关心的事件，或像 Telegram 那样自己交给后台处理）。返回失败即处理失败、不调用操作。
- 内部调用的主体是认证方案 `Webhook`、ID 为接收方类型的服务主体，照常鉴权：它持有的只是接收方经 Contracts 的 `AddWebhookReceiverPermissions(类型, 作用侧, 权限码…)` 声明的码，没声明的操作一律 403，不能声明 `*`。授予不落在授予存储里，命中后照常经作用侧与套餐收窄，以租户调用的还受那个租户的套餐限制。
- 作用侧是接收方派发调用的那一侧：`Platform` 的码只在不给 `Tenant` 的调用里算数，`Tenant` 的只在给了 `Tenant` 的调用里算数，`Both` 两侧都算。声明的码不在权限目录里、不属于声明的作用侧，或同一类型声明了两次，启动即失败；只调匿名操作或不调操作的接收方（如 Telegram）不用声明。
- 处理方式 `Dispatch` 在请求内处理、结果决定应答；`Defer` 放进有上限的后台队列（`XiHan:Protocols:Webhooks:DeferredCapacity`）后立即按成功应答，进程停止时没处理完的在入站报文页重放补上。
- 处理方必须幂等：对方会重推，管理员也会重放。来源 IP 白名单另登记 `IWebhookSourceFilter`（`AddWebhookSourceFilter<T>()`）。
- 按来源限流在宿主，缺省关闭，部署方在 [`BasicApp:InboundWebhooks:RateLimit`](../configuration#basicapp-inboundwebhooks) 里打开：读请求体之前按连接的客户端地址取许可（打开后缺省每个来源每 60 秒 300 次，IPv6 按前 64 位），超出 429 带 `Retry-After`、错误码 `KERNEL_UNAVAILABLE_002`，不读请求体、不进存储，大请求与洪泛请求在这里就挡下。额度在框架的限流存储里，配了 Redis 即多实例共用；地址取转发头还原后的，经反向代理时要配好 [`BasicApp:ForwardedHeaders`](../configuration#basicapp-forwardedheaders)，否则所有回调共用代理的那一份额度。框架的分区限流规则（协议含 `webhooks`）照旧作用在派发出的操作调用上。

Notification 的 Telegram 就是一个接收方（类型 `telegram`，地址 `/webhooks/telegram/{机器人名称}`，见[消息通知](./messaging#telegram-机器人)）。

### 入站报文

报文存进平台库按月分表的 `SysInboundWebhook`（替换框架缺省的内存环形缓冲），写入独立于任何调用的事务：

- 请求头与查询串里名字像签名、密钥、令牌、授权的值，以及 JSON、表单正文里的同类字段，展示时是 `***`；原值连同路径经数据保护加密另存一列，只给重放用。
- 验签不通过的也留着；验签与处理的结果、处理次数、调用的操作、业务键、错误与 trace-id 回写到同一行，只留最近的一次。
- 平台参数 `openplatform.inbound-webhooks.retention-days`（缺省 30 天）之前的由作业 `openplatform.inbound-webhooks.cleanup` 每天 03:45（UTC）删掉。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `inbound-webhooks.list` / `get` | `openplatform.inbound-webhooks.read` | 按接收时间、类型、方法、状态、业务键、来源地址、操作与 trace-id 筛选；详情带请求头与请求体 |
| `inbound-webhooks.replay` | `openplatform.inbound-webhooks.replay` | 批量重放（一次最多 100 条）：用存下的原值再走一遍接收方，重新验签、处理次数加 1，逐项给出结果（找不到、类型没有接收方、验签不过与处理失败都是失败项） |

页面在「集成中心 → 开放接口 → 入站 Webhook」，只在平台一侧。

## 出站 Webhook

事件发生时，本系统把它 `POST` 到订阅方给的地址。管理员在「集成中心 → 开放接口 → Webhook 订阅」管本侧的订阅，订阅方在个人中心「Webhook 订阅」页签管自己的；两侧各管各的，互相看不到。

### 订阅

订阅（平台库 `SysWebhookSubscription`，按 `OwnerTenantId` 分侧）记下推送地址、要的事件类型、成功判定与自动停用的阈值：

- 事件类型只能选公开事件（Contracts 的 `PublicEvents`，与插件订阅的是同一批），至少一个。`webhook-subscriptions.event-types` 只列出发出它的包登记过的（可选模块关掉时它的事件不在），名称的消息键在发出它的包的消息目录里（见[领域事件](./entity#领域事件)），列出时按调用方区域给出名称，界面上的下拉显示名称、主题作副文本；订阅列表与个人中心的订阅卡片上事件也显示名称、悬停看主题，详情里名称下面带主题，已不在列表里的主题（事件下线）照旧显示主题。
- 推送地址须是 `http` / `https` 的绝对地址，不带用户信息与片段。主机是字面 IP 时新建就按出站地址策略核对（回环、内网、云元数据地址 `OPENPLATFORM_VALIDATION_018`）；主机名到发送时才解析，连接回调只连策略允许的地址，不跟重定向。要推到内网，按 `XiHan:Security:Outbound` 放行。
- 每个订阅自带签名密钥（256 位随机数，加密存储），只在新建与重置时返回一次；重置后还在重试的投递按新密钥签。
- 成功判定：响应 2xx 即成功；填了约定文本的，还要响应体包含它（对方回 `200` 加 `fail` 这类写法）。
- 连续失败按尝试计，成功即清零；达到阈值（缺省 10）自动停用，给所属账号发一条站内通知。重新启用即清零，停用期间轮到的投递取消、不补发，要补就重推。
- 所属账号：订阅方在个人中心建的就是本人；管理员新建时可以选本侧的另一个账号（界面上要能读用户，`identity.users.read`），不选即本人，修改时也可以换人。指定的账号须是本侧在用的账号，别的侧的、停用的、删除的一律 `OPENPLATFORM_VALIDATION_020`。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `webhook-subscriptions.list` / `get` | `openplatform.webhook-subscriptions.read` | 本侧全部，含订阅方自管的；按状态、事件类型、所属账号筛选 |
| `webhook-subscriptions.create` | `openplatform.webhook-subscriptions.create` | 返回签名密钥，要近期验证过身份 |
| `webhook-subscriptions.update` / `set-status` / `reset-secret` | `openplatform.webhook-subscriptions.update` | 修改内容、启停、重置签名密钥 |
| `webhook-subscriptions.delete` | `openplatform.webhook-subscriptions.delete` | 软删除，投递记录保留 |
| `webhook-subscriptions.event-types` | 已登录 | 可订阅的事件（发出它的包登记过的）：主题、按调用方区域的名称、发出它的包与英文说明 |
| `my-webhook-subscriptions.*` | 已登录 | 本人在当前一侧的订阅：列表、取、建、改、启停、重置密钥、删除；模仿会话只能看 |

### 投递

公开事件发生时，OpenPlatform 为事件所在一侧（信封里的租户，没有即平台）订阅了它的启用中的订阅各入队一条投递；业务包要自己推，经 Contracts 的 `IWebhookDispatcher`：

```csharp
// 投递记录写在当前调用的工作单元里，随业务一起提交；只匹配调用所在一侧的订阅
var queued = await dispatcher.EnqueueAsync(context, WebhookOwner.User(userId), Topics.WorkflowApprovalCompleted, payload, urlOverride: callbackUri);
```

- `WebhookOwner.Side` 投给这一侧的全部订阅，`WebhookOwner.User(id)` 只投给这个账号的；`urlOverride` 只改这一次的目标地址，签名照用订阅的密钥。事件类型同样只能是公开事件。
- 每次尝试经框架的延迟消息（`IMessageScheduler`，清单依赖 `messaging.delayed@1`）排期：在调用里进发件箱、随事务提交，内存、Redis、RabbitMQ 三种代理都提供。失败后按 `BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds`（缺省 `60,300,1800,7200,21600` 秒）依次重试，用完即放弃；一次请求的超时是 `TimeoutSeconds`（缺省 10 秒）。
- 投递记录在平台库按月分表的 `SysWebhookDelivery`：请求体原样存下，重试与重推发同一份字节；最近一次的状态码、耗时、响应体（截断到 2000 个字符）与失败原因（非 2xx、缺约定文本、超时、连接失败、被出站策略拦下）回写同一行。请求也记进[出站调用日志](./logging)，业务键相同。
- 公开事件的投递以消息 ID 为事件 ID、以信封的主题标识（如用户 ID）为业务键；同一条消息重投时不会重复入队。
- 平台参数 `openplatform.webhook-deliveries.retention-days`（缺省 30 天）之前入队、已经结束的投递记录由作业 `openplatform.webhook-deliveries.cleanup` 每天 04:15（UTC）删掉，两侧的都删；还在等待的不删，结束之后下一轮再删。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `webhook-deliveries.list` / `get` | `openplatform.webhook-deliveries.read` | 按入队时间、状态、事件类型、事件 ID、业务键、订阅筛选；详情带请求体与最近一次的响应 |
| `webhook-deliveries.redeliver` | `openplatform.webhook-deliveries.redeliver` | 批量重推（一次最多 100 条）：另起一条投递立即发出，事件 ID、目标地址与请求体不变；还在等待的、订阅已删除或没启用的逐项失败 |

### 接收方核对

每次推送带这些请求头，请求体是事件信封：

| 请求头 | 内容 |
| --- | --- |
| `X-Timestamp` | 发出时的 Unix 秒 |
| `X-Signature` | 签名：用订阅密钥（UTF-8）对「`X-Timestamp` 原文 + `\n` + 请求体原始字节」做 HMAC-SHA256，小写十六进制 |
| `X-Event-Id` | 事件 ID，重试与重推不变，按它去重 |
| `X-Event-Type` | 事件类型（主题） |
| `X-Delivery-Id` | 投递 ID，重推时是新的 |

```json
{ "id": "…", "type": "basicapp.identity.user-created", "time": "2026-11-30T08:00:00+00:00", "data": { "userId": "…", "userName": "ann" } }
```

接收方按原始字节重算签名、恒定时间比较，核对时间戳在自己的时间窗内（如五分钟），再按 `X-Event-Id` 去重：同一个事件可能因重试、网络抖动或重推到达不止一次。签名写法与[签名开放接口](#签名开放接口)同一套算法与编码。

## 第三方登录

用 GitHub、企业微信这类外部身份登录 BasicApp，是 Identity 的能力，见[统一认证](./authentication)。

## 下一步

- [接口对接指南](../api-guide) · [统一认证](./authentication) · [日志审计](./logging)
