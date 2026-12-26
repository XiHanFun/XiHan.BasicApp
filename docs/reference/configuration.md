# 配置项

想调一个参数，却不知道键叫什么、写在哪、不写会怎样，在这一页按关键词搜。后端的配置都在 `backend/src/XiHan.BasicApp.Host/appsettings.json`，前端的在 `frontend/.env`。

## 常改的几项

| 想做什么 | 键 |
| --- | --- |
| 换后端端口 | `Kestrel:Endpoints:Http:Url` |
| 登录不要验证码 | `BasicApp:Auth:CaptchaEnabled` |
| 登录状态保持更久 | `BasicApp:Auth:RefreshTokenDays` |
| 上传更大的文件 | `BasicApp:Files:MaxUploadBytes` |
| 前后端不同域名，浏览器报跨域 | `BasicApp:Cors:AllowedOrigins` |
| 日志里的 IP 全是代理的 | `BasicApp:ForwardedHeaders:KnownProxies` |
| 关掉用不到的模块 | `BasicApp:Modules:<模块名>:Enabled` |
| 正式环境打开接口文档 | `BasicApp:ApiDocs:Enabled` |

## 怎么看这些表

- 每个小节的标题是配置节，表里的键是它下面的相对路径。`BasicApp:Auth` 一节里的 `CaptchaEnabled`，完整的键是 `BasicApp:Auth:CaptchaEnabled`。
- 用环境变量设置时把冒号换成双下划线，如 `BasicApp__Auth__CaptchaEnabled=false`。
- 「缺省」是仓库 `appsettings.json` 里的值，文件里没写的是不写时的行为。「—」表示没有缺省值。
- `<…>` 是要自己起的名字，`[]` 是列表里的一项。
- 时长写作 `hh:mm:ss`，带天数写 `d.hh:mm:ss`。
- 改完要重启后端，只有日志级别存盘就生效。类型或范围写错时，除了注明的几节，启动直接失败并指出是哪个键。

::: warning 列表和字典没有内容时整项不写
`XiHan:*` 下有的列表（如 `XiHan:Auditing:Exclude`）写成空的 `[]`，应用会启动失败。用不到就把这一项删掉。
:::

多个来源谁覆盖谁、密钥放哪里、`XiHan:Bindings` 怎么写，见[配置](/basics/configuration)。用编辑器打开 `appsettings.json`，也能看到每个键的说明。

## 必须填的

这四项没有缺省值。本机开发写在 `appsettings.Development.json` 里，部署时用环境变量提供。

| 键 | 说明 |
| --- | --- |
| `XiHan:Bindings:db:value` | 平台库的连接串，不配则启动失败 |
| `XiHan:Security:Jwt:Secret` | 签发登录令牌的密钥，至少 32 字节 |
| `XiHan:ObjectStorage:SignedUrls:Secret` | 签发文件下载地址的密钥，至少 32 字节 |
| `BasicApp:Seed:SuperAdminPassword` | `superadmin` 的初始密码，只在第一次写入种子时用 |

部署多个实例时，两个密钥在所有实例上必须相同。

开发环境另外打开了这几项，正式环境里是关的：

| 键 | 开发环境的值 |
| --- | --- |
| `XiHan:Persistence:SqlSugar:InitTables` | `true`，启动时按实体建表补列 |
| `BasicApp:Schema:CreateDatabase` | `true`，库不存在就新建 |
| `BasicApp:Seed:RunOnStartup` | `true`，启动时写入种子数据 |
| `BasicApp:ApiDocs:Enabled` | `true`，提供接口文档 |
| `BasicApp:Auth:SelfRegistrationEnabled` | `true`，开放自助注册 |
| `XiHan:Security:Outbound:AllowLoopback` | `true`，允许访问本机地址 |
| `BasicApp:CodeGeneration:EnableGenerateToProject` | `true`，代码直接生成到项目 |

## 端口与日志

ASP.NET Core 自己的配置，写在文件最外层。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Kestrel:Endpoints:Http:Url` | `http://localhost:9710` | HTTP、MCP 与实时推送的监听地址 |
| `Kestrel:Endpoints:Grpc:Url` | `http://127.0.0.1:9711` | gRPC 的监听地址 |
| `Kestrel:Endpoints:Grpc:Protocols` | `Http2` | gRPC 要求 HTTP/2，不要改 |
| `Logging:LogLevel:Default` | `Information` | 缺省的日志级别 |
| `Logging:LogLevel:<类别>` | — | 某一类日志的级别，如 `Microsoft.AspNetCore`（缺省 `Warning`）、`XiHan` |
| `AllowedHosts` | `*` | 允许访问的域名，分号分隔 |

## 连接

### XiHan:Bindings

数据库、缓存等外部服务的地址。绑定名固定，一律小写。

| 键 | 说明 |
| --- | --- |
| `db` | 平台库，必须有 |
| `cache` | Redis 缓存。不配用进程内缓存，只适合单机 |
| `queue` | 消息代理。`type` 是 `cache:distributed` 用 Redis，`queue` 用 RabbitMQ，不配用进程内消息 |
| `nacos` | Nacos 配置中心，可选 |

每个绑定有这些属性：

| 键 | 说明 |
| --- | --- |
| `<绑定名>:type` | 种类：`connection:relational`、`cache:distributed`、`queue`、`configuration:remote` |
| `<绑定名>:value` | 连接串或地址 |
| `<绑定名>:provider` | 数据库种类，不写即 `postgresql` |
| `<绑定名>:username` | 用户名，覆盖连接串里的；数据库的写在连接串里 |
| `<绑定名>:password` | 密码，同上 |

### BasicApp:Database

平台库的从库与 SQL 日志。独立库的租户不走从库。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Replicas:[]:ConnectionString` | — | 从库的连接串。配了之后，只读操作从从库读 |
| `Replicas:[]:HitRate` | — | 分到的读流量权重，不写取 `XiHan:Persistence:SqlSugar:Replicas:DefaultHitRate` |
| `LogSql` | `false` | 记录每条 SQL，日志量大，只在排查时开 |
| `LogSqlErrors` | `true` | 记录执行出错的 SQL |
| `LogSlowSql` | `true` | 记录慢 SQL |
| `SlowSqlThresholdMilliseconds` | `1000` | 超过多少毫秒算慢 |

### BasicApp:Schema

启动时怎么升级表结构，做法见[表结构升级](/engineering/schema)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AutoUpgrade` | `true` | 启动时自动升级，失败就不启动。关掉后要先手工执行 `schema upgrade` |
| `CreateDatabase` | `false` | 库不存在时先建库 |
| `Directory` | — | 升级脚本目录，不写即程序目录下的 `Schema` |
| `LockExpiryMinutes` | `30` | 升级中的实例意外退出后，过多久别的实例能接手 |
| `LockWaitMinutes` | `10` | 等别的实例升级完，最多等多久 |

