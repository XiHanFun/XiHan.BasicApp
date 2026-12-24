# 系统设置

本页讲参数配置、字典、业务编号与站点设置这几类「运行时可调」的数据：它们各自解决什么问题、平台与租户怎么共享与覆盖、代码怎么读，以及多实例下的行为。适合要让自己的功能可配置的后端开发者，以及在后台调参数、维护字典与编号规则的运营人员。

Settings 包（Tier 2）提供参数配置、字典与业务编号，并通过 `Contracts` 的 `IConfigValueReader`、`IDictItemReader`、`INumberGenerator`、`IBusinessClock` 与 `ISiteBrand` 供其他包使用。三类都是平台库实体、实现 `IOwnedByTenant`：平台一份，租户可以有自己的；读共享，写只在本侧。

::: tip 和 appsettings 的区别
`appsettings.json` 的 `BasicApp:*` 是部署配置（改了要重启，见[配置参考](../configuration)）；本页的参数是运营配置，存在库里、后台改了即生效，租户可以覆盖。
:::

## 概念

### 三类运行时数据

| 类别 | 解决什么 | 例子 | 不适合 |
| --- | --- | --- | --- |
| 参数 | 一个键对应一个值的开关与策略，运营改了即生效 | 登录方式、密码策略、保留天数、站点名 | 部署相关、改了必须重启的（连接串、端口），这些放 appsettings |
| 字典 | 一组可维护的选项，供下拉与显示 | 客户等级、行业分类 | 代码里要按值分支的枚举：值一变代码就错，应当写成枚举 |
| 业务编号 | 按规则发出可读、唯一的单据号 | 订单号 `SO-20261203-0001` | 只要唯一、不给人看的主键，用 GUID 即可 |

把这些数据放在库里而不是配置文件里的好处是运营能自己改、租户能各自不同、改了不用发版；代价是多一次读库（由缓存承担）以及要防止被改坏（保存时按类型校验，写错的值直接拒绝）。

### 平台与租户：读共享、写本侧

平台建的是缺省值，租户在自己这一侧建同键的参数即覆盖它；读的时候先看当前租户的，没有再看平台的。这样平台改一次缺省值，没有覆盖的租户全部跟着变；某个租户要不同，只改它自己的那份。

| 类别 | 租户能看到 | 租户能改 | 覆盖方式 |
| --- | --- | --- | --- |
| 参数 | 平台的与本租户的 | 只有本租户的 | 同键覆盖；平台参数关了「允许租户覆盖」即拒绝 |
| 字典 | 平台的与本租户的 | 只有本租户的 | 不覆盖：字典码在平台与租户之间都不能重复 |
| 业务编号规则 | 本租户的与平台标为「供租户使用」的 | 只有本租户的 | 发号时先找本租户的规则，没有再找供租户使用的平台规则 |

有些参数只认平台的（如登录方式、密码策略、保留天数）：它们关系到整个系统的安全或资源，不允许租户各自放宽。

### 参数缓存

