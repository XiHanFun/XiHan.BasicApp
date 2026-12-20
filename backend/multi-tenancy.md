来源：https://basicapp.docs.xihanfun.com/backend/multi-tenancy

# 多租户 SaaS

本页说明租户的标识与上下文、租户目录、开通流程、成员、套餐与配额，适用于后端开发者与平台运维人员。多租户的一般概念（隔离模型、租户识别、取舍）见[多租户 SaaS 概念](/concepts/multi-tenancy)，本页只讲本应用的做法与操作。

## 概念

### 三方分工

多租户是三件事的组合：

| 谁 | 管什么 |
| --- | --- |
| 框架 | 从令牌解析租户上下文、核对租户目录、对租户库实体严格过滤、按租户绑定分片 |
| Tenancy 包 | 租户的业务：开通、套餐、成员、配额、所有权、到期 |
| Runtime 包 | 把租户连接与分片接到 SqlSugar 上，独立库的结构版本闸门 |

### 平台不是租户

平台一侧（平台管理员、平台运维）不是一个特殊的租户：平台主体的令牌里没有 `tenant` 声明。平台库里需要分侧的实体用 `OwnerTenantId` 区分「平台的还是某个租户的」，租户库实体在平台一侧一行都查不到。这样做的好处是租户的数据不可能因为「平台也是一个租户」而被平台的查询顺带读到；代价是平台要看某个租户的业务数据时，必须以成员身份切进那个租户（运维支持成员），并留下切换与操作的记录。

### 共库还是独立库

<AuthTenantProvisionDiagram />

每个租户的隔离方式二选一，可以混用：

| | 共库 `Field`（缺省） | 独立库 `Database` |
| --- | --- | --- |
| 数据放哪 | 租户库实体的表就在平台库里，与其他共库租户同表，按 `tenant_id` 隔离 | 这个租户的租户库实体落在它自己的库里，表里仍带 `tenant_id` |
| 开通 | 一步，立即可用 | 多两步：配置连接、初始化数据库 |
| 成本 | 低：一套库服务所有租户 | 每个租户一个库，连接、备份、升级都按库计 |
| 隔离与合规 | 逻辑隔离，靠框架的过滤 | 物理隔离，能单独备份、迁移、放到客户指定的位置 |
| 升级 | 随平台库一起升级 | 逐库升级；某个库升级失败只让这个租户暂不可用 |

小租户、试用租户用共库；数据量大、有合规或单独备份要求、愿意为此付费的租户用独立库。账号、角色、套餐这些平台库实体无论哪种方式都在平台库里。

## 标识与上下文

| 项 | 说明 |
| --- | --- |
| 租户 ID | 字符串，文法 `^[a-z0-9][a-z0-9._-]{0,63}$`，创建后不可改；`platform` 是保留 ID |
| 平台 | 不是一个租户：平台主体的令牌没有 `tenant` 声明；平台库实体不实现 `IMultiTenant`，要区分「平台的还是某租户的」用 `OwnerTenantId`（平台为 `platform`） |
| 解析链 | 令牌 `tenant` 声明 → Baggage `xihan.tenant`（只来自内部调用：作业、消息处理、工作流）；不支持查询串与 `X-Tenant-Id` 头。HTTP、gRPC、MCP 入站丢掉调用方写的 `xihan.tenant`、`xihan.principal`：平台令牌带 `baggage` 头也还在平台一侧，进租户走 `auth.switch-tenant`。CloudEvents 入站的 `xihantenant` 能选租户，这是协议的设计，所以 `/events` 缺省关闭，打开后要 `runtime.cloud-events.deliver`，这个权限只在平台一侧，只授给平台的服务账号 |
| 隔离方式 | `Field`（缺省，共库、按 `tenant_id` 过滤）与 `Database`（独立库） |

框架仓储对实现 `IMultiTenant` 的实体做严格相等过滤，没有租户上下文时看不到任何行。宿主配置 `XiHan:MultiTenancy`：`RequireTenant` 为 `false`（平台主体可以调用平台侧操作），`ValidateAgainstStore` 为 `true`（每次调用都核对租户目录），`TenantClaim` 为 `tenant`。

## 租户目录与业务实体

租户分两处存：

