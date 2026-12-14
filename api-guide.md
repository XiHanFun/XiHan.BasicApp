来源：https://basicapp.docs.xihanfun.com/api-guide

# 接口对接指南

本页说明如何经 HTTP 调用后端，适合前端以外的对接方与集成开发者。接口全部是后端登记的操作（`[Operation("<资源>.<动词>")]`）：一个操作同时是 HTTP 端点，并可按需发布为 gRPC 方法与 MCP 工具。编写操作见[后端开发流程](./backend/development)。

<StartApiRequestFlowDiagram />

## 基址与在线文档

| 地址 | 内容 |
| --- | --- |
| `/api/` | 全部操作；前缀由 `XiHan:Protocols:Http:RoutePrefix` 决定 |
| `/openapi.json` | OpenAPI 3.1 全量文档，带 `x-tagGroups` |
| `/openapi/<组名>.json` | 按包分组：`identity`、`access`、`tenancy`、`organization`、`settings`、`files`、`notification`、`auditing`、`maintenance`、`openplatform`、`printing`、`reporting`、`chat`、`workflow`、`forms`、`codegeneration`、`ai`、`plugins` |
| `/scalar` | 交互式文档，可切换全量与各组 |
| `/operations.proto` | 由同一份操作 Schema 生成的 gRPC 定义，只含发布到 gRPC 的操作 |
| `/mcp` | MCP 端点，见 [MCP Server](./ai/mcp) |
| `/health/live`、`/health/ready` | 存活与就绪探针 |
| `/` | 应用名、版本与运行环境 |

`/openapi.json`、`/openapi/*` 与 `/scalar` 由 `BasicApp:ApiDocs:Enabled` 控制，缺省只在 Development 打开；`/operations.proto` 一直提供。文档的摘要与说明按 `Accept-Language` 本地化，每个操作标出它要求的权限码（`x-xihan-permission`）或策略（`x-xihan-policy`）。全部操作也可以用命令列出：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host -- operations
```

## 路由推导

路由由操作 ID 的动词与请求形状推导；操作也可以自己声明，实际地址以 `/openapi.json` 为准：

| 动词 | 请求带 `id` | 请求不带 `id` |
| --- | --- | --- |
| `create` | — | `POST /api/<资源>` |
| `get` | `GET /api/<资源>/{id}` | `GET /api/<资源>`（单例资源） |
| `update` | `PUT /api/<资源>/{id}` | `PUT /api/<资源>` |
| `delete` | `DELETE /api/<资源>/{id}` | `DELETE /api/<资源>`（批量，ID 在查询串） |
| `list` | — | `GET /api/<资源>` |
| 其他动词 | `POST /api/<资源>/{id}:<动词>` | `POST /api/<资源>:<动词>` |

两条修正：

- GET 与 DELETE 不读请求体。`get`、`list`、`delete` 的请求里有嵌套对象（如分页对象）时改用 POST 自定义动词，所以分页列表是 `POST /api/<资源>:list`。
- 声明为只读的自定义动词（`tree` 一类查询变体）在请求只有标量字段时走 GET，字段放查询串。

实际例子：

| 操作 | HTTP |
| --- | --- |
| `users.create` | `POST /api/users`（成功 201） |
| `users.get` | `GET /api/users/{id}` |
| `users.list` | `POST /api/users:list` |
| `users.delete` | `DELETE /api/users?ids=…&ids=…` |
| `users.lock` | `POST /api/users:lock`，请求体 `{ "ids": [...] }` |
| `users.reset-password` | `POST /api/users/{id}:reset-password` |
| `departments.tree` | `GET /api/departments:tree` |
| `login-bans.list` | `GET /api/login-bans`（请求没有嵌套对象） |
| `profile.get` | `GET /api/profile`（单例资源） |

服务端把路由值、JSON 请求体与查询串合并成一个载荷对象，同名时路由值优先，其次请求体，最后查询串。拿不准时以 `/openapi.json` 或前端生成的 `packages/contracts/operations.ts` 为准。

## 请求头

| 头 | 说明 |
| --- | --- |
| `Authorization: Bearer <访问令牌>` | 匿名操作（登录、验证码、刷新等）不带 |
| `Accept-Language` | 错误文案、批量结果的 `message` 与接口文档的区域，如 `zh-CN`；支持的区域见 `XiHan:Localization:Locales` |
| `traceparent` | W3C Trace Context，建议每个请求都生成；失败响应的 `traceId` 与它对应，链路追踪页按它查 |
| `xihan-deadline` | 可选，绝对截止时间（RFC 3339，带偏移，如 `2026-12-03T08:30:00Z`）；到点服务端取消调用，返回 504 `KERNEL_TIMEOUT_001` |
| `Content-Type: application/json` | 有请求体时 |

没有时区请求头：时间一律以 UTC 收发，按哪个时区显示是客户端的事。少数需要按时区计算的操作在请求体里带 IANA 时区字段，如导入任务的 `timeZone`、业务编号规则的 `timeZoneId`、作业的 `timeZone`。

租户不能由客户端自报：没有租户请求头，也不认查询串，租户来自令牌的 `tenant` 声明。

## 响应

### 成功

正文就是响应 DTO（`application/json`），不加信封。`create` 返回 201，其余 200。

- 属性名 camelCase；枚举序列化为字符串（如 `"Active"`）。
- 主键是 UUID v7 字符串；租户 ID 是字符串（文法 `^[a-z0-9][a-z0-9._-]{0,63}$`）。
- 时间是 UTC 的 ISO 8601，带偏移 `+00:00`，如 `2026-12-03T08:06:36.335557+00:00`。按偏移解析，不要当本地时间。

### 失败（RFC 9457）

```http
HTTP/1.1 409 Conflict
Content-Type: application/problem+json

