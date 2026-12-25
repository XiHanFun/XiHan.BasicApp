来源：https://basicapp.docs.xihanfun.com/backend/data-model

# 数据模型

本页说明 BasicApp 的实体怎么分到平台库与租户库、核心实体之间的关系、各包有哪些实体、框架自带哪些表，以及索引与唯一性规则，适用于要了解表结构归属或新增实体的后端开发者。实体基类见[实体基类](./entity)，库的连接与读写分离见[数据库配置](./database)。

## 概念

### 平台库与租户库

每个实体先回答一个问题：它属于整个平台，还是属于某个租户的业务数据？

- **平台库实体**跨租户存在：一个账号可以加入多个租户，角色与授权要在登录时、切换租户时立即可查，租户与套餐本身是平台的目录。它们永远落在平台库，独立库的租户也读写平台库里的这些表。
- **租户库实体**是某个租户自己的业务数据：部门、文件、通知、日志、聊天。共库租户的这些行与别的租户同表、按 `tenant_id` 隔离；独立库租户的这些行落在它自己的库里。

这条线由基类决定（「库决定协议」）：平台库实体用 `App*` 基类，租户库实体用 `TenantScoped*` 基类并实现 `IMultiTenant`，框架据此选连接、加租户条件，不需要每个查询自己判断。

好处是落点一目了然、不会因为漏写条件而串租户；代价是跨两种库的数据不能靠数据库联表或外键，要在代码里分两步读。拿不准时问自己：租户改成独立库之后，这张表应该跟着搬走吗？跟着搬走的是租户库实体，留在平台的是平台库实体。

### 按侧分属

