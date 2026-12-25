来源：https://basicapp.docs.xihanfun.com/backend/messaging

# 消息通知

本页讲 Notification 包怎么把一条消息送到人：站内通知与收件箱、消息模板，以及邮件、短信、群机器人、Telegram 机器人几条通道。适合要给用户发消息的后端开发者，以及配置发信通道、维护模板的运营人员。

Notification 包（Tier 2）负责以上全部；推送到浏览器经 Realtime 包的 `IRealtimePush`，见[实时推送](./realtime)。别的包只经 Contracts 的接口使用它，没装或没配通道时各包照常工作。

## 概念

### 通道一览

| 通道 | 送到哪里 | 记录 | 适合 |
| --- | --- | --- | --- |
| 站内通知 | 用户的收件箱、顶栏通知中心、横幅与弹窗 | `SysNotification` + 每人一条 `SysUserNotification` | 公告、待办、账号安全提醒 |
| 邮件 | SMTP | `SysEmail` | 验证码、重置密码、正式通知 |
| 短信 | 阿里云、腾讯云 | `SysSms` | 验证码、紧急通知 |
| 群机器人 | 钉钉、飞书、企业微信群 | `SysBotMessage` | 运维告警、团队广播 |
| Telegram | Telegram 群与私聊，带交互命令 | `SysBotMessage` + 出站审计 | 海外团队、需要在聊天里操作的场景 |

一条通知公告可以同时选多个通道：站内之外，按渠道给接收人另发邮件、短信，或往群里发一条。

### 应用表即发件箱

邮件、短信与机器人消息不是在请求里直接发出的。业务调用只往发送记录表里写一条「排队中」的记录，和业务数据在**同一个事务**里提交；后台的发送循环再把它领出来发。这就是应用层的发件箱。

<PlatformMessageDispatchDiagram />

这样做的理由：

- **不丢**：业务成功了消息一定在表里；SMTP 慢或服务商抖动不会拖垮请求，也不会让请求失败。
- **不多发**：业务回滚了记录也不在，不会出现「操作失败但验证码已经发出」。
- **可见可控**：发送记录可以查询、重发、取消，运营能直接看到哪条没发出去、为什么。
- **多实例安全**：领取用条件更新把「排队中」改成「发送中」，改到即领到，多个实例只有一个能领到同一条。

代价是**至少一次**：服务商已经收下、但「已发送」还没写回时进程挂了，重启后这条会在 `StuckAfter`（缺省 10 分钟）之后改回排队中再发一次。验证码这类重复无害的消息可以接受；对重复敏感的业务（扣费通知）要在内容或接收端带去重标识。

### 模板与品牌

所有通道的正文都经模板渲染：按模板编码取当前一侧（租户）启用的模板，没有再取平台的。模板变量 `brand` 调用方没传时，取发送这一侧站点设置里的系统名（经 Contracts 的 `ISiteBrand`），所以租户发出的消息自动带它自己的品牌。

## 快速开始

别的包要发邮件或短信，注入 Contracts 的 `IMessageSender`，按模板入队（下例的 `order-shipped` 是业务包自己在种子里写的模板）：

```csharp
// 在操作里调用：发送记录写进当前工作单元，随业务一起提交
if (!await sender.CanSendAsync(context, MessageKind.Email, "order-shipped"))
{
    // 这一侧与平台都没有启用的缺省配置或模板：按业务决定跳过还是报错
}

var queued = await sender.EnqueueAsync(context, new OutgoingMessage(
    MessageKind.Email,
    To: user.Email,
    TemplateCode: "order-shipped",
    Parameters: [new("orderNo", order.Number)],
    ReceiverId: user.Id));
if (queued.IsFailure)
{
    return queued.Error!;   // 模板不存在、渲染失败或没有可用的配置，不写记录
}
```

`OutgoingMessage` 还可带 `BusinessType` 与 `BusinessId`，发送记录页按它们筛选；业务类型 `identity.verification`（`MessageBusinessTypes.Verification`）的记录按验证码处理，正文不回显。

要给一组用户投站内信，注入 Contracts 的 `IInboxDelivery` 调 `DeliverAsync(context, InboxMessage)`：类别 `Todo`（审批待办、抄送、流程故障，按收件人的站内偏好过滤）或 `Security`（账号安全提醒，不看偏好），投在调用所在的一侧，提交之后实时推送，返回实际送达的人数。