{
  "type": "urn:xihan:error:SETTINGS_CONFLICT_001",
  "title": "CONFLICT",
  "status": 409,
  "detail": "参数键 'site.name' 已被占用。",
  "instance": "/api/configs",
  "code": "SETTINGS_CONFLICT_001",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "details": { "key": "site.name" }
}
```

| 字段 | 说明 |
| --- | --- |
| `type` | `urn:xihan:error:<错误码>` |
| `title` | 错误码的 KIND 段 |
| `status` | HTTP 状态码 |
| `detail` | 按 `Accept-Language` 本地化的说明，可直接展示，不要拿它做分支 |
| `instance` | 请求路径 |
| `code` | 错误码 `<包>_<KIND>_<NNN>`，程序分支看它 |
| `traceId` | 本次调用的 trace-id |
| `errors` | 字段级错误，只在 VALIDATION 上出现 |
| `details` | 错误的标量参数（如 `retryAfter`、`reason`） |

KIND 决定状态码：

| KIND | HTTP | 说明 |
| --- | --- | --- |
| `VALIDATION` | 400 | 请求不合法，带字段级 `errors` |
| `DENIED` | 403 | 已认证但无权限、会话锁定、被访问策略拦下 |
| `DENIED`（`SECURITY_DENIED_001`、`003`、`007`） | 401 | 未认证；令牌无效、过期或签名不符；需要二次验证。带 `WWW-Authenticate` 质询 |
| `NOTFOUND` | 404 | 找不到 |
| `CONFLICT` | 409 | 重复、状态不允许 |
| `UNAVAILABLE`（`KERNEL_UNAVAILABLE_002`） | 429 | 限流 |
| `UNAVAILABLE` | 503 | 登录节流、来源地址封禁、维护模式、租户库待升级、外部服务不可用 |
| `TIMEOUT` | 504 | 到了截止时间 |
| `CANCELLED` | 408 | 调用被取消 |
| 其他 | 500 | 未预期的错误 |

429 与 503 在 `details.retryAfter` 带了等待秒数时，同时写 `Retry-After` 响应头，标准的重试库直接认。

字段级错误的键是字段路径：

```json
{
  "status": 400,
  "code": "KERNEL_VALIDATION_003",
  "errors": {
    "page.index": ["<按 Accept-Language 本地化的说明>"],
    "lines[0].sku": ["<按 Accept-Language 本地化的说明>"]
  }
}
```

## 获取令牌

<StartApiTokenFlowDiagram />

### 认证相关操作

| 操作 | HTTP | 说明 |
| --- | --- | --- |
| `auth.login-config` | `GET /api/auth:login-config` | 匿名：登录方式、第三方提供方、是否要验证码、是否开放注册、密码规则 |
| `auth.captcha` | `POST /api/auth:captcha` | 匿名：图形验证码，返回 `captchaId`、`image` 与有效秒数 |
| `auth.login` | `POST /api/auth:login` | 匿名：密码登录 |
| `auth.send-login-code` / `auth.login-by-code` | `POST /api/auth:send-login-code` / `:login-by-code` | 匿名：邮箱或手机验证码登录 |
| `auth.begin-passkey-login` / `auth.login-by-passkey` | `POST /api/auth:begin-passkey-login` / `:login-by-passkey` | 匿名：通行密钥登录 |
| `auth.external-login` | `POST /api/auth:external-login` | 匿名：第三方登录回调后换令牌 |
| `auth.send-two-factor-code` / `auth.verify-two-factor` | `POST /api/auth:send-two-factor-code` / `:verify-two-factor` | 匿名：双因素第二步 |
| `auth.refresh` | `POST /api/auth:refresh` | 匿名：用刷新令牌换新的令牌对 |
| `auth.me` / `auth.permissions` | `GET /api/auth:me` / `:permissions` | 当前用户；权限码、角色、菜单树、页面码与首页 |
| `auth.switch-tenant` | `POST /api/auth:switch-tenant` | 换到成员租户或平台 |
| `auth.step-up-methods` / `auth.send-step-up-code` / `auth.step-up` | `GET /api/auth:step-up-methods` / `POST …:send-step-up-code` / `POST …:step-up` | 二次验证 |
| `auth.session-roles` / `auth.activate-roles` | `GET /api/auth:session-roles` / `POST …:activate-roles` | 会话角色激活 |
| `auth.lock` / `auth.unlock` | `POST /api/auth:lock` / `:unlock` | 锁屏与解锁 |
| `auth.logout` | `POST /api/auth:logout` | 吊销当前会话 |

另有 `auth.register`（自助注册，缺省关）与 `auth.request-password-reset` / `auth.reset-password`（找回密码）。

### 登录

```bash
curl -X POST http://localhost:9710/api/auth:login \
  -H 'Content-Type: application/json' -H 'Accept-Language: zh-CN' \
  -d '{"userName":"superadmin","password":"<密码>","captchaId":"<标识>","captchaCode":"<码>"}'