### BasicApp:Seed

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `RunOnStartup` | `false` | 启动时写入种子数据，可重复执行 |
| `EnableDemoData` | `false`，开发环境 `true` | 种子另写演示租户、成员与各页面的业务数据，见[公开演示站点](/engineering/demo-site) |
| `SuperAdminPassword` | — | 超级管理员的初始密码，账号已存在时不起作用 |

### BasicApp:Demo

公开的演示站点用，见[公开演示站点](/engineering/demo-site)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `ReadOnly` | `false` | 只读演示：经 HTTP、gRPC、MCP 进来的写入与上传一律 403（`RUNTIME_DENIED_001`），登录、切换租户、模仿登录等会话操作照常 |

## 功能开关

### BasicApp:Modules

可选模块写 `<模块名>:Enabled`，缺省全部开启。关掉后页面、菜单与权限码都不再出现，接口返回 404。

| 键 | 关掉后还会影响 |
| --- | --- |
| `Workbench:Enabled` | 登录后落到第一个有权限的页面，前端把 `VITE_HOME_PATH` 留空 |
| `Workflow:Enabled` | 流程定义、流程实例与审批中心一起消失 |
| `Forms:Enabled` | 已绑定表单的流程不能再发起 |
| `Printing:Enabled` | 不能再按模板打印 |
| `Reporting:Enabled` | 报表中心与数据大屏一起消失 |
| `CodeGeneration:Enabled` | 已登记的外部数据源不再连接 |
| `Chat:Enabled` | 聊天的实时连接与附件上传都不提供 |
| `AI:Enabled` | 聊天照常，AI 助手入口隐藏 |
| `Plugins:Enabled` | 已装的插件不再运行 |

### BasicApp:ApiDocs

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Enabled` | 开发环境 `true`，其余 `false` | 提供 `/scalar` 与 `/openapi.json`，不需要登录就能看 |

## 登录与权限

### BasicApp:Auth

能用哪些登录方式、密码要多复杂，在后台「参数配置」里改，不在这里。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AccessTokenMinutes` | `120` | 访问令牌有效期（分钟） |
| `RefreshTokenDays` | `7` | 多少天不用就要重新登录 |
| `SessionMaxDays` | `30` | 登录后最长保持多少天，到期一定要重新登录 |
| `MaxFailedAccessAttempts` | `5` | 连续输错多少次锁定账号 |
| `LockoutMinutes` | `15` | 锁定多久（分钟） |
| `SessionCacheSeconds` | `30` | 踢下线后，最迟多少秒在其他实例上生效 |
| `RefreshReuseGraceSeconds` | `30` | 旧刷新令牌再次出现的宽限秒数，过了就当令牌泄露，吊销会话 |
| `LoginIpAllowListEnabled` | `true` | 核对账号的登录 IP 白名单。自己被拦在外面时关掉再重启 |
| `CaptchaEnabled` | `true` | 密码登录要图形验证码 |
| `CaptchaSeconds` | `300` | 图形验证码有效期（秒） |
| `LoginThrottleWindowSeconds` | `60` | 统计登录失败次数的时间窗（秒） |
| `LoginThrottleAccountLimit` | `5` | 同一账号在同一地址，每个时间窗能失败几次 |
| `LoginThrottleIpLimit` | `30` | 同一地址，每个时间窗能失败几次 |
| `TwoFactorTicketMinutes` | `10` | 双因素这一步最多停留多久（分钟） |
| `TwoFactorTicketMaxFailures` | `5` | 双因素能输错几次，用完要重新登录 |
| `SelfRegistrationEnabled` | `false` | 开放自助注册，注册出来的是平台账号 |
| `VerificationCodeMinutes` | `10` | 邮件、短信验证码有效期（分钟） |
| `VerificationCodeIntervalSeconds` | `60` | 两次发码至少隔多久（秒） |
| `VerificationCodeDailyPerTarget` | `10` | 一个邮箱或手机号每天最多收几次 |
| `VerificationCodeDailyPerAddress` | `50` | 一个客户端地址每天最多发几次 |
| `VerificationCodeMaxFailures` | `5` | 一个验证码能输错几次 |
| `VerificationCodeLockoutMinutes` | `10` | 输错用完后，多久不能再发码（分钟） |

### BasicApp:Auth:OAuth

用 GitHub、微信等第三方账号登录，接入步骤见[登录与会话](/advanced/authentication)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Enabled` | `true` | 总开关，没配提供方时等于关 |
| `FrontendCallbackUrl` | `/#/auth/oauth-callback` | 登录完成后回到的前端页面 |
| `CallbackBaseUrl` | — | 回调地址的域名部分，如 `https://admin.example.com`；不写取请求的域名 |
| `Providers:[]:Name` | — | 名称，小写，也是回调地址的一段 |
| `Providers:[]:Provider` | — | 类型，不写按 `Name` 判断：`github`、`gitee`、`gitlab`、`google`、`microsoft`、`qq`、`wechat`、`wecom`、`lark`、`dingtalk` |
| `Providers:[]:ClientId` | — | 应用 ID；微信填 `appid`，企业微信填 `corpid` |
| `Providers:[]:ClientSecret` | — | 应用密钥 |
| `Providers:[]:Enabled` | `true` | 是否启用这一个 |
| `Providers:[]:DisplayName` | — | 登录页上的名字，不写同 `Name` |
| `Providers:[]:Mode` | `QrCode` | `QrCode` 扫码，`Account` 账号授权；只对微信、企业微信、飞书、钉钉有用 |
| `Providers:[]:AgentId` | — | 企业微信的应用 AgentId |
| `Providers:[]:CorpId` | — | 只允许某个钉钉组织登录 |
| `Providers:[]:LoadMemberProfile` | — | 企业微信再取一次成员资料，姓名通常只在里面 |
| `Providers:[]:Scopes` | — | 额外的授权范围；微信与企业微信是整体替换 |
| `Providers:[]:AuthorizationEndpoint` | — | 换一个授权页地址 |
| `Providers:[]:Audience` | `common` | 微软账号的范围：`common`、`organizations`、`consumers` |
| `Providers:[]:BaseUrl` | `https://gitlab.com` | 自建 GitLab 的地址 |

