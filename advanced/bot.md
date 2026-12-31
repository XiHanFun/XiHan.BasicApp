来源：https://basicapp.docs.xihanfun.com/advanced/bot

# 机器人

业务消息可以发到钉钉、飞书、企业微信和 Telegram 群，正文只写一份。发到 Telegram 的消息还能带按钮：点一下就在群里把事办了，结果回到群里；同一条消息按每个群选的语言发。

## 往群里发一条消息

第一步，在「消息中心 › 消息模板」新增模板：编码 `order-risk`，渠道选机器人，正文写 Markdown：

```md
**订单需要复核**

订单：`{{number}}`
金额：{{amount}}
```

编号、地址这类别人要复制的内容写进反引号里，在 Telegram 里点一下就复制。

第二步，在代码里按编码发：

```csharp
public sealed class OrderRiskNotifier(IBotMessenger bot)
{
    public async Task<Result> NotifyAsync(Order order, InvocationContext context)
    {
        // 没有默认的机器人，或没有启用的模板，就不用发
        if (!await bot.CanSendAsync(context, "order-risk").ConfigureAwait(false))
        {
            return Result.Success();
        }

        var queued = await bot.EnqueueAsync(context, new BotMessage(
            "order-risk",
            [new("number", order.Number), new("amount", order.Amount.ToString("0.00", CultureInfo.InvariantCulture))])).ConfigureAwait(false);
        return queued.IsFailure ? queued.Error! : Result.Success();
    }
}
```

消息随当前事务提交，再由后台发出，失败自动重试。发到哪些群由后台配置决定，代码里不写群号。

::: tip 群里没收到
先看 `CanSendAsync` 是不是返回了 `false`：核对模板的编码、渠道、启用状态，再看有没有默认的机器人。返回 `true` 还是没收到，在后端日志里搜 `attempt 1 failed`，后面就是服务商给的原因，如关键词或加签密钥不对。
:::

运营在「消息中心 › 通知公告」里勾选机器人渠道，走的是同一条路。

## 接上钉钉、飞书、企业微信

1. 在群里添加自定义机器人，复制它的 Webhook 地址。
2. 打开「集成中心 › 推送服务 › 机器人配置」，新增一个，粘贴地址；群里启用了加签或关键词的，把密钥或关键词也填上。

每个服务商的第一个机器人自动设为默认，消息只发给默认的那个。平台和租户各配各的，租户里发的消息只进租户自己的群。

## 接上 Telegram

Telegram 机器人由平台统一管理，租户没有。

1. 向 @BotFather 申请机器人，拿到 Token。
2. 打开「集成中心 › 推送服务 › Telegram 机器人」，新增一个，填 Token、广播群的 ChatId 和管理员的用户 ID。
3. 打开「平台管理 › 系统设置 › 参数配置」，把 `notification.telegram` 里的 `enabled` 改成 `true`。

ChatId 和用户 ID 不知道时，在群里或私聊里发 `/myid`，机器人会告诉你，点一下 ID 就能复制。

发什么都不回，先看第 3 步做了没有，再看后端日志。有 `conflicts with another consumer (409)`，是同一个 Token 在别处也在用，例如本机和线上共用了一个机器人，换一个。

::: warning 租户里发的消息进不了 Telegram
只有平台一侧发的消息才进 Telegram 的广播群。订单这类租户里的事要通知平台的群，用 `ITenantScopeRunner` 进到 `TenantIds.Platform` 再调 `EnqueueAsync`，照 `LoginBanAlert.cs` 写。
:::

缺省用长轮询收消息，本机没有公网地址也能用。上线后想用 Webhook，在同一个参数里填 `webhookBaseUrl`，再在 `notification.telegram.webhook-secret-token` 里填一个密钥。

## 给消息加按钮

按钮有两种：打开网址，和执行一个动作。

```csharp
new BotMessage(
    "order-risk",
    parameters,
    [
        BotButton.Link(MyPackageMessages.ViewOrderButton, new Uri($"https://admin.example.com/mypackage/orders?number={order.Number}")),
        BotButton.Run(MyPackageMessages.HoldOrderButton, HoldOrderAction.ActionCode, $"{tenantId}/{order.Number}", BotButtonStyle.Danger),
    ])
```

按钮文字写消息键，发出时按群的语言翻译。按钮只在 Telegram 上显示；其他三家会把链接接在正文后面，动作不显示。

动作写一个 `IBotAction`。它在平台一侧运行，看不到租户的数据，所以上面把租户 ID 一起放进了参数，这里先进到那个租户再改：