- **租户目录**是框架 `MultiTenancy.Database` 的 `tenant_record`：租户 ID、显示名、是否启用，以及 `ConnectionString`、`DatabaseProvider`、到期时间等属性。目录带缓存（`XiHan:MultiTenancy:Database:CacheTimeToLiveSeconds`，缺省 30 秒），经目录写入的停用、改连接即时对所有共用缓存的实例失效；删除的行留作墓碑，同一个租户 ID 不能再开通。
- **`SysTenant`**（`sys_tenant`）是 Tenancy 的业务实体：套餐、到期时间、席位与存储上限、管理员（所有者）、隔离方式、独立库状态与自定义域名。

开通、启停、到期、改名、配置与初始化独立库时，两者在同一个工作单元中同步写入；目录里的连接串是密文，由 Runtime 的分片解析器解密，解不开即 `RUNTIME_UNAVAILABLE_004`，不会退回共库。

| 状态 | 含义 |
| --- | --- |
| `Active` | 生效，租户用户可登录 |
| `Suspended` | 停用（`tenants.suspend`）：目录标记为禁用，带该租户声明的调用被框架拒绝（`MULTITENANCY_DENIED_001`），登录同样被拒绝 |
| `Expired` | 到期：见下面「到期与续期」 |

独立库另有状态：共库不需要（`NotRequired`）、待初始化（`Pending`）、已就绪（`Ready`）、初始化失败（`Failed`）。没到已就绪之前，这个租户的调用一律 503（`RUNTIME_UNAVAILABLE_008`），后台也不往这个库里写日志。

### 自定义域名