### BasicApp:Access

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `PermissionConditionMode` | `Enforce` | 权限条件：`Enforce` 生效，`LogOnly` 只记日志不拦，`Disabled` 不判断 |
| `AccessPolicyEnabled` | `true` | 访问策略总开关。策略把自己锁在外面时关掉 |
| `ConditionTimeZone` | `Asia/Shanghai` | 条件里的时间按哪个时区算 |

### XiHan:Security

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Jwt:Secret` | 必填 | 令牌密钥 |
| `Jwt:Issuer` | `xihan.basicapp` | 签发者，写了就会核对 |
| `Jwt:Audience` | `xihan.basicapp` | 受众，写了就会核对 |
| `Jwt:ClockSkewSeconds` | `60` | 核对有效期时允许的时钟误差（秒） |
| `Jwt:NameClaim` | `sub` | 哪个声明是用户 ID，不要改 |
| `RoleClaim` | `role` | 哪个声明是角色，不要改 |
| `RequireAuthentication` | `false` | 匿名请求一律拒绝。开了登录接口也进不来，保持 `false` |
| `Database:CacheTimeToLiveSeconds` | `30` | 授权数据的缓存秒数；改权限立即生效，不受它影响 |
| `Ip2Region:V4Database` | `IpDatabases/ip2region_v4.xdb` | IPv4 归属地库，文件缺了就不显示归属地 |
| `Ip2Region:V6Database` | `IpDatabases/ip2region_v6.xdb` | IPv6 归属地库 |

### XiHan:Security:Outbound

服务端访问用户填写的地址时，缺省只能连公网。连内网的 MinIO、Webhook、模型服务或流程接口，要在这里放行。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AllowLoopback` | `false` | 放行本机地址，只用于开发 |
| `AllowPrivateNetwork` | `false` | 放行全部私网地址 |
| `AllowedNetworks` | — | 放行指定网段，如 `10.0.8.0/24` |
| `AllowedHosts` | — | 放行指定主机名，不带协议和端口 |

### XiHan:Security:WebAuthn

通行密钥登录。填了 `RelyingPartyId` 才启用，还要在后台的登录方式里勾上。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `RelyingPartyId` | 空 | 前端页面的域名，不带协议和端口。换域名后已登记的通行密钥全部失效 |
| `Origins` | — | 前端页面的地址，如 `https://admin.example.com`，启用时至少一个 |
| `UserVerification` | `Required` | 要不要指纹、面容或设备密码：`Required`、`Preferred`、`Discouraged` |
| `ResidentKey` | `Required` | `Required` 时登录不用填账号 |
| `TimeoutSeconds` | `300` | 一次操作的超时（秒） |
| `ChallengeSize` | `32` | 随机挑战的字节数，16–64 |

### XiHan:MultiTenancy

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `RequireTenant` | `false` | 必须带租户。平台账号没有租户，保持 `false` |
| `DefaultTenant` | — | 没有租户时用哪个。写了平台请求会落到这个租户，不要写 |
| `ValidateAgainstStore` | `true` | 核对租户存在且启用 |
| `TenantClaim` | `tenant` | 哪个声明是租户 ID，不要改 |
| `Database:CacheTimeToLiveSeconds` | `30` | 租户信息的缓存秒数；停用租户立即生效，不受它影响 |

## 对外访问

### BasicApp:ForwardedHeaders

部署在 Nginx 等反向代理后面时配，否则拿到的客户端地址都是代理的。本机的代理不用写。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `KnownProxies` | — | 受信任的代理地址，如 `10.0.0.5` |
| `KnownNetworks` | — | 受信任的代理网段，如 `10.0.0.0/8` |
| `ForwardLimit` | `1` | 经过几层代理就写几 |
| `ClientIpHeader` | 空 | 经过 CDN 时，CDN 写客户端地址的请求头名，如 `CF-Connecting-IP` |

### BasicApp:Cors

前端和后端不在同一个域名时配。两个来源键都不写，就只允许同源访问。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `AllowedOrigins` | — | 允许的前端地址，如 `https://admin.example.com`，结尾不带斜杠 |
| `AllowAnyOrigin` | `false` | 允许全部来源，不能和 `AllowedOrigins`、`AllowCredentials` 同时用 |
| `AllowAnyMethod` | `true` | 允许全部请求方法 |
| `AllowedMethods` | — | 上一项为 `false` 时必须写 |
| `AllowAnyHeader` | `true` | 允许全部请求头 |
| `AllowedHeaders` | — | 上一项为 `false` 时必须写 |
| `AllowCredentials` | `true` | 允许带凭据 |
| `ExposedHeaders` | — | 前端脚本能读到的响应头 |
| `PreflightMaxAgeSeconds` | `0` | 预检结果缓存多少秒，0 不缓存 |

### BasicApp:DataProtection

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `KeysDirectory` | — | 加密密钥的存放目录。多实例必须指向同一个共享目录，否则互相解不开；容器部署要挂出来 |

### XiHan:Protocols