```csharp [Bots/HoldOrderAction.cs]
public sealed class HoldOrderAction(ITenantScopeRunner tenants, IMessageLocalizer localizer) : IBotAction
{
    public const string ActionCode = "mypackage.orders.hold";

    public string Code => ActionCode;

    public async ValueTask<Result<string>> RunAsync(BotActionRequest request, InvocationContext context)
    {
        var (tenantId, number) = request.Argument.Split('/', 2) is [var first, var second] ? (first, second) : throw new FormatException(request.Argument);
        var held = await tenants.RunAsync(
            tenantId,
            async scoped => await scoped.Services.GetRequiredService<OrderService>().HoldAsync(number, scoped.CancellationToken).ConfigureAwait(false),
            context.CancellationToken).ConfigureAwait(false);
        return held.IsSuccess
            ? localizer.Localize(MyPackageMessages.OrderHeld, request.Language, MessageArguments.Of(("number", BotText.Code(number))))
            : held.Error!;
    }
}
```

在 `Configure` 里登记：

```csharp
context.Services.AddBotAction<HoldOrderAction>();
```

返回的那句话按 Markdown 显示，会连同处理人一起回到群里，按钮随后去掉。编号用 `BotText.Code` 包起来，点一下就能复制；用户填的文字用 `BotText.Escape`，里面的 `*`、`_` 才不会变成格式。返回失败时数据回滚，原因只弹给点的人看，按钮还能再点。

整段都能照抄的例子是登录封禁告警 `LoginBanAlert.cs`：有地址因为多次登录失败被封，群里收到消息，点「解除封禁」就放行。

::: warning 谁点得动
动作按钮只有该机器人的管理员点得动，每条消息只受理一次。这里不走后台的权限码，管理员名单就是权限，只填可信的人。
:::

## 让每个群用自己的语言

同一个编码可以按语言各建一份模板。发的时候先用群里选过的语言，没选过用机器人的「缺省语言」。后台没有这种语言的，用随程序发布的那份；自己在后台建的编码没有随程序发布的，就用简体中文那份。

群里换语言发 `/language`，会列出可选语言的按钮，也可以直接写 `/language en`。群里只有管理员能用，选好后按钮就去掉。

## 加一个自己的命令

内置命令有 `/start`、`/help`、`/myid`、`/bind`、`/language`，它们的回复在「消息中心 › 消息模板」里能改（见下一节）。要加 `/stock A001` 这样查库存的，写一个处理器：

```csharp [Bots/StockCommand.cs]
public sealed class StockCommand(StockQueries stock) : ITelegramCommandHandler
{
    public TelegramCommand Command { get; } = new("/stock", MyPackageMessages.StockCommand, AdminOnly: true);

    public async Task HandleAsync(TelegramContext context, IReadOnlyList<string> arguments)
    {
        var found = await stock.FindAsync(arguments, context.CancellationToken).ConfigureAwait(false);
        await context.ReplyTemplateAsync(MyPackageBotTemplates.Stock, ("sku", found.Sku), ("quantity", found.Quantity)).ConfigureAwait(false);
    }
}
```

```csharp
context.Services.AddScoped<ITelegramCommandHandler, StockCommand>();
```

这几个类型在 `XiHan.BasicApp.Notification` 里，业务包要引用它。私聊机器人不需要登录，任何人都能发命令，涉及内部数据的一律写 `AdminOnly: true`。

登记后，编辑机器人时的「命令白名单」里就能选到它。白名单不选即不限，已经选过几个的，要把新命令也选上才能用。

群里的命令默认不理。自己人的群，把 ChatId 加进机器人的「群组白名单」；客户的群，用下面的群绑定。

## 回复写成模板

回复的文字不写在代码里，写成模板文件，随程序一起发布，运营还能在后台改。

第一步，在包里建 `Localization/BotTemplates` 目录，10 种语言各一个文件，如 `zh-CN.md`。每份模板以独占一行的编码开头：

```md
<!-- bot-mypackage-stock -->
货号：`{{ sku }}`
库存：{{ quantity }}
```

第二步，在 `.csproj` 里嵌入这些文件：

```xml
<EmbeddedResource Include="Localization/BotTemplates/*.md" LogicalName="BotTemplates/%(Filename)%(Extension)" />
```

第三步，写下每份模板的编码、名称和能用的变量，在 `Configure` 里登记：

```csharp [MyPackageBotTemplates.cs]
public static class MyPackageBotTemplates
{
    public const string Stock = "bot-mypackage-stock";

    public static BotTemplateCatalog Catalog { get; } = BotTemplateCatalog.FromEmbeddedResources(
        1000,
        typeof(MyPackageBotTemplates),
        new BotTemplateDefinition(Stock, "库存查询", new BotTemplateVariable("sku", "货号"), new BotTemplateVariable("quantity", "库存数量")));
}
```

```csharp
context.Services.AddBotTemplates(MyPackageBotTemplates.Catalog);
```