```

- 平台账号不填 `tenant`；租户账号填它注册地的租户 ID。
- 图形验证码开着时（`login-config` 的 `captchaEnabled`）先调 `auth.captcha`；本机脚本联调可以临时关掉，见[快速开始](./getting-started)。
- 开了双因素的账号返回 `{"token": null, "twoFactor": {"ticket": "…", "methods": [...], …}}`，再用 `auth.verify-two-factor` 凭票据与码换令牌。
- 成功时 `token` 里有 `accessToken`（缺省 120 分钟）、`refreshToken`（缺省 7 天）、`accessExpiresAt`、`refreshExpiresAt`、`sessionId`、`tenantId`（平台账号为 `null`）、`mustChangePassword` 与用户资料。

访问令牌是 HS256 签名的 JWT，主要声明：

| 声明 | 内容 |
| --- | --- |
| `sub` | 用户 ID |
| `name`、`preferred_username` | 显示名、登录名 |
| `sid` | 会话 ID |
| `tenant` | 当前租户；平台主体没有 |
| `role` | 本会话激活的角色 ID |
| `auth_time` | 最近一次认证（登录或二次验证）的时间 |
| `act` | 只在模仿登录的会话里出现，记着模仿者 |
| `iss`、`aud`、`exp`、`iat`、`nbf` | 签发方与受众（都是 `xihan.basicapp`）、过期、签发与生效时间 |

### 携带令牌调用

```bash
curl -X POST http://localhost:9710/api/users:list \
  -H 'Authorization: Bearer <访问令牌>' -H 'Content-Type: application/json' -H 'Accept-Language: zh-CN' \
  -d '{"page":{"index":1,"size":20},"keyword":"admin"}'
