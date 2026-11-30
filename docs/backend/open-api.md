# 开放平台

本页说明 OpenPlatform 包（Tier 2）提供的两种对外接入方式，适用于后端开发者与第三方对接方。

| 方式 | 适合 | 凭据 |
| --- | --- | --- |
| 签名开放接口 | 服务端到服务端，调用 `open.*` 操作 | 个人中心申请的 AppKey / 密钥，HMAC 签名，可加密请求与响应 |
| OAuth 2.0 / OIDC 服务端 | 第三方应用以用户身份登录、取用户信息 | OAuth 应用的客户端 ID / 密钥，授权码 + PKCE |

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

## 第三方登录

用 GitHub、企业微信这类外部身份登录 BasicApp，是 Identity 的能力，见[统一认证](./authentication)。

## 下一步

- [接口对接指南](../api-guide) · [统一认证](./authentication) · [日志审计](./logging)
