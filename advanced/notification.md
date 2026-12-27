来源：https://basicapp.docs.xihanfun.com/advanced/notification

# 消息通知

给某个人发一条站内信用 `IInboxDelivery`，可以顺带发邮件和短信；要发到指定的邮箱或手机号，用 `IMessageSender`。两者都随当前事务一起提交，业务回滚了就不会发出去。

## 给用户发一条站内信

订单发货后提醒下单人，直接在操作里写：

```csharp
public sealed partial class ShipOrder(OrderService orders, IInboxDelivery inbox, ILogger<ShipOrder> logger) : IOperation<ShipOrderRequest, OrderResponse>
{
    public async ValueTask<Result<OrderResponse>> HandleAsync(ShipOrderRequest request, InvocationContext context)
    {
        // …发货
        var sent = await inbox.DeliverAsync(context, new InboxMessage(
            [order.BuyerId],
            Title: "订单已发货",
            Content: $"订单 {order.Number} 已由 {order.Carrier} 发出。",
            Link: $"/mypackage/orders?number={order.Number}",
            BusinessType: "mypackage.order",
            BusinessId: order.Id.ToString(),
            Kind: InboxMessageKind.System)).ConfigureAwait(false);
        // 提醒发不出去不影响发货，只记日志
        if (sent.IsFailure)
        {
            LogNotDelivered(logger, order.Number, sent.Error!.Code);
        }

        return OrderResponse.From(order);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notifying the buyer of order '{Number}' failed: {Code}.")]
    private static partial void LogNotDelivered(ILogger logger, string number, string code);
}
```

提交后，在线的用户马上收到提醒，也能在「消息中心 › 我的消息」里看到。点开消息会跳到 `Link` 指的页面。

::: warning 收件人停用时会返回失败
收件人全都停用或不存在时，得到 400 `NOTIFICATION_VALIDATION_004`「按投递目标找不到任何正常的接收人」。这时直接 `return sent.Error!`，整次发货都会跟着回滚，所以上面只记日志。仓库里 `WebhookSender.cs` 也是这样写的。
:::

`Kind` 决定消息的类别，也决定用户能不能关掉它：

| 取值 | 用在 | 用户在「通知偏好」里关了 |
| --- | --- | --- |
| `Todo`（缺省） | 待审批、待处理 | 不发 |
| `System` | 系统提醒、业务进展 | 不发 |
| `Security` | 改密、异地登录等账号安全 | 照发 |

## 顺带发邮件和短信

加一个参数就行，收件地址取用户账号上的邮箱和手机号：

```csharp
new InboxMessage(…, AlsoEmail: true, AlsoSms: true)
```

没配邮件或短信网关时只发站内信，不会报错。

## 收件人看到哪种语言

邮件和短信按收件人的语言挑模板，依次看：

1. 用户资料里的「语言」。管理员在用户管理里填，本人在「个人中心」里填，和界面显示什么语言无关。
2. 没填的，用他的界面语言。
3. 都没有，用发起这次操作的人的界面语言。

验证码、异地登录、待办审批这些系统自带的提醒，标题和正文也按这个次序写。你自己传的 `Title`、`Content` 不会被翻译，要按收件人的语言写，先用 `IUserLocales` 取他的语言，照着 `WebhookSender.cs`。

## 发到指定的邮箱或手机号

收件人不是系统用户，或者内容要自己排版时，先建一个模板，再按编码发送。

第一步，在「消息中心 › 消息模板」新增一个：编码 `email-order-shipped`，渠道选邮件，主题和正文用双花括号写变量：

```html
<p>您好，订单 {{ number }} 已发货，运单号 {{ tracking }}。</p>
```

第二步，在代码里发：

```csharp
var queued = await sender.EnqueueAsync(context, new OutgoingMessage(
    MessageKind.Email,
    customer.Email,
    "email-order-shipped",
    [new("number", order.Number), new("tracking", order.TrackingNumber)],
    BusinessType: "mypackage.order",
    BusinessId: order.Id.ToString())).ConfigureAwait(false);
```