操作怎样发布成 HTTP、gRPC 与 MCP。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Http:RoutePrefix` | `/api` | 接口地址的前缀，前端也按它调用，不要改 |
| `Http:MaxRequestBodyBytes` | `4194304` | 接口请求体上限（4 MB），不管文件上传 |
| `Http:Routes:<操作 ID>` | — | 换一个地址，如 `GET /reports/daily` |
| `Grpc:Package` | `xihan.basicapp` | protobuf 包名 |
| `Grpc:Methods:<操作 ID>` | — | 换一个 gRPC 方法名，写作 `Service/Method` |
| `Mcp:ServerName` | `XiHan.BasicApp` | AI 客户端看到的服务名 |
| `Mcp:ServerVersion` | — | AI 客户端看到的版本，不写即框架版本 |
| `Mcp:Instructions` | — | 给 AI 的使用说明 |
| `Mcp:Tools:<操作 ID>` | — | 换一个工具名 |
| `Mcp:AllowedOrigins` | — | 允许哪些网页调用，写完整来源 |
| `Mcp:MaxRequestBodyBytes` | `4194304` | HTTP 请求体上限（字节） |
| `Mcp:MaxStdioLineBytes` | `4194304` | 以子进程方式运行时，一行的上限（字节） |

### CloudEvents 入站与出站

内部系统之间用 CloudEvents 格式收发事件。入站地址是 `POST /events`，只开放给内网。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `BasicApp:CloudEvents:Enabled` | `false` | 打开 `POST /events` |
| `XiHan:Protocols:CloudEvents:Topics:<事件类型>` | — | 这类事件交给哪个主题 |
| `XiHan:Protocols:CloudEvents:AcceptUnmappedTypes` | `false` | 接收没映射的事件类型 |
| `XiHan:Protocols:CloudEvents:Inbound` | `Dispatch` | `Dispatch` 当场处理完再应答，`Publish` 放进消息队列就应答 |
| `XiHan:Protocols:CloudEvents:MaxRequestBodyBytes` | `1048576` | 请求体上限（字节） |
| `XiHan:Protocols:CloudEvents:MaxBatchSize` | `100` | 一批最多多少个事件 |
| `XiHan:Protocols:CloudEvents:Webhooks:<主题>` | — | 这个主题的事件推送到哪个地址 |
| `XiHan:Protocols:CloudEvents:Outbound` | `Binary` | 推送的格式：`Binary` 或 `Structured` |
| `XiHan:Protocols:CloudEvents:PropagateTraceContext` | `false` | 推送时带上链路追踪信息 |

### 入站 Webhook

第三方平台回调进来的地址是 `/webhooks/{kind}`。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `BasicApp:InboundWebhooks:RateLimit:Enabled` | `false` | 按来源地址限流 |
| `BasicApp:InboundWebhooks:RateLimit:PermitLimit` | `300` | 每个来源每个周期允许多少次 |
| `BasicApp:InboundWebhooks:RateLimit:PeriodSeconds` | `60` | 周期（秒） |
| `BasicApp:InboundWebhooks:RateLimit:Burst` | — | 一瞬间最多放行多少次，不写同 `PermitLimit` |
| `XiHan:Protocols:Webhooks:DeferredCapacity` | `1000` | 先应答后处理的报文最多排队多少条 |
| `XiHan:Protocols:Webhooks:MaxReplayBatchSize` | `100` | 一次最多重放多少条 |
| `XiHan:Protocols:Webhooks:StoreCapacity` | `1000` | 报文存在数据库里，这一项不起作用 |

### BasicApp:OpenPlatform

签名接口、OAuth 2.0 / OIDC 授权与出站 Webhook，用法见[开放平台](/advanced/open-platform)。数字超出范围时按边界值处理，不报错；`Webhooks` 写错则启动失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `TimestampToleranceSeconds` | `300` | 签名时间与服务器时间最多差多少秒 |
| `MaxRequestBodyBytes` | `2097152` | 签名接口的请求体上限（字节） |
| `Issuer` | — | OIDC 签发者地址。经过反向代理时要写，不写取请求的域名 |
| `ConsentPageUrl` | `/#/oauth/authorize` | 用户确认授权的页面 |
| `IdTokenLifetimeSeconds` | `600` | `id_token` 有效期（秒） |
| `Webhooks:RetryDelaySeconds` | `60,300,1800,7200,21600` | 推送失败后每次隔多少秒重试，写空串不重试 |
| `Webhooks:TimeoutSeconds` | `10` | 一次推送的超时（秒） |

## 业务功能

### BasicApp:Files

存储位置在后台「存储配置」里管理。这一节的数值写错不报错，按缺省值处理；上传类型写错则启动失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `LocalRootPath` | `App_Data/files` | 本地存储的根目录 |
| `MaxUploadBytes` | `104857600` | 单个文件上限（100 MB）。前面有 Nginx 时，它的上限也要够大 |
| `UploadPartBytes` | `8388608` | 分片上传每片多大（8 MB），不小于 5 MB |
| `UploadLifetime` | `1.00:00:00` | 分片上传要在多久内传完 |
| `LinkLifetime` | `00:30:00` | 下载地址的有效期 |
| `MaxLinkLifetime` | `7.00:00:00` | 下载地址最长能设多久 |
| `Upload:AllowedExtensions` | `[]` | 允许上传的扩展名，空列表用内置的常见类型 |
| `Upload:AttachmentExtensions:<来源>` | — | 某类附件单独的扩展名，来源：聊天 `chat`、流程表单 `workflow-form` |

### BasicApp:Notification

邮件、短信与机器人的账号在后台页面配置。这一节写错不报错，按缺省值处理。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `DispatchInterval` | `00:00:05` | 多久检查一次待发的消息，新消息会立即发 |
| `RetryDelay` | `00:00:30` | 失败后隔多久重试，第 n 次等 n 倍 |
| `MaxAttempts` | `3` | 每条最多发几次 |
| `StuckAfter` | `00:10:00` | 发送中超过多久没结果，重新排队 |
| `Telegram:MaxDispatchConcurrency` | `16` | 同时处理多少条 Telegram 消息 |
| `Telegram:DedupLifetime` | `00:30:00` | 消息去重保留多久 |
| `Telegram:PollingTimeoutSeconds` | `50` | 不用 Webhook 时，长轮询每次等多久（秒） |
| `Telegram:PollingLeaseTimeToLive` | `00:00:30` | 多实例时轮询的实例挂了，别的实例多久后接手 |
| `Telegram:Retry:MaxRetries` | `3` | 调用 Telegram 失败后再试几次 |
| `Telegram:Retry:BaseDelayMs` | `500` | 第一次重试等多少毫秒，之后翻倍 |
| `Telegram:Retry:MaxDelayMs` | `10000` | 重试最多等多少毫秒 |
| `Telegram:Retry:MaxRetryAfterSeconds` | `60` | 被 Telegram 限流时最多等多少秒，超过算失败 |
| `Telegram:Retry:NotifyAdminOnFinalFailure` | `true` | 最终失败时私信机器人管理员 |

### BasicApp:Realtime

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `SignalR:EnableDetailedErrors` | `false` | 把详细错误发给浏览器，只用于开发 |
| `SignalR:KeepAliveInterval` | `00:00:15` | 服务端多久发一次保活，不要超过 30 秒 |
| `SignalR:ClientTimeoutInterval` | `00:00:30` | 多久没收到客户端消息算断开 |
| `SignalR:HandshakeTimeout` | `00:00:15` | 建立连接的超时 |
| `SignalR:MaximumReceiveMessageSize` | `32768` | 客户端单条消息上限（字节） |
| `SignalR:StreamBufferCapacity` | `10` | 流式调用的缓冲条数 |
| `SignalR:MaximumParallelInvocationsPerClient` | `1` | 每个客户端同时能调几个方法 |
| `Presence:OfflineGrace` | `00:00:08` | 断开多久后才显示离线，刷新页面不会闪一下 |

