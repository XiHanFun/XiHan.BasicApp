来源：https://basicapp.docs.xihanfun.com/advanced/authentication

# 登录与会话

这篇讲写业务时怎么拿到当前用户，以及怎么改登录有效期、接上公司的企业微信或钉钉、打开**通行密钥**（用指纹、面容或设备密码登录，不用输密码）。登录方式都是开关和配置，不用改代码。

## 在操作里取当前用户和租户

身份只从调用上下文取，不要让前端把用户 ID 传上来：

```csharp
var security = context.GetSecurity();

// 当前用户 ID；主体不是用户账号时（如插件）解析不成 Guid
if (!Guid.TryParse(security.Principal.Id, out var userId))
{
    return Error.Denied(MyErrors.UserOnly, MyMessages.UserOnly);
}

// 当前租户 ID，平台一侧是 null
var tenantId = security.Tenant?.Id;

// 要姓名、邮箱时注入 IUserDirectory；多个人一次传进去，别在循环里逐个查
var found = await users.FindAsync([userId], context.CancellationToken).ConfigureAwait(false);
var displayName = found.GetValueOrDefault(userId)?.DisplayName;
```

保存实体时，创建人、修改人和租户会自动填，不用拿这几行去赋值。

前端用 `useUserStore`（从 `~/stores` 导入）：`userInfo` 里有 `basicId`、`nickName`、`tenantId`，`isPlatform` 表示现在是不是在平台一侧。

写了 `Permission` 的操作，进到代码里时一定已经登录。只要求登录、不要求权限的，改写 `Policy = Policies.Authenticated`，见[操作](/basics/operation)。

## 把登录有效期改长

改 `BasicApp:Auth` 的后两项，重启后端。已经登录的人不受打扰，下次续签时按新值算：

```json [appsettings.json]
"BasicApp": {
  "Auth": {
    "AccessTokenMinutes": 120, // 访问令牌，过期后前端自动换新，用户没有感觉
    "RefreshTokenDays": 7,     // 多久不用要重新登录，每次续签顺延
    "SessionMaxDays": 30       // 从登录算起的上限，天天用也要重新登录
  }
}
```

想让人「30 天不用重新登录」，要把 `RefreshTokenDays` 改成 `30`，只改 `AccessTokenMinutes` 没有用。`SessionMaxDays` 也要够长，两个时间哪个先到就按哪个。

<ConceptTokenSessionDiagram />

令牌本身撤不回来，能撤回的是会话：每次调用都会核对会话，所以注销、改密、强制下线之后，手里的令牌马上失效，别的实例最迟 30 秒。把有效期改长，不影响随时把人请下线。

## 选择登录方式

在「平台管理 › 系统设置 › 参数配置」改 `identity.login-methods`，列出要开的方式，缺省只有密码。保存后刷新登录页，就能看到新的入口：

```json
["password", "email", "phone", "passkey"]
```

- `email`、`phone` 要先配好邮件、短信通道，见[消息通知](/advanced/notification)。手机号要用户先在个人中心验证过。
- `passkey` 要先配好域名，见下文。

要让外人自己注册，把 `BasicApp:Auth:SelfRegistrationEnabled` 改成 `true` 并重启。注册出来的是平台账号，没有任何角色，要由管理员分配角色才看得到功能。

## 接上企业微信或钉钉登录

以企业微信为例，其他平台只是名字和要填的项不同：

1. 在企业微信后台建一个自建应用，记下 corpid、应用 secret 和 AgentId，并登记回调地址 `https://<后端地址>/api/oauth/wecom/callback`。别的平台把 `wecom` 换成它的 `Name`；后台只让填域名的，填后端的域名。
2. 在宿主配置里加一项。密钥不要提交，写法见[配置](/basics/configuration)：

```json [appsettings.json]
"OAuth": {
  "Enabled": true,
  "FrontendCallbackUrl": "/#/auth/oauth-callback",
  "Providers": [
    { "Name": "wecom", "ClientId": "<corpid>", "ClientSecret": "<应用 secret>", "AgentId": "<AgentId>", "DisplayName": "企业微信" }
  ]
}
```

