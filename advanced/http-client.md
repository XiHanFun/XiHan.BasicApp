来源：https://basicapp.docs.xihanfun.com/advanced/http-client

# 调用外部接口

业务里要查快递、推 ERP、调支付，都是后端向别人的地址发一次 HTTP 请求。这篇讲客户端怎么登记、失败怎么返回，以及「浏览器能打开，后端却连不上」是怎么回事。

仓库里最简单的例子是 `backend/src/XiHan.BasicApp.Maintenance/Jobs/HttpCallJob.cs`，登记在同包的 `MaintenanceFeature.cs`，可以对照着抄。

## 登记一个客户端

不要自己 `new HttpClient()`。在 `<包>Feature.Configure` 里按名字登记，一个对接方一个名字：

```csharp [MyPackageFeature.cs]
context.Services.AddHttpClient(ExpressClient.Name, static client => client.Timeout = TimeSpan.FromSeconds(15))
    .UseSocketsHttpHandler(static (handler, services) => services.GetRequiredService<OutboundAddressPolicy>().Apply(handler))
    .AddOutboundCallLog();
context.Services.AddScoped<ExpressClient>();
```

三样都要写：

- `Timeout`：不写是 100 秒，对方卡住时页面会跟着转一分多钟。
- `OutboundAddressPolicy`：不许连内网地址，防止有人借你的服务器探测内部服务。
- `AddOutboundCallLog`：把每次调用记进「出站调用日志」。

## 发请求，把失败返回出去

写一个类包住这个对接方。连不上、超时、对方报错都转成 `Error.Unavailable`，不要让异常直接抛出去，否则用户只看到一句 500：

```csharp [Infrastructure/ExpressClient.cs]
public sealed record ExpressTrack(string Number, string Status);

public sealed class ExpressClient(IHttpClientFactory clients, MyPackageOptions options)
{
    // 与登记时是同一个名字
    public const string Name = "XiHan.BasicApp.MyPackage.Express";

    public async Task<Result<ExpressTrack>> TrackAsync(string number, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{options.ExpressUrl}/tracks/{Uri.EscapeDataString(number)}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ExpressKey);
        try
        {
            using var response = await clients.CreateClient(Name).SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                // 对方回了 4xx、5xx：带上状态码，方便判断是谁的问题
                return Error.Unavailable(MyPackageErrors.ExpressFailed, MyPackageMessages.ExpressFailed, MessageArguments.Of(("status", (int)response.StatusCode)));
            }

            var track = await response.Content.ReadFromJsonAsync(MyPackageJsonContext.Default.ExpressTrack, cancellationToken).ConfigureAwait(false);
            return track is null ? Unreachable() : track;
        }
        // 用户没有取消却中断了，就是等过了 Timeout
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unreachable();
        }
        // 连不上、被出站策略拦下，或回的不是 JSON
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            return Unreachable();
        }
    }

    private static Error Unreachable() => Error.Unavailable(MyPackageErrors.ExpressUnreachable, MyPackageMessages.ExpressUnreachable);
}
```

`ExpressTrack` 要在包的 JSON 上下文里加一行 `[JsonSerializable(typeof(ExpressTrack))]`，漏了编译不过；公开的类型和成员也要补 XML 注释，否则报 `CS1591`。两个错误码和文案怎么加，见[错误处理](/basics/error)。

操作里注入 `ExpressClient`，失败原样返回，页面收到 503 和你写的文案。具体原因不必放进文案，到日志里看。

## 在哪一步调，失败了怎么重试

- **查询类**（查快递、查汇率）：在操作里直接调。
- **会改对方数据的**（下单、扣款、推 ERP）：先保存自己的数据，再[发一个事件](/advanced/events)，由处理器去调。失败会自动再投，默认一共 3 次。
- **定时同步的**：写成[定时任务](/advanced/scheduling)，用 `Retry` 设隔多久再试。

不要在请求里写循环重试，用户一直在等，数据库连接也一直占着。

::: warning 超时不等于对方没收到
重试前先确认对方支持幂等：每次带上同一个业务单号或幂等键，让对方认出是同一笔，否则可能下两次单。
:::

## 浏览器能打开，后端却连不上

地址是内网的，被 `OutboundAddressPolicy` 拦下了。后端日志里有一条警告：

```text
The outbound address policy denied the connection to 'erp.corp.local:8080', which resolved to 10.1.3.20.
```

在 `appsettings.json` 里放行，改完重启：

```json [appsettings.json]
{
  "XiHan": {
    "Security": {
      "Outbound": {
        "AllowedHosts": ["erp.corp.local"],
        "AllowedNetworks": ["10.1.0.0/16"]
      }
    }
  }
}
```

- `AllowedHosts` 写主机名，不带 `http://` 和端口，也不支持通配符；`AllowedNetworks` 写网段。两个写一个就够，写错格式后端会启动失败，并指出是哪一项。
- `AllowPrivateNetwork` 放行全部内网，除非确实需要，否则不要开。
- 开发环境已经开了 `AllowLoopback`，本机的 `localhost` 能调通；到正式环境它是关着的，对接方就部署在同一台机器上时要自己放行。
- 登记了策略的客户端不走系统代理。服务器只能经代理上外网时，会连不上。

## 密钥放哪

| 谁来改 | 放哪里 |
| --- | --- |
| 部署时定好，很少变 | 配置，正式环境用环境变量，如 `BasicApp__MyPackage__ExpressKey`，写法见[配置](/basics/configuration) |
| 管理员在页面上改，或每个租户不同 | [系统参数](/advanced/settings)，登记时写 `IsEncrypted: true`，存库是密文，读出来已解密 |
| 存在自己的业务表里 | 注入 `ISecretProtector`，存之前 `Protect`，用之前 `TryUnprotect` |

不要写进代码，也不要拼在网址的查询串里。

## 看发了什么、对方回了什么

打开「平台管理 › 系统日志 › 出站调用日志」，每次调用一行：地址、状态码、耗时、请求正文、响应正文；没连上的，原因在「异常」列。名字里带密码、密钥、令牌、签名的字段会打码，正文只留前 4096 个字符。

想按订单号查，发请求前加一行，这次调用的「业务键」就是它：

```csharp
Activity.Current?.SetBaggage(OutboundCalls.BusinessKeyBaggage, order.Number);
```

::: tip 日志里一条都没有
先核对 `CreateClient` 的名字和登记的是否一样。名字对不上不会报错，只会拿到一个缺省客户端：没有日志、没有出站限制，超时也回到 100 秒。
:::

轮询这类每隔几秒就调一次的，不要登记 `AddOutboundCallLog`，会把日志刷满。

## 相关

- [Webhook](/advanced/webhook)：反过来，让对方在事情发生时来通知你
- [事务与并发](/basics/transaction)：为什么先提交再调外部接口