### BasicApp:Chat:Calls

语音与视频通话，搭建中继见[通话中继 TURN](/engineering/turn)。不配时只有同一网段的人能接通。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `StunUrls` | — | STUN 地址，如 `stun:turn.example.com:3478` |
| `TurnUrls` | — | TURN 地址，如 `turn:turn.example.com:3478?transport=udp`，配了就要配密钥 |
| `TurnSecret` | — | 和 TURN 服务器上一样的共享密钥 |
| `TurnCredentialLifetime` | `01:00:00` | 发给用户的临时凭据有效多久 |

### BasicApp:Auditing

登录、访问、异常与变更日志。保留天数优先用后台的参数。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `QueueCapacity` | `10000` | 最多多少条在排队写库，满了丢弃新的 |
| `BatchSize` | `200` | 一次写多少条 |
| `FlushIntervalSeconds` | `1` | 最迟隔多少秒写一次 |
| `AccessLog:Enabled` | `true` | 记录访问日志 |
| `AccessLog:Exclude` | — | 不记访问日志的操作 ID，如 `auth.me` |
| `DefaultRetentionDays` | `180` | 没设参数时，日志保留多少天 |
| `RetentionCron` | `0 3 * * *` | 什么时候清理旧日志，按 UTC 时间 |

### BasicApp:Plugins

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Isolations` | `["out-of-process"]` | 允许的插件运行方式，Wasm 还在实验，要自己加 |
| `MaxPackageSizeMegabytes` | `100` | 插件包上限（MB） |
| `CacheDirectory` | `App_Data/plugins` | 插件解压到哪里 |
| `ReconcileTimeoutSeconds` | `60` | 启动时加载插件最多等多久（秒） |
| `ReconcileIntervalSeconds` | `60` | 各实例多久核对一次该加载哪些插件（秒） |
| `AllowUnsigned` | 开发环境 `true`，其余 `false` | 允许没有可信签名的插件包 |
| `TrustedPublishers:[]:Name` | — | 受信任的发布者 |
| `TrustedPublishers:[]:PublicKey` | — | 发布者的公钥，由 `plugins keygen` 生成 |

### BasicApp:AI:Qdrant

AI 知识库用的向量库。不写 `Host` 知识库不可用，其他 AI 功能照常。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Host` | — | 主机名 |
| `Port` | `6334` | gRPC 端口，不是网页用的 6333 |
| `Https` | `false` | 是否走 HTTPS |
| `ApiKey` | — | API 密钥 |

### 其他业务项

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `BasicApp:Reporting:MaxRows` | `20000` | 报表一次最多取多少行，超过报错；导出不受限制 |
| `BasicApp:Workflow:UrgeCooldownMinutes` | `30` | 同一条待办隔多久能再催一次（分钟） |
| `BasicApp:CodeGeneration:TablePrefixes` | `sys_` | 生成类名时去掉的表名前缀，逗号分隔 |
| `BasicApp:CodeGeneration:EnableGenerateToProject` | `false` | 允许直接生成到源码目录，只在开发环境有效 |
| `BasicApp:CodeGeneration:AllowSqliteDataSource` | `false` | 允许连 SQLite 文件，等于允许读服务器上的库文件 |
| `BasicApp:CodeGeneration:BackendRootPath` | — | 后端源码目录，相对宿主目录 |
| `BasicApp:CodeGeneration:FrontendRootPath` | — | 前端源码目录，相对宿主目录 |

## 框架

下面这些由 XiHan.Framework 读取，多数时候不用动。

### XiHan:Kernel

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Banner:Enabled` | `true` | 启动时打印横幅 |
| `StartTimeoutSeconds` | `60` | 每个特性的启动超时（秒）。首次启动要建很多表而超时，就调大 |
| `StopTimeoutSeconds` | `30` | 每个特性的停止超时（秒） |
| `FailurePolicy` | `TerminateStartup` | 某个特性启动失败时：`TerminateStartup` 整个不启动，`IsolateFeature` 跳过它继续 |
| `UseBuiltInMiddleware` | `true` | 内置的观测、超时、限流与校验，不要关 |

### XiHan:Kernel:Resilience

按操作限流、限并发与熔断，缺省都不启用。根上的键对全部操作生效，`Operations` 下单独覆盖某一个。这里的额度每个实例各算各的，要多实例共用就用 `XiHan:Caching:RateLimiting`。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `PermitLimit` | — | 每个时间窗允许多少次，不写不限流 |
| `WindowSeconds` | `1` | 时间窗（秒） |
| `QueueLimit` | `0` | 超出后最多排队多少个，0 直接拒绝 |
| `ConcurrencyLimit` | — | 最多同时执行多少个，不写不限 |
| `ConcurrencyQueueLimit` | `0` | 并发满了最多排队多少个 |
| `FailureThreshold` | — | 连续失败多少次后熔断，不写不熔断 |
| `BreakSeconds` | `30` | 熔断多久后放一次试探（秒） |
| `Operations:<操作 ID>:<上面任一键>` | — | 只对这个操作生效，没写的沿用根上的值 |

### XiHan:Localization

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Locales` | 全部 10 种 | 启用哪些语言，是逗号分隔的字符串，写成数组无效 |
| `DefaultLocale` | `en-US` | 没说要哪种语言时用它，必须在上一项里 |
| `Database:ChangeCheckIntervalSeconds` | `1` | 多久检查一次后台改过的文案（秒），0 不检查 |
| `Database:RefreshIntervalSeconds` | `300` | 多久整体重新加载一次（秒），0 只在启动时 |
| `Database:MaxTranslations` | `100000` | 最多加载多少条后台文案 |

### XiHan:Caching