平台库里有些数据平台与各租户各有一份，比如参数、字典、角色、消息模板。它们实现 `IOwnedByTenant`，列 `owner_tenant_id` 写所属的一侧（平台为 `platform`）。读的时候通常是「平台的加本租户的」（读共享），写的时候只能写自己这一侧（写不共享），见[实体基类](./entity)与[数据访问](./database#数据访问)。

账号不按侧分属：它用 `HomeTenantId` 记注册地（平台账号为 `platform`），加入别的租户靠成员关系。

### 不建外键

实体之间的关系只是 ID 列，库里不建外键：

- 独立库租户的行在另一个库里，跨库的外键建不了；
- 软删除的行还留在表里，外键约束表达不了「引用的行已删除」；
- 按月分表的日志每月一张表，外键也指不过来。

引用的有效性由写入它的操作负责（写入前核对被引用的行存在、在本侧、未删除）；读的时候按 ID 分两步取，或在同一个库里联表。

## 落点规则

| | 平台库实体 | 租户库实体 |
| --- | --- | --- |
| 基类 | `AppEntity` / `AppRecord` / `AppAuditedEntity` / `AppAggregateRoot` | `TenantScopedEntity` / `TenantScopedRecord` / `TenantScopedAuditedEntity` / `TenantScopedAggregateRoot` |
| `IMultiTenant` | 不实现 | 实现，框架仓储按当前租户严格过滤 |
| 归属 | 需要分侧时实现 `IOwnedByTenant`，列 `owner_tenant_id`（平台为 `platform`）；账号用 `HomeTenantId` | `tenant_id`；平台一侧的数据以 `platform` 为租户落在同一张表 |
| 连接 | 永远是默认连接（平台库） | 租户有独立库时落 `shard` 连接，否则与平台库同库、按 `tenant_id` 过滤 |
| 例子 | 账号、会话、租户、角色与授权、菜单、参数、字典、模板、各类配置 | 部门、岗位、文件、通知与收件箱、日志、聊天、知识文档 |

框架仓储要求租户库实体的调用带租户，平台一侧（`platform`）的行经 Runtime 的 `SideRows` 按侧读写。平台扫各租户库的后台工作（日志写入、保留清理、独立库初始化与升级）在自建作用域里经框架 `TenantShardScope` 按租户绑定分片，不在同一个上下文里切换租户。

## 核心关系

<ArchDataModelDiagram />

- **租户与账号**：`SysTenant.TenantId` 是租户目录键，与框架租户目录（`tenant_record`）在同一个工作单元里同步。账号的 `HomeTenantId` 是注册地，进别的租户靠 `SysTenantMember`（租户 × 账号，带生效与到期）。租户的管理员（`AdminUserId`）与套餐（`EditionId`）也是 ID 列。
- **账号的附属**：`SysUserSecurity` 与账号一对一，放密码散列、失败计数、双因素等不随资料一起读的字段；`SysUserSession` 一次登录一行，会话 ID 就是令牌的 `sid`，`ActiveTenantId` 是会话当前所在的租户。
- **角色与授权**：`SysUserRole` 把账号指派到角色，`SysRoleInheritance` 只存直接的继承边，`SysSessionRole` 记会话激活的角色。普通的「角色或用户有某个权限」写在框架的权限授予记录里，`SysPermissionRule` 只存拒绝与带有效期或原因的授予。
- **组织**：`SysDepartment` 用 `ParentId` 组成树（聚合根，改名与换负责人时发领域事件），`SysDepartmentHierarchy` 是闭包表，存全部祖先与后代，查「某部门及下级」不用递归。`SysUserDepartment` 是部门成员（聚合根，变动时发领域事件），经 `UserId` 跨库引用平台库的账号。

## 平台库实体

### 身份（Identity）

| 实体 | 说明 |
| --- | --- |
| `SysUser` | 账号：`HomeTenantId` 为注册地租户（平台账号为 `platform`），状态、是否系统内置账号、资料与头像；外部主体的账号经 `ExternalPartyId` 挂到主体下 |
| `SysUserSecurity` | 账号安全：密码散列、失败计数、锁定期、双因素（密钥加密存储）、开放接口签名设置、登录策略、登录 IP 白名单 |
| `SysUserSession` | 会话：ID 即令牌的 `sid`，`ActiveTenantId` 为会话当前所在的租户；刷新令牌散列、客户端信息、登录地点、设备标识、锁屏、模仿发起人 |
| `SysUserDevice` | 账号登录过的设备：账号加设备唯一，只存设备 Cookie 的散列；判断新设备提醒，「记住此设备」的信任期也在这一行，每个账号最多 50 台 |
| `SysPasswordHistory` | 密码历史（不可复用的深度见系统参数 `identity.password` 的 `historyDepth`） |
| `SysUserPasskey` | 通行密钥：只存公钥、签名计数与认证器属性，按凭据 ID 的散列全局唯一 |
| `SysUserSetting` | 用户设置（用户 × 场景 × 键，值是 JSON）：偏好、收藏、工作台布局 |
| `SysUserNotificationPreference` | 通知偏好 |
| `SysUserExternalLogin` | 第三方账号绑定 |
| `SysUserApiCredential` | 开放接口凭证（密钥加密存储） |
| `SysExternalParty` | 外部主体（客户、合作方、供应商等）：账号挂进来，一个主账号、其余子账号；`IOwnedByTenant` |

### 租户（Tenancy）

| 实体 | 说明 |
| --- | --- |
| `SysTenant` | 租户：目录键 `TenantId`、名称、状态、到期、管理员（即所有者）、套餐、配额、隔离方式与独立库状态；与框架 `TenantRecord` 同事务同步 |
| `SysTenantMember` | 租户成员与运维支持成员，带生效与到期 |
| `SysTenantExpiryReminder` | 到期提醒的结果：租户、到期时间与提醒点唯一，同一个提醒点只发一次；投递前先占住，投完补记收件人数或投不进的原因，不删 |
| `SysEdition` / `SysEditionGrant` | 套餐（价格、计费周期、用户与存储配额）与权限白名单 |

### 授权（Access）

除 `SysMenu` 与 `SysStepUpRule` 外都实现 `IOwnedByTenant`，按侧分开。

| 实体 | 说明 |
| --- | --- |
| `SysRole` | 角色，带数据范围 |
| `SysUserRole` | 角色指派，带生效与到期 |
| `SysRoleInheritance` | 角色继承（只存直接边） |
| `SysPermissionRule` | 拒绝与带有效期或原因的授予；普通授予只写框架的 `PermissionGrantRecord` |
| `SysPermissionDelegation` | 限时委托 |
| `SysPermissionCondition` | 挂在授权绑定上的 ABAC 条件 |
| `SysRoleDataScope` · `SysUserDataScope` · `SysUserDataScopeDepartment` | 角色的自定义部门、用户级数据范围覆盖及其部门 |
| `SysDataScopeDimensionValue` | 角色或用户在一个数据范围维度上允许的一个键 |
| `SysFieldSecurityRule` | 字段安全规则 |
| `SysAccessPolicy` · `SysAccessPolicyCondition` | 访问策略及其条件 |
| `SysConstraintRule` · `SysConstraintRuleItem` | 约束规则及其规则项 |
| `SysSessionRole` | 会话激活的角色 |
| `SysStepUpRule` | 二次验证规则：按操作 ID 要求或加严二次验证，只在平台侧管理、作用于全部调用 |
| `SysMenu` | 菜单：两侧共用一棵树，页面节点由页面登记派生，另有运营建的目录与外链 |

### 平台能力与可选模块

| 包 | 实体 |
| --- | --- |
| Settings | `SysConfig`、`SysDict`、`SysDictItem`、`SysNumberingRule`、`SysNumberingAllocation`（均 `IOwnedByTenant`） |
| Notification | `SysMessageTemplate`、`SysEmail`、`SysSms`、`SysBotMessage`、`SysEmailConfig`、`SysSmsConfig`、`SysBotConfig`、`SysTelegramChatBinding`（均 `IOwnedByTenant`）；`SysTelegramBot`、`SysTelegramChat`、`SysTelegramMessage`（只在平台） |
| Files | `SysStorageConfig`（`IOwnedByTenant`，密钥加密存储） |
| OpenPlatform | `SysOAuthApp`、`SysOAuthCode`、`SysOAuthToken`、`SysOAuthConsent`、`SysOAuthSigningKey`；`SysInboundWebhook`（入站 Webhook 报文，只在平台，按月分表）；`SysWebhookSubscription`（出站 Webhook 订阅，按侧）、`SysWebhookDelivery`（出站 Webhook 投递，按侧，按月分表） |
| Printing | `SysPrintTemplate`（`IOwnedByTenant`） |
| Reporting | `SysReport`、`SysReportVersion`（均 `IOwnedByTenant`） |
| AI | `SysAiProvider`、`SysAiPrompt`、`SysAiAssistant`（只在平台） |
| CodeGeneration | `SysCodeGenDataSource`、`SysCodeGenTable`、`SysCodeGenTableColumn`、`SysCodeGenTemplate`、`SysCodeGenHistory`（只在平台） |
| Plugins | `SysPlugin`、`SysPluginVersion`、`SysPluginGrant`（只在平台） |
| Runtime | `SysVersion`、`SysMigrationHistory`：结构版本台账与升级脚本记录，平台库与每个独立库各一份 |

## 租户库实体

| 包 | 实体 | 说明 |
| --- | --- | --- |
| Organization | `SysDepartment`、`SysDepartmentHierarchy`、`SysPosition`、`SysUserDepartment` | 部门（闭包表维护层级）、岗位、部门成员（部门与部门成员是聚合根，发出领域事件） |
| Access | `SysPermissionRequest` | 授权申请 |
| Files | `SysFile`、`SysFileStorage`、`SysFileUpload`、`SysExportTask`、`SysImportTask`、`SysImportHistory` | 文件、副本、分片上传会话、导出任务、导入任务、导入历史 |
| Notification | `SysNotification`、`SysUserNotification`、`SysNotificationTenantDelivery` | 通知、按人投递、平台群发到各租户的投递进度与已读汇总（只在平台一侧） |
| Auditing | `SysAccessLog`、`SysLoginLog`、`SysExceptionLog`、`SysDiffLog`、`SysPermissionChangeLog`、`SysConditionHit`、`SysOpenApiLog`、`SysOutboundCallLog` | 八类日志，共同基类 `AuditLogRecord`，按月分表（`[SplitTable(SplitType.Month)]`），只追加 |
| Workflow | `SysWorkflowTaskRecord`、`SysWorkflowDelegation`、`SysWorkflowOpinion`、`SysWorkflowMessageReceipt` | 审批记录（办理、退回、转办、加签、催办、按代理转出、被改派、被跳转作废、抄送，办理类的记下待办到达时间供效率统计算用时）、审批代理设置、常用意见与已处理的工作流事件回执 |
| Forms | `SysFormTemplate`、`SysFormTemplateVersion`、`SysFormRecord` | 表单模板、已发布版本与流程实例的单据 |
| Chat | `SysChatConversation`、`SysChatConversationMember`、`SysChatMessage`、`SysChatMessageReaction`、`SysChatCall`、`SysChatCallParticipant` | 会话、成员、消息、表情回应、通话与通话参与者 |
| AI | `SysKnowledgeDocument` | 知识文档 |

操作日志没有应用表：它就是框架的操作审计 `audit_record`（经 `Auditing.Database` 落库），Auditing 包只提供查询面。

按月分表的日志建表时只建当期的表，之后写入时经分表入口按月建表。

## 框架 Provider 的表

框架 Provider 的表与应用实体一起由表结构升级器按实体建出，表名是类名的 snake_case：

| 表 | 来源 | 在哪个库 |
| --- | --- | --- |
| `tenant_record` | `MultiTenancy.Database`：租户目录与分片属性 | 平台库 |
| `permission_grant_record` | `Security.Database`：权限授予（主体类别、主体 ID、权限、所在侧） | 平台库 |
| `audit_record` | `Auditing.Database`：操作审计（即操作日志） | 平台库 |
| `job_entity`、`trigger_entity`、`job_run_entity`、`scheduler_lease_entity`、`scheduler_node_entity` | `Scheduling.Database`：作业、触发器、运行记录、租约与节点 | 平台库 |
| `workflow_*_record` | `Workflow.Database`：租户的流程定义、实例、节点实例与书签 | 租户库（实现 `IMultiTenant`） |
| `platform_workflow_*_record`、`workflow_lock_record` | `Workflow.Database`：平台的流程定义、实例、节点实例与书签，及租约 | 平台库 |
| `message_translation` | `Localization.Database`：运营覆盖的译文 | 平台库 |
| `outbox_message` | 事务发件箱 | 投递循环、积压探测与死信重投在平台库与每个独立库上各扫一遍 |

## 索引与唯一性

编码、键名这类唯一性由操作在写入前检查并返回本包的 `CONFLICT` 错误码（如参数键在本侧唯一），数据库再用唯一索引兜住并发写入：

- 软删除实体用部分唯一索引，只约束未删除的行（`ux_<表>_<列>… WHERE is_deleted = false`）：同一个编码删了再建、再删都不冲突。实体上写 `[EntityIndex(nameof(…), IsUnique = true, Name = "ux_<表>_<列>…")]`，由框架在建表之后补建（开发库跟着 InitTables，正式库与租户独立库跟着表结构升级器）：PostgreSQL、SQLite、SQL Server 是带条件的索引，MySQL（8.0.13 起）与 Oracle 是每列 `CASE WHEN is_deleted = 0 THEN 列 END` 的函数索引。
- 不软删除的实体（关联表、只增的记录）用唯一的 `[SugarIndex]`；外键查找与列表的筛选、排序用普通 `[SugarIndex]`（`ix_<表>_<列>`）。索引名都写出表名（`ix_sys_oauth_app_owner_user_id`），按月分表的日志用 `{split_table}` 占位，每张月表各带一份。
- 结构测试守护：集成测试 `EntityIndexTests` 检查软删除实体不写唯一的 `[SugarIndex]`，`[EntityIndex]` 只用于软删除实体的唯一约束，列都是实体的属性，索引名不超过 PostgreSQL 的 63 字符（过长时列段写短名）且不重名；架构测试 `EntityMappingTests` 守住表名、列名显式写出，索引名是 `ix_` / `ux_` + 表名 + 列。

跨归属的规则（如字典码平台与租户不可重复）索引表达不了，只靠操作里的检查。并发写入越过操作里的检查、撞上唯一索引（唯一的 `[SugarIndex]` 或软删除实体的 `[EntityIndex]`）时，框架仓储核对后按唯一键重复返回 `PERSISTENCE_CONFLICT_003`（HTTP 409，`index` 是索引名），调用回滚。

## 进阶与大型项目建议

- **新增实体先定落点**：照[平台库与租户库](#平台库与租户库)里的问题选基类；平台库里平台与租户各有一份的数据再实现 `IOwnedByTenant`。选错了之后改落点要搬数据，代价远大于一开始想清楚。
- **会无限增长的表**：只追加、按时间查的记录（日志、投递记录）参照现有日志用按月分表，配合保留期清理；查询时总带时间范围。
- **为列表建索引**：列表常用的筛选与排序列加普通索引，唯一性按上面的规则写；索引名照约定写出表名，结构测试会核对。
- **跨库的读**：租户库里的行要显示账号名时，先取出这一页的 `UserId`，再按 ID 批量读账号，不要逐行查。

## 常见问题

**能不能给表加外键？** 不建议。独立库租户的行与被引用的行不在一个库，软删除与按月分表也让外键表达不了真实的约束，见[不建外键](#不建外键)。

**删了一个编码，再建同一个编码为什么不冲突？** 软删除实体的唯一索引只约束未删除的行，删掉的行不参与唯一。

**我的实体该实现 `IOwnedByTenant` 还是用 `TenantScoped*` 基类？** 看数据要不要随独立库搬走：要搬走用 `TenantScoped*`；留在平台库、但平台与各租户各有一份的，实现 `IOwnedByTenant`。

**为什么独立库租户的操作日志在平台库？** 操作日志是框架的 `audit_record`，它不实现 `IMultiTenant`，落默认连接；Auditing 包自己的八类日志是租户库实体，随独立库走。

## 延伸阅读

- [实体基类](./entity) · [数据库配置](./database) · [表结构升级](./upgrade) · [多租户 SaaS](./multi-tenancy) · [数据权限](./data-permission)
- 框架：[领域模型](https://framework.docs.xihanfun.com/persistence/domain) · [仓储](https://framework.docs.xihanfun.com/persistence/repositories)