参数与字典项都是读穿缓存：按（侧、键）各存一份，放在共享缓存里 10 分钟，写入后在工作单元结束时失效（`settings:configs:`、`settings:dict-items:` 前缀，见[缓存与异步](./caching#缓存时长与失效)）。平台参数改了只失效平台那一份，租户读时照常先看自己的、再看平台的，不用逐个租户失效。加密参数在缓存里存的是密文，读出再解密。

## 参数配置

`SysConfig`：键、名称、分组、值、缺省值、数据类型、是否加密、是否内置、是否允许租户覆盖、状态、排序、说明。

| 规则 | 说明 |
| --- | --- |
| 键 | 3–128 位，创建后不可改；本侧唯一 |
| 数据类型 | `Text`、`Number`、`Boolean`、`Json`、`Array`，按类型校验值与缺省值；参数配置页的输入控件随类型换，不符的内容在字段下方当场报出，规则与后端一致 |
| 加密 | 值经 `ISecretProtector` 加密存放，不回显（`value` 为空、`hasValue` 标出）；更新时留空即保留原值；开关加密会就地加密或解密现值 |
| 租户覆盖 | 租户新建与平台参数同键的参数即覆盖它；平台参数 `allowTenantOverride = false` 时拒绝（`SETTINGS_DENIED_002`） |
| 生效值 | `IConfigValueReader`：只看启用的参数 → 当前租户的同键参数优先、其次平台的 → 值为空回落缺省值 → 加密值解密后返回 |

操作 `configs.create / get / list / update / delete`，权限 `settings.configs.*`（两侧）；内置参数不可删，也不能改数据类型。

### 内建参数

读参数的包在 `Configure` 里 `AddConfigCatalog` 登记 `ConfigDescriptor`（键的首段是包名），种子 `settings.configs` 据此写成平台的内建参数：名称、分组、数据类型、缺省值、是否允许租户覆盖、是否加密与说明每次对齐（没变不写，加密与否变了即就地加密或解密现值），值、状态与排序号只首写、之后归运营；首写的状态取登记的 `IsEnabled`（不写即启用），值留空，生效值即缺省值。运营先手建了同键的平台参数即收为内建，但它现有的值不符合登记的数据类型时种子报 `SETTINGS_VALIDATION_002`（消息带参数键）、不改它，要由人把值改对。下表的参数都由种子建好，在参数配置页直接改值；数据类型固定，JSON 与数组类型的值保存时即校验。

### 代码读取的参数

| 键 | 谁读 | 类型 | 含义 |
| --- | --- | --- | --- |
| `identity.login-methods` | Identity | 数组 | 登录页开放的方式（只认平台的，不许租户覆盖）：`password`、`email`、`phone`、`passkey`（还要宿主配了 `XiHan:Security:WebAuthn`）；缺省 `["password"]` 即只有密码登录；写错即登录配置报错，登录页仍可用账号密码登录 |
| `settings.site` | Settings | JSON | 站点设置（允许租户覆盖：租户的同键参数是它的品牌，只写要改的字段）：缺省系统名 `XiHan.BasicApp`、版权方 `XiHanFun`，写错的值保存时即拒绝，见下文[站点设置与租户品牌](#站点设置与租户品牌) |
| `settings.business-time-zone` | Settings | 文本 | 业务时区（租户可覆盖，缺省 `UTC`）：业务日按它切，经 Contracts 的 `IBusinessClock` 读（`DayOfAsync` 给出某一时刻所在业务日的日期与 UTC 起止）；验证码的每日上限按它清零。写 IANA 时区名，认不出的保存即拒绝 |
| `identity.password` | Identity | JSON | 密码策略（只认平台的）：最短长度、须含的字符、历史深度、有效天数与强制改密，写错的值保存时即拒绝，见[统一认证](./authentication#密码策略) |
| `identity.two-factor` | Identity | JSON | 强制双因素与记住设备（只认平台的）：`requiredForAll` 缺省 `false`，打开后所有账号都要开启双因素，只对部分账号要求时在角色上勾选；`rememberDeviceDays` 缺省 30（0–365，0 即不提供「记住这台设备」）。写错的值保存时即拒绝，见[统一认证](./authentication#强制双因素)与[可信设备](./authentication#可信设备) |
| `identity.security-alerts` | Identity | JSON | 安全提醒（只认平台的）：`email` 缺省 `true`（高危提醒一并发邮件）、`cooldownMinutes` 缺省 15（被动触发的提醒同一账号同一类多久只发一条，0–1440）、`twoFactorFailureThreshold` 缺省 3（一次登录的第二步连错几次即提醒，1–20）；写错的值保存时即拒绝，见[统一认证](./authentication#安全通知) |
| `identity.impersonation` | Identity | JSON | 模仿登录（租户可覆盖）：`sessionMinutes` 缺省 30、`notifyTarget` 缺省 `true`；写错即不能发起，见[统一认证](./authentication#模仿登录) |
| `access.security.login-auto-ban` | Access | JSON | 登录失败自动封禁（只认平台的，缺省关闭），见[访问策略](./access-policy#登录失败自动封禁) |
| `access.sub-accounts` | Access | JSON | 外部主体开子账号（租户可覆盖）：`{"maxPerParty":10}`，每个主体最多几个子账号（0–1000，0 即不让新开），写错即不能新建，见[子账号](./authentication#子账号) |
| `auditing.retention-days` | Auditing | 数字 | 日志保留天数（1–3650，只认平台的）；不给缺省值，为空即配置项 `BasicApp:Auditing:DefaultRetentionDays`（缺省 180） |
| `notification.telegram` | Notification | JSON | Telegram 的总开关、Webhook 根地址、刷新周期、兜底回复与网络设置（只认平台的，缺省关） |
| `notification.telegram.webhook-secret-token` | Notification | 文本（加密） | Telegram Webhook 密钥（只认平台的） |
| `notification.retention-days` | Notification | 数字 | 消息记录保留天数（1–3650，缺省 180，只认平台的）：作业 `notification.messages.cleanup` 删掉更早的、已结束的邮件、短信与机器人消息记录、Telegram 出站审计，以及系统投递的站内通知连同收件箱条目（管理员发的通知公告不删）；写错即清理失败 |
| `openplatform.inbound-webhooks.retention-days` | OpenPlatform | 数字 | 入站报文保留天数（1–3650，缺省 30，只认平台的）：作业 `openplatform.inbound-webhooks.cleanup` 删掉更早的入站 Webhook 报文；写错即清理失败 |
| `openplatform.webhook-deliveries.retention-days` | OpenPlatform | 数字 | Webhook 投递记录保留天数（1–3650，缺省 30，只认平台的）：作业 `openplatform.webhook-deliveries.cleanup` 删掉更早入队、已经结束的出站 Webhook 投递记录（还在等待的不删）；写错即清理失败 |
| `openplatform.api-credential-rate-limit` | OpenPlatform | JSON | 开放接口凭证的缺省额度（租户可覆盖）：`{"permits":0,"periodSeconds":60}`，每个凭证每 `periodSeconds` 秒（1–86400）最多调用 `permits` 次（0 即不限，至多 1000000），超出返回 429；凭证上单独设了额度的不看它，见[开放平台](./open-api) |
| `maintenance.job-alert` | Maintenance | JSON | 作业失败告警（只认平台的）：`{"isEnabled":true,"roleCodes":["admin"],"cooldownMinutes":30,"email":true}`，最终失败与运行失联时给 `roleCodes`（1–20 个平台角色）的成员发站内信，`email` 为真且邮件通道可用时一并发邮件，同一作业 `cooldownMinutes` 分钟（0–1440）内只发一条；写错即告警失败，见[定时任务](./scheduling#失败告警) |
| `tenancy.expiry-reminder` | Tenancy | JSON | 租户到期提醒（只认平台的）：`{"isEnabled":true,"days":[30,7,1],"tenantRoleCodes":["admin"],"platformRoleCodes":["admin"],"email":true,"sms":false}`，到期前 `days`（1–10 个、1–365 天）天给租户所有者与 `tenantRoleCodes` 角色的成员发站内信，同时给 `platformRoleCodes` 平台角色的成员发一条（空数组即不发；两组角色各至多 20 个），`email`、`sms` 为真且通道可用时一并发邮件、短信；写错的值保存时即拒绝，见[多租户 SaaS](./multi-tenancy#到期提醒) |
| `chat.policy` | Chat | JSON | 聊天策略（Chat 模块开着才有，敏感词租户可覆盖）：`retentionDays`（消息与通话记录的保留天数，1–3650，缺省 365）与 `sensitiveWords`；写错即失败，不按错误的值删数据或放过敏感词 |

## 字典

`SysDict` + `SysDictItem`：字典码、名称、状态；字典项是同一字典内无环的树，带值、标签、排序、缺省项（字典内唯一，设新的即清掉旧的）与 JSON 元数据。

| 规则 | 说明 |
| --- | --- |
| 字典码 | 创建后不可改；平台新建要求全库无同码，租户新建要求平台与本租户都无同码（字典不覆盖） |
| 可见性 | 读共享：平台字典 + 本租户字典；租户改不了平台字典 |
| 停用 | 停用的字典不再出现在下拉选项里 |
| 内建 | 各包登记的字典，不能删，登记的项也不能删（`SETTINGS_CONFLICT_006`） |

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `dicts.create / get / list / update / delete` | `settings.dicts.*` | 管理字典 |
| `dict-items.create / get / list / tree / update / delete` | `settings.dict-items.*` | 管理字典项 |
| `dicts.options` | 登录即可 | 业务表单的下拉（`GET /api/dicts:options?code=`） |

`dict-items.list` 分页检索字典项（按 `dictId` 筛选某本字典，关键字匹配编码、名称与附加值），`dict-items.tree` 一次取整本字典的项（深度优先、带层级，同级按排序号再按编码，给上级选择与级联取值用）。`dicts.list / get / options` 与 `dict-items.list / tree` 也是 MCP / AI 工具。前端 SchemaPage 的字典列与壳层的 `dictApi.options` 都接在 `dicts.options` 上。

### 内建字典 {#内建字典}

业务按编码依赖某本字典的包在 `Configure` 里 `AddDictCatalog` 登记 `DictDescriptor`（编码的首段是包名，项的上级排在下级前面、缺省项至多一个），种子 `settings.dicts` 据此写成平台的内建字典：字典的名称、分类、说明与登记的项（名称、附加值、上级）每次对齐，没变不写；状态、排序号、缺省项与项的说明、扩展数据只首写，之后归运营，字典与每一项的首写状态取各自登记的 `IsEnabled`（不写即启用）；运营另加的项不动，照常可删。运营先手建了同码的平台字典即收为内建；租户已有同码的字典时种子报 `SETTINGS_CONFLICT_002`、不改它，要由人处理。Identity 登记了外部主体类别 `identity.external-party-categories`，只建字典、项归运营（见[外部账号与外部主体](./authentication#外部账号与外部主体)）。

后端按字典核对编码或取附加值时注入 `IDictItemReader`：按编码读平台那一本的项（内建字典都在平台侧，租户不能建同码字典），与下拉选项同一份缓存；停用的字典没有项，停用的项照常给出并标为停用。

演示字典由种子 `settings.demo` 在演示开关打开时写入，不是内建的；同一个种子还往外部主体类别字典里写客户、合作方、供应商三个示例项，按项编码只首写，删了不补。

## 业务编号

`SysNumberingRule` + `SysNumberingAllocation`：编码、前缀、分隔符、日期格式（`None`、`Yyyy`、`YyyyMM`、`YyyyMMdd`、`YyMM`、`YyMMdd`、`MMdd`）、流水长度、重置周期（`Never`、`Daily`、`Monthly`、`Yearly`）、时区（缺省 `UTC`）、发号方式（`Strict` 严格连续，缺省；`Segment` 号段）与号段大小（缺省 100）。

<PlatformNumberingDiagram />

- 发号在独立的作用域与事务里完成（`StoreScope`），号一经发出永久消耗、外层调用失败也不回收、允许空洞；严格连续时先对规则行加锁更新，同一规则的发号由此串行，并发发号不重复。
- 号段模式一次锁规则行取一段号（号段大小与这次要的数量中较大的）、单独提交，之后在本进程内存里接着发，不再每次锁规则行；多实例各取各的段，号码不重复但不按时间递增。进程重启、周期翻转、剩下的不够一次要的数量、规则改回严格连续或往回重置流水（规则行的当前值退到号段末尾之下）时，手上没发出的号跳过；往大里重置时，各实例手上的号段照常发完再从新值取段。规则行的当前值在号段模式下是已取走的段尾。
- 幂等键：同一幂等键参数相同即重放（`isReplay`），不同即 `SETTINGS_CONFLICT_013`。业务在重试时带同一个幂等键（如单据 ID），就不会因为重试多拿一个号。
- 日期格式要能区分重置周期，时区要能解析，流水位数要装得下已发出的流水值。
- 发过号后格式（前缀、分隔符、日期格式、流水位数、重置周期、时区）冻结。没发过号时都能改，先重置过的起始值不会因此丢掉：比如先重置到 5000、再把周期从按月改成按年，下一个号仍是 5000，之后进入新周期才从 1 起算；重置时的那个周期已经过去的，照常从 1 起算。
- 租户看得见自己的规则与平台标为「供租户使用」的规则，只能改自己的；编码在所属一侧内唯一。供租户使用的平台规则只有一条流水，各租户发出的号互不重复。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `numbering-rules.create / get / list / update / delete` | `settings.numbering-rules.*` | |
| `numbering-rules.preview` | `settings.numbering-rules.read` | 按格式在当前时刻拼出号码，不读库、不发号 |
| `numbering-rules.generate` | `settings.numbering-rules.generate` | 发号（也可由其他包经 `INumberGenerator` 调用） |
| `numbering-rules.allocations` | `settings.numbering-rules.read` | 发号记录 |
| `numbering-rules.reset` | `settings.numbering-rules.reset` | 重置流水，理由必填（进操作审计） |

## 站点设置与租户品牌 {#站点设置与租户品牌}

站点名、Logo、浏览器图标、登录页（标语与说明）与页脚（版权方、链接、起始年份、备案号与链接）存在系统参数 `settings.site`：平台的是站点设置，租户的同键参数是它的品牌，只写要改的字段，没写的沿用平台的；系统名、登录页的标语与说明为空时用前端 [`.env`](../configuration#前端-env) 里的缺省值，标语与说明在那里也没填即用界面自带的各语言文案。

| 操作 / 端点 | 权限 | 说明 |
| --- | --- | --- |
| `site.get`（`GET /api/site`） | `settings.site.read` | 设置页用：平台取站点设置，租户取自己的品牌（`own`）与沿用的平台设置（`inherited`） |
| `site.update`（`PUT /api/site`） | `settings.site.update` | 整体覆盖调用方这一侧；图片只能保留现在的或去掉（去掉的随即回收），给别的文件 ID 即 `SETTINGS_VALIDATION_012` |
| `POST /api/site/assets/{slot}` | `settings.site.update` | 换掉 `logo` 或 `favicon`：按文件头认 PNG、JPEG、WebP 与 ICO（不认 SVG），不超过 2 MB，否则 `SETTINGS_VALIDATION_013`；旧图回收 |
| `site.resolve`（`GET /api/site:resolve?host=`） | 匿名 | 前端壳层用：登录了按令牌里的租户，没登录按 `host` 找绑定了这个域名的租户，返回生效的设置（租户的叠在平台的之上）与按域名找到的租户 ID |
| `GET /api/site/assets/{id}` | 匿名 | 读站点图片（登录页在登录之前就要显示），只认经上面的端点上传的文件、只出那四种图片类型，带沙箱 CSP，按不可变内容缓存一年 |

邮件、短信与机器人消息模板里的变量 `brand` 调用方没传时，取发送这一侧生效的系统名（经 Contracts 的 `ISiteBrand`），租户发出的消息即带它自己的品牌。绑定认证器的二维码与登记通行密钥也用它，认证器、密码管理器里显示的名称与侧栏左上角一致；名称改了，已经绑定、登记的要重做一次才会跟着变。

图片与头像一样存平台侧、公开级别，不计入租户的存储配额。按域名识别租户（`SysTenant.domain`，平台在租户编辑里填）只用于登录页展示品牌与预填租户框，不参与身份判定：租户仍只从令牌声明解析。套餐按包放行，基础版及以上的租户才能改自己的品牌。

## 用户设置

个人偏好不在 Settings，而在 Identity 的 `SysUserSetting`（用户 × 场景 `Preference` / `Page` × 键，值是 JSON）：`user-settings.get` / `update`（只要求登录）。壳层的偏好、收藏、列表的条件预设与列设置、工作台看板布局都存在这里，改了经 `UserSettingChanged` 推到同一用户的其他设备（见[实时推送](./realtime)）。

## 页面

菜单在「平台管理 › 系统设置」目录下，前端模块在 `src/modules/settings`：参数配置（`/settings/configs`，租户行可「覆盖此参数」）、字典（`/settings/dicts`，主从两栏）、业务编号（`/settings/numbering-rules`，预览与发号记录）、站点设置（`/settings/site`，平台改站点设置，租户改自己的品牌，没填的项以灰字显示沿用的平台值）。

## 多实例下的语义

部署层面见[多实例集群](/deployment/cluster)。这几类数据本身在多实例下：

| 方面 | 行为 |
| --- | --- |
| 参数与字典选项 | 配了 Redis 时缓存在共享缓存里，一个实例上改了，提交后即失效，别的实例下次读到的就是新值。没配 Redis 时缓存在各实例的进程内，只有改的那个实例立即失效，别的实例最长 10 分钟后才读到新值——多实例务必配 Redis |
| 严格连续发号 | 所有实例都锁同一条规则行，号码在整个集群里连续递增 |
| 号段发号 | 每个实例各持一段，互不重复；号码不按时间递增，实例重启跳过手上没发出的号。同一幂等键在两个实例上同时发号时，后写的那次撞唯一索引失败，重试即重放先写的结果 |
| 站点设置 | 存在参数里，随参数缓存一起失效 |

## 进阶与大型项目建议

- **配置分层想清楚**。部署相关、改了要重启的放 appsettings；运营要调、租户可能不同的放参数；代码要分支判断的写成枚举，不要放进字典。
- **只认平台的参数要谨慎放开**。安全相关的策略（密码、双因素、登录封禁）一旦允许租户覆盖，就可能被某个租户放宽；登记时 `AllowTenantOverride` 缺省为假，是有意为之。
- **编号方式按用途选**。要连续、可审计的（发票、凭证）用严格连续；量大、只要唯一的（订单、流水）用号段，号段大小按峰值每秒发号数的几十倍估。
- **发号必带幂等键**。用业务单据的 ID 或请求 ID 作幂等键，重试、超时重发都不会多耗号。
- **敏感参数加密**。存第三方密钥、令牌的参数打开「加密」，列表与详情都不回显；加密经 `ISecretProtector`（ASP.NET Core Data Protection），多实例要共用同一份密钥环，否则别的实例解不开（`SETTINGS_UNEXPECTED_001`）。
- **改动有审计**。参数、字典与编号规则的写操作都进操作日志，数据的前后值进数据变更日志，出了问题按 trace-id 查谁改的。

## 扩展与二次开发

- **让自己的功能可配置**：在包的 `Configure` 里登记参数，种子会把它写成平台的内建参数，运营即可在参数配置页修改：

  ```csharp
  public static ConfigDescriptor Config { get; } = new(
      "mypackage.export-limit", "导出上限", "我的模块", ConfigDataType.Number, "10000",
      "单次导出的最大行数", AllowTenantOverride: true,
      Accepts: static value => int.TryParse(value, out var n) && n > 0);

  context.Services.AddConfigCatalog("mypackage", [Config]);
  ```

  读的时候注入 `IConfigValueReader`，按调用上下文取生效值；没装 Settings 时容器里没有它，按 `IEnumerable<IConfigValueReader>` 注入或判空，回落到代码里的缺省值：

  ```csharp
  var value = await reader.GetAsync("mypackage.export-limit", context);
  if (value.IsFailure) return value.Error!;
  ```

- **内建字典**：业务按编码依赖某本字典时，`AddDictCatalog` 登记 `DictDescriptor`，种子写成不可删的内建字典：名称与登记的项随代码对齐，状态、排序、缺省项、项的说明与扩展数据只首写，之后与运营另加的项一样归运营。
- **发号**：注入 `INumberGenerator`，`GenerateAsync(new NumberRequest(规则编码, 幂等键, Count: 1, BusinessType: "order", BusinessId: order.Id.ToString()), context)`；规则由运营在业务编号页建，代码只引用编码。
- **业务日**：按「今天」统计、每日限额的逻辑用 `IBusinessClock.DayOfAsync` 取业务日的 UTC 起止，不要用服务器本地时间。

## 常见问题

**改了参数，有的请求还是旧值？**
多实例没配 Redis 时，别的实例最长 10 分钟后才失效。配上 Redis 即可立即生效。

**租户保存参数报 `SETTINGS_DENIED_002`？**
平台参数没有允许租户覆盖，这类参数只能由平台修改。

**业务编号有空号？**
号一经发出就不回收：外层调用失败、号段模式下实例重启都会留下空号。要求严格无空号的业务不能只依赖发号器，需要在业务上另做作废登记。

**租户建字典报字典码重复？**
字典不覆盖，平台已有同码的字典时租户不能再建，换一个编码或直接用平台的字典。

## 延伸阅读

- [配置参考](../configuration) · [缓存与异步](./caching) · [消息通知](./messaging) · [访问策略与权限条件](./access-policy) · [统一认证](./authentication)
- [多实例集群](/deployment/cluster) · [多租户](/concepts/multi-tenancy)
