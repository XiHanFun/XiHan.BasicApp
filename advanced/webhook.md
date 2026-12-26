来源：https://basicapp.docs.xihanfun.com/advanced/webhook

# Webhook

把系统里发生的事推给别的系统，如新建了用户、审批结束了，叫出站；对方有事通知我们，叫入站，比如支付平台告诉你「钱到了」。两个方向都在这篇。

## 把事件推给对方

不用写代码。打开「集成中心 › 开放接口 › Webhook 订阅」新增一个：

1. 填对方的接收地址。
2. 选要推的事件，比如「用户已创建」「审批已结束」。
3. 保存后把签名密钥交给对方，它只显示一次。

用户也可以在「个人中心 › Webhook 订阅」里建自己的。

事件发生后，对方会收到这样一个 `POST`：

```json
{
  "id": "0193c1f2a7b87c1e9d5e4f3a2b1c0d9e",
  "type": "basicapp.workflow.approval-completed",
  "time": "2026-12-01T08:30:00+00:00",
  "data": { }
}
```

`data` 是事件的内容。列表里没有你要的事件，就自己加一个公开事件，写法见[事件与后台任务](/advanced/events)，加好就能在这里订阅。

## 对方怎么核对签名

把这段交给接收方。它用密钥对「时间戳、换行、请求体」算一遍 HMAC-SHA256，和请求头比较：

```js
import { createHmac, timingSafeEqual } from 'node:crypto'

function verify(headers, rawBody, secret) {
  const timestamp = headers['x-timestamp']
  // 超过 5 分钟的当作重放，不收
  if (Math.abs(Date.now() / 1000 - Number(timestamp)) > 300)
    return false
  const expected = createHmac('sha256', secret).update(`${timestamp}\n${rawBody}`).digest()
  const actual = Buffer.from(headers['x-signature'] ?? '', 'hex')
  return actual.length === expected.length && timingSafeEqual(actual, expected)
}
```

`rawBody` 要用收到的原文，解析成对象再转回字符串，签名就对不上了。

::: warning 同一个事件可能收到多次
对方处理完了但响应超时，我们会再推一次。让接收方按请求头 `X-Event-Id` 去重。
:::

## 对方没收到怎么办

响应 2xx 算成功，10 秒没响应算失败。失败后隔 1 分钟、5 分钟、30 分钟、2 小时、6 小时各再试一次。

一直失败的订阅会自动停用，并通知所属账号；修好后手动启用。

每次推送的响应和失败原因都在「集成中心 › 开放接口 › Webhook 投递」里，可以重推。重试间隔和超时在 `BasicApp:OpenPlatform:Webhooks` 里改。

保存时报 400 `OPENPLATFORM_VALIDATION_018`，是推送地址写了内网 IP，防止有人借它访问内部服务。确实要推内网，把主机加到 `XiHan:Security:Outbound:AllowedHosts` 再重启。开发环境放行了 `localhost`，可以先推给自己本机的程序试。

## 接收第三方的回调

以支付平台的到账通知为例，写一个接收方，做三件事：验签、决定调哪个操作、按对方的格式回话。先在工程文件里加上 `<XiHanFrameworkReference Include="XiHan.Framework.Protocols.Webhooks" />`。

```csharp [Webhooks/PaymentWebhookReceiver.cs]
public sealed class PaymentWebhookReceiver(PaymentOptions options) : IWebhookReceiver
{
    public const string Kind = "payment";

    public long MaxBodyBytes => 64 * 1024;

    public WebhookProcessing Processing => WebhookProcessing.Dispatch;

    public ValueTask<Result> VerifyAsync(InboundWebhook webhook, CancellationToken cancellationToken)
    {
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.Secret), webhook.Body.Span);
        var verified = webhook.Header("X-Pay-Signature").TryGetValue(out var provided)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(Convert.ToHexStringLower(expected)));
        return ValueTask.FromResult(verified
            ? Result.Success()
            : Result.Failure(Error.Denied(WebhooksErrors.SignatureInvalid, WebhooksMessages.SignatureInvalid, MessageArguments.Of(("kind", webhook.Kind)))));
    }

    public ValueTask<Result<WebhookDispatch>> DispatchAsync(InboundWebhook webhook, CancellationToken cancellationToken)
    {
        var notice = JsonSerializer.Deserialize(webhook.Body.Span, MyPackageJsonContext.Default.PaymentNotice);
        // 不关心的通知直接算成功，对方不会再推
        Result<WebhookDispatch> dispatch = notice is not { Status: "paid" }
            ? WebhookDispatch.Ignore
            : WebhookDispatch.Invoke(MarkPaid.Id, new MarkPaidRequest(notice.OrderNumber), MyPackageJsonContext.Default.MarkPaidRequest) with
            {
                Tenant = webhook.Subpath,
                BusinessKey = notice.OrderNumber,
            };
        return ValueTask.FromResult(dispatch);
    }

    public async ValueTask WriteAckAsync(HttpResponse response, WebhookAck ack, CancellationToken cancellationToken)
    {
        response.StatusCode = ack.IsSuccess ? StatusCodes.Status200OK : StatusCodes.Status500InternalServerError;
        await response.WriteAsync(ack.IsSuccess ? "success" : "fail", cancellationToken).ConfigureAwait(false);
    }
}
```

在 `Configure` 里登记，并写明它能用哪些权限码：

```csharp
context.Services.AddWebhookReceiver<PaymentWebhookReceiver>(PaymentWebhookReceiver.Kind);
context.Services.AddWebhookReceiverPermissions(PaymentWebhookReceiver.Kind, PermissionScope.Tenant, MyPackagePermissions.OrdersPay);
```

回调地址是 `https://<你的域名>/webhooks/payment/<租户 ID>`，把它填到支付平台。最后一段放什么由你定，这里拿来区分租户，代码里用 `webhook.Subpath` 取。各租户的商户密钥不同时，验签也按它取对应的密钥。

`MarkPaid` 就是一个普通操作，照常走权限、事务和审计。对方可能推好几次，所以它要能重复执行：订单已经是「已付款」就直接返回成功。

调不通时看返回，或「入站 Webhook」里那一条的错误码：

| 看到的 | 原因 |
| --- | --- |
| 404 `PROTOCOLS_NOTFOUND_005` | 漏了 `AddWebhookReceiver`，或地址里的 `payment` 写错了 |
| `PROTOCOLS_DENIED_003` | 验签没过，先核对密钥，再核对对方是按哪段原文算的 |
| `SECURITY_DENIED_` 开头 | 漏了 `AddWebhookReceiverPermissions`，或作用侧写反了 |
| 启动报 `is not in the permission catalog` | 声明的权限码还没登记，见[权限码](/basics/permission) |

## 处理要很久时

对方通常只等几秒。`Processing` 改成 `WebhookProcessing.Defer`，验签通过就先回成功，再在后台处理。

## 回调处理失败怎么补

收到的每一条都存了原文。打开「集成中心 › 开放接口 › 入站 Webhook」，能看到请求头、请求体、验签结果和失败原因。改好代码后点「重放」，会用原文再处理一次，不用请对方重推。

原文缺省留 30 天，由参数 `openplatform.inbound-webhooks.retention-days` 决定。

接收地址是公开的，担心被刷，把 `BasicApp:InboundWebhooks:RateLimit:Enabled` 设为 `true`，按来源地址限流。

## 相关

- [开放平台](/advanced/open-platform)：让对方主动来调你的接口
- [调用外部接口](/advanced/http-client)：主动去调对方的接口
