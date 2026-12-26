来源：https://basicapp.docs.xihanfun.com/reference/api

# 接口约定

手机 App、小程序、脚本或别的系统要调这里的接口，从这一页开始：先照着做到调通第一个接口，后面是所有接口通用的规则，分页、报错、重试都一样，学会一个就会调其余的。

## 先选怎么接

| 你在做什么 | 怎么接 |
| --- | --- |
| 有人登录的客户端，如 App、小程序、自己写的前端 | 用账号登录拿令牌，就是下面几步 |
| 两个系统在后台互调，没有人登录 | 签名接口，见[开放平台](/advanced/open-platform)。只能调 `/api/open:` 开头的接口，业务接口要后端先开放出来 |
| 只想让用户用这里的账号登录你的系统 | OAuth 2.0 / OIDC，也在[开放平台](/advanced/open-platform) |

## 调通第一个接口

示例用 Bash 与 `curl`，地址是本机开发环境，换成你拿到的地址就行：

```bash
API=http://localhost:9710
```

**1. 看登录要不要验证码。** 返回里 `captchaEnabled` 是 `true` 就要：

```bash
curl "$API/api/auth:login-config"
```

**2. 取验证码。** 返回 `captchaId` 和 `image`。`image` 是一张 SVG 图的 `data:` 链接，粘进浏览器地址栏就能看，客户端里直接当图片地址用：

```bash
curl -X POST "$API/api/auth:captcha"
```

**3. 登录。** 租户的账号要带 `tenant`，填租户 ID；平台账号去掉这一项：

```bash
curl -X POST "$API/api/auth:login" \
  -H 'Content-Type: application/json' \
  -H 'Accept-Language: zh-CN' \
  -d '{"tenant":"demo","userName":"admin","password":"<密码>","captchaId":"<captchaId>","captchaCode":"<图上的字符>"}'
```

成功时返回一对令牌，里面还有当前用户与租户：

```json
{
  "token": {
    "accessToken": "eyJhbGciOi…",
    "accessExpiresAt": "2026-01-01T10:00:00+00:00",
    "refreshToken": "…",
    "refreshExpiresAt": "2026-01-08T08:00:00+00:00"
  },
  "twoFactor": null
}
```

**4. 带上令牌调接口。** 先看自己是谁，再查一页用户：

```bash
TOKEN=<accessToken 的值>

curl "$API/api/auth:me" -H "Authorization: Bearer $TOKEN"

curl -X POST "$API/api/users:list" \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"page":{"index":1,"size":20}}'
```

返回 `items` 和 `total`，就调通了。

### 没调通时

| 返回 | 原因 |
| --- | --- |
| 400 `IDENTITY_VALIDATION_007` | 验证码不对、过期或没带，重新取一张 |
| 403 `IDENTITY_DENIED_003` | 用户名、密码不对，或者 `tenant` 填错 |
| 200，但 `token` 是 `null` | 账号开了双因素。取 `twoFactor` 里的 `ticket`，和 `method`（认证器填 `Totp`）、`code` 一起发给 `/api/auth:verify-two-factor` |
| 登录成功，之后全是 403 `IDENTITY_DENIED_002` | 账号要先改初始密码，或先绑定双因素。用它在网页上登录一次，照提示做完 |
| 403 `SECURITY_DENIED_004` | 登录了，但没有权限，让管理员授权 |
| 浏览器报跨域错误（CORS） | 让后端把你网页的地址加进 `BasicApp:Cors:AllowedOrigins` |
| 404，响应体是空的 | 地址写错。冒号是地址的一部分，不能换成斜杠；查列表用 `POST`，不是 `GET` |

自己本机开发嫌验证码麻烦，启动后端前设环境变量 `BasicApp__Auth__CaptchaEnabled=false` 就能关掉。

### 令牌过期了

访问令牌缺省 2 小时过期，之后返回 401。用刷新令牌换一对新的，不用重新登录：

```bash
curl -X POST "$API/api/auth:refresh" \
  -H 'Content-Type: application/json' \
  -d '{"refreshToken":"<刷新令牌>"}'
```

