来源：https://basicapp.docs.xihanfun.com/backend/authentication

# 统一认证

统一认证回答「这次调用是谁发起的」：Identity 包管账号、各种登录方式、令牌与会话、双因素、通行密钥、第三方登录、锁屏与模仿登录，框架只校验它签出的令牌。本页面向后端开发者、接口对接方与安全配置人员。

JWT、OAuth 2.0、OIDC 这些通用概念见[概念：JWT、OAuth 2.0 与 OIDC](/concepts/authentication)，本页只讲它们在本系统里怎么落地。认证相关的配置在 `BasicApp:Auth`，通行密钥的依赖方在框架节 `XiHan:Security:WebAuthn`，见[配置参考](../configuration)。

## 概念

### 分工

| 谁 | 做什么 |
| --- | --- |
| 框架 `Security.Jwt` | 用 `XiHan:Security:Jwt` 的密钥、签发者与受众校验 HS256 访问令牌，把声明变成这次调用的主体 |
| Identity 包 | 签发与刷新令牌、会话与会话门禁、各种登录方式、双因素、锁屏、二次验证、模仿登录、登录策略、安全通知 |
| Access 包 | 登录守卫（登录时机的访问策略、登录失败自动封禁）、会话角色激活、`auth.permissions` |
| Tenancy 包 | 租户目录：登录前核对租户存在、启用且没到期 |

「是谁」之后的「能做什么」归授权，见[权限管理](./permission)。

### 以会话为中心的令牌

本系统没有在「纯 JWT」与「服务端会话」之间二选一，而是把两者叠在一起：

- **访问令牌**是短命的自包含 JWT（缺省 120 分钟），带用户、当前租户、会话 ID 与激活的角色。框架校验签名就能认人，HTTP、gRPC、MCP 三种协议共用同一枚。
- **会话**是平台库里的一行（`SysUserSession`），令牌里的 `sid` 指向它。会话门禁在每次调用时核对会话仍有效，结果缓存 30 秒，吊销时主动清掉缓存。
- **刷新令牌**是不透明的随机串，库里只存散列；每用一次就换一张新的，旧的立即作废。作废的旧令牌再被拿来用，说明它被复制过，后端吊销那个会话并提醒本人。
- **安全戳**记在账号上，改密等敏感变化时换新；会话签发时记下当时的戳，对不上即失效。

这样做的取舍：

| 方案 | 吊销生效 | 每次调用的开销 | 多协议 |
| --- | --- | --- | --- |
| 纯 JWT，不查会话 | 只能等令牌过期 | 只验签 | 好 |
| 服务端会话 + Cookie | 立即 | 每次查会话 | 依赖 Cookie，gRPC、MCP 不便 |
| 本系统：JWT + 会话门禁 | 立即（门禁缓存一并清掉） | 验签 + 一次共享缓存读取，缓存过期才查库 | 好 |