不配 Redis 时用进程内缓存，配了自动换成两级缓存，用法见[缓存](/advanced/caching)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `InMemory:MaxEntries` | `10000` | 进程内缓存最多多少条 |
| `InMemory:DefaultTimeToLiveSeconds` | `300` | 没指定过期时间时存多久（秒） |
| `InMemory:RateLimitPartitions` | `100000` | 单机限流最多记多少个来源 |
| `Redis:Configuration` | — | Redis 连接串，没有绑定 `cache` 时用它 |
| `Redis:KeyPrefix` | `xihan:` | 键的前缀，几套环境共用一个 Redis 时各取一个 |
| `Redis:PublishChanges` | `true` | 改动后通知其他实例清掉本机缓存 |
| `Redis:DefaultTimeToLiveSeconds` | `300` | 没指定过期时间时存多久（秒） |
| `Hybrid:LocalCapacity` | `10000` | 配了 Redis 时，本机最多缓存多少条 |
| `Hybrid:LocalTimeToLiveSeconds` | `30` | 本机缓存最多存多久（秒） |
| `Idempotency:TimeToLiveSeconds` | `86400` | 重复提交时，第一次的结果保留多久（秒） |
| `Idempotency:InProgressTimeToLiveSeconds` | `60` | 处理中断后，多久允许重新提交（秒） |

### XiHan:Caching:RateLimiting

按来源、租户或用户限流，配了 Redis 时多实例共用额度。规则名自己起，如 `login-by-ip`。

| 键 | 说明 |
| --- | --- |
| `Rules:<规则名>:PermitLimit` | 每个周期允许多少次，必填 |
| `Rules:<规则名>:PeriodSeconds` | 周期（秒），必填 |
| `Rules:<规则名>:Burst` | 一瞬间最多放行多少次，不写同 `PermitLimit` |
| `Rules:<规则名>:PartitionBy` | 按什么分开计数，可多选：`operation`、`address`、`tenant`、`principal`；不写全部算在一起 |
| `Rules:<规则名>:Operations` | 只限制这些操作 ID，不写即全部 |
| `Rules:<规则名>:Protocols` | 只限制这些协议，不写即 `http`、`grpc`、`mcp` |

### XiHan:Messaging

事件与后台任务的收发。没配消息代理时走进程内；Redis 与 RabbitMQ 只能选一个，都配会启动失败。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `MaxAttempts` | `3` | 一条消息最多处理几次，超过进死信 |
| `DeadLetterSuffix` | `.dlq` | 死信主题的后缀 |
| `InstanceId` | — | 本实例的标识，不写随机生成；写了每个实例必须不同 |
| `DataSchemas:[]:Type` | — | 给哪种 CloudEvents 类型带 `dataschema` |
| `DataSchemas:[]:DataSchema` | — | 带上的地址 |
| `InMemory:MaxQueuedMessages` | `10000` | 进程内每个主题最多积压多少条 |
| `InMemory:MaxScheduledMessages` | `10000` | 进程内延迟消息最多多少条 |
| `Redis:Configuration` | — | Redis 连接串，没有绑定 `queue` 时用它 |
| `Redis:KeyPrefix` | `xihan:messaging:` | 键的前缀 |
| `Redis:ConsumerGroup` | `xihan` | 消费组名 |
| `Redis:BatchSize` | `10` | 一次取多少条 |
| `Redis:PollIntervalSeconds` | `0.2` | 没有新消息时隔多久再取（秒） |
| `Redis:ClaimIdleTimeSeconds` | `60` | 实例挂了，它没处理完的消息多久后转给别的实例（秒） |
| `Redis:MaxLength` | `100000` | 每个主题最多保留多少条 |
| `Redis:MaxScheduledMessages` | `100000` | 每个主题的延迟消息最多多少条 |
| `RabbitMQ:Configuration` | — | AMQP 地址，没有绑定 `queue` 时用它 |
| `RabbitMQ:QueuePrefix` | `xihan.` | 队列名的前缀 |
| `RabbitMQ:Exchange` | `xihan` | 交换机名 |
| `RabbitMQ:PrefetchCount` | `16` | 每个消费者一次预取多少条 |
| `RabbitMQ:DelayTiersSeconds` | 1 秒到 1 天共 13 档 | 延迟消息的档位，整秒列表，最多 32 个 |

### XiHan:Messaging:Outbox

要发的事件先和业务数据一起写库，再由后台发出去，这里是后台的节奏。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `PollIntervalSeconds` | `1` | 多久检查一次（秒） |
| `BatchSize` | `100` | 一次发多少条，1–1000 |
| `MaxAttempts` | `10` | 最多发几次，用完进死信 |
| `RetryDelaySeconds` | `5` | 第一次重试等多久（秒），之后翻倍 |
| `MaxRetryDelaySeconds` | `300` | 重试最多等多久（秒） |
| `DispatchedRetentionSeconds` | `86400` | 发成功的记录保留多久（秒），0 立即删 |
| `IncludeShards` | `false` | 也检查租户独立库。事件都写在平台库，不用开 |
| `ShardRefreshIntervalSeconds` | `60` | 上一项打开时，多久刷新一次独立库清单（秒） |
| `HealthMaxPending` | `1000` | 积压超过多少条，健康检查降级 |
| `HealthMaxPendingAgeSeconds` | `300` | 最老的一条等了多久（秒），健康检查降级 |
| `HealthMaxDeadLettered` | `0` | 死信超过多少条，健康检查降级 |

### XiHan:Persistence

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `SqlSugar:InitTables` | `false` | 启动时按实体建表补列，只用于开发 |
| `SqlSugar:CommandTimeoutSeconds` | `300` | 一条 SQL 的超时（秒） |
| `SqlSugar:Connections:<连接名>` | — | 额外的命名连接，值是连接串。只有用 SQLite 跑工作流时要配 |
| `SqlSugar:Replicas:DefaultHitRate` | `10` | 从库没写权重时用多少 |
| `SqlSugar:Replicas:HealthCheck` | `true` | 从库连不上时自动摘掉，恢复后加回 |
| `SqlSugar:Replicas:HealthCheckIntervalSeconds` | `30` | 多久检查一次从库（秒） |
| `SqlSugar:Replicas:FailureCooldownSeconds` | `120` | 从库恢复后，多久才重新分流量（秒） |
| `DataSources:MaxCount` | `64` | 代码生成最多登记多少个外部数据源 |

### XiHan:ObjectStorage

业务文件的存储在后台配置，目录见 `BasicApp:Files:LocalRootPath`。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `SignedUrls:Secret` | 必填 | 签发下载地址的密钥 |
| `SignedUrls:BaseUrl` | `/blobs` | 下载地址的前缀 |
| `StoreMaxCount` | `64` | 最多同时连多少个存储 |
| `FileSystem:RootPath` | — | 框架自带存储的目录，业务不用它；不写即程序目录下的 `blobs` |
| `FileSystem:MaxTotalBytes` | `1073741824` | 自带存储的总上限（1 GB） |
| `FileSystem:MaxBlobBytes` | `268435456` | 自带存储的单文件上限（256 MB） |
| `FileSystem:MultipartExpiryHours` | `168` | 没传完的分片保留多久（小时） |
| `FileSystem:MaxMultipartUploads` | `1000` | 没传完的分片上传最多多少个 |

