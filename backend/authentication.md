来源：https://basicapp.docs.xihanfun.com/backend/authentication

# 统一认证

本页说明账号模型、令牌与会话、登录方式、锁屏与模仿登录，适用于后端开发者与接口对接方。

分工：框架只校验令牌（`Security.Jwt`，HS256）与判定策略；签发、刷新、会话、双因素、第三方登录、模仿与锁屏都是 Identity 包的操作与中间件。认证相关的配置都在 `BasicApp:Auth`，见[配置参考](../configuration)。

## 账号模型

账号是平台库实体 `SysUser`，不实现 `IMultiTenant`，以 `HomeTenantId` 记注册地租户（平台账号为 `platform`）。同一个登录名可以在不同租户各有一个账号；登录时填的 `tenant` 即注册地租户 ID，平台账号不填。账号还可以是别的租户的成员（`SysTenantMember`，含运维支持成员），登录后经切换租户进入。

| 状态 | 含义 |
| --- | --- |
| `Active` | 正常 |
| `Locked` | 管理员锁定（`users.lock`），由 `users.unlock` 解除；登录返回 `IDENTITY_DENIED_004` |
| `Disabled` | 管理员停用或本人停用，所有登录方式返回 `IDENTITY_DENIED_018` |

连续登录失败另有锁定期（`SysUserSecurity.LockoutEndAt`），不改账号状态，到期自动解除，期间登录返回 `IDENTITY_DENIED_004` 并带剩余秒数。

**系统内置账号**（`isSystemAccount`）：初始超级管理员与租户开通时的管理员。不能被停用、删除、锁定或由管理员重置密码，管理员也不能改它的邮箱与手机号；本人不能改用户名或关闭账号。一律返回 `IDENTITY_CONFLICT_014`。

**本人关闭账号**：`profile.deactivate-account`（停用，管理员可以重新启用）与 `profile.delete-account`（注销，账号软删除）。都要当前密码，模仿会话不能做，租户所有者要先转移所有权（`IDENTITY_CONFLICT_011`），成功后吊销本人全部会话。

