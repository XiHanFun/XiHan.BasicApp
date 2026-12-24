来源：https://basicapp.docs.xihanfun.com/backend/permission

# 权限管理

权限管理回答「这个人能不能调用这个操作」：每个操作声明一个权限码，Access 包在框架的授予判定之上，按 Deny、有效期、作用侧、套餐与权限条件逐层收窄。本页面向后端开发者与权限配置人员，讲权限码、角色、Deny、继承、委托、套餐门控与菜单。

RBAC、ABAC 与数据权限的通用概念见[概念：RBAC、ABAC 与数据权限](/concepts/access-control)。能看到哪些行、哪些字段见[数据权限与字段安全](./data-permission)，按 IP、时间等条件放行或拒绝见[访问策略与权限条件](./access-policy)。

## 概念

### 一次调用经过的几层

授权不是一个开关，而是一串只会收窄、不会放宽的关卡：前一层放行了，后一层还可以拿走；没有哪一层能凭空给出权限。

<AuthAuthorizationLayersDiagram />

| 层 | 谁做 | 拿走什么 |
| --- | --- | --- |
| 授予 | 框架 `PermissionChecker`，授予读框架 `Security.Database` 的 `PermissionGrantRecord`；上级角色与委托带来的授予由 Access 的 `AccessGrantSource`（`IPermissionGrantSource`）补充 | 没有授予即不持有 |
| Access 收窄 | `AccessPermissionFilter`（`IPermissionFilter`） | 作用侧不符、模仿态的拒绝清单、外部账号不能持有的码、[子账号管理](./authentication#子账号)的码而调用方不是主账号、Deny、不在有效期内的授予、令牌里已不算数的角色 |
| 套餐门控 | `EditionPermissionFilter`（`IPermissionFilter`） | 租户主体的码不在套餐白名单里 |
| 权限条件 | `PermissionConditionMiddleware`，框架授权之后 | 挂在授予或拒绝上的 ABAC 条件不满足 |
| 数据范围、字段安全 | 各包的查询、Access 的 `FieldSecurityMiddleware` 与响应过滤器 | 看不到的行、看不到或改不了的字段 |

授予存储、过滤器或条件判定本身失败时（库读不到），调用以 503 `SECURITY_UNAVAILABLE_001` 结束，不当作没有权限，也不当作放行。

### 为什么这样分层

- **权限码绑在操作上，不绑在页面或按钮上。** 一个写动作就是一个操作、一个权限码；HTTP、gRPC、MCP 与 AI 工具走同一份判定，前端只拿权限码决定按钮显不显示，安全边界在后端。
- **授予与例外分开存。** 普通授予写框架的授予存储（别的包直接写入的授予同样算数），Deny、有效期与原因这些例外另存在 `SysPermissionRule`：框架不需要懂 Deny，Access 也不必复制一份授予。
- **一律在判定时比时间。** 有效期、到期、指派的起止都在判定那一刻比较，到点生效、到点失效，不需要定时作业去改状态。

代价是判定比纯 RBAC 多几次缓存读取（规则、指派、继承图、委托各缓存 60 秒，写入后在工作单元结束时失效），排查「为什么没有权限」时要逐层看。权限目录页的试算与权限变更日志就是为此准备的。

## 快速开始

给一个租户里的「客服」开放查看与修改用户的能力：

1. 在角色页新建角色 `support`（`roles.create`，角色码创建后不可改）。
2. 授予权限码 `identity.users.read` 与 `identity.users.update`（`roles.grant`，可带生效、到期与原因）。
3. 把成员指派进角色（`roles.assign`，可带有效期）。
4. 成员下一次刷新令牌后（或重新登录），`auth.permissions` 就带上这两个码，前端出现对应的菜单与按钮。

用接口做是这样：

```http
POST /api/roles
Content-Type: application/json
Authorization: Bearer <租户管理员的令牌>

{ "code": "support", "name": "客服", "dataScope": "DepartmentAndChildren" }

POST /api/roles/{id}:grant
Content-Type: application/json

{ "permissions": ["identity.users.read", "identity.users.update"], "reason": "客服日常处理账号问题" }
```

路由按操作 ID 生成，以接口文档（`ApiDocs` 打开时的 `/scalar`，缺省只在开发环境打开）与前端生成的契约层为准，见[接口对接指南](/api-guide)。

## 权限码

文法 `<包>.<资源>.<动作>`，全部小写点分，资源段等于操作 ID 的资源段，例如 `identity.users.read`、`access.roles.grant`、`tenancy.tenants.transfer-owner`。

每个包在 `<包>Permissions.cs` 中用 `PermissionDescriptor` 声明权限码（码、显示名、作用侧、是否审计、说明、是否对外开放），并在 `Configure` 时登记到框架。权限目录、菜单门控、套餐白名单与前端生成的 `packages/contracts/permissions.ts` 都来自这份登记，没有手写的权限或按钮码清单。页面上的一个写动作对应一个操作，前端直接用该操作的权限码控制按钮。

显示名与说明另写在所属包语言文件的 `permissions.<码>.name` / `.description`（权限码的 `-` 换 `_`，10 种区域齐全，`PackageStructureTests` 守着）：权限目录 `permissions.list`、约束规则的目标名与接口文档都按调用方的区域取，描述表里的英文只在回退链用尽时用。目录项的 `resourceName` 是资源的显示名，取接口文档的资源标签 `openapi.tags.<资源>.name`（只给普通端点用的权限码也要登记它的资源标签；插件的来自它握手带来的消息目录）；角色授权、用户直授与套餐白名单的穿梭框按「包.资源」分段，段名用它、资源码跟在后面。

| 属性 | 说明 |
| --- | --- |
| 作用侧 | `Platform` / `Tenant` / `Both`，平台主体与租户主体只能命中各自作用侧的权限（持 `*` 也一样）。任务调度、缓存管理、租户与套餐管理、菜单管理、登录封禁、二次验证规则为 `Platform`，部门与岗位、用户级数据范围与「我的订阅」为 `Tenant`，多数目录类为 `Both` |
| 审计 | `audited: true` 的操作写操作日志 |
| 对外开放 | `external: true` 的码才能给外部账号持有，见[外部账号与外部主体](./authentication#外部账号与外部主体) |

全部权限码可在权限目录页（`/access/permissions`，操作 `permissions.list`）按包、作用侧与审计筛选查看；可选模块关掉后它的权限码不在目录里；插件的权限码随插件加载进目录，卸载即撤回（见[插件](./plugins#加载后的权限与主体)）。宿主命令 `operations` 列出每个操作的权限码或策略（`authenticated` 即登录就能调用，什么都不写的是匿名操作）。

权限码没有通配匹配的语义：前端 `can('identity.users.create')` 精确匹配；后端只有通配授予 `*` 覆盖全部权限（内置角色 `admin` 持有），它同样会被 Deny、作用侧与套餐收窄，`auth.permissions` 返回时把 `*` 展开成本侧目录的全部码。

## 角色

角色是平台库实体 `SysRole`（`sys_role`），不实现 `IMultiTenant`：`OwnerTenantId` 为 `platform` 的是平台角色，否则是那个租户的角色，同表按侧隔离。授予写在框架的授予存储里，主体是 `role:<角色 ID>`，用 ID 不用角色码，各租户可以有同码的角色而授予不串。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `roles.create` / `update` / `delete` / `get` / `list` | `access.roles.create` / `update` / `delete` / `read` | 角色码 2–64 位，小写字母开头、只含小写字母数字与 `-`，创建后不可改；`dataScope` 不写即平台角色全部、租户角色只看自己；`requireTwoFactor` 要求成员开启双因素 |
| `roles.grant` | `access.roles.grant` | 授予权限码（至少 1 个，全部权限可以一次给完），可带生效 / 到期与原因 |
| `roles.deny` | `access.roles.grant` | 拒绝：撤掉同码授予并写 Deny |
| `roles.revoke` | `access.roles.grant` | 解除授予或拒绝 |
| `roles.assign` / `unassign` / `update-member` | `access.roles.assign` | 指派成员（用户须与角色同一侧：注册在这一侧，或本租户的[外部成员](./multi-tenancy#外部成员)与[运维支持成员](./multi-tenancy#运维支持成员)），指派可带有效期，`update-member` 改有效期；再指派时没到期的不变，到期的按这次的有效期续上 |
| `roles.members` / `roles.by-user` / `roles.hierarchy` | `access.roles.read` | 成员、某用户的角色、继承关系 |
| `roles.set-parents` | `access.roles.set-parents` | 设置直接上级（最多 50 个），只存直接边，图上推导，拒绝成环 |

内置角色 `admin` 持有通配授予 `*`、数据范围「全部」：平台一侧由种子 `access.platform` 建并指派 `superadmin`，每个租户在 `tenants.initialize-admin` 时建一份并指派租户管理员。内置角色不能删，也不参与继承、委托与权限条件。

停用角色保留成员与授予，只是不进令牌、也不往下级传授予，用来临时冻结一个角色而不丢配置。删除角色是软删除，但成员指派、授予、规则行、条件、委托、字段安全规则、自定义部门与它作为下级的继承边一并清掉；仍被别的角色继承的不能删，免得悄悄拿走下级持有人的授予。

### 合并优先级 {#合并优先级}

```text
用户 Deny  >  用户 Grant ≈ 委托的权限码  >  角色链 Deny（只拿走本链）  >  角色链 Grant
```

<AuthGrantMergeDiagram />

- Grant 行写框架的 `PermissionGrantRecord`；Deny 以及带有效期或原因的授予另有伴随行 `SysPermissionRule`（`sys_permission_rule`，每个「侧 × 主体 × 权限码」一行）。普通授予不留规则行。
- 授予按侧存放：平台侧的授予（租户列为空）只对平台调用生效，租户侧的只对该租户生效，两边互不渗透；平台账号切换进租户后只按该租户的角色与授予判定，超级管理员的 `*` 也不带进租户。
- 有效期在判定时按当前时间比较，到点即失效，不必重建缓存；规则、指派、继承图与委托在共享缓存里存 60 秒，写入方在工作单元结束后即时失效。
- 判定用的角色取「令牌里激活的角色」与「有效指派」的交集：解除与到期立即生效；新指派的角色等下一次刷新令牌进令牌。
- 授予存储读不到时把失败原样返回（框架给 503 `SECURITY_UNAVAILABLE_001`），不当作没有权限。

**为什么角色上的 Deny 只拿走本链。** 一个人往往同时持有几个角色，各自代表一份职责。角色 A 上写 Deny 的意思是「凭 A 这份职责不能做」，不是「这个人不能做」；要禁止这个人，就在用户本人上写 Deny。这样给角色加 Deny 不会误伤持有别的角色的人。

### 会话角色

签发令牌时（登录、续签、切换租户）由 Access 的 `ISessionRoleActivator` 决定这次会话激活哪些角色：按角色排序号、再按编码逐个加入，会违反拦截类动态职责分离规则的不激活，激活集记在 `SysSessionRole`，有角色被停掉时记一条登录日志（`RoleActivation`）。用户可经 `auth.session-roles` 查看可激活的角色、`auth.activate-roles` 换激活集；`session-roles.list / get`（`access.session-roles.read`）给管理员查各会话的激活情况。规则写法见[约束规则与审批](./approval)。

### 继承与委托

**继承**（`SysRoleInheritance`）：角色继承上级角色的授予，上级的拒绝同样作用于下级。只存直接上级的边，祖先在判定时按边广度优先展开，改一条边不必重算整条链。

- 继承来的授予不写进授予存储，经框架的 `IPermissionGrantSource` 交给检查器，判定仍由过滤器按完整的授予集合给出：上级的授予变了，下级不必跟着改写。
- 停用的上级不传下授予，也截断经过它的继承。
- 只在同一侧的角色之间；写入时防环（新上级不能是本角色的下级）、防冗余（直接上级之间不能互为祖先）。新加上级会让持有者多持有角色，所以按静态职责分离重查，拦截类违规即整体不做。
- 数据范围与字段安全不继承。

**限时委托**（`SysPermissionDelegation`）：委托人把当前持有的一个权限码或一个角色委托给同侧的另一个用户，用于临时代办，不必改角色指派或直授。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `delegations.list` | `access.delegations.read` | 委托列表，状态（未生效、生效中、已到期、已撤销）按时间推出 |
| `delegations.create` | `access.delegations.create` | 必须设到期时间；生效时间为空即立即生效 |
| `delegations.revoke` | `access.delegations.revoke` | 撤销，记撤销时间与撤销人，记录保留 |
| `delegations.delete` | `access.delegations.delete` | 删除记录，任何状态都可删，生效中的随之失效 |

- 被委托人在有效期内、且委托人此刻仍持有时获得该授予：委托人自己被收回了，转出去的随之失效，委托不会比来源更持久。
- 委托不传递：被委托人不能把受委托的东西再委托出去；也不包含数据范围与字段安全。委托的角色须启用且不是内置角色，按它的继承链给授予；约束规则把它算作被委托人持有的角色。
- 同一委托人、被委托人与目标上未撤销、未到期的只能有一条，撤销或到期后可以重建。
- 代他人委托时，操作者自己也要持有所委托的权限或角色（或持 `*`），否则是 `ACCESS_DENIED_012`。
- 被委托人是外部账号时只能委托对外开放的权限码，委托角色则它与上级授予的码都要对外开放，否则新建即 `ACCESS_VALIDATION_065`（见[外部账号与外部主体](./authentication#外部账号与外部主体)）。新建委托的弹窗按 `users.list` 列表项的 `isExternalAccount` 认出外部账号，这时权限码只列权限目录里 `external` 为真的，换成外部账号时已选的不对外开放的码清掉重选；角色不在前端收窄，由后端拒绝。

委托与授权申请在同一个页面（「授权申请」，`/access/delegations`）。授权申请是用户为自己申请权限码或角色、经审批通过后指派，见[约束规则与审批](./approval)。

**继承、委托与直授怎么选**：

| 需求 | 用什么 |
| --- | --- |
| 「经理」天然拥有「员工」的全部能力 | 继承：设上级，员工的授予变了经理自动跟上 |
| 某人休假一周，同事临时代批 | 委托：带到期时间，到点自动收回，委托人被收权即失效 |
| 个别人需要一个角色之外的码 | 用户直授；长期、多人都需要时改成角色 |
| 某人不能做某事，不管他持有什么角色 | 用户 Deny |

## 用户直授

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `user-grants.list` | `access.user-grants.read` | 某用户的直接授予与拒绝 |
| `user-grants.grant` / `deny` / `revoke` | `access.user-grants.grant` | 同一权限码只能在授予或拒绝一侧，可带有效期 |

用户须在这一侧（注册在这里或是本租户的外部成员）；运维支持成员不能直授。

## 套餐门控

租户主体的有效权限与所在租户套餐的白名单求交（Tenancy 经 `Contracts` 的 `IEditionGate` 暴露套餐网关，Access 的 `EditionPermissionFilter` 消费）。作用于 `auth.permissions`、`permissions.list` 与判定本身，不在白名单里即 `SECURITY_DENIED_004`。平台主体不门控；租户未绑定套餐即不受限；新租户缺省绑定缺省套餐（见[多租户 SaaS](./multi-tenancy#套餐与配额)）。

套餐门控让「卖什么版本」与「授给谁」分开：租户管理员可以随意配角色，但套餐里没有的能力，授了也用不上；换套餐（`tenants.change-edition`）或改白名单（`editions.set-permissions`）立即作用于这个租户的全部用户。

::: tip 套餐白名单只在创建时写入
套餐白名单在套餐创建时按当时的权限目录写入，之后才有的权限码（新版本带来的、启用的可选模块、插件）不会自动进已有套餐，要在套餐页给相应套餐放行。
:::

## 菜单

菜单从各包的 `<包>Pages.cs` 页面登记与已安装插件的页面汇总而来（种子 `access.menus` 每次对齐，插件安装、卸载之后也对齐一次）。菜单是平台库目录实体 `SysMenu`（`sys_menu`），两侧共用一棵树、只在平台侧管理，下发时按当前主体的有效权限裁剪：

- 页面节点的来源字段（页面码、路由、组件路径、所需权限）归登记，展示字段（标题、图标、排序、是否显示、是否缓存、是否固定标签、上级目录、启停、徽标）可以在菜单管理里定制，改过即标为已定制、种子不覆盖，`menus.reset` 恢复登记值；登记里已不存在的页面节点随种子删除；页面节点本身不能删，不想显示就设为隐藏；
- 运营可以另建目录、外链与内嵌节点（`menus.create`，编码 `custom.<名>`），都可以放在顶层或某个目录下：外链新标签打开；内嵌的路由按编码生成为 `/embed/<名>`，在应用里的 iframe 中打开，能进标签栏、能固定（对方站点禁止被嵌入时浏览器不显示）；目录可以一层层套，只是不能挂到自己或自己的下级目录下，上级也只能是目录（`ACCESS_VALIDATION_006`）；内置的目录、帮助中心的官方文档（内嵌）与 GitHub、Gitee 外链种类相同，种子只首写一次，之后改、停用、删掉都不覆盖、不补回；
- 没有按钮节点，也不给角色另行分配菜单：菜单可见性完全由页面的权限码决定。

菜单管理的权限码 `access.menus.read / create / update / delete` 只在平台一侧，`menus.set-status` 与 `menus.reset` 用 `update`。

页面登记用 `directory` 指定缺省所属目录（编码在 `Contracts` 的 `MenuDirectories`）：没被定制的页面跟着目录走，目录不在即留在顶层，`menus.reset` 回到这个目录。`affix` 是缺省的固定标签，`badge`（`MenuBadge`）是缺省徽标，`visible`、`keepAlive`、`enabled` 是缺省的显示、缓存与启停（不写即显示、不缓存、启用），没被定制的页面跟着它们对齐：工作台登记为固定，项目概览登记为成功色的圆点。

内置的目录、内嵌与外链定义在 `Access` 包的 `BuiltInMenus.cs`，每个节点逐项写明上级目录、地址、权限、显示、缓存、固定、启停与徽标首写时的值，如 AI 中心带品牌色的 new。二次开发要换缺省就改那一行，只对还没写过菜单的库起作用，已有的库在菜单管理里改。要让一个目录连同下级都不出现，把它的 `Status` 写成停用：隐藏的目录只是自己不显示，下级照常显示。

缺省的树是：

- 工作台：单页，在顶层；
- AI 中心：AI 提供商、AI 助手、AI 提示词、AI 知识库；
- 流程中心：发起中心、审批中心、流程定义、流程实例、表单模板、审批效率；
- 集成中心：邮件配置、短信配置，推送服务（机器人配置、Telegram 机器人、Telegram 群绑定），开放接口（应用管理、开放接口日志）；
- 消息中心：我的消息、通知公告、消息模板、邮件短信、在线聊天、聊天审计；
- 租户管理：租户、套餐、我的订阅；
- 平台管理：系统权限（部门、岗位、用户、子账号、外部主体、角色、权限目录、授权申请、访问策略、约束规则、字段安全、菜单）、系统设置（参数配置、字典、业务编号）、系统服务（任务调度、缓存管理、版本管理、升级记录）、系统监控（服务监控、在线用户）、系统日志（链路追踪与七类日志）、文件服务（文件管理、存储配置、导出中心）、打印服务（打印模板）、报表开发（报表设计、报表中心、数据大屏）、在线开发（代码生成）；
- 插件应用：已安装插件的页面，插件没在本节点加载时不下发（见[插件](./plugins#加载后的权限与主体)）；
- 帮助中心：项目概览、官方文档（内嵌，在应用里打开本项目文档站）与 GitHub、Gitee 两个外链，排在最后。

目录只管展示，页面跨包归到一个目录没有问题；裁剪后空了的目录不下发，所以租户侧看不到只装平台页面的「系统服务」。

「在导航里显示」与「启停」是两回事：隐藏的页面仍有路由、可直接访问；停用的节点（`menus.set-status`）连同子树不下发，页面没有路由。徽标由文字（`badge`，最多 50 个字符）、语气（`badgeType`，取组件库的 `neutral`、`brand`、`info`、`success`、`warning`、`danger`）与圆点（`badgeDot`，优先于文字）组成，壳层显示在菜单项右侧。

`auth.permissions` 一次返回有效权限码、角色、按权限裁剪的菜单树（不含停用的节点）与页面码，前端据此装载动态路由，见[前端路由](../frontend/routing)。

## 权限变更日志

角色授予与撤销、Deny、成员加入与移出（含有效期）、上级角色、委托、用户直授、数据范围、字段安全、权限条件、约束违例、删除角色、套餐白名单、租户换套餐与所有权转移都写权限变更日志（只在调用成功时），见[日志审计](./logging)。

## 进阶与大型项目建议

- **按职责建角色，不按人建。** 角色数量与人数无关、与职责数量相关；一个人身兼几职就持有几个角色。角色上的 Deny 只拿走本链，正好支持这种组合。
- **用继承表达层级，控制深度。** 「员工 → 组长 → 经理」这类层级用上级表达，不要把下级的码逐个复制到上级。每个角色最多 50 个直接上级，但链越深越难排查，三四层通常够用。
- **临时权限带期限。** 授予、指派与委托都能带生效与到期时间，判定时比较，不需要人记得收回。审计时按权限变更日志查「谁在什么时候给了谁什么」。
- **Deny 慎用、留原因。** Deny 是例外，多了就难以推理；写 Deny 时填上原因，规则行会带着它。
- **职责分离交给约束规则。** 「申请人不能审批自己」「出纳与会计不能同一人」这类规则用约束规则（静态与动态职责分离、权限互斥、基数、条件），不要靠人工检查，见[约束规则与审批](./approval)。
- **套餐是商业边界。** SaaS 场景下先按售卖的版本定好白名单，再让租户自己配角色；新版本带来的权限码要在发布说明里提示运营给套餐放行。
- **多实例共享缓存。** 规则、指派、继承图与委托都缓存在共享缓存里，写入方在提交后失效；多实例必须配 Redis，否则别的实例要等 60 秒才看到变化。

## 扩展与二次开发

**登记权限码。** 新建的包在 `<包>Permissions.cs` 里声明，在 Feature 的 `Configure` 里登记进权限目录与框架，菜单页面另用 `<包>Pages.cs` 登记：

```csharp{6-11}
public static class CrmPermissions
{
    public const string OrdersRead = "crm.orders.read";
    public const string OrdersExport = "crm.orders.export";

    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(OrdersRead, "Read orders", PermissionScope.Tenant, description: "View orders.", external: true),
        new(OrdersExport, "Export orders", PermissionScope.Tenant, audited: true, description: "Export orders to a file."),
    ];
}

// CrmFeature.Configure
context.Services.AddPermissionCatalog("crm", CrmPermissions.All);
context.Services.AddPageCatalog("crm", CrmPages.All);
foreach (var permission in CrmPermissions.All)
{
    context.AddPermission(permission.ToDefinition());
}
```

- 资源段要等于操作 ID 的资源段（操作 `orders.export` → `crm.orders.export`），架构测试守着文法与对应关系；每个码在 10 个区域文件里补 `permissions.<码>.name` / `.description`。
- 会与别的扩展包装在一起时资源段带包名前缀，操作 ID 与权限码一起带（操作 `crm-orders.export` → `crm.crm-orders.export`），见[扩展包的资源名](./package#扩展包的资源名)。
- 操作上写 `[Operation("orders.export", Expose = Expose.Http, Permission = CrmPermissions.OrdersExport)]`；只要求登录的自助操作写 `Policy = "authenticated"`。
- 新码不会自动授给任何角色（`admin` 的 `*` 除外），也不会进已有套餐；要在角色页授予、在套餐页放行。
- 加一个包的完整步骤见[新增能力包](./package)。

**判定的扩展点。** 框架的 `IPermissionFilter`（授予命中之后收窄，返回 `Result<bool>`）与 `IPermissionGrantSource`（存储之外的授予）是公开扩展点，Access 自己就是这样接进来的。要加一道全局收窄（例如按许可证关掉某些码），实现一个过滤器登记成单例即可；过滤器只能拿走、不能给出，判定本身失败要返回失败而不是 `false`。

**前端。** 按钮的 `permission` 填后端权限码，路由与菜单由 `auth.permissions` 驱动，不在前端写权限码清单，见[前端权限与脱敏](../frontend/permission)。

## 常见问题

::: details 授了权限，用户还是 403
依次看：令牌是不是还没刷新（新指派要等下一次刷新进令牌）；权限码的作用侧与当前一侧是否相符；用户本人或这条角色链上有没有 Deny、授予与指派是否在有效期内；租户套餐白名单里有没有这个码（`SECURITY_DENIED_004`）；授予上挂没挂权限条件（`ACCESS_DENIED_003`）。权限目录页的试算能按人、按码给出结论。
:::

::: details 超级管理员切进租户后什么都做不了
授予按侧存放，平台侧的 `*` 不带进租户。平台账号要在租户里做事，先作为成员（或运维支持成员）加进租户，再在租户里指派角色。
:::

::: details 菜单里看不到新页面
页面登记在种子 `access.menus` 执行时才进菜单表，发布后要跑一次 `seed`（编排的 init 容器会跑）；之后看页面要求的权限码是否在有效权限里、节点是否被停用、所在目录是否被裁剪为空。
:::

::: details 新权限码租户用不上
新码不会自动进已有套餐，要在套餐页给相应套餐放行；平台主体不受套餐限制，所以平台上能用、租户里用不上多半是这个原因。
:::

::: details 权限分组的标题是英文资源段，或显示成别的包的文案
标题按权限码的资源段取 `openapi.tags.<资源>.name`。显示成英文资源段，多半是权限码的资源段与操作 ID 的不一致，或没登记这个键；显示成别的包的文案，是两个包的资源段重名。两种情况都按[扩展包的资源名](./package#扩展包的资源名)改权限码与文案键。改过的权限码是新码，要重新授给角色，并在套餐白名单里放行。
:::

## 延伸阅读

- [概念：RBAC、ABAC 与数据权限](/concepts/access-control)
- [数据权限与字段安全](./data-permission) · [访问策略与权限条件](./access-policy) · [约束规则与审批](./approval)
- [统一认证](./authentication) · [多租户 SaaS](./multi-tenancy) · [前端权限与脱敏](../frontend/permission)