## 站内通知 {#站内通知}

### 通知公告

`SysNotification`（租户库实体）：标题、正文（`Text` / `Markdown` / `Html`）、类型（`System`、`Security`、`Business`、`Todo`、`Emergency`）、优先级（`Low`、`Normal`、`High`、`Urgent`）、图标、链接、业务类型与 ID、投递渠道、目标、展示方式与生效 / 到期时间。HTML 正文渲染前净化：去掉脚本、事件处理器、`javascript:` 链接、`<style>` 与表单控件，行内样式保留。

| 维度 | 取值 |
| --- | --- |
| 目标 | `All`、`Role`、`Department`（含下级）、`User`；接收人经 Contracts 的 `IRecipientSource` 解析，再按接收人的通知偏好过滤。平台另有投给租户的 `AllTenants`、`Editions`（按套餐）、`Tenants`（指定租户），见[群发到租户](#群发到租户) |
| 展示 | 普通、横幅（`IsBanner`）、弹窗（`IsPopup`） |
| 阅读 | 需确认（`NeedConfirm`）、强制阅读（`IsMandatory`，前端路由守卫据此拦截） |
| 渠道 | `InApp`、`Email`、`Sms`、`Bot`，可多选 |

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `notifications.list` / `get` / `read-stats` / `recipients` | `notification.notifications.read` | 阅读统计、接收人与阅读确认状态 |
| `notifications.create` / `update` / `delete` | `notification.notifications.create` / `update` / `delete` | 缺省存草稿；`publishImmediately` 另要发布权限（`NOTIFICATION_DENIED_001`） |
| `notifications.publish` | `notification.notifications.publish` | 解析接收人、写收件箱，提交后按人推 `ReceiveNotification`，并按渠道入队；重复发布 `NOTIFICATION_CONFLICT_001`，找不到接收人 `NOTIFICATION_VALIDATION_004` |
| `notifications.remind` | `notification.notifications.publish` | 再推给未读或未确认的接收人；草稿 `NOTIFICATION_CONFLICT_002` |
| `notifications.tenant-deliveries` | `notification.notifications.read` | 群发的逐租户投递：状态、接收 / 已读 / 确认人数、失败原因；不是群发 `NOTIFICATION_CONFLICT_012` |
| `notifications.redeliver` | `notification.notifications.broadcast` | 把失败的租户（缺省全部，或指定租户 ID）改回排队，作业随即重投 |

发布的进度经 `TaskProgress` 推给发布人：开始与失败由工作单元之外的 `PublishProgressMiddleware` 立即发出（回滚、异常都会收尾），成功随提交发出，见[实时推送](./realtime#任务进度)。

### 群发到租户 {#群发到租户}

平台的通知公告可以投给租户：目标选全部租户（`AllTenants`）、按套餐（`Editions`，目标 ID 是套餐 ID）或指定租户（`Tenants`，目标 ID 是租户目录的 ID），另选每个租户里发给谁（`TenantAudience`：缺省 `AllUsers` 全部正常账号，`Admins` 只发租户所有者与 `admin` 角色的成员）。

- 只在平台一侧（租户一侧 `NOTIFICATION_VALIDATION_019`），新建、修改与发布另要权限 `notification.notifications.broadcast`（`NOTIFICATION_DENIED_003`）；不能选机器人渠道（`NOTIFICATION_VALIDATION_020`，群机器人是各租户自己的）；选的套餐或租户不存在 `NOTIFICATION_VALIDATION_021`。
- 发布只在平台库按目标挑出生效的租户、每家写一条排队的投递记录（`sys_notification_tenant_delivery`），返回的 `tenantCount` 是家数；提交后立刻排一次作业 `notification.broadcasts.deliver`（另每 5 分钟兜底一次），每批 50 家逐家经 `ITenantScopeRunner` 以该租户身份写一份副本进它的通知公告与收件箱，按人推送、按渠道入队，与租户自己发布的一样。租户库里的副本记着来源，租户的通知公告列表不列出，按 ID 的查看、统计、提醒与删除都当作不存在；收件人在「我的消息」里照常阅读、确认。
- 投不进的租户（独立库未就绪 `RUNTIME_UNAVAILABLE_008`、找不到接收人等）记为失败并留下原因，不影响其他租户；修好后在运营数据里重投（`notifications.redeliver`），已写过副本的租户不会重复投递。
- 运营数据（`notifications.read-stats` 的 `tenants`）汇总目标、已送达、失败与排队的家数；接收、已读与确认人数由作业 `notification.broadcasts.stats` 每 10 分钟从各租户数一次写回投递记录（只数 30 天内送达的），`statsAt` 是最近一次的时刻。群发的接收人在各租户里，没有接收人名单与提醒（`NOTIFICATION_CONFLICT_013`）。
- 删除群发即撤回：投递记录改为撤回中，作业逐家删掉副本连同收件箱条目，删完记为已撤回。

### 收件箱

`SysUserNotification` 是按人的投递记录，「消息中心 › 我的消息」页与顶栏通知中心都读它。全部是自助操作（只要求登录）：

| 操作 | 说明 |
| --- | --- |
| `inbox.list` | 我的消息 |
| `inbox.banners` / `inbox.popups` / `inbox.mandatory` | 未读横幅、还没弹过的弹窗、待强制阅读 |
| `inbox.mark-read` / `mark-all-read` / `confirm` / `mark-popup-shown` | 已读、全部已读、确认、弹窗已展示 |
| `inbox.delete` | 删除自己的投递 |

别的包经 Contracts 的 `IInboxDelivery` 直接投递的站内信（工作流的待办、Identity 的安全提醒）记为系统投递，只在本人的收件箱里：通知公告的列表不列出，按 ID 的查看、统计、提醒与删除都当作不存在。

### 通知偏好

个人中心的 `profile.notification-preference` / `profile.update-notification-preference`（Identity）：按渠道与类别开关接收，两者都开着才收；没设置过的用户缺省全收。偏好存在平台库，跟着账号走、不分租户；Notification 发布与扇出时经 Contracts 的 `INotificationPreferences` 过滤接收人。

## 消息模板 {#消息模板}

`SysMessageTemplate`（平台库实体，按 `OwnerTenantId` 分侧）：编码、渠道、主题、正文、是否 HTML、变量说明。模板引擎是 Scriban，变量写作 `{{name}}`。

| 渠道 | 主题 | 正文 |
| --- | --- | --- |
| `Email` | 有 | 纯文本或 HTML |
| `InApp` 站内通知 | 有（作通知标题） | 纯文本 |
| `Sms` | — | 纯文本 |
| `Bot` 机器人 | — | [Markdown](#机器人的正文) |

- **租户优先、平台回退**：发送时先找当前一侧启用的同编码模板，再找平台的；都没有即这个渠道不可用。
- 租户的模板列表同时列出平台模板（`isPlatform`），平台模板对租户只读（改删给 `NOTIFICATION_DENIED_002`），租户新建同编码即覆盖。
- 机器人渠道的模板还分语言，见[多语言](#机器人的语言)。
- 模板按侧 × 渠道 × 编码缓存 10 分钟，增删改即失效（见[缓存与异步](./caching#缓存时长与失效)）。
- **安全限制**：模板不能加载别的文件，循环与递归有上限，语法树限深（保存与渲染前都判），一次渲染最多 5 秒；HTML 模板里的参数值先做 HTML 编码，参数里的尖括号不会变成标签。

平台种子 `notification.templates` 写 11 个模板，只首写、之后归运营：

| 编码 | 渠道 | 用途 |
| --- | --- | --- |
| `auth-email-login-code` / `auth-sms-login-code` | 邮件 / 短信 | 登录验证码 |
| `auth-email-verification-code` / `auth-sms-verification-code` | 邮件 / 短信 | 绑定、换绑、两步验证的验证码 |
| `auth-password-reset` | 邮件 | 重置密码 |
| `auth-welcome` | 邮件 | 注册欢迎 |
| `notification-email` / `notification-sms` | 邮件 / 短信 | 通知公告选了邮件、短信渠道时 |
| `notification-bot` | 机器人 | 通知公告选了机器人渠道时（变量 `title / content / link / brand`） |
| `auth-login-ban` | 机器人（中文、英文各一份） | [登录封禁告警](./access-policy#登录封禁告警)（变量 `ip / window / failures / minutes / brand`） |

操作 `message-templates.list / get / create / update / delete`，权限 `notification.message-templates.*`。

## 邮件与短信

| 配置 | 实体 | 操作 / 权限 | 说明 |
| --- | --- | --- | --- |
| 邮件 | `SysEmailConfig` | `email-configs.*` / `notification.email-configs.*` | SMTP（MailKit），可配多个通道，`set-default` 设缺省；连接过[出站地址策略](../configuration#xihan-security-outbound)，内网中继要放行 |
| 短信 | `SysSmsConfig` | `sms-configs.*` / `notification.sms-configs.*` | 阿里云、腾讯云，直接签名调用、不引 SDK；模板编码到服务商模板的映射在配置里登记 |

- **平台代发**：租户没有可用通道时用平台的配置发出；机器人不回落（租户的通知不进平台的群）。
- 密钥经 `ISecretProtector` 加密存放，不回显。改通道的地址（SMTP 的主机、端口，关掉加密或不再验证书）时，留空的口令不再保留，要重新填（`NOTIFICATION_VALIDATION_016`），防止把旧口令发给新主机。
- 发送记录「消息中心 › 邮件短信」：`emails.list / get / resend / cancel / delete`，`sms.*` 同（权限 `notification.emails.read / resend / delete`，`cancel` 用 `resend` 的权限；短信同理）。重发把已结束的记录改回排队中、尝试次数清零；取消只对排队中的有效；发送中的不能删。
- 验证码（业务类型 `identity.verification`）的记录不返回正文与参数，发送结束即清空，也不能重发：读发送记录的权限不能拿它接管账号。

## 群机器人

`SysBotConfig`：钉钉、飞书、企业微信群机器人的 Webhook（含签名密钥），两侧都能配，可以配多个、每个服务商设一个缺省。通知选了机器人渠道时按模板 `notification-bot` 渲染，给本侧每个服务商的缺省机器人各写一条；平台一侧另给每个启用的 Telegram 机器人的广播群各写一条。

### 机器人的正文 {#机器人的正文}

机器人渠道的模板一律写 Markdown，钉钉、飞书、企业微信与 Telegram 共用一份，发送时各用平台自己的 Markdown 消息：

| 平台 | 消息类型 | 留意 |
| --- | --- | --- |
| 钉钉 | `markdown` | 会话列表里的标题取正文第一行；官方只列了标题、引用、加粗、斜体、链接与图片 |
| 飞书 | 卡片里的 Markdown 组件 | 安全关键词显示在卡片标题里 |
| 企业微信 | `markdown` | 最长 4096 字节；不认斜体、列表与代码块 |
| Telegram | 富消息 `sendRichMessage` | 标准 Markdown 都认，点一下等宽文字就复制 |

- 四个平台都认的是标题、加粗、链接与引用，模板先用这几种。单个换行就是换行，不用空一行。
- 空串与没给一样算没有值，可以用 `{{ if link }}…{{ end }}` 决定显示哪一段。
- 变量值里的尖括号只当文字显示，不会变成标签；星号、下划线这类 Markdown 记号会生效。
- 通知公告的正文先转成 Markdown 再放进模板：富文本留下分段、列表与链接，图片只留替代文字。

### 多语言 {#机器人的语言}

机器人渠道的模板分语言：同一个编码可以每种语言各建一份（应用的十种语言），新建时选，建好不改；其他渠道不分语言。每个群按自己的语言收：

1. Telegram 会话用 `/language` 选过的语言（存在 `sys_telegram_chat`）；
2. 没选过，用机器人的「缺省语言」（两类机器人都能设，不设是简体中文）；
3. 没有这种语言的模板，用简体中文那份，再没有取排序最前的。

租户只要有一份启用的同编码模板就只用租户的，不与平台的混着用，所以覆盖平台模板时要把用到的语言都建上。

Telegram 的消息在模板有两种以上语言时，下面带换语言的按钮。群里谁都能点，**全群一起换**：按新语言重新渲染，原消息就地改掉。这只换这一条，群以后收到的仍按上面的次序。

机器人自己的提示（`/help`、绑定、没有权限等）也用会话的语言，10 种语言都有。

### 按钮 {#机器人的按钮}

业务包发机器人消息时可以带按钮，有两种：

| 按钮 | 点了以后 | 谁能点 |
| --- | --- | --- |
| `BotButton.Link(文字, 网址)` | 打开网页 | 所有人 |
| `BotButton.Run(文字, 动作编码, 参数, 样子)` | 执行登记的动作，在群里回一句结果和处理人 | 只有这个机器人的管理员 |

- 按钮文字写消息键就按消息的语言翻译，写别的原样显示；样子有缺省、主要、绿色、红色四种。
- 只有 Telegram 有按钮。钉钉、飞书与企业微信把链接接在正文后面，动作不显示。
- 动作按钮每条消息只受理一次：第一个点的人占住它，做成之后按钮去掉，后面再点的人看到是谁处理的。动作失败就整次回滚，原因只弹给点的人看，可以再点。
- 发送记录过了保留天数被清理后，旧消息上的按钮点了提示已失效。
- 主机名里没有点的网址（`localhost`、内网短名）Telegram 会拒收整条消息，这种链接不做成按钮。
- 通知公告的链接是完整网址时，Telegram 的消息下面带「查看详情」。

内置的动作有[解除登录封禁](./access-policy#登录封禁告警)。加自己的见[扩展与二次开发](#扩展与二次开发)。

Webhook 地址本身带凭据：经 `ISecretProtector` 加密存放，响应只给主机（如 `https://oapi.dingtalk.com/***`），修改时交回这个值即保留原地址；差异日志打码，请求日志不记。解不开（数据保护密钥变了，或是没加密的数据）时不当明文用：响应只给 `***`，发送失败并在记录里写明原因，交回遮过的值报 503 `NOTIFICATION_UNAVAILABLE_004`，重新填完整地址即恢复。

操作 `bot-configs.list / get / create / update / set-default / delete`，权限 `notification.bot-configs.*`。

## Telegram 机器人 {#telegram-机器人}

`SysTelegramBot`：平台托管（权限码只在平台一侧），可以有多个机器人，令牌加密存储、不回显，带管理员、群组白名单、命令白名单与广播群。

### 接收方式：Webhook 与长轮询

平台参数 `notification.telegram`（JSON）管总开关（缺省关）、Webhook 对外根地址、刷新周期与网络（代理、Bot API 根地址、超时），运行中改了下一个刷新周期生效；自建 Bot API Server 的主机要在 `XiHan:Security:Outbound:AllowedHosts` 放行。

| | Webhook | 长轮询 |
| --- | --- | --- |
| 怎么开 | 配了 Webhook 根地址 | 没配根地址 |
| 怎么收 | Telegram 回调 `{根地址}/webhooks/telegram/{botName}`，按请求头核对 secret token（加密参数 `notification.telegram.webhook-secret-token`），不对即 401 | 调 `getUpdates`，超时 `BasicApp:Notification:Telegram:PollingTimeoutSeconds`（缺省 50 秒） |
| 多实例 | 各实例都能收回调，不选主 | 按框架调度的领导租约选主（资源 `notification.telegram.polling`），只有持有者轮询 |
| 交接 | 不丢也不重复 | 持有者挂了，最迟一个存活时长后另一个接手 |
| 要求 | 有公网可达的 HTTPS 地址 | 能出站访问 Bot API |
| 适合 | 生产 | 开发与内网 |

Webhook 模式下 Telegram 是入站 Webhook 的一种接收方（见[开放平台](./open-api#入站-webhook)）：验过的立即 200 并交给后台处理，报文进入站报文页；JSON 坏、机器人没在运行的记成处理失败、可以重放，业务键是「机器人名称:update_id」。

长轮询的租约存活时长是 `BasicApp:Notification:Telegram:PollingLeaseTimeToLive`（缺省 30 秒），持有者每三分之一个存活时长续约；没选上的实例不调 Bot API、按同样的间隔争取，原持有者续不上即停下轮询。两种模式下同一个 Update 都按「机器人 + update_id」在共享缓存里去重（`DedupLifetime`，缺省 30 分钟）。

### 交互与出站

- 消息与回调按路由与守卫处理，内置命令 `/start`、`/help`、`/myid`、`/bind`、`/language`；处理器登记有误（命令重复、正则写错）启动即失败。
- `/language`（别名 `/lang`）看当前会话的语言，点按钮或带语言代码更换（如 `/language en-US`），`/language auto` 恢复缺省。私聊谁都能改，群里只有机器人管理员能改。它是常驻命令，不受群组白名单限制。
- 发文字时解析模式给 `markdown`（富消息）或 `html`，不给即纯文本。
- 出站发送带重试（`BasicApp:Notification:Telegram:Retry`），最终失败可私发管理员告警；被移出群、内容不对这类再试也没用的错误，发件箱一次就记失败。
- 图片与文件可以给地址、Telegram 的 `file_id`，也可以直接上传内容（`TelegramNotifier` 的 `SendPhotoAsync`、`SendDocumentAsync` 收 `TelegramFile`）。Bot API 的上限是图片 10 MB、文件 50 MB、说明 1024 个字符。

### 群内中英互译 {#群内互译}

机器人的「群内互译」打开后（缺省关），群里的消息含汉字就译成英文，其余译成中文，引用原消息回复译文。用的是缺省 [AI 提供商](./ai#提供商)，所以**群聊内容会发给那家模型厂商**，开之前先征得群里的人同意。

- 不译：命令、私聊、机器人发的消息、编辑过的消息，超过 2000 字的，以及只有单号、网址、金额或用户名的。
- 别的消息处理器先处理，已经接手的不再翻译；翻译了的消息不再触发兜底回复。
- 没译成（没有缺省提供商、模型不可用、等了 30 秒还没好）只记日志，群里不提示。AI 模块关掉时不翻译。
- Telegram 的机器人缺省只收命令与对它的回复，要在 BotFather 里关掉隐私模式（`/setprivacy`）再把机器人重新拉进群，才收得到普通消息。

操作 `telegram-bots.list / get / create / update / delete`，权限 `notification.telegram-bots.*`。

### 群绑定 {#群绑定}

`SysTelegramChatBinding`（平台库，按 `OwnerTenantId` 分侧）把一个群绑到某一侧的一个业务主体（主体类型 + 键），两侧各管自己的。

- **主体类型由业务包登记**：实现 Contracts 的 `ITelegramBindingOwner`（类型、名称的消息键、按关键字或键查本侧的主体），在 Feature 里 `services.AddTelegramBindingOwner<TOwner>()`；类型是小写的「包.资源」，写错或重复 Notification 启动即失败。
- **流程**：管理员在「集成中心 › 推送服务 › Telegram 群绑定」页选机器人与主体，生成一次性绑定码（有效 1–10080 分钟，缺省 60；明文只显示这一次，库里只存 SHA-256）→ 把机器人拉进群，在群里发 `/bind 绑定码`（页上给出的命令带 `@机器人用户名`：群开着隐私模式时机器人只稳定收到点名给它的命令）→ 绑定转为待确认，记下群名与发起人，码随即作废 → 管理员在页上确认后生效；随时可以解绑，没用掉的码也可以作废。
- `/bind` 只在群与超级群里认，是常驻命令（不受群组白名单限制）；码不对、用过或过期，群里已有待确认或已生效的绑定，都回一句提示。机器人的命令白名单里去掉 `bind` 即关掉这个机器人的群绑定。同一个机器人里一个群只能绑一个主体。
- 生效的群视同在群组白名单里。处理器从 `TelegramContext.Binding` 拿到所属侧、主体类型、主体键与显示名；处理器仍跑在平台调用里，按所属侧读写业务数据由处理器自己负责。
- 机器人模板按「绑定的所属侧 → 平台」找：`TelegramContext.RenderAsync(编码, 参数)` 取机器人渠道的模板、按会话的语言挑一份，所属侧有启用的同编码模板即用它，没有取平台的；没绑定的群与私聊只看平台的。渲染出来是 Markdown，用 `ReplyAsync(正文, "markdown")` 发出。

操作 `telegram-chat-bindings.list / create / confirm / delete`，生成绑定码时的选项 `telegram-chat-bindings.options` 与主体候选 `telegram-chat-bindings.owners`；权限 `notification.telegram-chat-bindings.read / create / confirm / delete`（两侧都有）。

## 保留清理

发送记录与系统投递的站内通知按平台参数 `notification.retention-days`（1–3650，缺省 180）保留，由作业 `notification.messages.cleanup` 每天 03:30（UTC）清理：已结束（已发送、失败、已取消）的邮件、短信与机器人消息记录连同 Telegram 出站审计删掉，排队中与发送中的再老也不动；系统投递的站内通知连同收件箱条目在平台与各租户删掉。管理员发的通知公告不清理，过了到期时间只是不再显示。见[定时任务](./scheduling#内建作业)。

## 多实例下的语义

部署配置见[多实例集群](/deployment/cluster)，这里只讲功能本身：

- **发送循环**：每个实例都有一个，领取靠条件更新，同一条记录只会被一个实例发出。新记录只唤醒写入它的那个实例，其他实例按 `DispatchInterval`（缺省 5 秒）轮询。
- **站内推送**：`ReceiveNotification` 经 Realtime 发出，没配 Redis 时只送到本实例上的连接；收件箱照常写入，别的实例上的用户刷新即可看到。
- **Telegram**：生产用 Webhook 模式，各实例对等；长轮询模式靠租约保证只有一个实例在调 `getUpdates`。

## 进阶与大型项目建议

- **发信通道单独限流**：服务商对发送频率有限制，量大时把批量通知拆成多次发布，或错开时间；发送循环每类每轮至多取 20 条。
- **验证码与通知分通道**：给验证码单独配一个邮件、短信通道并设为缺省，营销与通知用另一个，避免互相占额度。
- **监控失败率**：发送记录按状态筛选「失败」即可看到原因；把它纳入日常巡检，比等用户反馈「收不到验证码」早。
- **租户的通道**：租户自己配了通道就用自己的，账单与额度归租户；没配就由平台代发，平台要预留额度。
- **模板改动先在租户侧覆盖试一遍**：租户新建同编码模板即覆盖平台的，验证无误再改平台模板。

## 扩展与二次开发

- **发消息**：经 Contracts 的 `IMessageSender`（邮件、短信）与 `IInboxDelivery`（站内信），不要直接引用 Notification 的实体。
- **往群里发机器人消息**：注入 Contracts 的 `IBotMessenger`，用 `EnqueueAsync(context, new BotMessage(模板编码, 参数, 按钮))` 排队，发到当前一侧的缺省机器人与（平台一侧）Telegram 广播群，各用各的语言。平台没装通知包时没有这个服务，按可选依赖取。
- **动作按钮**：实现 `IBotAction`（编码习惯写「包.资源.动词」），在 Feature 里 `services.AddBotAction<T>()`。动作跑在平台一侧的一次独立调用里，返回的一句话发回群里，用 `BotActionRequest.Language` 写；编码重复启动即失败。样例看 Access 包的 `LoginBanAlert` 与 `LiftLoginBanAction`。
- **新增模板**：给自己的业务加模板时，在种子里按编码写平台模板（只首写），代码里按编码发；文案与变量说明写在模板的说明里。
- **Telegram 群绑定的主体**：实现 `ITelegramBindingOwner` 并 `AddTelegramBindingOwner<T>()`，绑定页即出现这一类主体（Identity 的外部参与方就是这样接入的）。
- **Telegram 命令与消息处理器**：处理器接口（`ITelegramCommandHandler`、`ITelegramCallbackHandler`、`ITelegramMessageHandler` 等）在 Notification 包里，依赖 Notification 的包在 Feature 里以作用域服务登记（`TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramCommandHandler, MyCommand>())`）。命令与别名重复、正则写错启动即失败。
- **套用消息模板**：自己的包要按同一套规则渲染模板时用 `TemplateRenderer.TryRender`（限时、限循环与嵌套深度），不另写渲染。
- **接收方订阅领域事件再发通知**：处理器按消息 ID 幂等；只能「至少一次」的通知要在同一事务里先写回执表，再投递站内信。

## 常见问题

**收不到验证码？**
先到「消息中心 › 邮件短信」按接收人查记录：没有记录说明没有可用的模板或通道配置；状态「失败」看原因（SMTP 认证、服务商拒绝、出站地址被拦）；一直「排队中」说明发送循环没在跑，查应用日志。

**租户能不能用平台的短信通道？**
能。租户没有可用通道时自动由平台代发；租户配了自己的就优先用自己的。

**Telegram 机器人没反应？**
看平台参数 `notification.telegram` 的总开关是否打开；Webhook 模式下看「集成中心 › 开放接口 › 入站 Webhook」里有没有 Telegram 的报文、验签是否通过；长轮询模式下多实例只有持有租约的那个在轮询。

## 延伸阅读

- [实时推送](./realtime) · [缓存与异步](./caching) · [开放平台](./open-api) · [系统设置](./settings)
- [前端实时通信](../frontend/realtime)