```

### 令牌失效与会话状态

| `code` | 状态 | 含义 | 处理 |
| --- | --- | --- | --- |
| `SECURITY_DENIED_001` | 401 | 未认证 | 用刷新令牌调一次 `auth.refresh` 后重放；刷新也失败即回登录 |
| `SECURITY_DENIED_003` | 401 | 令牌过期、签名不符或格式错 | 同上 |
| `SECURITY_DENIED_007` | 401 | 操作要求最近验证过本人 | `auth.step-up-methods` 取可用方式，`auth.step-up` 验证后换到新令牌，再重放 |
| `SECURITY_DENIED_008` | 403 | 模仿登录的会话不能执行要求二次验证的操作 | 结束模仿，用本人账号操作 |
| `IDENTITY_DENIED_001` | 403 | 会话已吊销（注销、改密、被强制下线等） | 直接回登录，不要刷新 |
| `IDENTITY_DENIED_002` | 403 | 会话已锁定，`details.reason` 说明原因 | `ScreenLock` 调 `auth.unlock`；`PasswordChangeRequired` 调 `profile.change-password`；`TwoFactorEnrollmentRequired` 开启一种双因素 |

刷新令牌每次轮换，旧的立即失效；并发请求要把刷新串行化，只刷一次。

### 切换租户

`auth.switch-tenant` 续用同一个会话（`sid` 不变）、轮换刷新令牌、按新租户重算角色，返回新的令牌对。客户端换令牌后整页重载，不要在旧页面状态上继续操作。只能切到注册地租户、生效中的成员租户（含运维支持）或平台；模仿登录的会话不能切换。

## 分页、筛选与批量

### 分页查询

```json
{
  "page": { "index": 1, "size": 20 },
  "filters": [
    { "field": "status", "operator": "in", "value": "Active,Locked" },
    { "field": "createdAt", "operator": "ge", "value": "2026-10-01T00:00:00Z" }
  ],
  "keyword": "zhang",
  "sorts": [{ "field": "createdAt", "descending": true }]
}
```

| 项 | 规则 |
| --- | --- |
| `page.index` | 1 到 100000 |
| `page.size` | 1 到 500，缺省 20 |
| `filters` | 最多 32 条；`field` 至多 64 个字符，`value` 至多 1024 个字符，多值用逗号分隔 |
| `operator` | 只有 `eq`、`ne`、`contains`、`gt`、`ge`、`lt`、`le`、`in` |
| `sorts` | 最多 8 条 |
| `keyword` | 至多 256 个字符，匹配哪些列由各操作决定 |

越界是 400 `KERNEL_VALIDATION_003`，`errors` 指出哪个字段。每个操作只接受自己白名单里的字段与运算符，其余返回该包的 VALIDATION 错误；受字段安全保护的字段不能筛选或排序（`ACCESS_DENIED_006`）。

响应：

```json
{ "items": [], "total": 128, "page": { "index": 1, "size": 20 } }
```

### 批量写操作

删除、启停、锁定、撤销一类按标识的写操作只有批量形态，单条就是一元集合，一次 1 到 100 个 ID。删除的 ID 走查询串 `ids`，其余批量动词是 POST，请求体 `{ "ids": [...] }`（不接受顶层数组）。响应逐项给结果：

```json
{
  "succeeded": ["0193…"],
  "failed": [{ "id": "0193…", "code": "IDENTITY_CONFLICT_002", "message": "不能对自己的账号执行该操作。" }]
}
```

部分失败时 HTTP 仍是 200，逐项看 `failed`。`message` 已按 `Accept-Language` 本地化，可以直接显示；程序分支看 `code`。

## 文件上传与下载

操作只收 JSON；文件走宿主的普通端点，它们同样在 `/openapi.json` 里，同样要带令牌：

| 端点 | 说明 |
| --- | --- |
| `POST /api/files/upload` | `multipart/form-data` 上传（字段 `file`），返回与 `files.get` 相同的响应；类型按白名单与文件头核对，可收的类型由 `files.upload-policy` 给出 |
| `GET /api/files/{id}/content` | 按身份读取内容，支持 `Range` |
| `POST /api/import-tasks/upload` | 上传导入源文件（CSV 或 XLSX），再用 `import-tasks.submit` 提交 |
| `POST /api/profile/avatar` | 上传头像（只要求登录，JPEG / PNG，不超过 2 MB） |
| `POST /api/site/assets/{slot}` / `GET /api/site/assets/{id}` | 上传站点 Logo 或浏览器图标；匿名读取，登录页用 |
| `POST /api/chat-messages/attachments` | 聊天附件（聊天模块开着时） |
| `GET /api/codegen-histories/{id}/package` | 代码生成产物包（代码生成模块开着时） |

另有两个相关操作：`files.presign`（`GET /api/files/{id}:presign`）换限时签名地址，本地存储走 `/blobs`，S3 兼容存储直连；大文件分片直传按 `files.start-upload` → `files.sign-upload-parts` → `files.complete-upload` 的顺序调用。

## 开放接口：签名调用

服务端之间的调用走签名开放接口（`open.*` 操作），不用 JWT。凭证在个人中心的「开放接口凭证」里申请，管理员在「开放接口 › API 凭证」里启停与限流。

### 请求头

| 头 | 必需 | 说明 |
| --- | --- | --- |
| `X-Access-Key` | 是 | 凭证的 AppKey |
| `X-Timestamp` | 是 | Unix 秒，与服务端相差不超过 `BasicApp:OpenPlatform:TimestampToleranceSeconds`（缺省 300） |
| `X-Nonce` | 是 | 随机串，防重放 |
| `X-Content-Sign` | 是 | 请求体明文的 SHA256（或 SHA512）小写十六进制；空体即空串的散列，GET 也要带 |
| `X-Signature` | 是 | 请求签名，十六进制或 Base64 |
| `X-Sign-Algorithm` | 否 | 须与凭证的设置一致（HMAC-SHA256 或 HMAC-SHA512） |
| `X-Content-Sign-Algorithm` | 否 | `SHA256`（缺省）或 `SHA512` |
| `X-Encrypt-Algorithm`、`X-Encrypt-Iv` | 否 | 请求体用 AES-CBC 加密时带；明文请求不必带 |
| `X-Encrypt-Response` | 否 | 要求加密响应 |

响应被加密时带 `X-Secure-Response: 1`，正文是信封 `{ alg, data, iv, contentSign }`。

### 签名算法

```text
规范串 = 方法大写 \n 路径 \n 规范查询串 \n 内容签名 \n X-Timestamp 原文 \n X-Nonce
签名   = HMAC(凭证密钥的 UTF-8 字节, 规范串)
```

规范查询串：键按序数排序、同键的值也排序，键与值都做百分号编码，用 `&` 连接，没有值写 `key=`。加密是 AES-CBC + PKCS7，密钥取凭证密钥的 UTF-8 字节（正好 16、24 或 32 字节直接用，否则取 SHA256）。验签失败按类别返回 400、403 或 409；每次调用无论成败都记一条开放接口日志。

### 核对响应签名

成功的响应带两个头，用来确认内容出自本系统、中途没有改过：

| 头 | 说明 |
| --- | --- |
| `X-Timestamp` | 响应时间的 Unix 秒 |
| `X-Signature` | 响应签名，小写十六进制，算法与请求签名相同 |

```text
规范串 = 响应的 X-Timestamp \n 自己请求时的 X-Nonce \n 响应体
签名   = HMAC(凭证密钥的 UTF-8 字节, 规范串)
```

- 响应体按收到的原始字节算，不要解析后再序列化；加密的响应先解开信封，按解密后的明文算。
- 样例（HMAC-SHA256）：密钥 `sk_example`，`X-Timestamp` 是 `1767225601`，`X-Nonce` 是 `n-1`，响应体是 `{"ok":true}`，签名是 `ae7d96d717f4490558fdfdc5f486cfbbba17e47ca41bd128a817dcbc112ae842`。
- 签名不对就当没有收到，重新查询。失败的响应（非 2xx）没有签名，不要只凭它判定业务已经失败。

### 自测端点

| 操作 | HTTP | 说明 |
| --- | --- | --- |
| `open.ping` | `GET /api/open:ping` | 验签自检，返回 AppKey、归属人与服务端时间（可用来对时） |
| `open.echo` | `POST /api/open:echo` | 原样回显请求体，检查加解密 |

OAuth 2.0 / OIDC 服务端（`/api/oauth2/*`）与 Webhook 见[开放平台](./backend/open-api)。

## 实时通信（SignalR）

| Hub | 服务端推送的方法 | 客户端可调用 |
| --- | --- | --- |
| `/hubs/notification` | `ForceLogout`（会话被吊销，回登录）、`ReceiveNotification`（新的站内通知）、`TaskProgress`（导出等后台任务进度）、`UserSettingChanged`（个人设置在别的设备上改了） | — |
| `/hubs/chat` | `ReceiveChatMessage`、`ChatMessageEdited`、`ChatMessageRecalled`、`ChatReactionChanged`、`ChatReadPositionChanged`、`ChatTyping`、`ChatPresenceChanged`、`ChatConversationChanged`、`ChatAssistantDelta`、`ChatAssistantCompleted`、`ChatCallChanged`、`ChatCallSignal` | `JoinConversation`、`LeaveConversation`、`Typing`、`CallSignal` |

浏览器的 WebSocket 不能带 `Authorization` 头，令牌放在查询串 `access_token`；只有 `/hubs` 下的路径认它，其他接口一律不认查询串令牌。方法清单由 `contracts export` 一并导出为 `realtime.json`。详见[实时推送](./backend/realtime)。

## 下一步

- [前端契约与请求](./frontend/request) · [认证](./backend/authentication) · [请求生命周期](./backend/request-lifecycle)
- [常见问题](./faq) · [开放平台](./backend/open-api)