自定义域名（`domain`，`tenants.create` / `update` 填，小写、不带端口与末尾的点，一个域名只能绑一个租户，否则 `TENANCY_CONFLICT_018`）只用于登录前按访问的域名显示租户的品牌、预填租户框（`site.resolve`，见[系统设置](./settings#站点设置与租户品牌)），停用或到期的租户不再按域名显示；身份仍只认令牌声明，不接受按域名切换租户。

### 到期与续期

租户有到期时间（`expiresAt`，为空即不限），它随目录属性同步：

- 到期时间一过，登录（各种方式）、刷新令牌、切换租户与模仿登录即被拒绝（`IDENTITY_DENIED_019`），不等作业。
- 内建作业 `tenancy.tenants.expire` 每 5 分钟把过了到期时间、仍生效的租户标为到期（`Expired`）并停用目录，之后带该租户声明的调用也被拒绝。不吊销会话、不发通知。
- 续期：先改到期时间（`tenants.update`），再恢复（`tenants.resume`）；没延长就恢复，逐项失败 `TENANCY_CONFLICT_015`。

### 到期提醒

内建作业 `tenancy.tenants.remind` 每小时整点按平台参数 `tenancy.expiry-reminder` 在到期前提醒（缺省到期前 30、7、1 天，见[系统设置](./settings#内建参数)）：

- 只看生效、有到期时间、还没到期的租户；停用、到期、没有到期时间的不提醒。剩余时间落进的最小提醒点，这个到期时间下还没发过不大于它的点才发，错过的更早的点不补。
- 租户那一条经 `ITenantScopeRunner` 进该租户，发给所有者与参数里 `tenantRoleCodes` 角色（缺省内建的 `admin`）的成员：「系统」类站内信，点开到「我的订阅」；`email`、`sms` 为真且对应通道可用时一并发邮件、短信。文案按收件人的界面语言，到期时间按租户的业务时区写。
- 同时给平台参数里 `platformRoleCodes` 角色（缺省平台 `admin`，空数组即不发）的成员发一条，写明租户的管理员是否收到、收到几人，点开到租户列表。
- 同一个到期时间的每个提醒点只尝试一次，记在平台库 `sys_tenant_expiry_reminder`（租户、到期时间、提醒点唯一）：投不进的租户（独立库未就绪 `RUNTIME_UNAVAILABLE_008`、没有管理员 `TENANCY_VALIDATION_011`）也记下原因，平台那一条照常发，不让整批失败。记录在投递之前写下，先记成结果未知（`TENANCY_UNAVAILABLE_002`），投完再补上送达人数或原因，途中进程退出也不会重发。续期（改了到期时间）即按新的到期时间重新算。
- 租户详情（`tenants.get` 的 `expiryReminder`）列出当前到期时间下已发的提醒点、送达人数与失败原因，以及下一个提醒点和它到来的时刻；没有到期时间的为空。

## 开通三步

```text
tenants.create                        写 SysTenant + 登记租户目录（启用），绑定套餐（不填即缺省套餐）
  └─（独立库时）tenants.configure-database → tenants.initialize-database
tenants.initialize-admin              建租户管理员（系统参数 identity.password 打开时首次登录必须改密），成为所有者，并建租户内置角色 admin
```

以平台管理员的身份开通一个共库租户（`{id}` 是 `tenants.create` 返回的租户主键，不是租户 ID）：

```http
POST /api/tenants
Content-Type: application/json
Authorization: Bearer <平台管理员的令牌>

{ "tenantId": "acme", "name": "Acme 公司", "expiresAt": "2027-12-31T16:00:00Z" }

POST /api/tenants/{id}:initialize-admin
Content-Type: application/json

{ "userName": "admin", "password": "<初始密码>", "displayName": "Acme 管理员" }
```

独立库在两步之间加上：

```http
POST /api/tenants/{id}:configure-database
Content-Type: application/json

{ "isolationMode": "Database", "databaseProvider": "postgresql", "connectionString": "<独立库的连接串>" }

POST /api/tenants/{id}:initialize-database
```

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `tenants.create` / `update` / `get` / `list` | `tenancy.tenants.create` / `update` / `read` | 平台侧；租户 ID 已占用 `TENANCY_CONFLICT_001`；套餐不存在 `TENANCY_NOTFOUND_004`，已停用 `TENANCY_CONFLICT_016`；没指定套餐又没有缺省套餐 `TENANCY_VALIDATION_003` |
| `tenants.delete` | `tenancy.tenants.delete` | 要求近期二次验证；还有用户的租户不能删（`TENANCY_CONFLICT_003`） |
| `tenants.suspend` / `resume` | `tenancy.tenants.suspend` | 批量启停；停用与到期的都能恢复，要没过到期时间（`TENANCY_CONFLICT_015`） |
| `tenants.change-edition` | `tenancy.tenants.update` | 换套餐，进权限变更日志 |
| `tenants.configure-database` | `tenancy.tenants.configure-database` | 设隔离方式与独立库连接（`ISecretProtector` 加密，独立库要给连接串 `TENANCY_VALIDATION_008`）；独立库就绪后不能再改（`TENANCY_CONFLICT_013`） |
| `tenants.initialize-database` | `tenancy.tenants.initialize-database` | 建库、只建租户库实体的表、在该库登记结构版本；幂等，失败记原因，改连接后可重试；共库租户即 `TENANCY_VALIDATION_009` |
| `tenants.initialize-admin` | `tenancy.tenants.initialize-admin` | 每个租户只能一次（`TENANCY_CONFLICT_002`）；独立库要先初始化数据库（`TENANCY_CONFLICT_014`） |
| `tenants.transfer-owner` | `tenancy.tenants.transfer-owner` | 要求近期二次验证；所有权转移给注册地用户或生效中的普通成员（启用、未锁定，否则 `TENANCY_VALIDATION_005`）；新所有者长期进 `admin` 角色（原来带有效期的改成长期），原所有者保留已有角色 |
| `tenants.quotas` | `tenancy.tenants.read` | 各租户的用量与配额（平台侧） |
| `tenants.mine` | 登录即可 | 我能进入的租户（控制中心、个人中心「我的租户」） |

除 `tenants.mine` 外都只有平台主体能调用（`TENANCY_DENIED_001`）。二次验证见[认证](./authentication#二次验证)。

独立库的库类型：`postgresql`、`sqlite`、`mysql`、`sqlserver`，不填即与平台库相同（表结构按实体建出，见[表结构升级](./upgrade)）。跨库写入是顺序提交，不是两阶段提交，见[数据库配置](./database)。独立库没有升级到当前结构版本时，这个租户的调用一律 503（`RUNTIME_UNAVAILABLE_007`），平台一侧不受影响，管理员在维护页里预览与重试这个库的升级。

初始化管理员时由 Access 经 `Contracts` 的 `ITenantInitializer` 建内置角色并把管理员指派进去；没有任何实现时开通管理员失败（`TENANCY_UNAVAILABLE_001`），不会建出一个没有权限的管理员。

## 成员与切换

| 成员类型 | 说明 |
| --- | --- |
| 注册地用户 | `SysUser.HomeTenantId` 为该租户，可直接进入 |
| 普通成员（`Member`） | 别处注册的账号加入该租户，带生效 / 到期 |
| 运维支持（`Support`） | 只能是平台账号，平台运维进入租户排障用 |

`tenant-members.list / create / delete`（`tenancy.tenant-members.read / create / delete`，平台侧，表 `sys_tenant_member`）。平台账号只能以运维支持加入、运维支持只能是平台账号（`TENANCY_VALIDATION_006`）；到期时间要晚于生效时间（`TENANCY_VALIDATION_007`）；已是成员或注册地就在该租户即 `TENANCY_CONFLICT_005`；所有者不能移出，要先转移所有权（`TENANCY_CONFLICT_012`）。

登录后用 `auth.switch-tenant` 在注册地、生效中的成员租户与平台之间切换：会话续用、令牌重签、前端整页重建。进不去的租户即 `IDENTITY_DENIED_006`。

### 外部成员

生效中的普通成员在这个租户里叫外部成员，算租户内的用户（运维支持成员不算）：

- `users.list`、`users.get`、`users.detail` 带出他们，响应标 `isExternalMember`；不是本租户成员的账号查不到，也搜不到。
- 能配本租户的角色（`roles.assign`）、部门（`memberships.create`、部门负责人）、数据范围（`user-data-scopes.set`）与直授（`user-grants.*`、权限条件），也能作为委托人、字段安全目标与约束规则目标。切进租户后这些权限才算数，回到注册地不带过去。
- 账号本身只有注册地（或平台）能动：`users.update`、`users.reset-password`、`users.lock`、`users.disable`、`users.delete`、`users.reset-two-factor`、`users.set-login-policy` 在成员租户里一律按不存在回答。`users.detail` 不给账号安全一节，今日统计与当前会话只算这个租户里的。
- 被移出租户时（`tenant-members.delete`）解除他在这个租户的角色，再加回来不带旧角色；部门归属与直授留着，人不在这一侧就用不上。成员关系到期不解除，只是看不到、用不上。

### 运维支持成员

生效中的运维支持成员不算租户内的用户，只进用户管理：

- `users.list`、`users.get`、`users.detail` 带出他们，响应标 `isSupportMember`（注册在平台，`isExternalMember` 也为真）。别的选人入口用 `users.list` 的 `isSupportMember eq false` 筛掉他们。
- 账号只读，与外部成员相同，由平台维护。最近登录时间与 IP 是平台账号的全局信息，租户一侧不下发。
- 能配本租户的角色（`roles.assign`、`roles.update-member`），切进租户后按角色使用；权限条件与访问策略的试算认他们。到期或被移出之后切不进去，留在里面的会话续签被拒（`IDENTITY_DENIED_006`）；被移出时解除角色，再加回来不带旧角色。
- 不能配部门、数据范围与直授，也不能作为委托人、字段安全目标与约束规则目标。
- 不占席位，不进模仿候选、群发收件人、工作流受理人与聊天目录。

## 套餐与配额

`SysEdition`（`sys_edition`）/ `SysEditionGrant`（`sys_edition_grant`）：

| 字段 | 说明 |
| --- | --- |
| 白名单 | 租户能生效的权限码（作用侧 Tenant / Both），至多 500 个，不是租户能生效的即 `TENANCY_VALIDATION_002`；与有效权限求交（套餐门控，见[权限管理](./permission#套餐门控)） |
| 席位上限 / 存储上限（MB） | 为空不限；租户自己的上限优先于套餐的 |
| 价格 / 计费周期 / 是否免费 | 展示与订阅用，免费套餐不能标价（`TENANCY_VALIDATION_004`） |
| 缺省套餐 | 新租户不指定时绑定它；必须启用（`TENANCY_CONFLICT_017`），要停用先把别的启用套餐设为缺省 |
| 状态 | 启用 / 停用，启停并入 `editions.update`。停用后不能再分配给租户（开通或换套餐到它即 `TENANCY_CONFLICT_016`，下拉也不列）；已绑定的租户不受影响，白名单与配额照旧 |

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `editions.list` / `get` | `tenancy.editions.read` | 平台侧 |
| `editions.create` / `update` / `delete` | `tenancy.editions.create` / `update` / `delete` | 编码已占用 `TENANCY_CONFLICT_006`；还有租户绑定的不能删（`TENANCY_CONFLICT_007`） |
| `editions.set-permissions` | `tenancy.editions.update` | 整体替换白名单，绑定的租户立即跟随，进权限变更日志 |

种子 `tenancy.editions` 写四个套餐，只首写（编码已存在即跳过）：

| 编码 / 名称 | 白名单 | 席位 | 存储 | 价格 |
| --- | --- | --- | --- | --- |
| `free` / 免费版（缺省） | 租户侧全部 `read` 权限 | 5 | 1 GB | 免费 |
| `basic` / 基础版 | 免费版 + Identity、Organization、Settings、Files 的管理权限（不含模仿登录） | 20 | 10 GB | 99 / 月 |
| `pro` / 专业版 | 基础版 + Access 的全部权限 | 100 | 100 GB | 299 / 月 |
| `enterprise` / 企业版 | 创建时的全部租户侧权限 | 不限 | 不限 | 不标价，按年 |

配额经 `Contracts` 的 `ITenantQuota` 约束租户一侧的建用户（含导入）、上传与秒传：席位按注册地是该租户的用户与普通成员计（运维支持成员不占），存储按 Files 报的用量计；超额即 `TENANCY_CONFLICT_009`（席位）或 `TENANCY_CONFLICT_008`（存储）。平台主体代租户办事不受限，已超额的只报告不阻止既有数据；头像不计入租户存储。`subscription.get`（`tenancy.subscription.read`，租户侧；平台调用即 `TENANCY_DENIED_002`）给租户看自己的套餐、期限与用量（「我的订阅」页）。

## 平台扫租户库

日志写入与清理、独立库的初始化与升级这类后台工作，在自建作用域里经框架 `TenantShardScope.BindTenantAsync` 按租户目录绑定分片，再开工作单元；不在同一个上下文里切换租户。要以某个租户的身份发起一次完整调用（种子、后台写入）用 `Contracts` 的 `ITenantScopeRunner`：到期提醒与[平台群发通知](./messaging#群发到租户)都这样逐家投进租户，某家投不进只记下这一家的原因。

## 演示租户

`BasicApp:Seed:EnableDemoData` 打开时：

- 种子 `tenancy.demo` 按 `Contracts` 的演示名册 `DemoRoster` 写主演示租户 `demo`（企业版）与它的管理员 `admin`、三十多名成员；另外五个租户覆盖各套餐与正常、即将到期、已到期、已停用四种状态，各有管理员 `admin` 与几名成员；平台一侧的演示人员（`platform.ops`、`platform.support`、`platform.audit` 与一个停用的外包账号）；平台超级管理员与客户支持在若干租户的运维支持成员身份（演示切换租户与模仿），以及跨租户的普通成员。演示账号的密码都是 `Demo@123456`，标记为由他人设置：系统参数 `identity.password` 打开首次登录改密时都要先改密。
- 种子 `tenancy.demo-supplements` 另写一档停用的旧版套餐与一档集团定制版，以及即将到期、已到期租户的到期提醒记录。
- 种子 `access.demo` 在 `demo` 里建七个角色并按名册指派：数据范围五种都有（人事专员是自定义的研发中心与市场部），部门经理继承普通员工，实习生角色停用，另有一条限时指派与一条已过期的临时指派；平台一侧建运维与审计两个角色。可选模块的权限码只授出已登记的。
- 种子 `access.demo-policies` 在 `demo` 里写两条只记录的访问策略（`demo.off-hours`、`demo.overseas`，内容取同名模板），让命中记录页有数据。
- 种子 `settings.demo` 写两个平台字典（`demo_customer_level` 带缺省项与停用项，`demo_region` 是树形），并往外部主体类别字典里写客户、合作方、供应商三个示例类别；`notification.demo` 写三条草稿通知（平台的上手指南，`demo` 里一条按部门、一条按角色定向），发布之后才展开收件人。

组织与流程的演示数据见[组织架构](./organization#演示数据)与[工作流](./workflow#演示流程)，各能力包页面上的演示数据与演示账号见[公开演示站点](../deployment/demo-site)。这几个种子都只首写：写过一次（含已删除的）就不再碰。

## 进阶与大型项目建议

- **定租户 ID 的规则。** 租户 ID 创建后不能改、删除后也不能重用，又出现在令牌、日志与独立库的数据里；用稳定的客户编码，不用会变的公司简称。
- **独立库按需开。** 每个独立库都要单独备份、监控与升级。升级新版本时先在平台一侧的维护页预览各租户库的升级，失败的租户在修好之前一直是 503，安排在低峰并准备回滚（见[首次初始化与表结构升级](/deployment/initialization)与[备份与恢复](/deployment/backup)）。
- **保管好加密密钥。** 独立库的连接串用 `ISecretProtector` 加密，密钥换了或丢了，所有独立库租户都连不上（`RUNTIME_UNAVAILABLE_004`）；多实例共用同一份密钥（见[集群部署](/deployment/cluster)）。
- **多实例配 Redis。** 租户目录走缓存；共用缓存时停用、改连接立即在所有实例生效，各实例独立缓存时最多要等一个缓存周期（缺省 30 秒）。
- **套餐只放租户侧权限，并随版本复查。** 白名单在创建时按当时的权限目录写入，之后才有的权限码（启用的可选模块、插件）不会自动进已有套餐；启用新模块或装插件后在套餐页复查一遍白名单。
- **运维进入租户留痕。** 平台运维以运维支持成员的身份进入租户，按角色给最小权限、设到期时间，事后移出；在租户里的操作照常进日志（见[日志审计](./logging)）。

## 扩展与二次开发

- **新实体选平台库还是租户库。** 属于某个租户、只在租户里用的业务数据继承 `TenantScoped*` 基类（带 `tenant_id`，随隔离方式落库）；平台与租户都要用、要跨租户查询的配置类数据做成平台库实体，用 `OwnerTenantId` 分侧（实体写法见[实体](./entity)）。
- **开通时为新租户准备数据。** 实现 `Contracts` 的 `ITenantInitializer`，在开通管理员时逐个执行，任何一个失败即开通管理员失败；Access 的 `TenantRoleInitializer` 用它建内置角色并把管理员指派进去。所有权转移与移出成员时也会调用它（新所有者拿到管理员身份；移出的成员解除在这个租户的角色），实现要幂等。
- **后台按租户处理。** 遍历租户时用 `TenantShardScope.BindTenantAsync` 在新作用域里绑定，或用 `ITenantScopeRunner` 以租户身份发起一次完整调用；不要在一个作用域里来回切换租户。
- **限额与计费。** 自己的资源要计入配额时，在写入前调 `ITenantQuota` 的检查方法，超额返回它给出的冲突，不要自己读套餐算上限。
- **测试。** 集成测试 `TenantDatabaseTests`（独立库）、`ExternalMembersTests`、`SupportMembersTests` 覆盖隔离与成员规则，`BasicAppTestServer` 下用令牌声明进入不同租户验证租户隔离。

## 常见问题

::: details 带了 `X-Tenant-Id` 头为什么还在平台一侧？
租户只从令牌的 `tenant` 声明解析，请求头、查询串与外部传入的 Baggage 都不认。平台账号要进租户，先成为该租户的成员，再调 `auth.switch-tenant`。
:::

::: details 租户到期后续了期，用户还是登录不了？
续期要两步：先 `tenants.update` 改到期时间，再 `tenants.resume` 恢复。只改到期时间不恢复，状态仍是到期、目录仍是停用。
:::

::: details 独立库租户提示 503？
看错误码：`RUNTIME_UNAVAILABLE_008` 是这个库还没初始化，在租户管理里初始化独立库；`RUNTIME_UNAVAILABLE_007` 是这个库还没升级到当前结构版本，在维护页重试升级；`RUNTIME_UNAVAILABLE_004` 是连接串解不开，检查加密密钥是否与开通时一致；`RUNTIME_UNAVAILABLE_005` 是初始化或读取独立库失败，检查库是否可达。
:::

::: details 删掉租户后想用同一个租户 ID 重开？
不行。租户目录里删除的行留作墓碑，这个 ID 不能再开通；换一个 ID。要保留 ID，用停用代替删除。
:::

## 延伸阅读

- [多租户 SaaS 概念](/concepts/multi-tenancy)
- [组织架构](./organization) · [权限管理](./permission) · [数据模型](./data-model) · [数据库配置](./database)