**密码**：PBKDF2-SHA256 散列；规则见[密码策略](#密码策略)。

### 外部账号与外部主体

外部主体（`SysExternalParty`）是一个外部组织：客户、合作方、供应商等，类别由业务包登记。主体按侧分属平台或租户，编码本侧唯一。账号经 `SysUser.ExternalPartyId` 挂进来，有值即外部账号：其中一个是主账号（主体的 `MasterUserId`），其余是子账号。外部账号和员工走同一个登录入口，首页与菜单按类别区分。

**登记类别。** 业务包在 Feature 里登记，首页可选：

```csharp
context.Services.AddExternalCategory(new ExternalCategory("partner", "crm.partner.label", HomePath: "/crm/partner-home"));
```

**权限。** 权限码在 `<包>Permissions.All` 里标 `external: true` 才对外开放。

- 外部账号只能持有对外开放的码：直接授予不对外开放的码逐项被拒（`ACCESS_VALIDATION_064`）；委托给外部账号时，委托的码不对外开放、或委托的角色（连同它的上级）授予了不对外开放的码，新建即拒绝（`ACCESS_VALIDATION_065`，提示带个数并列出被拒的码，过多时只列前 10 个）；经角色等别的途径拿到的，判定与 `auth.permissions` 时一律去掉，写入时的拒绝之外这一道照旧兜底。
- 子账号再以主账号此刻持有的为上限（按指派判定）：主账号持有的随时会变，只在判定时收窄，写入时不核对。
- 管理类包（Identity、Tenancy、Organization、Access、Settings、Auditing、Maintenance、Plugins、CodeGeneration）的码不能对外开放，架构测试守护。

**登录与会话。**

- 外部账号只能登录所属主体的那一侧（`IDENTITY_DENIED_028`）。
- 主体停用（`IDENTITY_DENIED_026`）、或子账号的主账号停用（`IDENTITY_DENIED_027`），都不能登录与续期；已有会话在会话缓存到期后的下一次请求失效。
- 令牌带 `account_kind=external` 与 `external_party`。挂入或移出账号会吊销它的会话，重新登录后才换种类。

**首页与数据范围。**

- `auth.permissions` 的 `homePath` 是所属主体类别登记的首页，前端登录后与访问根路径时先去这里。
- 外部主体是数据范围维度 `identity.external-party`（键是主体主键）。业务包把实体上「所属外部主体」那一列登记到这个维度，外部账号就只看得到自己主体的行；员工默认不受限，可以给角色或用户挑几个主体（见[数据权限](./data-permission#业务维度)）。
- 外部主体也是 Telegram 群绑定的主体类型（同一编码）：给主体绑定的群里，命令处理器拿到的就是这个主体。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `external-parties.list` / `get` / `categories` | `identity.external-parties.read` | 列表带主账号与账号数；详情带账号，主账号在前 |
| `external-parties.create` | `identity.external-parties.create` | 类别必须登记过（`IDENTITY_VALIDATION_030`），编码重复为 `IDENTITY_CONFLICT_020` |
| `external-parties.update` / `set-status` | `identity.external-parties.update` | 编码不能改；启停批量 |
| `external-parties.attach-accounts` / `detach-accounts` / `set-master` | `identity.external-parties.update` | 只能挂本侧注册的、不是系统账号、也没挂在别处的用户（`IDENTITY_VALIDATION_031`）；没有主账号时第一个挂入的成为主账号 |
| `external-parties.delete` | `identity.external-parties.delete` | 还挂着账号的不能删（`IDENTITY_CONFLICT_021`） |

页面 `identity.external-parties`（系统权限目录下）：列表、新建与修改、启停、删除，「账号」抽屉里挂入、移出与指定主账号。账号先在用户管理里建好。

## 令牌与会话

| 项 | 说明 |
| --- | --- |
| 访问令牌 | HS256 JWT，缺省 120 分钟（`AccessTokenMinutes`）；声明 `sub` 用户 ID、`tenant` 当前租户（平台没有）、`sid` 会话 ID、`role` 本会话激活的角色、模仿时 `act`；`auth_time` 是会话最近一次认证的时刻（登录或[二次验证](#二次验证)时写入，续签、切换租户与激活角色沿用，模仿会话没有） |
| 刷新令牌 | 32 字节随机数，库里只存 SHA-256 散列，缺省 7 天（`RefreshTokenDays`）；每次刷新轮换、旧的立即失效，并顺延会话有效期；模仿会话的到期时间不顺延 |
| 会话 | `SysUserSession` 一行一个，ID 即 `sid`；记下浏览器、操作系统、设备类型、IP、登录地点（IP 归属地）与客户端报的设备标识 |
| 会话门禁 | `SessionGateMiddleware` 在 Authenticate 阶段、框架 JWT 认证之后核对会话仍有效（结果缓存 `SessionCacheSeconds` 秒，缺省 30），已吊销、已过期、用户不正常或签发时的安全戳已换新即 `IDENTITY_DENIED_001`；不带 `sid` 的令牌不经门禁 |

吊销会话的场景：注销、改密、管理员重置密码、找回密码、本人开关双因素、管理员重置双因素、锁定或停用用户、删除用户、本人关闭账号、登录策略超限、强制下线、结束模仿、锁屏密码连错 5 次。吊销提交之后经 Realtime 推 `ForceLogout` 并断开这些会话的连接。

账号的安全戳在设密码、开关或重置双因素、本人停用账号时换新。会话签发时记下当时的戳，门禁与 `auth.refresh` 对不上即 `IDENTITY_DENIED_001`：与换新并发的登录开出的会话也用不了。换新的同时吊销本人的其余会话；本人改密、开关双因素时当前会话改记新戳，照常可用。

## 登录方式

开放哪些方式由系统参数 `identity.login-methods` 决定（方式名的 JSON 数组，如 `["password","passkey"]`，可写 `password`、`email`、`phone`、`passkey`，只认平台的）：缺省 `["password"]` 即只有密码登录，密码登录总是开着；不是字符串数组或有认不出的方式名即 `IDENTITY_VALIDATION_021`。`passkey` 还要宿主配了 `XiHan:Security:WebAuthn`，没配时列出也不算开放。`auth.login-config`（匿名 `GET`）把开放的方式、可用的第三方提供方、是否要图形验证码、是否开放注册与设新密码的规则返回给登录页。登录页取不到它时在表单上方常驻提示并可重试，取到之前「登录」不可点。

### 密码登录 `auth.login`

依次过三关：

1. 登录节流（`LoginThrottle`）：固定窗口只数失败，同一账号同一地址每个窗口 `LoginThrottleAccountLimit`（5）次、同一地址跨账号 `LoginThrottleIpLimit`（30）次，窗口 `LoginThrottleWindowSeconds`（60 秒）；超限 `IDENTITY_UNAVAILABLE_001` 并带 `retryAfter`。
2. 图形验证码（`CaptchaEnabled`，缺省开）：`auth.captcha` 发一张 4 位数字的 SVG（数字画成随机变形的路径、混着干扰曲线，SVG 里没有可直接读出的文本），共享缓存里只存散列，`CaptchaSeconds`（300 秒）内用一次即作废，错了是 `IDENTITY_VALIDATION_007`。
3. 账号与密码：租户账号先核对租户存在、启用且没到期；连续失败达到 `MaxFailedAccessAttempts`（5）次锁定 `LockoutMinutes`（15）分钟。用户名错还是密码错不区分，都是 `IDENTITY_DENIED_003`。同一账号的核对排队（分布式锁）：并发的尝试排不上即 `IDENTITY_UNAVAILABLE_001`、不核对密码，失败次数一次不少记，锁定才作数；两步验证的第二步同一把锁。

账号开了双因素即返回挑战（见[双因素](#双因素)）；否则先过登录守卫（Access 实现：访问策略的登录时机、登录失败自动封禁），再开会话、签令牌对。

### 密码策略

规则都在系统参数 `identity.password`（JSON，只认平台的：账号跨租户、登录在进入租户之前），没建参数即缺省值，参数配置页改了立即生效：

| 字段 | 缺省 | 含义 |
| --- | --- | --- |
| `minLength` | `8` | 最短长度，6 到 128 |
| `requireLetter` / `requireDigit` | `true` / `true` | 须含字母、数字 |
| `requireUppercase` / `requireLowercase` / `requireSymbol` | `false` | 须含大写字母、小写字母、字母与数字以外的字符 |
| `historyDepth` | `3` | 不得与最近几个用过的密码相同（连同当前密码）；0 不检查，最多 1000 |
| `expiryDays` | `0` | 密码有效天数，0 不过期，最多 3650；过期后凭密码登录要先改密，见下一节 |
| `forceChange` | `false` | 强制修改由他人设置的密码，见下一节 |

设密码的各个入口（创建用户、重置、导入、开通租户管理员、注册、找回、本人改密、种子）按同一份规则校验，不满足报 `IDENTITY_VALIDATION_003`（文案说明第一条不满足的规则）或 `IDENTITY_VALIDATION_004`（用过的密码）；请求只限 128 位上限，下限由 `minLength` 定。登录页配置 `auth.login-config` 带出 `passwordPolicy`（长度与须含的字符），注册、找回与改密的表单据此提示。

写错的值（字段类型不对、取值越界、不是 JSON 对象）经参数配置保存时即拒绝（`SETTINGS_VALIDATION_011` / `002`），不会挡住登录；库里的值被直接改坏时，设密码与凭密码登录都报 `IDENTITY_VALIDATION_025`，已登录的会话不受影响。

### 强制修改由他人设置的密码与过期的密码

密码由管理员创建或重置、由平台开通、由种子写入的账号都记着「密码由他人设置」，本人改密或找回密码后清除。`identity.password` 的 `forceChange` 决定要不要逼；`expiryDays` 大于 0 时，最近一次设密码超过这么多天的账号同样要先改密：

| 状态 | 效果 |
| --- | --- |
| 关（缺省） | 只留着标记，直接放行 |
| 开 | 这些账号**凭密码登录**（含两步验证的第二步）时会话一开即锁定（令牌响应 `mustChangePassword` 为 `true`，锁定原因 `PasswordChangeRequired`），并发一条安全站内信提醒；打开之前已有的标记同样生效，已经在线的会话下次登录才受影响 |

密码过期的账号凭密码登录时同样锁定、原因同样是 `PasswordChangeRequired`，站内信说明是过期（标题「密码已过期」，正文带有效天数）；没有改密时间的按已过期算。改密之后重新计时；已经在线的会话不因到期被锁，下次凭密码登录才受影响。

锁定中除 `profile.change-password` 与 `auth.logout` 外都是 `IDENTITY_DENIED_002`（`auth.refresh` 照常可用，新令牌还锁着）；前端弹改密表单，改完当场解开。验证码登录、第三方登录、通行密钥登录与模仿打开的会话不走这一步。

### 验证码登录 `auth.send-login-code` → `auth.login-by-code`

方式要在 `identity.login-methods` 里开放。按邮箱（不分大小写）或已验证的手机号在登录租户里找账号；账号不存在、不唯一或停用时同样回答「已发送」，签发并计入限频，只是不发，不给探测账号的机会。

| 限制 | 配置键（缺省） |
| --- | --- |
| 码的有效期 | `VerificationCodeMinutes`（10 分钟） |
| 同一用途、同一目标两次发码的间隔 | `VerificationCodeIntervalSeconds`（60 秒） |
| 每个目标每个业务日（按业务时区 `settings.business-time-zone` 切，缺省 UTC） | `VerificationCodeDailyPerTarget`（10 次） |
| 每个客户端地址每个业务日 | `VerificationCodeDailyPerAddress`（50 次） |
| 输错即作废 | `VerificationCodeMaxFailures`（5 次），之后锁定 `VerificationCodeLockoutMinutes`（10 分钟） |

这组限制对找回密码、个人中心验证联系方式与双因素的邮件 / 短信码同样适用。码对、发码之后联系方式没变才认账号，再核对状态与锁定期；账号开了双因素照样要第二步。码连同错误次数加密后存在共享缓存里（数据保护密钥），缓存管理里 `identity:` 命名空间不回显值；同一个码的核对排队，并发的猜测不会少记次数。

### 第三方登录

GitHub、Gitee、Google、QQ、微信、企业微信、飞书、钉钉，配置在 `BasicApp:Auth:OAuth:Providers`，不分租户、不存库，启用且填了 `ClientId` 的才出现在登录页（见[配置参考](../configuration)）。

```text
浏览器 → GET /api/oauth/{provider}/challenge  → 提供方授权页
       ← GET /api/oauth/{provider}/callback   回调不发令牌，只发一次性票据（5 分钟），重定向到前端回调页
前端回调页 → POST /api/auth:external-login（票据 + 注册地）→ 令牌
```

- 两个端点是普通端点、不经内核管道；发起时生成随机 `state` 存进共享缓存，同时种一枚 HttpOnly Cookie，回调时两者都对上才认（Google 另用 PKCE）。
- 只认已绑定的账号，不自动建号：没绑定即 `IDENTITY_DENIED_015`。先用账号密码登录，到个人中心「第三方绑定」由本人领绑定意图（`profile.begin-external-bind`，10 分钟、用一次），回调之后再由本人确认（`profile.link-external`）；`profile.external-logins` 列出、`profile.unlink-external` 解绑。
- 第三方登录同样过租户、账号状态、锁定期、登录守卫与双因素。

### 通行密钥 `auth.begin-passkey-login` → `auth.login-by-passkey`

用指纹、面容或设备密码代替密码登录。选项生成与响应核对用框架的 `Security.WebAuthn`：宿主在 `XiHan:Security:WebAuthn` 配了依赖方 ID（前端页面所在的域名，本地开发用 `localhost`）与来源（前端页面的地址）才装，再在 `identity.login-methods` 列出 `passkey` 才开放；没配即 `IDENTITY_UNAVAILABLE_007`，没开放即 `IDENTITY_DENIED_016`。通行密钥绑定在依赖方 ID 上，换了域名已登记的全部失效。

```text
登录页 → POST /api/auth:begin-passkey-login           请求选项 + 一次性票据（不列允许的凭据，由认证器列出本站的通行密钥）
浏览器 navigator.credentials.get                     本人在设备上验证
登录页 → POST /api/auth:login-by-passkey（票据 + 断言）→ 令牌
```

- 不用填账号与注册地：按凭据 ID 找到登记的通行密钥，登录进它的注册地；没登记或已删除即 `IDENTITY_DENIED_022`。票据随选项的超时（缺省 300 秒）过期、只能用一次（`IDENTITY_VALIDATION_028`）。
- 框架核对来源、挑战、依赖方、用户在场与用户验证、签名、签名计数与凭据归属（断言必须带用户句柄，且等于这把凭据登记时的所属用户），失败是 `SECURITY_DENIED_005`（签名计数回退是 `SECURITY_DENIED_006`，可能是克隆的认证器），同时计入登录节流与登录守卫的认证失败。
- 同样过租户、账号状态、锁定期与登录守卫。认证器做了用户验证即顶替双因素；依赖方把 `UserVerification` 放宽到 `Preferred` 时，没做用户验证而账号开了双因素照样要第二步。
- 个人中心「安全设置」登记：`my-passkeys.begin-create` 先核对当前密码（错即 `IDENTITY_DENIED_003`），给创建选项与票据（列出已登记的凭据，同一认证器不重复登记）；浏览器创建之后 `my-passkeys.create` 连票据交回登记（票据只认发起的本人），成功后给本人发一条安全站内信。每人最多 10 个（`IDENTITY_CONFLICT_017`）。`my-passkeys.list` 列出、`my-passkeys.update` 改名、`my-passkeys.delete` 删除（删除后立即不能登录，设备上的那份要本人在设备上删）。登记、改名与删除模仿会话都不能做。
- 平台库只存公钥、签名计数、认证器型号与能否同步，不要求证明（`none`），私钥不离开认证器；用户句柄是用户 ID 的 16 个字节，不含个人信息。

### 双因素

方式有认证器（`Totp`）、邮箱（`Email`）与短信（`Phone`），另有一次性恢复码（`RecoveryCode`，只在第二步用）。启用双因素的账号在第一步只得到挑战：

```json
{ "token": null, "twoFactor": { "ticket": "…", "methods": ["Totp", "Email"], "method": null, "codeSent": false, "expiresAt": "…" } }
```

- `method` 只在恢复码之外唯一可用的方式是认证器时预先选定，否则为 `null`，由用户选；手里还有恢复码时 `methods` 末尾另有 `RecoveryCode`。
- `auth.send-two-factor-code` 凭票据把码发到账号已验证的邮箱或手机号（认证器不发码），`auth.verify-two-factor` 凭票据与码换令牌；第二步重新核对账号状态、锁定期与租户。
- 票据有效期 `TwoFactorTicketMinutes`（10 分钟，从签发起算、不顺延），输错 `TwoFactorTicketMaxFailures`（5）次即作废、须重新登录（`IDENTITY_DENIED_008`）；码错同时计入账号的失败计数与登录节流。认证器的码按时间步防重放。
- 验证码登录的第二步不能用同一种渠道（`IDENTITY_DENIED_017`）。

个人中心：`profile.setup-totp`（新密钥先加密暂存共享缓存 10 分钟）→ `profile.enable-two-factor`（用认证器的码确认才落库；邮箱与短信用 `profile.send-two-factor-code` 发的码确认）；`profile.disable-two-factor`（认证器要当前码，邮箱与短信要发到本人的码）。这几项模仿会话都不能做。

恢复码：开着双因素时 `profile.generate-recovery-codes` 一次生成 10 个（`XXXXX-XXXXX`，各用一次），明文只在响应里给一次，库里只存散列，重新生成即作废旧的一组；`profile.get` 给出剩余个数。登录第二步以 `RecoveryCode` 方式提交，不分大小写、不要连字符，用掉即删、随登录提交，登录日志的说明记为 `RecoveryCode`；输错与别的方式一样计数。关闭最后一种方式或管理员 `users.reset-two-factor`（不能重置自己）时恢复码一并作废。

### 强制双因素

系统参数 `identity.two-factor` 的 `requiredForAll` 要求所有账号开启，`requiredForExternal` 要求所有外部账号开启，`requiredCategories` 要求这些类别的外部主体下的账号开启；只对部分员工要求时在角色上勾「要求开启双因素」（`roles.create` / `roles.update` 的 `requireTwoFactor`，按登录进入那一侧生效的角色算）。被要求而还没开的账号，不论怎么登录（含切换租户进这一侧），会话一开即锁定（`IDENTITY_DENIED_002`，原因 `TwoFactorEnrollmentRequired`，令牌响应的 `twoFactorEnrollmentRequired` 为真）：只放行 `profile.get`、`profile.setup-totp`、`profile.send-two-factor-code`、`profile.enable-two-factor` 与注销，开启成功即解锁、同一枚令牌接着用；同时要先改密的先锁改密，改完再锁这一种。被要求时本人不能关掉最后一种方式（`IDENTITY_DENIED_023`）。模仿会话不锁。前端在锁屏层里引导开启（认证器扫码，或给已验证的邮箱、手机发码）。

## 刷新、注销、切换

| 操作 | 说明 |
| --- | --- |
| `auth.refresh` | 匿名，凭刷新令牌换新令牌对，刷新令牌轮换；会话已吊销或过期即 `IDENTITY_DENIED_001`，成员租户里的成员关系被移除或到期即 `IDENTITY_DENIED_006` |
| `auth.logout` | 吊销当前会话；模仿会话的发起人注销时一并吊销模仿会话 |
| `auth.switch-tenant` | 换到注册地租户、生效中的成员租户（含运维支持），平台账号还可回到平台：会话续用（同一 `sid`）、刷新令牌轮换、按新租户重算角色；先过目标一侧的登录守卫；模仿态不能切换 |
| `auth.activate-roles` / `auth.session-roles` | 换 / 查本会话激活的角色（动态职责分离，见[约束规则与审批](./approval)）；`auth.session-roles` 在 Access 包 |
| `auth.me` | 当前用户、租户（含显示名）、会话、角色与模仿发起人 |
| `auth.permissions` | Access 包：有效权限码、角色、按权限裁剪的菜单树与页面码 |

## 自助注册与找回密码

| 操作 | 说明 |
| --- | --- |
| `auth.register` | 匿名，注册平台账号：要在配置里打开（`SelfRegistrationEnabled`，缺省关，否则 `IDENTITY_DENIED_020`）；开了图形验证码时同样先过验证码；登录名在平台一侧唯一，邮箱不能与平台一侧的正常账号重复（`IDENTITY_CONFLICT_013`）；注册后立即可用、不带任何角色，配好邮件且有 `auth-welcome` 模板时发一封欢迎邮件 |
| `auth.request-password-reset` | 匿名，租户须存在、启用且没到期；按邮箱或已验证的手机号发验证码（验证类模板，标题「重置密码」）；账号不存在、不唯一也回答已发送，签发并计入限频，只是不发 |
| `auth.reset-password` | 匿名，凭验证码设新密码：密码先按策略校验（不合格不消费验证码），码对、联系方式没变、账号正常才认；设好后清掉登录失败锁定，并吊销这个账号的全部会话 |

`auth.login-config` 带 `registrationEnabled`，登录页据此决定出不出注册入口；注册页要先勾选同意隐私政策与服务条款才提交，两份文书按界面语言放在前端 `packages/views/_core/authentication/legal/<语言>/`，部署方改主体、联系方式或条款时直接改对应语言的 Markdown；找回密码入口总在。要进租户的人先注册平台账号，再由租户加为成员。找回密码发验证码、不发链接，不依赖前端地址配置；平台模板里的 `auth-password-reset`（链接式）目前没有用到。

## 锁屏

`auth.lock` 给当前会话记下锁屏密码的散列，之后这个会话除 `auth.unlock` 与 `auth.logout` 外都以 `IDENTITY_DENIED_002` 拒绝（`details.reason` 是 `ScreenLock`），只影响这一个端。解锁密码错一次是 `IDENTITY_DENIED_013`（带剩余次数），连错 5 次吊销会话（`IDENTITY_DENIED_014`）。强制改密的锁（`PasswordChangeRequired`）用不了锁屏密码（`IDENTITY_CONFLICT_006`），见[强制修改由他人设置的密码与过期的密码](#强制修改由他人设置的密码与过期的密码)；锁屏的会话也不能靠改密解开。

## 二次验证

改密钥、重置他人凭据、删除租户这类操作在 `[Operation]` 上声明 `StepUpMaxAge`（秒），要求最近这么久之内认证过：框架在权限之后按令牌的 `auth_time` 判定，过了或没有即 401 `SECURITY_DENIED_007`（`WWW-Authenticate: Bearer error="insufficient_user_authentication", max_age="300"`，`details.maxAge`）；模仿会话一律 403 `SECURITY_DENIED_008`，模仿者不能替本人确认。续签不算认证，`auth.refresh` 换来的令牌沿用原来的认证时刻。

| 操作 | 说明 |
| --- | --- |
| `auth.step-up-methods` | 自助，当前用户能用的方式：开了双因素即它开着的方式（认证器、邮箱、短信，不认恢复码与密码），没开时是登录密码与已验证的邮箱、手机号；有密码时预选密码；为空（没有密码、也没验证过联系方式）即须先设置密码或验证联系方式 |
| `auth.send-step-up-code` | 自助，把码发到已验证的邮箱或手机号（验证类模板，标题「邮箱身份验证」/「手机身份验证」），限频同其他验证码 |
| `auth.step-up` | 自助，凭认证器的码、发出的码（`code`）或登录密码（`password`）再验证一次：会话的认证时刻记为此刻，按 `auth.refresh` 的形态换发令牌对（刷新令牌轮换）；码错 `IDENTITY_DENIED_024`、密码错 `IDENTITY_DENIED_029`（都带剩余次数），两者按会话合并计数，连错 5 次即吊销会话（`IDENTITY_DENIED_025`）、只能重新登录；模仿会话 `IDENTITY_CONFLICT_003`；每次核对记一条登录日志（事件 `StepUp`，说明是验证方式），成败与错误码取调用结果，失败的调用回滚了也照样记 |

代码里声明了 5 分钟（`StepUpMaxAges.Sensitive`）的操作：`users.reset-password`、`users.reset-two-factor`、`impersonation.start`、`my-api-credentials.create`、`my-api-credentials.rotate-secret`、`oauth-apps.create`、`oauth-apps.reset-secret`、`webhook-subscriptions.create`、`webhook-subscriptions.reset-secret`、`my-webhook-subscriptions.create`、`my-webhook-subscriptions.reset-secret`、`tenants.delete`、`tenants.transfer-owner`。

**运营加严**：平台侧的「二次验证规则」页（`step-up-rules.*`，权限码 `access.step-up-rules.*`）给要求登录的操作（`auth` 下的除外）额外要求二次验证，或把代码声明的有效期缩短（30 到 86400 秒）；规则作用于平台与所有租户的调用，只能比代码更严（不比它短即 `ACCESS_VALIDATION_060`），生效的是两者较短的那个，由 Access 的 `StepUpRuleMiddleware` 在框架授权之后补判。规则缓存 60 秒，写入后在工作单元结束时失效，下一个调用即按新规则。

前端请求层拦下 `SECURITY_DENIED_007`（或 401 带 `insufficient_user_authentication` 的质询）即弹统一的验证框，通过后换上新令牌并重放原调用，取消则原调用失败；并发的几个调用只弹一个框、通过后一起重放；验证框的等待不算进原调用的截止时间。`SECURITY_DENIED_008` 不弹框，提示先退出模仿。

## 模仿登录

| 操作 | 说明 |
| --- | --- |
| `impersonation.candidates` | 可模仿的用户，分页（`pageIndex` 从 1 起、`pageSize` 1–100），关键字匹配登录名与显示名 |
| `impersonation.start` | 以目标身份另开会话并签发令牌（`sub` 是目标、`act` 是发起人），不写目标的登录痕迹；发起人会话保留 |
| `impersonation.stop` | 自助操作：吊销模仿会话，在发起人原会话上轮换刷新令牌、签回本人的令牌；原会话已失效即要重新登录 |

范围不填即发起人当前所在的上下文；租户主体只能在自己的租户里模仿；平台主体可指定租户（目标须是该租户的注册地用户或成员）或平台。不能模仿自己，不能在模仿态里再模仿；一条原会话同时只挂一条模仿会话，还没结束时再发起是 `IDENTITY_CONFLICT_015`（先 `impersonation.stop`，或等它到期）。权限码 `identity.impersonation.start`，开始与结束都进登录日志。

**权限上限**：不能模仿超级管理员；除平台侧持 `*` 的超级管理员外，发起人不能模仿持 `*` 的账号，目标在目标上下文持有的权限码都要在发起人手里。

**二次验证**：发起本身要求发起人 5 分钟内认证过，过了即 401 `SECURITY_DENIED_007`，前端弹验证框、通过后重放。模仿会话的令牌没有 `auth_time`、带 `act`，声明或配置了二次验证的操作一律 403 `SECURITY_DENIED_008`（见[二次验证](#二次验证)），在模仿态里再发起模仿也是它。

**模仿态拒绝的权限码**：接管账号（重置密码、重置双因素、锁定、登录策略）、变更授权（角色的修改、授予、指派、继承，用户直授，用户数据范围，委托的新建、撤销与删除）、销毁数据（删除用户、角色、租户，初始化独立库）、OAuth 应用的修改（含重置客户端密钥）。持 `*` 也拦，`auth.permissions` 也不返回这些。

系统参数 `identity.impersonation`（JSON，按发起人所在的一侧取，租户可建同键参数覆盖，写错或越界即 `IDENTITY_VALIDATION_027`、不发起）：

| 字段 | 缺省 | 说明 |
| --- | --- | --- |
| `sessionMinutes` | `30` | 模仿会话存活分钟数，1 到 480。从发起算起的硬期限：`auth.refresh` 只换令牌不顺延，访问令牌也不超过它；到期后 `IDENTITY_DENIED_001`，要接着用就重新发起 |
| `notifyTarget` | `true` | 发起时给被模仿者发一条安全站内信（落在模仿会话所在的一侧，按被模仿者的界面语言，不看通知偏好）；投递失败只记日志，不挡模仿 |

## 登录策略

每个账号可以单独限制同时登录：`users.login-policy` 查看（`identity.users.read`），`users.set-login-policy` 设置（`identity.users.login-policy`），下次登录生效，已有会话不动。

| 设置 | 登录时的效果 |
| --- | --- |
| 不允许多端登录（`allowMultiLogin` 为 `false`） | 只保留新会话，其余吊销 |
| 允许多端、`maxLoginDevices` 为 1 到 99 | 保留新会话和最近的几个，超过的吊销最早的 |
| 允许多端、`maxLoginDevices` 为 0（缺省） | 不限 |

模仿会话不算设备。被吊销的会话先收到登录提醒（见[安全通知](#安全通知)），再收到 `ForceLogout`。

## 用户详情

`users.detail`（`GET /api/users/{id}:detail`，`identity.users.read`，可带 `timeZone` 按时区分天，缺省 UTC）给管理员看一个人的账号与活动，可见范围同 `users.get`：

| 字段 | 内容 |
| --- | --- |
| `user` | 资料（字段安全同样套用） |
| `security` | 邮箱与手机验证状态、双因素、是否锁定（管理员锁定或登录失败锁定期内）、锁定截止时间、连续失败次数；[外部成员](./multi-tenancy#外部成员)为空，账号由其注册地维护 |
| `today` | 今日登录次数、访问次数、在线时长，只算当前一侧；平台看租户的用户时为空 |
| `currentSession` | 这一侧最近活动的会话（IP 遮掩，模仿会话不算）；没有有效会话时为空 |

## 在线用户与会话管理

| 操作 | 权限 | 说明 |
| --- | --- | --- |
| `sessions.list` | `identity.sessions.read` | 一行一个有效会话：只看当前一侧，租户一侧按数据范围收窄，IP 遮掩，标出是否持有实时连接 |
| `sessions.summary` | `identity.sessions.read` | 有效会话数、有会话的用户数（同样按数据范围收窄）与持有实时连接的用户数 |
| `sessions.revoke` | `identity.sessions.revoke` | 批量吊销，可带给被下线用户看的原因；看不到的会话逐项 `IDENTITY_NOTFOUND_002`，调用方自己当前的会话逐项 `IDENTITY_CONFLICT_005` |
| `profile.sessions` / `profile.revoke-session` / `profile.revoke-other-sessions` | 登录即可 | 个人中心的「登录设备」：只按本人，不分侧、不套数据范围 |

## 安全通知

账号上发生下面这些事时，Identity 经 Notification 的站内投递给本人发一条安全站内信：类型是安全（前端弹警告色卡片），不看通知偏好，按本人的界面语言（没存语言的按触发这次调用的区域），点开到个人中心；只进本人的收件箱，不出现在通知公告管理里；投递失败只记日志，不挡业务。收件箱与推送都按侧，提醒别的设备时投到那些会话各自所在的一侧、每侧一条，那一侧在线的端实时收到；运维支持成员在租户一侧不是收件人，投到那一侧的提醒落空。

| 时机 | 通知 | 投到 |
| --- | --- | --- |
| 登录（五种登录方式都算），账号别的设备上还登录着 | 「账号在其他设备登录」或「账号在新设备登录」，带新登录的浏览器、系统、IP 与地点 | 别的设备会话所在的各侧 |
| 登录，账号别处都没登录着 | 「登录成功」 | 新会话这一侧 |
| `auth.logout` | 「账号在其他设备退出登录」，带退出的那台设备；退出的这台设备先断开实时连接，收不到它 | 退出的这一侧与别的设备所在的各侧 |
| `sessions.revoke` 下线别人的会话 | 「登录会话被强制下线」，带那台设备与管理员填的原因 | 那个会话所在的一侧 |
| `profile.change-password` / `profile.change-username` | 「密码已修改」/「用户名已修改」 | 当前一侧 |
| `profile.link-external` 绑上新的第三方账号 | 「绑定了第三方账号」 | 当前一侧 |
| `my-api-credentials.create` / `rotate-secret` / `delete` | 「新建了 API 凭证」/「API 凭证密钥已滚动」/「删除了 API 凭证」，带凭证名与 AppKey | 当前一侧 |

另有强制改密与密码过期的提醒（见上文）、模仿登录的通知（`notifyTarget`）与添加通行密钥的通知。

只提醒、不踢人：同时登录几端由[登录策略](#登录策略)决定，被它挤掉的会话也先收到登录提醒，再收到 `ForceLogout`。「新设备」按设备标识判断：各种登录请求都可带 `deviceId`（前端报浏览器的设备指纹，只收字母、数字、下划线与连字符，最长 64 个字符），记在会话上；这个账号以前（含已吊销、已过期的会话，模仿会话不算）有同一标识的会话即「其他设备」，没有或没报即「新设备」。指纹可被伪造、也会撞，只决定提醒的措辞，不作安全判定。

## 下一步

- [权限管理](./permission) · [访问策略与权限条件](./access-policy) · [实时推送](./realtime)