3. 重启后端，刷新登录页，下方多出「企业微信」按钮。没出现，多半是 `Name` 拼错或 `ClientId` 没填，这样的项会被跳过，不报错。
4. 每个人先用密码登录一次，在「个人中心 › 账号绑定」绑定，之后就能扫码进来。

第三方登录**不会自动建账号**，没绑定就扫码会得到 `IDENTITY_DENIED_015`。扫完码提示「未能从第三方取得账号信息」，多半是密钥填错，或服务器访问不了对方的接口。

`Name` 可以是 `wecom`、`dingtalk`（钉钉）、`lark`（飞书）、`wechat`（微信）、`qq`、`github`、`gitee`、`gitlab`、`google`、`microsoft`，每家要填什么，`appsettings.json` 的注释里各有一行样子。本机调试时回调地址是 `http://localhost:9100/api/oauth/<Name>/callback`。

## 打开通行密钥

通行密钥绑定域名，要写明前端的地址：

```json [appsettings.json]
"XiHan": {
  "Security": {
    "WebAuthn": {
      "RelyingPartyId": "admin.example.com",
      "Origins": [ "https://admin.example.com" ]
    }
  }
}
```

`Origins` 除 `localhost` 外必须是 https。`RelyingPartyId` 上线后不要换，换了以后已登记的都用不了。开发环境已经配好 `localhost:9100`，直接能试。

用户在「个人中心 › 安全设置 › 通行密钥」添加。用它登录不再要求第二步验证，因为设备已经验过人。

## 登录不上，按错误码查

<AuthLoginGatesDiagram />

| 错误码 | 原因和处理 |
| --- | --- |
| `IDENTITY_DENIED_003` | 用户名、密码不对，或租户填错：平台账号留空，租户账号填租户 ID |
| `IDENTITY_DENIED_004` | 账号被锁定。密码连错 5 次锁 15 分钟，怎么解见[账号安全](/advanced/account-security) |
| `IDENTITY_DENIED_018` | 账号被停用，在用户管理里启用 |
| `IDENTITY_DENIED_005` | 租户不存在或已停用 |
| `IDENTITY_DENIED_019` | 租户已到期，由平台在租户列表里续期 |
| `IDENTITY_DENIED_016` | 这种登录方式没打开 |
| `IDENTITY_DENIED_030` | 当前 IP 不在这个账号的登录白名单里 |
| `IDENTITY_UNAVAILABLE_001` | 一分钟内失败太多次，按提示的秒数等 |
| `IDENTITY_DENIED_001` | 登录后又被退回登录页：会话到期，或被人下线 |

次数和时长在 `BasicApp:Auth` 里改，如 `MaxFailedAccessAttempts`、`LockoutMinutes`。

## 以某个用户的身份排查问题

用户说「我这里看不到按钮」时，在用户管理里点「更多 › 模仿登录」，就能看到他看到的界面。缺省 30 分钟后自动结束，时长在参数 `identity.impersonation` 里改。

模仿期间，`Principal.Id` 是被模仿的人，审计日志两个人都记。重置密码、改授权这类操作一律被拒。

## 踢人下线，限制只在一处登录

「平台管理 › 系统监控 › 在线用户」列出全部会话，点「强制下线」立即失效，对方的页面会回到登录页。

限制只在一处登录，有两种范围：

- **某个人**：在用户管理的编辑表单里关掉「允许多端登录」，这个人新登录就会挤掉旧的。允许几台，填「最大登录设备数」。
- **所有人**：把系统参数 `identity.single-device` 改成 `true`，在「平台管理 › 系统设置 › 参数配置」里改，不用重启。个人的这两项设置会保留，但不起作用，改回 `false` 后恢复。

两种都从下一次登录起生效，已经登录着的不会马上下线，急的话去「在线用户」里强制下线。电脑和手机、两个不同的浏览器各算一处；几个人共用一个账号的会互相挤掉，先给每人单独开账号。

## 相关

- [账号安全](/advanced/account-security)：密码规则、双因素、二次验证与锁屏。
- [多租户](/advanced/multi-tenancy)：平台账号和租户账号怎么分，怎样切换租户。