- 正文格式随渠道带出：邮件是 HTML，短信与站内通知是纯文本，机器人是 Markdown，可以自己改。邮件只有 HTML 会排版，另外两种照原文发出；机器人一律按 Markdown 显示，HTML 会先转成 Markdown。
- 模板是 Scriban 语法，支持 `if`、`for`。选了 HTML 的，变量的值会自动转义，用户输入的内容可以放心传。
- `{{ brand }}` 是系统名称，不用传。
- 没有启用的模板，返回 503 `NOTIFICATION_UNAVAILABLE_002`；没有启用的邮件或短信配置，返回 503 `NOTIFICATION_UNAVAILABLE_003`。不想让它们挡住业务，先用 `CanSendAsync` 问一下能不能发。
- 编码按渠道开头：邮件 `email-`，短信 `sms-`，机器人 `bot-`。
- 同一个编码可以每种语言各建一份。没有收件人那种语言的，用系统自带的那份；自己建的编码没有自带的，就用简体中文那份。
- 收件人不是系统用户时，用 `Language: "en-US"` 说明他的语言，不写就用发起这次操作的人的界面语言。
- 租户可以建同编码、同语言的模板，盖过平台的那份，发送时自动选用；没建的语言照旧用平台的。
- 停用一种语言的模板，这种语言改用系统自带的；要彻底不发，把这个编码的每种语言都停用。

想让模板随代码一起部署，把内容写成文件，再用[种子](/basics/seed)写进去，照着 `MessageTemplateSeeder`。文件里每份模板以独占一行的编码开头，邮件的主题写在编码的下一行：

```html [Localization/EmailTemplates/zh-CN.html]
<!-- email-order-shipped -->
<title>订单 {{ number }} 已发货</title>
<p>您好，运单号 {{ tracking }}。</p>
```

在 `.csproj` 里嵌入：

```xml
<EmbeddedResource Include="Localization/EmailTemplates/*.html" LogicalName="EmailTemplates/%(Filename)%(Extension)" />
```

种子里用 `TemplateFiles.Read(typeof(MySeeder), "EmailTemplates/zh-CN.html")` 读出来，按编码取主题和正文。短信的同样写法，放 `Localization/SmsTemplates/zh-CN.txt`。别的语言各加一个文件，如 `en-US.html`，种子里按语言各写一份。

## 配置邮件和短信网关

**邮件**：在「集成中心 › 邮件配置」填 SMTP 地址、端口、账号和发件人。

**短信**：在「集成中心 › 短信配置」选阿里云或腾讯云，填密钥和签名。云厂商只认它自己审核过的模板，所以还要填「模板映射」，把本系统的模板编码对到厂商的模板 ID：

```json
{ "sms-order-shipped": "SMS_123456789" }
```

厂商的模板按编码对应，不分语言：发出去的内容以厂商审核过的那份为准。

第一份配置会自动设为默认并启用。租户没有自己的配置时，用平台的。

## 没收到时看哪里

打开「消息中心 › 邮件短信」，每条邮件和短信都有状态、重试次数和失败原因，可以重发。

发送失败会自动再试，一共 3 次，第一次隔 30 秒，之后逐次加长。次数和间隔在 `BasicApp:Notification` 里改。

<PlatformMessageDispatchDiagram />

记录缺省保留 180 天，由参数 `notification.retention-days` 决定。

::: warning 验证码不要自己发
登录、换绑手机这类验证码由系统的验证码功能发送，它负责有效期、次数限制，并且不留下验证码原文。
:::

## 给很多人发公告

运营发公告不用写代码：在「消息中心 › 通知公告」新增，可以发给全员、角色、部门或指定用户，选站内信、邮件、短信、机器人几个渠道，还能要求确认、登录时弹窗、催办未读的人。平台可以一次发给所有租户。

## 相关

- [机器人](/advanced/bot)：发到钉钉、飞书、企业微信和 Telegram 群
- [实时推送](/advanced/realtime)：不留记录，只让打开着的页面立刻更新
- [账号安全](/advanced/account-security)：验证码与双因素认证