自己写代码要用另一个存储时，在 `Stores:<名称>` 下声明再按名称取用。名称不要用 `local` 和 `storage-` 开头的：

| 键 | 说明 |
| --- | --- |
| `Stores:<名称>:Provider` | `filesystem` 或 `s3` |
| `Stores:<名称>:RootPath` | `filesystem` 的目录，必填 |
| `Stores:<名称>:ServiceUrl` | `s3` 的服务地址 |
| `Stores:<名称>:Region` | `s3` 的区域 |
| `Stores:<名称>:AccessKey` | `s3` 的访问密钥 ID |
| `Stores:<名称>:SecretKey` | `s3` 的访问密钥 |
| `Stores:<名称>:ForcePathStyle` | 桶名放在路径里，自建 MinIO 一般要开 |
| `Stores:<名称>:EnsureBuckets` | 启动时建出缺的桶 |
| `Stores:<名称>:HealthBucket` | 健康检查用哪个桶 |
| `Stores:<名称>:ConditionalWrites` | 服务端是否支持条件写入 |

### XiHan:Scheduling

定时任务，多实例时自动选出一个来调度。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `PollIntervalSeconds` | `1` | 多久检查一次到期的任务（秒） |
| `MaxConcurrentRuns` | `32` | 本实例最多同时跑多少个 |
| `AcquireBatchSize` | `16` | 一次最多取多少个 |
| `MisfireThresholdSeconds` | `60` | 晚了多少秒才算错过 |
| `HistoryRetentionDays` | `7` | 运行历史保留多少天，0 不删 |
| `HousekeepingIntervalSeconds` | `60` | 多久清理一次（秒） |
| `NodeId` | — | 本实例的标识，不写自动生成 |
| `NodeTimeoutSeconds` | `90` | 实例多久没心跳算失联（秒） |
| `LeaseResource` | `scheduling.jobs` | 选主用的资源名 |
| `LeaseTimeToLiveSeconds` | `30` | 主实例挂了，多久后重新选（秒） |

### XiHan:Workflow

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `HttpTimeoutSeconds` | `30` | 流程里 HTTP 节点的缺省超时（秒） |
| `MaxHttpTimeoutSeconds` | `300` | HTTP 节点最多能设多久（秒） |
| `RetentionDays` | `0` | 结束的流程保留多少天，0 不清理 |
| `HousekeepingIntervalSeconds` | `3600` | 多久清理一次（秒） |
| `MaxNodeExecutionsPerBurst` | `1000` | 一口气最多执行多少个节点，防止死循环 |
| `MaxSubWorkflowDepth` | `16` | 子流程最多套几层 |
| `MaxForEachItems` | `1000` | 循环最多处理多少项 |
| `MaxVariablesBytes` | `8388608` | 一个流程的变量总大小（8 MB） |
| `LockTimeoutSeconds` | `10` | 同一流程被同时操作时，最多等多久（秒） |
| `NotResumableBackoffSeconds` | `300` | 流程没在运行，到期任务推后多久再看（秒） |
| `ExpressionCacheSize` | `10000` | 缓存多少条表达式 |
| `Database:PollIntervalSeconds` | `1` | 多久检查一次到期的延时与超时（秒） |
| `Database:BatchSize` | `100` | 一次恢复多少个 |
| `Database:LockLeaseSeconds` | `60` | 实例挂了，它锁住的流程多久后释放（秒） |
| `Database:HolderId` | — | 本实例的标识，不写自动生成 |
| `Database:LockConnection` | — | 锁放在哪个命名连接。只有 SQLite 要配，而且要用另一个库文件 |

### XiHan:AI

模型服务商在后台「AI 提供商」里管理，不要写在这里。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Tools:<操作 ID>` | — | 换一个 AI 工具名 |
| `Prompts:<名称>:Template` | — | 提示词模板，给下面的 `Knowledge:PromptName` 用 |
| `Prompts:<名称>:Description` | — | 模板说明 |
| `Guardrails:Enabled` | `false` | 启用关键词护栏 |
| `Guardrails:BlockedKeywords` | — | 禁止的关键词 |
| `Guardrails:InjectionPatterns` | — | 识别提示注入的正则 |
| `Guardrails:UseBuiltInInjectionHeuristics` | `true` | 同时用内置的识别规则 |
| `Knowledge:EmbeddingProvider` | — | 知识库用哪个嵌入服务，不写用后台设为缺省的 |
| `Knowledge:PromptName` | — | 用哪个提示词模板，不写用内置的 |
| `Knowledge:Collection` | `knowledge` | 向量库里的集合名 |
| `Knowledge:Dimensions` | `1536` | 向量维度，要和嵌入模型一致 |
| `Knowledge:ChunkSize` | `1000` | 文档切成每块多少字符 |
| `Knowledge:ChunkOverlap` | `100` | 相邻两块重叠多少字符 |
| `Knowledge:Top` | `5` | 一次检索取多少块 |

### XiHan:Plugins:OutOfProcess

插件进程的启停，允许装哪些插件见 `BasicApp:Plugins`。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `HandshakeTimeoutSeconds` | `10` | 插件进程启动后多久要连上（秒） |
| `StartTimeoutSeconds` | `30` | 插件初始化的超时（秒） |
| `StopGraceSeconds` | — | 停止时等多久（秒），不写取 `XiHan:Kernel:StopTimeoutSeconds` |
| `HealthIntervalSeconds` | `10` | 多久检查一次插件（秒） |
| `HealthFailures` | `3` | 连续几次检查失败算挂了 |
| `RestartWindowSeconds` | `600` | 统计重启次数的时间窗（秒） |
| `RestartLimit` | `5` | 时间窗内最多自动重启几次 |
| `WorkDirectory` | — | 插件的工作目录，不写用系统临时目录 |

### XiHan:Observability

链路、指标与日志的导出，怎么接监控见[监控与日志](/engineering/monitoring)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Host:SampleIntervalSeconds` | `5` | 服务监控多久采一次 CPU、内存（秒） |
| `OpenTelemetry:Otlp:Endpoint` | — | 导出到哪个 OTLP 地址 |
| `OpenTelemetry:Otlp:Protocol` | `Grpc` | `Grpc` 或 `HttpProtobuf`，要和地址一起写 |
| `OpenTelemetry:Otlp:Enabled` | — | 不写时，配了地址就启用 |
| `OpenTelemetry:Tracing` | `true` | 导出链路 |
| `OpenTelemetry:Metrics` | `true` | 导出指标 |
| `OpenTelemetry:Logging` | `true` | 导出日志 |
| `OpenTelemetry:Console` | `false` | 同时打印到控制台，用于排查 |
| `OpenTelemetry:SamplingRatio` | `1` | 链路采样比例，0–1 |
| `OpenTelemetry:ServiceName` | — | 服务名，不写即 `XiHan.BasicApp.Host` |
| `OpenTelemetry:ServiceVersion` | — | 服务版本，不写即程序版本 |
| `OpenTelemetry:Sources` | — | 额外采集的链路来源，逗号分隔 |
| `OpenTelemetry:Meters` | — | 额外采集的指标来源，逗号分隔 |