::: warning 刷新令牌只能用一次
每次刷新都会换新的，要立刻存下来。旧的过了 30 秒再拿来用，会当成令牌泄露：整个会话作废，用户要重新登录。客户端同时有几个请求返回 401 时，只刷新一次，其余的等结果。
:::

<StartApiTokenFlowDiagram />

## 有哪些接口

开发环境打开 `http://localhost:9710/scalar`，每个接口的参数、响应、需要的权限都在上面。`http://localhost:9710/openapi.json` 能导入 Postman、Apifox，也能用来生成客户端代码。正式环境缺省不提供这两个地址，向后端要一份 `openapi.json`。

地址按动作拼，前缀统一是 `/api`：

| 做什么 | 请求 |
| --- | --- |
| 分页查 | `POST /api/users:list` |
| 看一条 | `GET /api/users/{id}` |
| 新增 | `POST /api/users`，成功返回 201 |
| 修改 | `PUT /api/users/{id}` |
| 删除 | `DELETE /api/users?ids=…&ids=…` |
| 其他动作 | `POST /api/users:enable`、`POST /api/users/{id}:reset-password` |

## 请求头

| 请求头 | 什么时候带 |
| --- | --- |
| `Authorization` | 除登录等公开接口外都要，值是 `Bearer <访问令牌>` |
| `Content-Type` | 有请求体就要写 `application/json`，写成别的返回 400 |
| `Accept-Language` | 想要哪种语言的提示，如 `zh-CN`；不带是英文 |
| `baggage` | 需要安全重试时带幂等键，见[重试](#重试不会重复提交) |
| `xihan-deadline` | 最晚什么时候要结果，如 `2026-01-01T08:00:30Z`；到点还没做完就停下，返回 504 |
| `traceparent` | 接入自己的链路追踪时带，不带会自动生成 |

租户由令牌决定，没有切换租户的请求头。账号加入了多个租户时，调 `POST /api/auth:switch-tenant`，传 `{"tenantId":"<租户 ID>"}`，换回一组新租户的令牌。

## 分页、筛选与排序

```bash
curl -X POST "$API/api/users:list" \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{
    "page": { "index": 1, "size": 20 },
    "keyword": "alice",
    "filters": [{ "field": "status", "operator": "eq", "value": "Active" }],
    "sorts": [{ "field": "createdAt", "descending": true }]
  }'
```

返回 `items`（这一页的数据）、`total`（总条数）和 `page`。请求的几部分都可以省略，全省略就是取第一页。

| 部分 | 规则 |
| --- | --- |
| `page` | 页码从 1 开始；每页 1–500 条，缺省 20 |
| `keyword` | 模糊搜索，搜哪些字段由接口决定，最长 256 个字符 |
| `filters` | 最多 32 个，同时满足才算命中 |
| `sorts` | 最多 8 个，写在前面的优先 |

`operator` 可以是 `eq`（等于）、`ne`（不等于）、`contains`（包含）、`gt`、`ge`、`lt`、`le`（大小比较）、`in`（任意一个，值用逗号隔开）。`value` 一律写成字符串，数字与时间也一样。

不是每个字段都能筛选和排序。用了不支持的字段或比较方式会返回 400，提示里写明是哪个字段。

要把数据全部取走时，按 `createdAt` 正序一页页翻，直到 `items` 为空。

## 新增与修改

```bash
curl -X POST "$API/api/users" \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"userName":"alice.w","displayName":"Alice"}'
```

修改用 `PUT`，提交的是**整份**可编辑内容：没写的可选字段会被清空。先 `GET` 取回来，改掉要改的，再整份交回去。

数据的写法在所有接口里一致：

- 主键是 GUID 字符串。
- 时间是带时区的 ISO 8601 字符串，返回的都是 UTC，如 `2026-01-01T08:00:00+00:00`。
- 枚举是名称字符串，如 `"Active"`，不是数字。
- 请求体最大 4 MB，文件走单独的[上传接口](/advanced/file)。

## 批量操作

删除、启用、停用这类接口一次处理 1–100 条：

```bash
curl -X POST "$API/api/users:disable" \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"ids":["<用户 ID>","<用户 ID>"]}'

curl -X DELETE "$API/api/users?ids=<用户 ID>&ids=<用户 ID>" \
  -H "Authorization: Bearer $TOKEN"
```

每条单独成败，一条失败不影响其他的：

```json
{
  "succeeded": ["0199…"],
  "failed": [
    { "id": "0199…", "code": "IDENTITY_NOTFOUND_001", "message": "用户 '0199…' 不存在。" }
  ]
}
```

::: warning 部分失败时状态码也是 200
不要只看状态码，`failed` 为空才是全部成功。
:::

## 失败时返回什么

状态码不是 2xx 就是失败，响应体格式统一，类型是 `application/problem+json`：

```json
{
  "type": "urn:xihan:error:KERNEL_VALIDATION_003",
  "title": "VALIDATION",
  "status": 400,
  "detail": "操作 'users.list' 的请求不符合契约：…",
  "instance": "/api/users:list",
  "code": "KERNEL_VALIDATION_003",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "errors": { "page.size": ["值必须 <= 500"] }
}
```

- 程序里按 `code` 判断，它不会变；`detail` 是给人看的，会随语言变化。
- `errors` 只在参数有误时出现，按字段列出原因。
- 找人排查时把 `traceId` 发过去，用它能在日志里找到这一次请求。

| 状态码 | 意思 | 怎么办 |
| --- | --- | --- |
| 400 | 参数不对 | 看 `errors` 和 `detail`，改了再发 |
| 401 | 没登录、令牌过期，或要求再验证一次身份 | 见下面 |
| 403 | 没有权限，或会话已失效 | 找管理员授权，或重新登录 |
| 404 | 数据不存在、看不到，或对应模块没启用 | 核对 ID 与租户 |
| 409 | 和现有数据冲突，如重名、别人刚改过 | 取回最新数据再决定 |
| 429 | 请求太频繁 | 等 `Retry-After` 秒后重试 |
| 503 | 正在启动、升级或过载 | 有 `Retry-After` 就按它等，没有就隔几秒再试 |
| 504 | 超过了截止时间 | 可以重试 |
| 500 | 服务端出错 | 带着 `traceId` 查日志 |

401 与 403 要再看 `code`：

| `code` | 情况 |
| --- | --- |
| `SECURITY_DENIED_001` | 没带令牌 |
| `SECURITY_DENIED_003` | 令牌无效或过期，去刷新 |
| `SECURITY_DENIED_007` | 敏感操作，要[再验证一次身份](/advanced/account-security)后重发 |
| `SECURITY_DENIED_004` | 登录了，但没有这个权限 |
| `IDENTITY_DENIED_001` | 会话已退出或被踢下线，刷新也没用，重新登录 |

## 重试不会重复提交

网络断了，不知道刚才的新增成功没有，直接重发可能建出两条。给请求带一个幂等键，用同一个键重发就只会执行一次：

```bash
curl -X POST "$API/api/users" \
  -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -H 'baggage: xihan.idempotency-key=order-20260101-0001' \
  -d '{"userName":"alice.w","displayName":"Alice"}'
```

- 键由你生成，每次新的提交换一个，最长 256 个字符。
- 第一次已经做完，重发会拿到当时的结果，不再执行。结果缺省保留 24 小时。
- 第一次还没做完，重发返回 409 `CACHING_CONFLICT_002`，等一会儿再试。
- 同一个键用在了别的接口上，返回 409 `CACHING_CONFLICT_003`，换一个键。

## 相关

- 自己写接口，或想知道地址是怎么推导的：[操作](/basics/operation)
- 对接方要用的密钥、签名算法与 OAuth 端点：[开放平台](/advanced/open-platform)
- 数据变化时主动通知你的系统：[Webhook](/advanced/webhook)
- 按错误码和现象找原因：[常见问题与排查](/reference/troubleshooting)