`1000` 是这组模板在后台列表里从几号排起。少写一种语言、漏写一份、语法写错，启动时就报错。

模板是 Scriban 语法，支持 `if`、`for`，写法照着自带的 `Notification/Localization/BotTemplates/zh-CN.md`：

- 变量的值按字面显示，用户写的 `*`、`_` 不会变成格式。要点一下就能复制的，在模板里用反引号包住变量。
- 值本身就是写好的 Markdown，用 `new BotMarkup(text)` 传。
- 列表传字典的集合，每一项用 `MessageArguments.Of` 建；登记时把字段写进 `BotTemplateVariable` 的第三个参数。
- 没有值的传 `null` 或空串，模板里用 `{{ if name }}` 判断。

跑一遍种子，10 种语言各一份就出现在「消息中心 › 消息模板」里，说明列写着能用的变量，页面上能按语言筛选。运营改过的，以后升级不会覆盖；没改过的跟着新版本走。停用、删掉或写坏了，机器人改用程序自带的那份，不会没有回复。

租户建同编码的，只对绑定到这个租户的群生效。

后台作业里没有 `context`，注入 `BotTemplates`，用它的 `RenderAsync` 渲染，发出时把解析模式写成 `TelegramNotifier.Markdown`。按钮、弹窗和命令菜单里的说明不能带格式，仍写在[多语言文件](/basics/i18n)里。

## 认出这是哪个客户的群

客户在自己的群里发 `/order` 查订单，机器人得知道这是哪个客户，才能只查他的数据。这种命令不写 `AdminOnly`，否则客户用不了。

1. 在「集成中心 › 推送服务 › Telegram 群绑定」点「生成绑定码」，选机器人和客户。
2. 把机器人拉进群，在群里发 `/bind 绑定码`。
3. 回到页面点「确认绑定」，几秒内群里会收到「绑定成功」。以后在这里解绑，群里也会收到通知。

之后在命令里从 `context.Binding` 取：`OwnerTenantId` 是哪个租户，`OwnerKind` 和 `OwnerKey` 是哪个客户。没绑定的群它是空的。

能选的客户缺省是外部主体（供应商、经销商等）。想绑定自己的业务对象，如项目，就实现 `ITelegramBindingOwner`，用 `AddTelegramBindingOwner` 登记。

## 替一个群去另一个群问

两个群里各有一个别人的机器人，要让 A 群的能问到 B 群的：把自己的机器人拉进两个群，配一条中转规则。它把 A 群里指定的人或机器人说的话转到 B 群，等到回复，再引用原消息带回 A 群。不用写代码。

1. 在 @BotFather 里给自己的机器人打开 Bot-to-Bot Communication Mode，再把它设为两个群的管理员。别人的机器人不用改设置。
2. 打开「集成中心 › 推送服务 › Telegram 中转」，新增一条规则：选机器人，填两个群的 ChatId、A 群听谁的、B 群等谁回。
3. 填「发过去的写法」。多数机器人只认叫到自己的命令，写成 `/check@a3_bot {{text}}` 这样；语法与消息模板相同，还能用 `name`（发的人的名称）和 `username`（用户名）。

保存后立即生效。规则里的群不用再写进机器人的「群组白名单」，在里面也只做中转。

- 对方引用着回，就按引用对回原来那条，同时问几条也不会串；连回几条就带回几条，之后改了回复，A 群里的也跟着改。
- 对方回复时不引用的，打开「没引用也算」：算给最近一条还没等到回复的，同时问几条时可能对错。
- 「只转哪些」填关键词或正则，匹配到的才转；不填就全转。
- 超过「等待时间」的回复不再带回；打开「没等到时提示」，会在 A 群里引用原消息说一句。提示的文字是模板 `bot-relay-timeout`，在「消息中心 › 消息模板」里能改。
- 图片和文件一样能转。两边看到的都是自己机器人发的，不显示「转发自」。

::: warning 对方不一定回
规则都对、B 群里也看得到转过去的消息，对方却不回，多半是那个机器人的程序不理别的机器人，只能请它的主人放行。先在 B 群用自己的机器人发一条试试。

转过去的内容，B 群的人和那个机器人的主人都看得到，反过来也一样，先确认两边都同意。
:::

为了不让两边的机器人互相触发、停不下来：别的机器人发来的消息只进中转，不会执行命令，也不会得到兜底回复；每条规则每分钟至多转 10 条，多出来的不转；几条规则首尾相接成环的，保存时就会报错。

## 相关

- [消息通知](/advanced/notification)：站内信、邮件、短信，模板语法也在那里
- [Webhook](/advanced/webhook)：把事件推给别的系统，而不是发给人看
- [AI 助手与知识库](/mastery/ai)：群内中英互译要先配好模型