代价是多了一次缓存读取，以及多实例部署必须共用缓存（见[进阶与大型项目建议](#进阶与大型项目建议)）。不带 `sid` 的令牌（不是本系统签发的）不经门禁，只按授予判定。

<AuthTokenSequenceDiagram />

### 登录方式怎么选

| 方式 | 适合 | 前提与代价 |
| --- | --- | --- |
| 密码 | 缺省，总是开着 | 靠节流、图形验证码、失败锁定与密码策略抵御猜测；密码会被钓鱼 |
| 邮箱 / 短信验证码 | 不想记密码的用户、移动端 | 要配好邮件或短信通道；只认已验证的手机号；验证码会被转发或拦截 |
| 通行密钥 | 管理员、财务等高价值账号 | 要配依赖方（前端所在的域名）；私钥不离开设备、不怕钓鱼；换域名后已登记的全部失效 |
| 第三方登录 | 团队已有 GitHub、企业微信、飞书、钉钉等账号体系 | 只认已绑定的账号、不自动建号；依赖第三方可用 |
| 双因素 | 叠加在以上任一方式之上 | 多一步操作；可以按全体、外部账号、外部类别或角色强制 |

建议：对外的生产环境至少保持图形验证码与失败锁定开着；管理员角色勾上「要求开启双因素」，有条件的再开放通行密钥。

## 快速开始

用初始超级管理员走一遍「登录 → 调用 → 刷新 → 注销」。超级管理员 `superadmin` 是平台账号，密码来自 `BasicApp:Seed:SuperAdminPassword`；开发环境的地址见[开发环境](/dev-environment)。

```http
### 取图形验证码（CaptchaEnabled 关掉时跳过这一步）
POST /api/auth:captcha

### 密码登录：平台账号不填 tenant
POST /api/auth:login
Content-Type: application/json

{ "userName": "superadmin", "password": "<初始密码>", "captchaId": "<上一步的 captchaId>", "captchaCode": "<图上的 4 位数字>" }
```

响应里 `token` 有值即登录成功（账号开了双因素时 `token` 为空、`twoFactor` 给出挑战，见[双因素](#双因素)）：

```json
{
  "token": {
    "accessToken": "eyJhbGciOiJIUzI1NiIs…",
    "accessExpiresAt": "2026-12-03T10:00:00+00:00",
    "refreshToken": "q3Rk…",
    "refreshExpiresAt": "2026-12-10T08:00:00+00:00",
    "sessionId": "0193…",
    "tenantId": null,
    "mustChangePassword": false,
    "user": { "userName": "superadmin", "…": "…" }
  },
  "twoFactor": null
}
```

带访问令牌调用，访问令牌到期前后用刷新令牌换新的一对，不用时注销：

```http
GET /api/auth:me
Authorization: Bearer <accessToken>

### 刷新令牌每用一次就作废，要保存响应里新的那张
POST /api/auth:refresh
Content-Type: application/json

{ "refreshToken": "<refreshToken>" }

POST /api/auth:logout
Authorization: Bearer <accessToken>
```

同一个会话的刷新要串行：拿已经换过的旧刷新令牌再去换，过了宽限期（`RefreshReuseGraceSeconds`，缺省 30 秒）即被当成令牌被复制，整个会话被吊销。多个进程或线程共用一个会话时，先换的那个把新令牌存好，其余的读它，不要各拿旧令牌去换。

## 账号模型

账号是平台库实体 `SysUser`（表 `sys_user`），不实现 `IMultiTenant`：账号跟着人走，以 `HomeTenantId` 记注册地租户（平台账号为 `platform`）。登录名只在注册地内唯一，同一个登录名可以在不同租户各有一个账号；登录时填的 `tenant` 即注册地租户 ID，平台账号不填。账号还可以是别的租户的成员（`SysTenantMember`，含运维支持成员），登录后经切换租户进入，见[多租户 SaaS](./multi-tenancy)。密码散列、失败计数、锁定与双因素拆在一对一的 `SysUserSecurity`（`sys_user_security`）里，用户列表与各包的读取碰不到散列与密钥。

| 状态 | 含义 |
| --- | --- |
| `Active` | 正常 |
| `Locked` | 管理员锁定（`users.lock`），由 `users.unlock` 解除；登录返回 `IDENTITY_DENIED_004` |
| `Disabled` | 管理员停用或本人停用，所有登录方式返回 `IDENTITY_DENIED_018` |

连续登录失败另有锁定期（`SysUserSecurity.LockoutEndAt`），不改账号状态，到期自动解除，期间登录返回 `IDENTITY_DENIED_004` 并带剩余秒数。停用、锁定与删除都会吊销这个用户的全部会话。

**系统内置账号**（`isSystemAccount`）：初始超级管理员与租户开通时的管理员。不能被停用、删除、锁定或由管理员重置密码，管理员也不能改它的邮箱与手机号；本人不能改用户名或关闭账号。一律返回 `IDENTITY_CONFLICT_014`。

**本人关闭账号**：`profile.deactivate-account`（停用，管理员可以重新启用）与 `profile.delete-account`（注销，账号软删除）。都要当前密码，模仿会话不能做，租户所有者要先转移所有权（`IDENTITY_CONFLICT_011`），成功后吊销本人全部会话。

**密码**：PBKDF2-SHA256、60 万次迭代、随机盐；规则见[密码策略](#密码策略)。

### 外部账号与外部主体

外部主体（`SysExternalParty`）是一个外部组织：客户、合作方、供应商等，类别由平台运营在字典里维护。主体按侧分属平台或租户，编码本侧唯一。账号经 `SysUser.ExternalPartyId` 挂进来，有值即外部账号：其中一个是主账号（主体的 `MasterUserId`），其余是子账号。外部账号和员工走同一个登录入口，首页与菜单按类别区分。

为什么不另做一套「客户门户」账号：外部账号复用全部登录方式、双因素、会话与审计，差别只在三处收窄——能持有的权限码、能看到的数据、登录能进的一侧。代价是权限码要逐个声明是否对外开放。

**类别。** 类别是平台内建字典 `identity.external-party-categories`（「外部主体类别」，Identity 登记、种子建出、不能删）的项，平台运营在字典管理里增改、停用与排序，不用写代码。

- 项编码即类别编码，存进主体；名称是显示名；项值是这类外部账号登录后的首页路由，留空用缺省首页。
- 字典开箱没有项。类别全平台一份，平台与租户两侧都从这里选，租户不能自建。
- 停用的项不能再选给主体（`IDENTITY_VALIDATION_030`）；已归此类的主体照常能改别的字段，首页照旧。
- 业务包要按类别做事（某类专属的首页、流程）时只认编码：经 `IDictItemReader` 读 `ExternalAccounts.CategoryDict`，由运营建同编码的项。

**权限。** 权限码在 `<包>Permissions.All` 里标 `external: true` 才对外开放。

- 外部账号只能持有对外开放的码：直接授予不对外开放的码逐项被拒（`ACCESS_VALIDATION_064`）；委托给外部账号时，委托的码不对外开放、或委托的角色（连同它的上级）授予了不对外开放的码，新建即拒绝（`ACCESS_VALIDATION_065`，提示带个数并列出被拒的码，过多时只列前 10 个）；经角色等别的途径拿到的，判定与 `auth.permissions` 时一律去掉，写入时的拒绝之外这一道照旧兜底。
- 子账号再以主账号此刻持有的为上限（按指派判定）：主账号持有的随时会变，只在判定时收窄，写入时不核对。
- 管理类包（Identity、Tenancy、Organization、Access、Settings、Auditing、Maintenance、Plugins、CodeGeneration）的码不能对外开放，架构测试守护；唯一的例外是[子账号管理](#子账号)的四个码，它们的操作只碰得到调用方自己主体下的账号。

**登录与会话。**

- 外部账号只能登录所属主体的那一侧（`IDENTITY_DENIED_028`）。
- 主体停用（`IDENTITY_DENIED_026`）、或子账号的主账号停用（`IDENTITY_DENIED_027`），都不能登录与续期；已有会话在会话缓存到期后的下一次请求失效。
- 令牌带 `account_kind=external` 与 `external_party`。挂入或移出账号会吊销它的会话，重新登录后才换种类。

**首页与数据范围。**

- `auth.permissions` 的 `homePath` 是所属主体类别登记的首页，前端登录后与访问根路径时先去这里。
- 外部主体是数据范围维度 `identity.external-party`（键是主体主键）。业务包把实体上「所属外部主体」那一列登记到这个维度，外部账号就只看得到自己主体的行；员工缺省不受限，可以给角色或用户挑几个主体（见[数据权限](./data-permission#业务维度)）。
- 外部主体也是 Telegram 群绑定的主体类型（同一编码）：给主体绑定的群里，命令处理器拿到的就是这个主体。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `external-parties.list` / `get` / `categories` | `identity.external-parties.read` | 列表带主账号与账号数；详情带账号，主账号在前；类别按字典里的次序，停用的也列出（`disabled`） |
| `external-parties.create` | `identity.external-parties.create` | 类别要在类别字典里且没停用（`IDENTITY_VALIDATION_030`），编码重复为 `IDENTITY_CONFLICT_020` |
| `external-parties.update` / `set-status` | `identity.external-parties.update` | 编码不能改，换类别时同样核对；启停批量 |
| `external-parties.attach-accounts` / `detach-accounts` / `set-master` | `identity.external-parties.update` | 只能挂本侧注册的、不是系统账号、也没挂在别处的用户（`IDENTITY_VALIDATION_031`）；没有主账号时第一个挂入的成为主账号 |
| `external-parties.delete` | `identity.external-parties.delete` | 还挂着账号的不能删（`IDENTITY_CONFLICT_021`） |

页面 `identity.external-parties`（系统权限目录下）：列表、新建与修改、启停、删除，「账号」抽屉里挂入、移出与指定主账号。账号先在用户管理里建好；子账号也可以由主账号自己开，见下。

### 子账号

外部主体的主账号自己开子账号、勾权限、重置密码，不用找管理员。操作在 Access 包：建账号与配权限要在同一个事务里完成。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `sub-accounts.list` / `get` / `grantable-permissions` | `access.sub-accounts.read` | 列表按状态筛选，关键字匹配登录名与姓名；详情带勾选的、角色带来的与管理员禁止的权限；能勾的权限按资源分组 |
| `sub-accounts.create` | `access.sub-accounts.create` | 登录名、姓名、初始密码、权限、[登录 IP 白名单](#登录-ip-白名单)与备注；哪一步不成就整个不成立 |
| `sub-accounts.update` / `set-status` | `access.sub-accounts.update` | 登录名不能改；停用即下线全部会话、取消可信设备 |
| `sub-accounts.reset-password` / `reset-two-factor` | `access.sub-accounts.reset-credentials` | 与管理员重置同一套规则：旧会话全部下线并通知本人 |

写操作都要[二次验证](#二次验证)，模仿态不能做。

- **只有主账号用得上。** 子账号与主账号挂了同一个角色、员工持有 `*`，都当作没有这四个码，菜单也不出现；不是主账号的调用为 `ACCESS_DENIED_013`。主体从令牌里取，别的主体的账号与主账号自己一律按不存在回答（`ACCESS_NOTFOUND_015`）。
- **能勾的权限**是主账号此刻持有的码去掉这四个，勾了别的为 `ACCESS_VALIDATION_066`。保存以勾选为准：新勾的授予，去掉的收回，没变的不动（管理员设过的有效期与条件保留）。角色带来的与管理员明确禁止的，这里改不了。约束规则照常判定，被拦下或需要审批的整个保存失败（`ACCESS_CONFLICT_022`）。
- **数据范围**：租户一侧的子账号一建就是「仅本人」，看不到租户里别的用户；业务数据照旧按外部主体的维度收窄。
- **管理员锁定的账号**主账号启停都不行（`ACCESS_CONFLICT_023`）；子账号不能由主账号删除，不用的停用即可。
- **数量**由系统参数 `access.sub-accounts` 的 `maxPerParty` 限制（缺省 10，停用的也算，主账号不算），到了上限为 `ACCESS_CONFLICT_021`；填 0 即不让新开，已有的照常使用。

页面 `access.sub-accounts`（`/access/sub-accounts`）在系统权限目录下，排在用户管理后面。要给一类外部账号开放，把这四个码授给主账号的角色；租户的套餐白名单里没有它们的，先在套餐管理里加上。

## 令牌与会话

| 项 | 说明 |
| --- | --- |
| 访问令牌 | HS256 JWT，缺省 120 分钟（`AccessTokenMinutes`）。声明：`sub` 用户 ID、`name` 显示名、`preferred_username` 登录名、`tenant` 当前租户（平台没有）、`sid` 会话 ID、`role` 本会话激活的角色 ID（可多条）、模仿时 `act`（发起人）；外部账号另有 `account_kind` 与 `external_party`；`auth_time` 是会话最近一次认证的时刻（登录或[二次验证](#二次验证)时写入，续签、切换租户与激活角色沿用，模仿会话没有） |
| 刷新令牌 | 32 字节随机数，库里只存 SHA-256 散列，缺省 7 天（`RefreshTokenDays`）；每次刷新轮换、上一张立即失效，并顺延会话有效期，但不超过从登录起算的 `SessionMaxDays`（缺省 30 天），到了即须重新登录；模仿会话的到期时间不顺延。令牌形如「家族.密文」，家族随会话不变：作废的令牌再来即凭家族认出会话，吊销它（原因 `refresh-reused`）、记一条说明为 `RefreshTokenReused` 的失败刷新日志并提醒本人；刚作废的上一枚在 `RefreshReuseGraceSeconds`（缺省 30 秒）内再来只拒绝，照顾两处同时刷新与响应丢失后的重发 |
| 会话 | `SysUserSession`（`sys_user_session`）一行一个，ID 即 `sid`；记下浏览器、操作系统、设备类型、IP、登录地点（IP 归属地）与登录的设备（见[可信设备](#可信设备)） |
| 会话门禁 | `SessionGateMiddleware` 在 Authenticate 阶段、框架 JWT 认证之后核对会话仍有效（结果缓存 `SessionCacheSeconds` 秒，缺省 30），已吊销、已过期、用户不正常或签发时的安全戳已换新即 `IDENTITY_DENIED_001`；模仿会话还要求发起人的原会话仍有效。账号设了[登录 IP 白名单](#登录-ip-白名单)的，来源地址不在名单里即 `IDENTITY_DENIED_030` |

吊销会话的场景：注销、改密、管理员重置密码、找回密码、本人开关双因素、管理员重置双因素、锁定或停用用户、删除用户、本人关闭账号、登录策略超限、登录 IP 白名单改动后不在名单里、强制下线、结束模仿、锁屏密码连错 5 次、作废的刷新令牌被再次使用。吊销提交之后经 Realtime 推 `ForceLogout` 并断开这些会话的连接。

账号的安全戳在设密码、开关或重置双因素、本人停用账号时换新。会话签发时记下当时的戳，门禁与 `auth.refresh` 对不上即 `IDENTITY_DENIED_001`：与换新并发的登录开出的会话也用不了。换新的同时吊销本人的其余会话；本人改密、开关双因素时当前会话改记新戳，照常可用。

## 登录方式

开放哪些方式由系统参数 `identity.login-methods` 决定（方式名的 JSON 数组，如 `["password","passkey"]`，可写 `password`、`email`、`phone`、`passkey`，只认平台的）：缺省 `["password"]` 即只有密码登录，密码登录总是开着；不是字符串数组或有认不出的方式名即 `IDENTITY_VALIDATION_021`。`passkey` 还要宿主配了 `XiHan:Security:WebAuthn`，没配时列出也不算开放。`auth.login-config`（匿名 `GET`）把开放的方式、可用的第三方提供方、是否要图形验证码、是否开放注册与设新密码的规则返回给登录页。登录页取不到它时在表单上方常驻提示并可重试，取到之前「登录」不可点。

### 密码登录

`auth.login` 依次过三关：

1. 登录节流（`LoginThrottle`）：固定窗口只数失败，同一账号同一地址每个窗口 `LoginThrottleAccountLimit`（5）次、同一地址跨账号 `LoginThrottleIpLimit`（30）次，窗口 `LoginThrottleWindowSeconds`（60 秒）；超限 `IDENTITY_UNAVAILABLE_001` 并带 `retryAfter`。
2. 图形验证码（`CaptchaEnabled`，缺省开）：`auth.captcha` 发一张 4 位数字的 SVG（数字画成随机变形的路径、混着干扰曲线，SVG 里没有可直接读出的文本），共享缓存里只存散列，`CaptchaSeconds`（300 秒）内用一次即作废，错了是 `IDENTITY_VALIDATION_007`。
3. 账号与密码：租户账号先核对租户存在、启用且没到期；连续失败达到 `MaxFailedAccessAttempts`（5）次锁定 `LockoutMinutes`（15）分钟。用户名错还是密码错不区分，都是 `IDENTITY_DENIED_003`。同一账号的核对排队（分布式锁）：并发的尝试排不上即 `IDENTITY_UNAVAILABLE_001`、不核对密码，失败次数一次不少记，锁定才作数；两步验证的第二步同一把锁。

账号开了双因素即返回挑战（见[双因素](#双因素)）；否则先过登录守卫（Access 实现：访问策略的登录时机、登录失败自动封禁；外部账号另核对主体状态；账号自己的[登录 IP 白名单](#登录-ip-白名单)），再开会话、签令牌对。

<AuthLoginGatesDiagram />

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

### 验证码登录

`auth.send-login-code` 发码，`auth.login-by-code` 凭码登录。方式要在 `identity.login-methods` 里开放（`email` 或 `phone`）。按邮箱（不分大小写）或已验证的手机号在登录租户里找账号；账号不存在、不唯一或停用时同样回答「已发送」，签发并计入限频，只是不发，不给探测账号的机会。

| 限制 | 配置键（缺省） |
| --- | --- |
| 码的有效期 | `VerificationCodeMinutes`（10 分钟） |
| 同一用途、同一目标两次发码的间隔 | `VerificationCodeIntervalSeconds`（60 秒） |
| 每个目标每个业务日（按业务时区 `settings.business-time-zone` 切，缺省 UTC） | `VerificationCodeDailyPerTarget`（10 次） |
| 每个客户端地址每个业务日 | `VerificationCodeDailyPerAddress`（50 次） |
| 输错即作废 | `VerificationCodeMaxFailures`（5 次），之后锁定 `VerificationCodeLockoutMinutes`（10 分钟） |

这组限制对找回密码、个人中心验证联系方式与双因素的邮件 / 短信码同样适用。码对、发码之后联系方式没变才认账号，再核对状态与锁定期；账号开了双因素照样要第二步。码连同错误次数加密后存在共享缓存里（数据保护密钥），缓存管理里 `identity:` 命名空间不回显值；同一个码的核对排队，并发的猜测不会少记次数。

### 第三方登录

GitHub、Gitee、GitLab、Google、微软、QQ、微信、企业微信、飞书、钉钉，配置在 `BasicApp:Auth:OAuth:Providers`，不分租户、不存库，启用且填了 `ClientId` 的才出现在登录页（见[配置参考](../configuration)）。每一项的 `Name` 是登录页与回调路径用的名字，协议类型按 `Provider` 认（不写即与 `Name` 相同），所以同一家可以配几项，例如两个企业微信应用。

```text
浏览器 → GET /api/oauth/{provider}/challenge  → 提供方授权页
       ← GET /api/oauth/{provider}/callback   回调不发令牌，只发一次性票据（5 分钟），重定向到前端回调页
前端回调页 → POST /api/auth:external-login（票据 + 注册地）→ 令牌
```

- 两个端点是普通端点、不经内核管道；发起时生成 256 位随机 `state` 存进共享缓存，同时种一枚只给回调路径的 HttpOnly Cookie，回调时两者都对上才认（Google、微软与 GitLab 另用 PKCE）。在第三方后台登记的回调地址是 `CallbackBaseUrl`（不配即取请求的来源）加 `/api/oauth/{名称}/callback`。
- 只认已绑定的账号，不自动建号：没绑定即 `IDENTITY_DENIED_015`。先用账号密码登录，到个人中心「第三方绑定」由本人领绑定意图（`profile.begin-external-bind`，10 分钟、用一次），回调之后再由本人确认（`profile.link-external`）；`profile.external-logins` 列出、`profile.unlink-external` 解绑。绑定时意图与确认两头都认人，别人发来的链接绑不到自己名下，也绑不到受害者名下。
- 第三方登录同样过租户、账号状态、锁定期、登录守卫与双因素。
- 微软走 Microsoft 身份平台（OpenID Connect），`Audience` 选收哪类账号：`common`（缺省，工作或学校账号与个人账号）、`organizations`（只收工作或学校账号）、`consumers`（只收个人账号）；限定某一个组织的目录属于企业单点登录，不在这里配。GitLab 缺省连 gitlab.com，自建实例在 `BaseUrl` 填实例地址。

### 通行密钥 {#通行密钥-auth-begin-passkey-login-→-auth-login-by-passkey}

`auth.begin-passkey-login` 取选项，`auth.login-by-passkey` 交回断言，用指纹、面容或设备密码代替密码登录。选项生成与响应核对用框架的 `Security.WebAuthn`：宿主在 `XiHan:Security:WebAuthn` 配了依赖方 ID（前端页面所在的域名，本地开发用 `localhost`）与来源（前端页面的地址）才装，再在 `identity.login-methods` 列出 `passkey` 才开放；没配即 `IDENTITY_UNAVAILABLE_007`，没开放即 `IDENTITY_DENIED_016`。通行密钥绑定在依赖方 ID 上，换了域名已登记的全部失效。

```text
登录页 → POST /api/auth:begin-passkey-login           请求选项 + 一次性票据（不列允许的凭据，由认证器列出本站的通行密钥）
浏览器 navigator.credentials.get                     本人在设备上验证
登录页 → POST /api/auth:login-by-passkey（票据 + 断言）→ 令牌
```

- 不用填账号与注册地：按凭据 ID 找到登记的通行密钥，登录进它的注册地；没登记或已删除即 `IDENTITY_DENIED_022`。票据随选项的超时（缺省 300 秒）过期、只能用一次（`IDENTITY_VALIDATION_028`）。
- 框架核对来源、挑战、依赖方、用户在场与用户验证、签名、签名计数与凭据归属（断言必须带用户句柄，且等于这把凭据登记时的所属用户），失败是 `SECURITY_DENIED_005`（签名计数回退是 `SECURITY_DENIED_006`，可能是克隆的认证器），同时计入登录节流与登录守卫的认证失败。
- 同样过租户、账号状态、锁定期与登录守卫。认证器做了用户验证即顶替双因素；依赖方把 `UserVerification` 放宽到 `Preferred` 时，没做用户验证而账号开了双因素照样要第二步。
- 个人中心「安全设置」登记：`my-passkeys.begin-create` 先核对当前密码（错即 `IDENTITY_DENIED_003`），给创建选项与票据（列出已登记的凭据，同一认证器不重复登记；认证器上显示的名称是当前一侧的系统名，与双因素的二维码同一个）；浏览器创建之后 `my-passkeys.create` 连票据交回登记（票据只认发起的本人），成功后给本人发一条安全站内信。每人最多 10 个（`IDENTITY_CONFLICT_017`）。`my-passkeys.list` 列出、`my-passkeys.update` 改名、`my-passkeys.delete` 删除（删除后立即不能登录，设备上的那份要本人在设备上删）。登记、改名与删除模仿会话都不能做。
- 平台库只存公钥、签名计数、认证器型号与能否同步（`SysUserPasskey`），不要求证明（`none`），私钥不离开认证器；用户句柄是用户 ID 的 16 个字节，不含个人信息。

### 双因素

方式有认证器（`Totp`）、邮箱（`Email`）与短信（`Phone`），另有一次性恢复码（`RecoveryCode`，只在第二步用）。启用双因素的账号在第一步只得到挑战：

```json
{ "token": null, "twoFactor": { "ticket": "…", "methods": ["Totp", "Email"], "method": null, "codeSent": false, "expiresAt": "…", "rememberDeviceDays": 30 } }
```

- 可用的方式要真能用：认证器要有密钥，邮箱与短信要绑定且已验证（管理员改了联系方式即复位，须本人重新验证）。
- `method` 只在恢复码之外唯一可用的方式是认证器时预先选定，否则为 `null`，由用户选；手里还有恢复码时 `methods` 末尾另有 `RecoveryCode`。
- `auth.send-two-factor-code` 凭票据把码发到账号已验证的邮箱或手机号（认证器不发码），`auth.verify-two-factor` 凭票据与码换令牌；第二步重新核对账号状态、锁定期与租户。
- 票据有效期 `TwoFactorTicketMinutes`（10 分钟，从签发起算、不顺延），输错 `TwoFactorTicketMaxFailures`（5）次即作废、须重新登录（`IDENTITY_DENIED_008`）；码错同时计入账号的失败计数与登录节流。失败计数与锁定等第二步通过才清零，只知道密码的人不能靠反复登录把计数清掉。认证器的码按时间步防重放。
- 验证码登录的第二步不能用同一种渠道（`IDENTITY_DENIED_017`）。

个人中心：`profile.setup-totp`（新密钥先加密暂存共享缓存 10 分钟；认证器里显示的发行方是当前一侧[站点设置](./settings#站点设置与租户品牌)的系统名，与侧栏左上角同一个：在平台是平台的，在租户是租户的，没设沿用平台的）→ `profile.enable-two-factor`（用认证器的码确认才落库；邮箱与短信用 `profile.send-two-factor-code` 发的码确认）；`profile.disable-two-factor`（认证器要当前码，邮箱与短信要发到本人的码）。这几项模仿会话都不能做。

恢复码：开着双因素时 `profile.generate-recovery-codes` 一次生成 10 个（`XXXXX-XXXXX`，各用一次），明文只在响应里给一次，库里只存散列，重新生成即作废上一组；`profile.get` 给出剩余个数。登录第二步以 `RecoveryCode` 方式提交，不分大小写、不要连字符，用掉即删、随登录提交，登录日志的说明记为 `RecoveryCode`；输错与别的方式一样计数。关闭最后一种方式或管理员 `users.reset-two-factor`（不能重置自己）时恢复码一并作废。

### 强制双因素

系统参数 `identity.two-factor`（JSON，只认平台的）的 `requiredForAll` 要求所有账号开启，`requiredForExternal` 要求所有外部账号开启，`requiredCategories` 要求这些类别的外部主体下的账号开启；只对部分员工要求时在角色上勾「要求开启双因素」（`roles.create` / `roles.update` 的 `requireTwoFactor`，按登录进入那一侧生效的角色算）。被要求而还没开的账号，不论怎么登录（含切换租户进这一侧），会话一开即锁定（`IDENTITY_DENIED_002`，原因 `TwoFactorEnrollmentRequired`，令牌响应的 `twoFactorEnrollmentRequired` 为真）：只放行 `profile.get`、`profile.setup-totp`、`profile.send-two-factor-code`、`profile.enable-two-factor` 与注销，开启成功即解锁、同一枚令牌接着用；同时要先改密的先锁改密，改完再锁这一种。被要求时本人不能关掉最后一种方式（`IDENTITY_DENIED_023`）。模仿会话不锁。前端在锁屏层里引导开启（认证器扫码，或给已验证的邮箱、手机发码）。

### 可信设备

登录过的浏览器由设备 Cookie 认出：登录成功时服务端签发一个随机值（`xh_device`，HttpOnly、`SameSite=Strict`、HTTPS 下 `Secure`，路径 `/api/`，400 天，每次登录写回），平台库 `SysUserDevice`（`sys_user_device`）按账号记下它的 SHA-256、浏览器、系统与最近一次登录的 IP、地点。前端不报设备标识，脚本也读不到这个 Cookie；前后端要同源（开发代理与前端镜像的 nginx 都是），不经 HTTP 的调用一律当作新设备。每个账号最多留 50 台，超过即删最久没登录过的。

- 第二步的挑战带 `rememberDeviceDays`：系统参数 `identity.two-factor` 的 `rememberDeviceDays`（缺省 30，0 到 365，0 即不提供）。`auth.verify-two-factor` 带 `rememberDevice: true` 即信任这台设备，期内在它上面不论用哪种方式登录都免第二步，登录日志的说明记为 `TrustedDevice`。每个账号最多信任 20 台，超过即取消最早的。
- 免的只是登录的第二步：这样开的会话没有认证时刻，[二次验证](#二次验证)照样要做。
- 信任连同当时的安全戳记下：改密、开关或重置双因素、本人停用账号之后全部作废；管理员锁定、停用用户也一并取消。调短天数即提前到期。
- 个人中心「登录设备」列出可信设备（`my-trusted-devices.list`，带平台给的天数）并可逐台取消（`my-trusted-devices.delete`）；管理员用 `users.revoke-trusted-devices`（权限 `identity.users.reset-two-factor`，不能处置自己）一次取消一个人的全部，本人收到站内信。

## 刷新、注销、切换

| 操作 | 说明 |
| --- | --- |
| `auth.refresh` | 匿名，凭刷新令牌换新令牌对，刷新令牌轮换；会话已吊销或过期即 `IDENTITY_DENIED_001`，成员租户里的成员关系被移除或到期即 `IDENTITY_DENIED_006`，来源地址不在登录 IP 白名单里即 `IDENTITY_DENIED_030`（会话不吊销）；作废的令牌被再次使用时同样是 `IDENTITY_DENIED_001`，并吊销那个会话 |
| `auth.logout` | 吊销当前会话；模仿会话的发起人注销时一并吊销模仿会话 |
| `auth.switch-tenant` | 换到注册地租户、生效中的成员租户（含运维支持），平台账号还可回到平台：会话续用（同一 `sid`）、刷新令牌轮换、按新租户重算角色；先过目标一侧的登录守卫；模仿态不能切换 |
| `auth.activate-roles` / `auth.session-roles` | 换 / 查本会话激活的角色（动态职责分离，见[约束规则与审批](./approval)）；`auth.session-roles` 在 Access 包 |
| `auth.me` | 当前用户、租户（含显示名）、会话、角色与模仿发起人 |
| `auth.permissions` | Access 包：有效权限码、角色、按权限裁剪的菜单树与页面码，外部账号另带 `homePath` |

## 自助注册与找回密码

| 操作 | 说明 |
| --- | --- |
| `auth.register` | 匿名，注册平台账号：要在配置里打开（`SelfRegistrationEnabled`，缺省关，否则 `IDENTITY_DENIED_020`）；开了图形验证码时同样先过验证码；登录名在平台一侧唯一，邮箱不能与平台一侧的正常账号重复（`IDENTITY_CONFLICT_013`）；注册后立即可用、不带任何角色，配好邮件且有 `auth-welcome` 模板时发一封欢迎邮件 |
| `auth.request-password-reset` | 匿名，租户须存在、启用且没到期；按邮箱或已验证的手机号发验证码（验证类模板，标题「重置密码」）；账号不存在、不唯一也回答已发送，签发并计入限频，只是不发 |
| `auth.reset-password` | 匿名，凭验证码设新密码：密码先按策略校验（不合格不消费验证码），码对、联系方式没变、账号正常才认；设好后清掉登录失败锁定，并吊销这个账号的全部会话 |

`auth.login-config` 带 `registrationEnabled`，登录页据此决定出不出注册入口；注册页要先勾选同意隐私政策与服务条款才提交，两份文书按界面语言放在前端 `packages/views/_core/authentication/legal/<语言>/`，部署方改主体、联系方式或条款时直接改对应语言的 Markdown；找回密码入口总在。要进租户的人先注册平台账号，再由租户加为成员。找回密码发验证码、不发链接，不依赖前端地址配置；消息模板里链接式的 `auth-password-reset` 没有被任何流程使用。

## 锁屏

`auth.lock` 给当前会话记下锁屏密码的散列，之后这个会话除 `auth.unlock` 与 `auth.logout` 外都以 `IDENTITY_DENIED_002` 拒绝（`details.reason` 是 `ScreenLock`），只影响这一个端。解锁密码错一次是 `IDENTITY_DENIED_013`（带剩余次数），连错 5 次吊销会话（`IDENTITY_DENIED_014`）。强制改密的锁（`PasswordChangeRequired`）用不了锁屏密码（`IDENTITY_CONFLICT_006`），见[强制修改由他人设置的密码与过期的密码](#强制修改由他人设置的密码与过期的密码)；锁屏的会话也不能靠改密解开。

## 二次验证

改密钥、重置他人凭据、删除租户这类操作在 `[Operation]` 上声明 `StepUpMaxAge`（秒），要求最近这么久之内认证过：框架在权限之后按令牌的 `auth_time` 判定，过了或没有即 401 `SECURITY_DENIED_007`（`WWW-Authenticate: Bearer error="insufficient_user_authentication", max_age="300"`，`details.maxAge`）；模仿会话一律 403 `SECURITY_DENIED_008`，模仿者不能替本人确认。续签不算认证，`auth.refresh` 换来的令牌沿用原来的认证时刻。

| 操作 | 说明 |
| --- | --- |
| `auth.step-up-methods` | 自助，当前用户能用的方式：开了双因素即它开着的方式（认证器、邮箱、短信，不认恢复码与密码），没开时是登录密码与已验证的邮箱、手机号；有密码时预选密码；为空（没有密码、也没验证过联系方式）即须先设置密码或验证联系方式 |
| `auth.send-step-up-code` | 自助，把码发到已验证的邮箱或手机号（验证类模板，标题「邮箱身份验证」/「手机身份验证」），限频同其他验证码 |
| `auth.step-up` | 自助，凭认证器的码、发出的码（`code`）或登录密码（`password`）再验证一次：会话的认证时刻记为此刻，按 `auth.refresh` 的形态换发令牌对（刷新令牌轮换）；码错 `IDENTITY_DENIED_024`、密码错 `IDENTITY_DENIED_029`（都带剩余次数），两者按会话合并计数，连错 5 次即吊销会话（`IDENTITY_DENIED_025`）、只能重新登录；模仿会话 `IDENTITY_CONFLICT_003`；每次核对记一条登录日志（事件 `StepUp`，说明是验证方式），成败与错误码取调用结果，失败的调用回滚了也照样记 |

代码里声明了 5 分钟（`StepUpMaxAges.Sensitive`）的操作：`users.reset-password`、`users.reset-two-factor`、`impersonation.start`、`my-api-credentials.create`、`my-api-credentials.rotate-secret`、`oauth-apps.create`、`oauth-apps.reset-secret`、`webhook-subscriptions.create`、`webhook-subscriptions.reset-secret`、`my-webhook-subscriptions.create`、`my-webhook-subscriptions.reset-secret`、`tenants.delete`、`tenants.transfer-owner`。宿主命令 `operations` 列出的每个操作带 `stepUpMaxAge` 一项。

**运营加严**：平台侧的「二次验证规则」页（`step-up-rules.*`，权限码 `access.step-up-rules.*`）给要求登录的操作（`auth` 下的除外）额外要求二次验证，或把代码声明的有效期缩短（30 到 86400 秒）；规则作用于平台与所有租户的调用，只能比代码更严（不比它短即 `ACCESS_VALIDATION_060`），生效的是两者较短的那个，由 Access 的 `StepUpRuleMiddleware` 在框架授权之后补判。规则缓存 60 秒，写入后在工作单元结束时失效，下一个调用即按新规则。

前端请求层拦下 `SECURITY_DENIED_007`（或 401 带 `insufficient_user_authentication` 的质询）即弹统一的验证框，通过后换上新令牌并重放原调用，取消则原调用失败；并发的几个调用只弹一个框、通过后一起重放；验证框的等待不算进原调用的截止时间。`SECURITY_DENIED_008` 不弹框，提示先退出模仿。

## 模仿登录

模仿登录让管理员以某个用户的身份看到他看到的界面，用来排查「我这里为什么没有这个按钮」一类问题。它另开一条会话、不碰被模仿者的密码与会话，全程留痕；能力很大，所以有权限上限、硬期限与一份「模仿态拒绝」清单。

| 操作 | 说明 |
| --- | --- |
| `impersonation.candidates` | 可模仿的用户，分页（`pageIndex` 从 1 起、`pageSize` 1–100），关键字匹配登录名与显示名 |
| `impersonation.start` | 以目标身份另开会话并签发令牌（`sub` 是目标、`act` 是发起人），不写目标的登录痕迹；发起人会话保留 |
| `impersonation.stop` | 自助操作：吊销模仿会话，在发起人原会话上轮换刷新令牌、签回本人的令牌；原会话已失效即要重新登录 |

范围不填即发起人当前所在的上下文；租户主体只能在自己的租户里模仿；平台主体可指定租户（目标须是该租户的注册地用户或成员）或平台。不能模仿自己，不能在模仿态里再模仿；一条原会话同时只挂一条模仿会话，还没结束时再发起是 `IDENTITY_CONFLICT_015`（先 `impersonation.stop`，或等它到期）。权限码 `identity.impersonation.start`，开始与结束都进登录日志。

**权限上限**：不能模仿超级管理员；除平台侧持 `*` 的超级管理员外，发起人不能模仿持 `*` 的账号，目标在目标上下文持有的权限码都要在发起人手里。

**二次验证**：发起本身要求发起人 5 分钟内认证过，过了即 401 `SECURITY_DENIED_007`，前端弹验证框、通过后重放。模仿会话的令牌没有 `auth_time`、带 `act`，声明或配置了二次验证的操作一律 403 `SECURITY_DENIED_008`（见[二次验证](#二次验证)），在模仿态里再发起模仿也是它。

**模仿态拒绝的权限码**：接管账号（重置密码、重置双因素、锁定、登录策略）、变更授权（角色的修改、授予、指派、继承，用户直授，用户数据范围，委托的新建、撤销与删除，[子账号](#子账号)的新建、修改与重置）、销毁数据（删除用户、角色、租户，初始化独立库）、OAuth 应用的修改（含重置客户端密钥）。持 `*` 也拦，`auth.permissions` 也不返回这些。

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

## 登录 IP 白名单

每个账号可以限定只从哪些地址登录和使用，名单为空（缺省）即不限。条目是单个 IP 或 CIDR 网段，IPv4 与 IPv6 都行，最多 50 条，与开放接口的 IP 白名单同一套写法。

| 谁来设 | 操作 | 说明 |
| --- | --- | --- |
| 本人 | `profile.login-ip-allow-list` / `profile.update-login-ip-allow-list` | 个人中心「安全设置」，登录即可，改要[二次验证](#二次验证)，模仿态不能改。整份替换，名单非空时必须含本人当前的地址，否则 `IDENTITY_VALIDATION_034` |
| 管理员 | `users.login-policy` / `users.set-login-policy` | 与[登录策略](#登录策略)同一处、同一个权限码。`loginIpAllowList` 不传即不改，空数组即清掉；不要求含管理员或对方当前的地址 |

保存立即生效：名单外的其他会话当场吊销（原因 `login-ip-allow-list`）并收到 `ForceLogout`。之后在三处核对，不在名单里都是 `IDENTITY_DENIED_030`，文案带着来源地址：

| 时机 | 说明 |
| --- | --- |
| 登录与切换租户 | 登录守卫，各种登录方式都过，开会话之前判定；记一条失败的登录日志 |
| 每次调用 | 会话门禁，名单随会话一起缓存；名单外只放行 `auth.logout`。Hub 连接同样核对 |
| 续签 | `auth.refresh` 拒绝但不吊销会话，回到名单里的地址就能接着用 |

- 模仿会话看发起人的名单，不看被模仿者的。
- 认不出来源地址时，设了名单的账号一律拒绝。
- 开放接口的签名调用看的是凭证归属人的开放接口白名单，与这里互不影响。

把自己锁在外面时由管理员在用户管理里清掉名单。没有别的管理员能登录时，把配置项 `BasicApp:Auth:LoginIpAllowListEnabled` 设为 `false` 后重启：全部账号暂停核对，名单照常保留、可以修改，改好再打开。

## 在线用户与会话管理

| 操作 | 权限 | 说明 |
| --- | --- | --- |
| `sessions.list` | `identity.sessions.read` | 一行一个有效会话：只看当前一侧，租户一侧按数据范围收窄，IP 遮掩，标出是否持有实时连接 |
| `sessions.summary` | `identity.sessions.read` | 有效会话数、有会话的用户数（同样按数据范围收窄）与持有实时连接的用户数 |
| `sessions.revoke` | `identity.sessions.revoke` | 批量吊销，可带给被下线用户看的原因；看不到的会话逐项 `IDENTITY_NOTFOUND_002`，调用方自己当前的会话逐项 `IDENTITY_CONFLICT_005` |
| `profile.sessions` / `profile.revoke-session` / `profile.revoke-other-sessions` | 登录即可 | 个人中心的「登录设备」：只按本人，不分侧、不套数据范围 |
| `profile.secure-account` | 登录即可 | 「不是我」：下线本人除当前会话外的全部会话（连同本人发起、还没结束的模仿会话），取消全部可信设备（含这一台）；返回下线与取消的数量，之后应立即改密；模仿会话不能做 |

### 用户详情

`users.detail`（`GET /api/users/{id}:detail`，`identity.users.read`，可带 `timeZone` 按时区分天，缺省 UTC）给管理员看一个人的账号与活动，可见范围同 `users.get`：

| 字段 | 内容 |
| --- | --- |
| `user` | 资料（字段安全同样套用） |
| `security` | 邮箱与手机验证状态、双因素、是否锁定（管理员锁定或登录失败锁定期内）、锁定截止时间、连续失败次数、信任中的设备数；[外部成员](./multi-tenancy#外部成员)为空，账号由其注册地维护 |
| `today` | 今日登录次数、访问次数、在线时长，只算当前一侧；平台看租户的用户时为空 |
| `currentSession` | 这一侧最近活动的会话（IP 遮掩，模仿会话不算）；没有有效会话时为空 |

## 安全通知

账号上发生下面这些事时，Identity 经 Notification 的站内投递给本人发一条安全站内信：类型是安全（前端弹警告色卡片），不看通知偏好，按本人的界面语言（没存语言的按触发这次调用的区域）；只进本人的收件箱，不出现在通知公告管理里；投递失败只记日志，不挡业务。收件箱与推送都按侧，提醒别的设备时投到那些会话各自所在的一侧、每侧一条，那一侧在线的端实时收到；运维支持成员在租户一侧不是收件人，投到那一侧的提醒落空。

| 时机 | 通知 | 投到 |
| --- | --- | --- |
| 登录（五种登录方式都算），这台设备没登录过这个账号（账号第一次登记设备不算） | 「账号在新设备登录」（高危） | 别的设备会话所在的各侧，别处没登录着即新会话这一侧 |
| 登录，这台设备登录过、但地点与它上次登录的不同 | 「账号在新的地点登录」 | 同上 |
| 登录，别的设备上还登录着 | 「账号在其他设备登录」 | 别的设备会话所在的各侧 |
| 登录，以上都不是 | 「登录成功」 | 新会话这一侧 |
| 第二步用恢复码通过 | 「用恢复码完成了登录」，带还剩几个（高危） | 新会话这一侧 |
| 连续登录失败、账号临时锁定 | 「账号已被临时锁定」，带锁定分钟数（高危） | 登录的这一侧 |
| 一次登录的第二步连错到 `twoFactorFailureThreshold` 次（票据先作废的按作废时算） | 「两步验证连续失败」（高危） | 登录的这一侧 |
| 二次验证连错用完、会话被吊销 | 「敏感操作的身份验证连续失败」（高危） | 那个会话所在的一侧 |
| 作废的刷新令牌被再次使用、会话被吊销 | 「登录凭证疑似被复制」（高危；模仿会话不发） | 那个会话所在的一侧 |
| `auth.logout` | 「账号在其他设备退出登录」，带退出的那台设备；退出的这台设备先断开实时连接，收不到它 | 退出的这一侧与别的设备所在的各侧 |
| `sessions.revoke` 下线别人的会话 | 「登录会话被强制下线」，带那台设备与管理员填的原因 | 那个会话所在的一侧 |
| `profile.change-password` / `profile.change-username` | 「密码已修改」/「用户名已修改」 | 当前一侧 |
| `auth.reset-password` 找回密码 | 「通过找回密码重设了密码」（高危） | 账号的注册地 |
| `profile.enable-two-factor` / `profile.disable-two-factor` | 「开启了双因素认证」/「关闭了双因素认证方式」（关闭是高危） | 当前一侧 |
| `profile.generate-recovery-codes` | 「重新生成了恢复码」（高危） | 当前一侧 |
| 管理员 `users.reset-password` / `users.reset-two-factor` / `users.lock` / `users.disable` / `users.revoke-trusted-devices` | 「管理员重置了你的密码」「账号已被管理员锁定」「可信设备已被取消」等（取消可信设备之外都是高危） | 管理员的这一侧 |
| `profile.link-external` / `profile.unlink-external` | 「绑定了第三方账号」/「解绑了第三方账号」 | 当前一侧 |
| `my-passkeys.create` / `my-passkeys.delete` | 「账号添加了通行密钥」/「账号删除了通行密钥」 | 当前一侧 |
| `my-api-credentials.create` / `rotate-secret` / `delete` | 「新建了 API 凭证」/「API 凭证密钥已滚动」/「删除了 API 凭证」，带凭证名与 AppKey | 当前一侧 |

另有强制改密与密码过期的提醒（见上文）与模仿登录的通知（`notifyTarget`）。

- **点开去哪里**：登录、恢复码登录、锁定、两步验证与二次验证连续失败、登录凭证疑似被复制、关闭双因素、重新生成恢复码与找回密码这几条链接到个人中心的「不是我」（`/profile?tab=devices&notMe=1`），打开即确认处置（`profile.secure-account`）；其余链接到个人中心。
- **邮件**：系统参数 `identity.security-alerts`（只认平台的）的 `email` 缺省打开，标了高危的一并发邮件到本人已验证的邮箱，按本人的邮件偏好筛，标题带站点名；没配邮件或没验证邮箱即只有站内信。
- **冷却**：锁定、第二步连错、二次验证用完、登录凭证疑似被复制、新设备与异地这些被动触发的提醒，同一账号同一类在 `cooldownMinutes`（缺省 15，0 到 1440，0 即每次都发）内只发一条；本人主动做的事每次都发。
- **失败的调用也发**：锁定、验证失败与令牌被复制发生在失败的调用里，提醒另起一次调用独立提交，不随原调用回滚。
- 只提醒、不踢人：同时登录几端由[登录策略](#登录策略)决定，被它挤掉的会话也先收到登录提醒，再收到 `ForceLogout`。新设备按[可信设备](#可信设备)一节的设备 Cookie 判断，清掉 Cookie 或换了浏览器即新设备。

## 其他调用方怎么认证

不是每个调用方都是坐在浏览器前的人。下面三种调用方不走本页的登录，各有各的凭据：

| 调用方 | 凭据 | 以谁的身份 | 详见 |
| --- | --- | --- | --- |
| 服务端到服务端的开放接口（`open.*` 操作） | 个人中心申请的 AppKey 与密钥，请求逐个签名 | 凭证的归属人 | [开放平台](./open-api) |
| 接入本系统单点登录的第三方应用 | OAuth 2.0 授权码 + PKCE，本系统是 OIDC 提供方 | 只拿身份：令牌只认 userinfo 与 id_token，后台接口不认 | [开放平台](./open-api) |
| 进程外插件回调宿主操作 | 宿主为插件建立的调用通道（认证方案 `Plugin`） | 插件主体（主体 ID 是清单 ID），只持有平台批准的 `callback:<权限码>` | [插件](./plugins) |

## 进阶与大型项目建议

- **多实例必须共用缓存。** 会话门禁缓存、图形验证码、两步验证票据、验证码、登录节流与锁屏计数都在共享缓存里，同一账号的核对排队靠分布式锁。只配一台时进程内实现就够；多实例部署要配 Redis（绑定 `cache`），否则各实例各算各的：节流被分摊、一台上吊销的会话在另一台上最多再活一个门禁缓存周期。见[集群部署](/deployment/cluster)。
- **令牌密钥。** `XiHan:Security:Jwt:Secret` 至少 32 字节，所有实例同一份，不进代码库（用环境变量或配置中心）。换密钥会让已签发的访问令牌全部失效，刷新令牌不受影响：前端下一次刷新即可拿到新签的令牌。
- **令牌时长的取舍。** 访问令牌越长，单个令牌泄露的窗口越大，但会话门禁照样能立即拦下已吊销的会话；刷新令牌（会话）越长，用户越少重新登录。对外系统可以把 `AccessTokenMinutes` 调到 15 到 30 分钟，内网系统维持缺省即可。
- **反向代理与真实地址。** 节流、自动封禁、登录地点、登录 IP 白名单与访问策略都按客户端地址计，放在反向代理后要配好 `BasicApp:ForwardedHeaders`，否则所有人都是代理的地址，同一地址跨账号的失败上限很快被占满，大家一起被节流。见[反向代理与 HTTPS](/deployment/nginx)。
- **通行密钥与域名。** 依赖方 ID 定下来就别改（换域名已登记的全部失效）。前端有几个域名时，依赖方 ID 取它们共同的上级域名（WebAuthn 要求依赖方 ID 是来源的域名本身或它的上级），各个来源逐个写进 `XiHan:Security:WebAuthn:Origins`。
- **高价值账号。** 平台管理员与租户管理员的角色勾「要求开启双因素」，再用登录策略限制同时登录的设备数，固定办公地点的加上登录 IP 白名单；超级管理员只在必要时使用，日常运维另建受限的平台账号。
- **审计。** 每一次登录、第二步、二次验证、切换租户、模仿的开始与结束都进登录日志，失败的调用回滚了也照样记，见[日志审计](./logging)。

## 扩展与二次开发

| 想做的事 | 怎么做 |
| --- | --- |
| 接入一类外部组织（经销商、门店） | 平台运营在字典 `identity.external-party-categories` 里加类别、项值填首页，业务包按类别编码认它；权限码标 `external: true`，实体的「所属外部主体」列登记到维度 `identity.external-party`（见[数据权限](./data-permission#业务维度)） |
| 登录时加一道自己的判定 | 实现 `Contracts` 的 `ILoginGuard`（`CheckAsync` 在开会话之前判定，失败即不签发、错误原样返回给调用方；`RecordFailureAsync` 在认证失败时计数），在 Feature 里登记；各种登录方式开会话之前与切换租户之前都会调用全部登录守卫 |
| 新增一家第三方登录 | 提供方是 Identity 内置的协议实现（`IExternalLoginProvider`），协议类型由 `ExternalProviderTypes` 认，不是配置能扩展的：要在 Identity 包里实现协议并登记类型 |
| 让某个操作要求二次验证 | 在 `[Operation]` 上写 `StepUpMaxAge = StepUpMaxAges.Sensitive`；只想在部署里加严的，用「二次验证规则」页 |
| 要第三方系统以本系统账号登录 | 不要自己发 JWT，在「应用管理」里建 OAuth 应用，走 OIDC（见[开放平台](./open-api)） |

改了登录相关的行为，相应的集成测试在 `backend/test/XiHan.BasicApp.Integration.Tests`：`AuthFlowTests`、`LoginByCodeTests`、`PasskeyTests`、`ExternalLoginTests`、`TwoFactorCodesTests`、`TwoFactorEnforcementTests`、`StepUpTests`、`ImpersonationTests`、`ForcePasswordChangeTests`、`PasswordPolicyTests`、`LoginGuardTests`、`LoginIpAllowListTests` 等。

## 常见问题

::: details 登录一直报 IDENTITY_UNAVAILABLE_001
是登录节流或同一账号的核对排队：响应带 `retryAfter`，等过这个秒数再试。放在反向代理后又没配 `BasicApp:ForwardedHeaders` 时，所有人共用代理的地址，`LoginThrottleIpLimit` 很快就满。
:::

::: details 改了权限或角色，前端为什么没变
令牌里的 `role` 只在签发时（登录、刷新、切换租户、激活角色）写入，新指派的角色等下一次刷新才进令牌；解除与到期立即生效，因为判定取的是令牌里的角色与有效指派的交集。前端重新取 `auth.permissions` 就能看到新的菜单与按钮。
:::

::: details 多实例部署后被踢下线的用户还能用一会儿
多实例没配 Redis 时会话门禁的缓存各实例一份，吊销只清掉了发起吊销那一台的缓存。配上共享缓存即可，见[进阶与大型项目建议](#进阶与大型项目建议)。
:::

::: details 第三方登录回调报地址不匹配
在第三方后台登记的回调地址要与 `CallbackBaseUrl` + `/api/oauth/{名称}/callback` 完全一致；不配 `CallbackBaseUrl` 时取请求的来源，经反向代理时要转发头正确。
:::

::: details 通行密钥按钮不出现
三件事都要满足：宿主配了 `XiHan:Security:WebAuthn`（依赖方 ID 与来源），系统参数 `identity.login-methods` 列出了 `passkey`，浏览器访问的域名与依赖方 ID 一致。
:::

## 延伸阅读

- [概念：JWT、OAuth 2.0 与 OIDC](/concepts/authentication)
- [权限管理](./permission) · [访问策略与权限条件](./access-policy) · [多租户 SaaS](./multi-tenancy)
- [开放平台](./open-api) · [实时推送](./realtime) · [日志审计](./logging)
- [前端权限与脱敏](../frontend/permission)
