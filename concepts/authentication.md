来源：https://basicapp.docs.xihanfun.com/concepts/authentication

# JWT、OAuth 2.0 与 OIDC

认证回答「你是谁」，授权回答「你能做什么」。本页讲前后端分离应用里最常见的三样东西：JWT 令牌、OAuth 2.0 授权框架与建立在它之上的 OpenID Connect（OIDC），以及本应用在登录、第三方登录与开放平台里各用到了哪些、扮演什么角色。

## 是什么

### JWT

[JWT（RFC 7519）](https://www.rfc-editor.org/rfc/rfc7519.html)是一种紧凑的、可签名的声明格式，形如 `xxxxx.yyyyy.zzzzz` 三段：

| 段 | 内容 |
| --- | --- |
| Header | 签名算法与类型，如 `{"alg":"HS256","typ":"JWT"}` |
| Payload | 声明（claims）：`sub` 主体、`iss` 签发者、`aud` 受众、`exp` 过期时间、`iat` 签发时间，以及应用自定义的声明 |
| Signature | 用密钥对前两段签名（[JWS，RFC 7515](https://www.rfc-editor.org/rfc/rfc7515.html)），防篡改 |

前两段只是 Base64URL 编码，**任何人都能解开看内容**，所以不要往里放秘密。签名算法分两类：

- **对称（HS256 等）**：签发方与校验方共用一个密钥。简单、快，适合签发与校验在同一个系统里。
- **非对称（RS256、ES256 等）**：私钥签名、公钥校验，公钥可以公开发布（JWKS）。适合令牌要交给第三方校验的场景。

### 无状态与吊销的矛盾

JWT 的卖点是**无状态**：服务端只验签名与过期时间，不查库，适合多实例。代价是签出去的令牌在过期前一直有效，用户注销、改密码、被管理员踢下线时**收不回来**。常见的折中：

- 访问令牌设得短（分钟到小时级），配一个长期的**刷新令牌**换新；
- 刷新令牌存在服务端、可吊销，每次使用都换新（轮换），旧的作废；
- 需要立即生效时，在令牌里放会话 ID，每次请求再查一次会话状态（可以加短时缓存），用少量状态换来可吊销。

### OAuth 2.0

[OAuth 2.0（RFC 6749）](https://www.rfc-editor.org/rfc/rfc6749.html)是**授权**框架：用户允许第三方应用以有限的权限访问自己在某个服务上的资源，而不必把密码交给第三方。四个角色是资源所有者（用户）、客户端（第三方应用）、授权服务器、资源服务器。常用的授权方式：

- **授权码模式 + PKCE**：浏览器经授权服务器登录并同意，拿到一次性授权码，客户端再用它换令牌。[PKCE（RFC 7636）](https://www.rfc-editor.org/rfc/rfc7636.html)让客户端先生成随机的 `code_verifier`、只把它的散列 `code_challenge` 交给授权端点，换令牌时出示原文——授权码被截获也换不到令牌。没有密钥的公开客户端（单页应用、移动端）必须用它，[当前的安全最佳实践（RFC 9700）](https://www.rfc-editor.org/rfc/rfc9700.html)也建议所有客户端都用。
- **客户端凭据模式**：没有用户参与，服务对服务调用，客户端用自己的 ID 与密钥直接换令牌。
- 隐式模式与密码模式已不推荐使用。

### OIDC

[OpenID Connect](https://openid.net/specs/openid-connect-core-1_0.html)在 OAuth 2.0 上加了一层**身份**：请求范围里带 `openid`，授权服务器（此时叫 OpenID 提供方）除访问令牌外再签发一个 **ID 令牌**（JWT，说明「谁、何时、在哪里登录」），并提供 `userinfo` 端点、发现文档（`/.well-known/openid-configuration`）与公钥集（JWKS）。OAuth 2.0 回答「这个应用能不能访问」，OIDC 回答「登录的是谁」。

## 解决什么问题

- JWT：让多实例后端不依赖共享会话就能认出调用者。
- OAuth 2.0：让第三方应用拿到有限、可撤销的授权，而不是用户的密码。
- OIDC：让一个账号体系给多个应用做统一登录（「用 XX 账号登录」）。

## 优缺点

| | 优点 | 缺点 |
| --- | --- | --- |
| JWT 访问令牌 | 无状态，校验快，跨实例 | 难以立即吊销；体积比随机串大；内容可被解码 |
| 服务端会话（随机串 + 查库） | 随时吊销，令牌里没有信息可泄露 | 每次请求都要查存储，多实例要共享存储 |
| 授权码 + PKCE | 令牌不经过浏览器地址栏；授权码被截获也无用 | 流程长，要处理回调、`state` 与重定向地址白名单 |
| OIDC | 标准化的身份与发现，客户端库成熟 | 配置项多；签名密钥要轮换并公布 |

## 适用场景

- 自家前端调自家后端：短期 JWT 访问令牌 + 服务端可吊销的刷新令牌，就是本应用的做法。
- 「用微信、钉钉、GitHub 登录」：自己的应用作为 OAuth 2.0 / OIDC 的**客户端**。
- 让别的系统「用本系统账号登录」：自己的应用作为 OIDC 的**提供方**（授权服务器）。
- 服务对服务调用：客户端凭据模式，或请求签名（AK/SK）。

## 怎么取舍

- **小型项目**：一个前端、一个后端时，不必自建 OAuth 服务器；用对称签名的短期 JWT 加可吊销的刷新令牌即可。第三方登录只做客户端，选一两家真正需要的提供方。令牌放在 `localStorage` 还是 HttpOnly Cookie 是取舍：前者实现简单、不受跨站请求影响，但页面一旦被注入脚本就可能被读走，所以要把 XSS 防护做好；后者脚本读不到，但要处理 CSRF 与跨域。
- **大型项目**：多个应用共用账号时，建一个统一的 OIDC 提供方，ID 令牌用非对称签名并定期轮换密钥；访问令牌要么做成可本地校验的 JWT 并接受分钟级的吊销延迟，要么做成不透明令牌由资源服务器回查；所有客户端都用授权码 + PKCE，严格校验 `redirect_uri` 与 `state`；记录登录、刷新、吊销的审计日志。

## 本应用怎么落地

本应用同时扮演三种角色：自家前端的认证服务、第三方登录的**客户端**、开放平台的 **OIDC 提供方**。

### 自家前端的登录令牌

<ConceptTokenSessionDiagram />

- **访问令牌**是 JWT，签名算法 **HS256**，密钥 `XiHan:Security:Jwt:Secret`（UTF-8 至少 32 字节，部署时用环境变量提供），签发者与受众缺省都是 `xihan.basicapp`，校验时允许 60 秒时钟偏差（`ClockSkewSeconds`）。有效期 `BasicApp:Auth:AccessTokenMinutes`，缺省 120 分钟。
- 声明：`sub`（用户 ID）、`name`、`preferred_username`、`sid`（会话 ID）、`tenant`（当前租户，平台账号没有）、`role`（本次会话激活的角色）、`auth_time`（最近一次认证时刻）；模仿登录的令牌另带 `act`（发起人）。
- **刷新令牌**是 32 字节随机数的 Base64URL 文本，库里（平台库的 `sys_user_session`）只存它的 SHA-256；`auth.refresh` 每次都换一枚新的并顺延会话有效期，作废的旧令牌再被拿来用即当被复制、吊销那个会话（`BasicApp:Auth:RefreshTokenDays`，缺省 7 天），从登录起算最长 `SessionMaxDays`（缺省 30 天）。
- **吊销**：每次调用都按令牌里的 `sid` 经会话门禁核对会话仍然有效——没被吊销、没过期、签发时的账号安全戳没变（改密等操作会换新安全戳）。结果在共享缓存里存 `BasicApp:Auth:SessionCacheSeconds`（缺省 30 秒），吊销时主动清掉；多实例部署而没配 Redis 时，其他实例最迟在这个时长之后生效。
- 前端把会话存在 `localStorage`，请求带 `Authorization: Bearer`；收到 401 时用刷新令牌换新再重放请求。多个标签页共用这份会话：刷新经 Web Locks 排队，轮到的先看存储里是否已被别的标签页换过；别的标签页续签即原样接过，退出即跟着回登录页，切换租户、角色或身份即跟着整页重建。
- 登录方式除密码外还有邮箱或手机验证码、通行密钥（WebAuthn），可开启双因素；敏感操作要求最近验证过身份，按 `auth_time` 判定。详见[统一认证](/backend/authentication)。

### 作为第三方登录的客户端

<ConceptOAuthFlowDiagram />

在 `BasicApp:Auth:OAuth:Providers` 里配置提供方（`github`、`gitee`、`gitlab`、`google`、`microsoft`、`qq`、`wechat`、`wecom`、`lark`、`dingtalk`）的客户端 ID 与密钥，登录页即出现对应按钮。流程走授权码模式：

- 发起地址 `/api/oauth/{提供方}/challenge`，回调地址 `/api/oauth/{提供方}/callback`。发起时生成 256 位随机的 `state` 存进共享缓存，同时种一个只发往回调路径的 HttpOnly Cookie，回调时两者都对上才认，防止别的浏览器冒用；对 Google、微软与 GitLab 另外使用 PKCE。
- 回调地址缺省按请求的协议与主机拼出，放在反向代理之后要么让代理正确转发 `X-Forwarded-Proto` / `Host`，要么直接配置 `BasicApp:Auth:OAuth:CallbackBaseUrl`。
- 回调拿到第三方身份后**不直接签发令牌**，而是发一张 5 分钟内用一次的票据，带去前端回调页（`FrontendCallbackUrl`，缺省 `/#/auth/oauth-callback`），前端再调 `auth.external-login` 换令牌——与密码登录一样经过账号状态、锁定、访问策略与双因素检查。

### 作为开放平台的 OIDC 提供方

在「开放接口 → 应用管理」里登记第三方应用后，第三方可以「用本系统账号登录」。端点在 `/api/oauth2` 下：

| 端点 | 说明 |
| --- | --- |
| `GET /authorize` | 把请求带到前端的同意页（`BasicApp:OpenPlatform:ConsentPageUrl`，缺省 `/#/oauth/authorize`） |
| `POST /token` | 授权码换令牌（`authorization_code`）与刷新（`refresh_token`） |
| `POST /revoke` | 吊销令牌（[RFC 7009](https://www.rfc-editor.org/rfc/rfc7009.html)） |
| `GET` / `POST /userinfo` | 按访问令牌返回用户信息 |
| `GET /.well-known/openid-configuration`、`GET /jwks` | 发现文档与公钥集 |

- 只支持授权码模式（加刷新），`response_type` 只认 `code`，范围是 `openid`、`profile`、`email`、`phone`，且必须含 `openid`。PKCE 方法支持 `S256` 与 `plain`；**公开客户端**（没有密钥的单页应用、移动端）必须带 PKCE，**机密客户端**用 `client_secret_basic` 或 `client_secret_post` 认证。
- **ID 令牌**用 **RS256** 签名：RSA 2048 密钥存在库里（私钥加密存放），没有时自动生成，可以轮换，JWKS 公布全部在用的公钥；有效期 `BasicApp:OpenPlatform:IdTokenLifetimeSeconds`，缺省 600 秒；签发者取 `BasicApp:OpenPlatform:Issuer`，不配即按请求地址拼出。
- 发给第三方的**访问令牌与刷新令牌是不透明随机串**，库里只存散列，每次使用都回库核对，吊销立即生效；刷新令牌轮换，作废的刷新令牌或用过的授权码再次出现时整条令牌链一起吊销。这些令牌**只用于身份**，只有 `userinfo` 认它们，后台业务接口不认。
- 不支持客户端凭据模式。系统对系统的调用走**签名开放接口**：账号下创建 AppKey 与密钥，请求带 `X-Access-Key`、`X-Timestamp`、`X-Nonce`、`X-Signature`，用 HMAC-SHA256（或 SHA512）签名，服务端校验时间窗、随机串防重放与签名。验签只对 `open.*` 操作生效（内置的是自检用的 `open.ping` 与 `open.echo`），要开放给第三方的能力以 `open.*` 操作的形式新增，见[开放接口](/backend/open-api)。

### 详细说明

- [统一认证](/backend/authentication) · [开放接口](/backend/open-api) · [配置参考](/configuration)
- 令牌与权限码如何组合判定：[RBAC、ABAC 与数据权限](./access-control)

## 延伸阅读

- [RFC 7519：JSON Web Token](https://www.rfc-editor.org/rfc/rfc7519.html) 与 [RFC 7515：JSON Web Signature](https://www.rfc-editor.org/rfc/rfc7515.html)
- [RFC 6749：OAuth 2.0 授权框架](https://www.rfc-editor.org/rfc/rfc6749.html)、[RFC 7636：PKCE](https://www.rfc-editor.org/rfc/rfc7636.html)、[RFC 7009：令牌吊销](https://www.rfc-editor.org/rfc/rfc7009.html)、[RFC 9700：OAuth 2.0 安全最佳实践](https://www.rfc-editor.org/rfc/rfc9700.html)
- [OpenID Connect Core 1.0](https://openid.net/specs/openid-connect-core-1_0.html)、[OpenID Connect Discovery 1.0](https://openid.net/specs/openid-connect-discovery-1_0.html)、[OpenID Connect 是怎样工作的](https://openid.net/developers/how-connect-works/)
- [OAuth 2.0 概览](https://oauth.net/2/) 与 [PKCE 说明](https://oauth.net/2/pkce/)（oauth.net）
- [JSON Web Token](https://zh.wikipedia.org/wiki/JSON_Web_Token) 与 [OAuth](https://zh.wikipedia.org/wiki/OAuth)（维基百科）
- [ASP.NET Core 身份验证概述](https://learn.microsoft.com/zh-cn/aspnet/core/security/authentication/)（Microsoft Learn）
- 框架层的认证与管道见开发框架站：[认证](https://framework.docs.xihanfun.com/security/authentication)、[执行管道](https://framework.docs.xihanfun.com/startup/pipeline)
