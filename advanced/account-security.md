来源：https://basicapp.docs.xihanfun.com/advanced/account-security

# 账号安全

密码会泄露，电脑会忘了锁。系统内置**双因素**登录、敏感操作二次验证、服务端锁屏和登录 IP 白名单。写业务时通常只要做一件事：给删除、重置这类危险操作加上二次验证。

## 给危险操作加二次验证

在操作上写 `StepUpMaxAge`，意思是「最近 5 分钟内验证过身份才能做」：

```csharp [Operations/Orders/DeleteOrders.cs]
[Operation(Id, Expose = Expose.Http, Permission = MyPermissions.OrdersDelete, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class DeleteOrders(IRepository<Order, Guid> orders) : IOperation<OrderIdsRequest, BatchResult>
{
    public const string Id = "orders.delete";
    // …
}
```

前端什么都不用写。登录超过 5 分钟后点删除，会弹出「验证身份」对话框，验证完自动重发刚才的请求。现成的例子是 `XiHan.BasicApp.Tenancy` 包里的 `DeleteTenants.cs`。

::: tip 加了却不弹
刚登录也算刚验证过，5 分钟内不会弹。想马上看到效果，在「平台管理 › 系统权限 › 二次验证规则」里给这个操作设一个更短的时间，最短 30 秒。这个页面也能给没写 `StepUpMaxAge` 的操作加要求，但只能更严，不能放宽代码里的。
:::

开了双因素的账号用它开着的方式验证；没开的用登录密码，或已验证的邮箱、手机号。连错 5 次，这次登录会被吊销。

两个错误码会在接口里看到：

| 错误码 | 含义 |
| --- | --- |
| `SECURITY_DENIED_007` | 要再验证一次身份，状态码 401。自己写客户端时要处理它 |
| `SECURITY_DENIED_008` | 正在模仿别人，不能做这种操作，要由本人登录后做 |

## 改密码规则

在「平台管理 › 系统设置 › 参数配置」改 `identity.password`，下面是缺省值：

```json
{
  "forceChange": false,
  "minLength": 8,
  "requireLetter": true,
  "requireDigit": true,
  "requireUppercase": false,
  "requireLowercase": false,
  "requireSymbol": false,
  "historyDepth": 3,
  "expiryDays": 0
}
```

| 键 | 含义 |
| --- | --- |
| `forceChange` | 密码由别人设置的账号（新建、重置、初始管理员），登录后必须先改密码 |
| `minLength` | 最短长度，6 到 128 |
| `historyDepth` | 不能和最近几次的密码相同，`0` 不检查 |
| `expiryDays` | 多少天后必须换，`0` 不过期 |

保存后，下一次设密码就按新规则查：不符合报 `IDENTITY_VALIDATION_003`，和用过的相同报 `IDENTITY_VALIDATION_004`。已经在用的密码不受影响。全平台共用一份，租户不能单独设。

自己写建账号的功能时，不要直接写密码散列。用 `UserAccountService`，它会检查规则、记历史、让旧会话失效：

```csharp
var found = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
if (!found.TryGetValue(out var security))
{
    return found.Error!;
}

// mustChange: true 表示密码不是本人设的，配合 forceChange 使用
var set = await accounts.SetPasswordAsync(security, password, mustChange: true, context).ConfigureAwait(false);
if (set.IsFailure)
{
    return set.Error!; // 不符合密码规则时，这里带着具体原因
}
```

## 密码忘了、账号锁了、手机丢了

| 情况 | 怎么办 |
| --- | --- |
| 忘记密码 | 登录页点「忘记密码」，用邮箱收验证码重设；没填邮箱就由管理员点「更多 › 重置密码」 |
| 密码连错 5 次被锁 | 等 15 分钟自动解开。等不及就重置密码，锁会一起解开；「解锁」按钮管不了这种 |
| 被管理员锁定 | 只能由管理员点「更多 › 解锁」 |
| 手机丢了，过不了双因素 | 用恢复码登录；没有恢复码由管理员点「更多 › 重置双因素」 |

「更多」在用户管理每一行的右侧。「忘记密码」要先配好邮件通道，见[消息通知](/advanced/notification)。

## 打开双因素登录

用户自己在「个人中心 › 安全设置 › 两步验证」开启，可以同时开几种：认证器 App、邮箱验证码、短信验证码。开启后记得生成一组恢复码，每个只能用一次。

要强制开启，有两种范围：

- **部分人**：编辑角色，勾上「要求开启双因素」。持有这个角色的人登录后要先开好才能继续。
- **所有人**：改系统参数 `identity.two-factor`。

```json
{ "requiredForAll": true, "rememberDeviceDays": 30 }
```

`rememberDeviceDays` 是登录第二步勾选「记住这台设备」后免验证的天数，写 `0` 就不提供这个选项。改密码或开关双因素后，记住的设备全部作废。

## 锁屏

用户点右上角头像菜单里的「锁屏」，设一个只在这次有效的锁屏密码。

锁屏由服务端执行：锁着的时候，这个会话除了解锁和注销，调什么接口都返回 `IDENTITY_DENIED_002`，绕过页面直接调接口也不行。强制改密、强制开双因素用的是同一套机制，所以看到这个错误码，先看对方是不是还没改密码。

## 限制从哪些地址登录

给单个账号设名单：管理员在用户管理的编辑表单里填「登录 IP 白名单」，用户自己在「个人中心 › 安全设置」里填。每行一个 IP 或网段，如 `10.0.0.0/8`，留空不限。

- 保存后立即生效，不在名单里的会话马上下线，再登录报 `IDENTITY_DENIED_030`。
- 用户给自己设时，名单必须包含当前的地址，避免把自己锁在外面。
- 名单写对了却全被拒，多半是前面有反向代理，后端拿到的是代理的 IP，见 [Nginx 与 HTTPS](/engineering/nginx)。
- 真的都进不去了，把 `BasicApp:Auth:LoginIpAllowListEnabled` 改成 `false` 重启，名单会保留。

要让一批人只能在公司网络里用，不用逐个填，用[访问策略](/advanced/access-policy)。

## 出事时提醒本人

账号被锁定、在新设备或异地登录、双因素被关掉、密码被重置时，系统会给本人发站内信，高危的同时发邮件。开关和频率在系统参数 `identity.security-alerts` 里改：

```json
{ "email": true, "cooldownMinutes": 15, "twoFactorFailureThreshold": 3 }
```

`cooldownMinutes` 是同一类提醒的最短间隔，避免有人反复试密码时刷屏；`twoFactorFailureThreshold` 是第二步连错几次就提醒。

## 相关

- [登录与会话](/advanced/authentication)：登录有效期、登录方式与模仿登录。
- [安全加固](/engineering/security)：上线前要改的密钥、验证码与限流设置。
