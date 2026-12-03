来源：https://basicapp.docs.xihanfun.com/concepts/multi-tenancy

# 多租户 SaaS

多租户是让一套部署同时服务多个客户（租户），而每个租户只看得到自己的数据。本页讲多租户的几种数据隔离模型与租户识别方式的取舍，以及本应用的「平台库 + 租户库」是怎样落地的。

## 是什么

- **租户**：使用系统的一个组织（一家公司、一个学校、一个门店集团）。租户有自己的用户、角色、业务数据与配置。
- **多租户**：一套程序、一次部署服务所有租户，相对的是「每个客户单独部署一套」。这是[软件即服务（SaaS）](https://zh.wikipedia.org/wiki/软件即服务)最常见的交付方式，见[多租户技术](https://zh.wikipedia.org/wiki/多租户技术)。
- **平台**：运营这套系统的一方。平台管理员开通租户、分配套餐，但平台本身不是一个租户。

多租户要回答两个问题：**这次请求属于哪个租户**（租户识别），以及**租户的数据放在哪里、怎么隔开**（数据隔离）。

## 解决什么问题

- **成本**：一套部署、一份运维服务成百上千个客户，比每个客户一套省得多。
- **交付速度**：开通一个新客户只是写几条数据，不必装一套环境。
- **统一升级**：修一个缺陷、发一个功能，所有租户同时受益。

代价是隔离必须做对：任何一处查询忘了带租户条件，都可能把 A 公司的数据给 B 公司看到。

## 三种隔离模型

<ConceptTenancyModelsDiagram />

| | 共享库、共享表 | 共享库、独立 schema | 独立库 |
| --- | --- | --- | --- |
| 做法 | 所有租户的数据在同一组表里，每行带租户列 | 一个数据库里每个租户一个 schema，表结构相同 | 每个租户一个数据库 |
| 隔离强度 | 弱：全靠每条查询带租户条件 | 中：靠连接切换 schema | 强：物理分开，连错库才会串 |
| 单租户成本 | 最低 | 中 | 最高（连接数、存储、监控逐库计） |
| 升级表结构 | 一次完成 | 逐 schema 执行 | 逐库执行，要处理部分失败 |
| 单租户备份、恢复、迁出 | 难：要按租户列筛出数据 | 较易：按 schema 导出 | 容易：整库操作 |
| 「吵闹的邻居」 | 明显：大租户拖慢所有人 | 仍共用一个库的资源 | 可以把大租户放到单独的服务器 |
| 适合 | 大量中小租户 | 租户数中等、库支持 schema 的场景 | 大客户、合规要求数据独立存放 |

实践中常见的是**混合模型**：缺省用共享表承载大量小租户，对付费更高或有合规要求的租户单独建库。

## 租户识别

| 来源 | 说明 | 风险 |
| --- | --- | --- |
| 子域名或自定义域名 | `acme.example.com` → 租户 `acme` | 需要泛域名证书与 DNS；域名只能说明「想访问谁」，不能证明「你是谁」 |
| 请求头或查询串 | `X-Tenant-Id: acme` | 调用方可以随意改写，必须再和登录身份核对 |
| 令牌声明 | 登录时把租户写进签名的访问令牌 | 改不了；切换租户要重新签发令牌 |

最稳妥的做法是**以令牌声明为准**：租户是身份的一部分，由服务端在登录时确定并签名，其他来源最多用于登录前的展示。

## 优缺点

| | 说明 |
| --- | --- |
| 优点 | 运维成本按租户摊薄；开通快；升级一次覆盖全部租户；平台可以统一做计费、配额与运营 |
| 缺点 | 隔离逻辑渗透到每个查询、缓存键、文件路径、后台作业与消息里，写错一处就是数据泄露；单个租户的定制受限；大租户可能影响其他租户 |

## 适用场景

- 适合：面向多个企业客户的 SaaS 产品、集团内多个子公司或门店共用的系统、给渠道商开通独立空间的平台。
- 不必用：只服务一个组织的内部系统。这时多租户只增加复杂度，可以只用平台一侧，或在开通一个租户后一直在其中使用。

## 怎么取舍

- **小型项目**：用共享表模型，并让框架在仓储层统一加租户过滤，而不是在每个查询里手写条件；租户只从令牌解析。等真有客户要求独立存放数据时，再把它切到独立库。
- **大型项目**：采用混合模型——缺省共享表，为大客户或受监管客户配独立库；把独立库的建库、升级、备份做成可重复执行的流程，并为「某个租户的库升级失败」准备好只影响该租户的处理方式。租户数量再大时，考虑按租户把共享表也分到多个库（分片）。

::: warning 隔离不只在数据库
缓存键、对象存储路径、后台作业、消息与推送都要带上租户。只隔开了表，没隔开缓存，一样会串数据。
:::

## 本应用怎么落地

<ConceptTenancyLayoutDiagram />

### 平台库与租户库

- **平台库**是宿主绑定 `db`（`XiHan:Bindings:db`）指向的库，启动必需。用户、会话、租户、套餐、角色、菜单、参数、字典等平台库实体放在这里，它们不按租户过滤。平台与租户各有一份的数据（角色与用户的角色分配、参数、字典、消息模板、存储配置等）用 `OwnerTenantId` 区分属于平台（`platform`）还是某个租户；账号用 `HomeTenantId` 记注册地，会话用 `ActiveTenantId` 记当前所在的租户；租户、套餐与菜单由平台统一维护，不分侧。
- **租户库实体**（部门、岗位、文件、通知、聊天、工作流等）继承 `TenantScoped*` 基类、带 `tenant_id` 列，由框架仓储按当前租户严格相等过滤；没有租户上下文的调用一行也查不到。

### 两种隔离方式，按租户选择

每个租户的隔离方式（`SysTenant.IsolationMode`）二选一：

| 方式 | 说明 |
| --- | --- |
| `Field`（缺省） | 共享库、共享表：租户库实体的表就在平台库里，与其他 `Field` 租户同表，按 `tenant_id` 隔离 |
| `Database` | 独立库：这个租户的租户库实体落在它自己的库里，库类型可以是 `postgresql`、`mysql`、`sqlserver` 或 `sqlite`；表里仍带 `tenant_id`，过滤照常生效 |

「共享库、独立 schema」不提供。独立库的连接串经 `ISecretProtector` 加密后存进租户记录，用到时由分片解析器解密；解不开即报错，不会退回共享库。开通独立库分两步：`tenants.configure-database` 设隔离方式与连接，`tenants.initialize-database` 建库、只建租户库实体的表并登记结构版本；初始化成功之后连接不能再改。

表结构升级时，平台库升级失败会中断启动；某个独立库升级失败只让这一个租户暂不可用，其他租户不受影响（见[首次初始化与表结构升级](/deployment/initialization)）。

### 租户只从令牌解析

- 访问令牌的 `tenant` 声明就是当前租户（声明名由 `XiHan:MultiTenancy:TenantClaim` 配置，缺省 `tenant`）；平台账号的令牌没有这个声明，按平台一侧处理。
- HTTP、gRPC、MCP 的入站请求不能用请求头、查询串或 Baggage 指定租户；作业、消息处理、工作流这类进程内调用由框架带上租户上下文。
- `XiHan:MultiTenancy:ValidateAgainstStore` 为 `true` 时，每次调用都核对租户目录：租户不存在或已停用即拒绝。`RequireTenant` 为 `false`，所以平台账号可以调用平台一侧的操作。
- 一个账号可以属于多个租户（注册地租户与作为成员加入的租户），登录后用 `auth.switch-tenant` 切换：会话保留、令牌重新签发、前端整页重建。
- 租户可以绑定自定义域名，但域名只用于登录前显示租户的品牌、预填租户（`site.resolve`），不参与身份判定。

### 套餐、配额与平台运营

租户绑定套餐：套餐的权限白名单与租户的有效权限求交，席位与存储上限经配额约束。租户的开通、启停、到期、成员与所有权转移都由平台在「租户管理」里操作，详见[后端：多租户 SaaS](/backend/multi-tenancy)。

### 详细说明

- [后端：多租户 SaaS](/backend/multi-tenancy) · [数据库配置](/backend/database) · [数据模型](/backend/data-model)
- [首次初始化与表结构升级](/deployment/initialization) · [表结构升级](/backend/upgrade)

## 延伸阅读

- [多租户技术](https://zh.wikipedia.org/wiki/多租户技术) 与 [软件即服务](https://zh.wikipedia.org/wiki/软件即服务)（维基百科）
- [多租户解决方案的体系结构指南](https://learn.microsoft.com/zh-cn/azure/architecture/guide/multitenant/overview) 与其中的 [租户模型](https://learn.microsoft.com/zh-cn/azure/architecture/guide/multitenant/considerations/tenancy-models)、[存储与数据的方法](https://learn.microsoft.com/zh-cn/azure/architecture/guide/multitenant/approaches/storage-data)（Microsoft Learn）
- [多租户 SaaS 数据库租户模式](https://learn.microsoft.com/zh-cn/azure/azure-sql/database/saas-tenancy-app-design-patterns)（Microsoft Learn）
- [分片模式](https://learn.microsoft.com/zh-cn/azure/architecture/patterns/sharding)（Microsoft Learn）
- PostgreSQL 的 [schema](https://www.postgresql.org/docs/current/ddl-schemas.html) 与 [行级安全策略](https://www.postgresql.org/docs/current/ddl-rowsecurity.html)