### XiHan:Auditing

框架自己的操作审计，和 `BasicApp:Auditing` 的日志是两套。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Selection` | `None` | 没标审计的操作要不要记：`None`、`Protected`（有权限码的）、`All`。应用已经逐个标好，保持 `None` |
| `IncludeSuccesses` | `true` | 成功的也记，`false` 只记失败 |
| `Exclude` | — | 不记哪些操作，可用 `users.*` 这样的前缀 |
| `Database:QueueCapacity` | `10000` | 最多多少条在排队写库 |
| `Database:BatchSize` | `100` | 一次写多少条 |
| `Database:FlushIntervalSeconds` | `1` | 最迟隔多少秒写一次 |
| `Database:LogEvents` | `true` | 同时写进应用日志 |

### XiHan:Configuration:Nacos

从 Nacos 取配置，接入步骤见[配置中心 Nacos](/engineering/nacos)。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `ServerAddresses` | — | Nacos 地址，多个用逗号分隔；不写就不接入 |
| `Group` | `DEFAULT_GROUP` | 配置分组 |
| `Tenant` | 空 | 命名空间 ID，不是名称 |
| `UserName` | — | 登录用户名 |
| `Password` | — | 登录密码，用环境变量提供 |
| `AllowInsecureHttp` | `false` | 允许用 `http` 地址发送账号密码 |
| `Format` | `Json` | `Json` 或 `Properties` |
| `ApiVersion` | `Auto` | 接口版本，探测不出时写 `V1` 或 `V3` |
| `LongPollTimeoutSeconds` | `30` | 监听变化每次等多久（秒），只对 Nacos 2 有用 |
| `RequestTimeoutSeconds` | `10` | 一次请求的超时（秒） |

### XiHan:Hosting

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Roles` | — | 这个实例做什么：`http` 对外提供接口，`worker` 处理消息、定时任务与流程到期。不写两样都做 |

### 健康检查的间隔

这些键都是「多久检查一次」，也是单次检查的超时，单位秒，缺省都是 `15`。

| 键 | 检查什么 |
| --- | --- |
| `XiHan:Persistence:SqlSugar:HealthProbeIntervalSeconds` | 平台库 |
| `XiHan:Persistence:DataSources:HealthProbeIntervalSeconds` | 代码生成的外部数据源 |
| `XiHan:Caching:Redis:HealthProbeIntervalSeconds` | 缓存用的 Redis |
| `XiHan:Messaging:Redis:HealthProbeIntervalSeconds` | 消息用的 Redis |
| `XiHan:Messaging:RabbitMQ:HealthProbeIntervalSeconds` | RabbitMQ |
| `XiHan:Messaging:Outbox:HealthProbeIntervalSeconds` | 待发事件有没有积压 |
| `XiHan:ObjectStorage:StoreHealthProbeIntervalSeconds` | 每个文件存储 |
| `XiHan:Scheduling:Database:HealthProbeIntervalSeconds` | 定时任务的主实例 |
| `XiHan:Workflow:Database:HealthProbeIntervalSeconds` | 工作流的到期检查 |
| `XiHan:AI:VectorData:HealthProbeIntervalSeconds` | 向量库 |

## 前端

写在 `frontend/.env`，开发环境的写在 `.env.development`，只给自己用的写在 `.env.development.local`（不会提交，盖过前两个）。这些值在构建时写进产物，改了要重新构建，开发服务器要重启。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `VITE_APP_TITLE` | `XiHan.BasicApp` | 系统名，后台站点设置里没填时用它 |
| `VITE_APP_META_DESCRIPTION` | 项目简介 | 给搜索引擎看的页面描述 |
| `VITE_APP_LOGO` | `/favicon.png` | Logo 与浏览器图标，后台没设时用它 |
| `VITE_APP_SUBTITLE` | — | 登录页左侧的大标题，后台没设时用它 |
| `VITE_APP_DESCRIPTION` | — | 大标题下面的说明，后台没设时用它 |
| `VITE_APP_TENANT` | — | 登录页预填的租户 ID，平台账号登录前要先清空 |
| `VITE_HOME_PATH` | `/workbench/dashboard` | 登录后的首页，关了工作台就留空 |
| `VITE_API_BASE_URL` | — | 后端地址。同一个域名时不用写 |
| `VITE_REALTIME_HUB` | `/hubs/notification` | 实时推送的地址，留空不连接 |
| `VITE_ROUTER_HISTORY` | `hash` | 地址栏的形式：`hash` 带 `#`；用 `history` 要让服务器把未知地址转给 `index.html` |
| `VITE_BASE` | `/` | 部署在子路径时写子路径，如 `/admin/` |
| `VITE_APP_WELCOME` | `true`，开发 `false` | 首次登录显示欢迎页 |
| `VITE_APP_GUIDE` | `true`，开发 `false` | 页面第一次打开时显示引导 |
| `VITE_PORT` | `9100` | 开发服务器端口 |
| `VITE_DEV_PROXY_TARGET` | `http://localhost:9710` | 开发时把接口转发到哪个后端 |

## 环境变量

除了能覆盖上面全部键，还有几个单独的环境变量：

| 变量 | 说明 |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | 环境名，决定读哪个 `appsettings.{环境}.json`，不设即 `Production` |
| `XIHAN_CONFIG_PATH` | 另一个配置目录，适合把配置文件挂载进容器 |
| `SERVICE_BINDING_ROOT` | Kubernetes Service Binding 的挂载目录 |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | OTLP 地址，和 `OpenTelemetry:Otlp:Endpoint` 二选一 |
