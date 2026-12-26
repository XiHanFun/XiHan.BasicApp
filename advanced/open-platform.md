来源：https://basicapp.docs.xihanfun.com/advanced/open-platform

# 开放平台

别的系统要接进来，有两条路：调你的接口，用**签名接口**，密钥不在网络上传，截获了也改不了、重放不了；想用你的账号登录，用 **OAuth 2.0 / OIDC**，你的系统就是身份提供方，对方用现成的 OIDC 库就能接。

## 调通第一个签名接口

1. 登录后打开「个人中心 › 开放接口」，创建凭证，得到 AppKey 和 Secret。Secret 只显示一次。
2. 把下面的脚本存成 `ping.mjs`，填上两个值，运行 `node ping.mjs`：

```js [ping.mjs]
import { createHash, createHmac, randomUUID } from 'node:crypto'

const appKey = '<AppKey>'
const secret = '<Secret>'
const method = 'GET'
const path = '/api/open:ping'
const query = '' // 有参数时按键名排序，如 a=1&b=2
const body = ''

const contentSign = createHash('sha256').update(body).digest('hex')
const timestamp = String(Math.floor(Date.now() / 1000))
const nonce = randomUUID()
const text = [method, path, query, contentSign, timestamp, nonce].join('\n')

const response = await fetch(`http://localhost:9710${path}${query && `?${query}`}`, {
  method,
  headers: {
    'X-Access-Key': appKey,
    'X-Timestamp': timestamp,
    'X-Nonce': nonce,
    'X-Content-Sign': contentSign,
    'X-Signature': createHmac('sha256', secret).update(text).digest('hex'),
  },
})
console.log(response.status, await response.text())
```

返回 200 就通了。`open:echo` 会把你发的请求体原样回给你，用来验证带请求体的签名。

签名的内容是六段文本用换行拼起来：方法、路径、查询串、请求体的 SHA-256、时间戳、随机串。任何一处被改，签名就对不上。

<PlatformOpenApiVerifyDiagram />

## 开放自己的接口

写一个资源段是 `open` 的操作，验签就自动生效：

```csharp [Operations/Open/GetOrder.cs]
/// <summary>
/// 给合作方查订单
/// </summary>
[Operation(Id, ReadOnly = true, Expose = Expose.Http)]
public sealed class GetOrder(ITenantScopeRunner tenants) : IOperation<GetOrderRequest, OpenOrderResponse>
{
    public const string Id = "open.get-order";

    public async ValueTask<Result<OpenOrderResponse>> HandleAsync(GetOrderRequest request, InvocationContext context)
    {
        // 验签通过后，从上下文拿到凭证
        var credential = context.FindApiCredential().ValueOrThrow();

        OpenOrderResponse? order = null;
        var outcome = await tenants.RunAsync(credential.HomeTenantId, async scoped =>
        {
            var found = await scoped.Services.GetRequiredService<OrderQueries>().FindAsync(request.Number, scoped).ConfigureAwait(false);
            order = found.TryGetValue(out var value) ? value : null;
            return found.IsSuccess ? Result.Success() : found.Error!;
        }, context.CancellationToken).ConfigureAwait(false);
        return outcome.IsSuccess ? order! : outcome.Error!;
    }
}
```

地址是 `GET /api/open:get-order?number=A001`。两点和普通操作不同：

- **没有登录用户**。凭证只说明是谁在调，不带权限，也不带租户。要查租户的数据，像上面那样进到凭证归属的租户里。
- **能看什么由你控制**。没有权限码把关，返回哪些数据全看这段代码，只给合作方需要的字段。

不带权限码的操作要登记到架构测试 `OperationContractTests` 的匿名名单里，否则测试不过。

## 限制来源和次数

- **IP 白名单、签名算法**：凭证的主人在「个人中心 › 开放接口」里设。
- **调用额度**：管理员在「集成中心 › 开放接口 › API 凭证」里给某个凭证单独设；统一的缺省额度改参数 `openplatform.api-credential-rate-limit`。超出返回 429，响应头 `Retry-After` 写着要等几秒。

## 加密请求和响应

内容敏感时，请求体用 AES-CBC 加密后再发，加请求头 `X-Encrypt-Algorithm: AES-CBC`，响应会一起加密。只想加密响应，带 `X-Encrypt-Response: 1`。注意请求体的 SHA-256 按明文算。

成功的响应也带签名，合作方可以用它确认响应没被改过：对「响应的时间戳、请求的随机串、响应体」三段算同样的 HMAC，和响应头 `X-Signature` 比较。

## 验签失败怎么查

打开「集成中心 › 开放接口 › 开放接口日志」，每次调用都有一条，失败的写着原因：

| 状态码与错误码 | 原因 |
| --- | --- |
| 403 `OPENPLATFORM_DENIED_001` | 少了请求头，提示里写着少哪个 |
| 403 `OPENPLATFORM_DENIED_002` | 两边时钟差了 5 分钟以上，对一下服务器时间 |
| 403 `OPENPLATFORM_DENIED_003` | AppKey 写错，或凭证停用了 |
| 403 `OPENPLATFORM_DENIED_004` | 来源 IP 不在白名单 |
| 403 `OPENPLATFORM_DENIED_006` | 请求体的 SHA-256 不对，多半是算完又重新序列化了一次 |
| 403 `OPENPLATFORM_DENIED_007` | 签名不对：查 Secret、六段的先后、查询串有没有排序 |
| 409 `OPENPLATFORM_CONFLICT_001` | 随机串用过了，每次请求都要换新的 |
| 400 `OPENPLATFORM_VALIDATION_001` | 时间戳要用秒，不是毫秒 |

## 让别的应用用你的账号登录

1. 在「集成中心 › 开放接口 › 应用管理」新增应用，填回调地址，范围选 `openid profile email`。
2. 有后端的应用选「机密客户端」，拿到 Client Secret；网页、手机应用选「公开客户端」，用 PKCE 代替密钥。
3. 把发现地址交给对方：

```text
https://<你的域名>/api/oauth2/.well-known/openid-configuration
```

对方的 OIDC 库读到它，就知道去哪登录、去哪换令牌、怎么验签。

<ConceptOAuthFlowDiagram />

用户第一次登录会看到同意页，自家的应用可以在应用管理里勾「跳过授权确认」。发出去的令牌只证明用户是谁，不能拿来调本系统的接口。

::: warning 上线前固定签发者
配置 `BasicApp:OpenPlatform:Issuer`，如 `https://admin.example.com/api/oauth2`。不配就取请求的域名，用户换个域名访问，对方会因为签发者不一致而拒绝登录。
:::

签名用的密钥自动生成，要换时在应用管理的「签名密钥」里轮换，新旧两把会同时公布一段时间，对方不用停机。

## 相关

- [Webhook](/advanced/webhook)：反过来，系统里发生了事主动通知对方
- [接口约定](/reference/api)：接口地址、分页、错误格式的约定
- [账号安全](/advanced/account-security)：用微信、GitHub 等账号登录本系统
