来源：https://basicapp.docs.xihanfun.com/backend/entity

# 实体基类

BasicApp 的每个实体都从 `XiHan.BasicApp.Contracts/Entities/` 里的一组基类派生：选对基类，主键、并发戳、审计时间与操作人、软删除、租户列就都有了，仓储会自动维护它们。本页说明有哪些基类、怎么选、字段由谁维护、平台数据怎么分侧，以及领域事件怎么发，适合新增实体之前阅读。

## 为什么要有应用基类

框架只提供实体协议接口（`IEntity<TKey>`、`IHasConcurrencyStamp`、`IHasCreationTime`、`IHasModificationTime`、`ISoftDeletable`、`IMultiTenant`、`IAggregateRoot<TKey>` 等），不提供基类；仓储看到实体实现了哪个接口，就自动做对应的事（填时间、比对并发戳、软删除、按租户过滤）。领域模型的通用概念见框架站的[领域模型](https://framework.docs.xihanfun.com/persistence/domain)。

BasicApp 用这些接口组合出一组固定的基类，并补上框架没有的「操作人」字段（`IHasCreator`、`IHasModifier`、`IHasDeleter`）。这样做的好处：

- 全应用的公共列名、类型、长度只在基类上写一次，`EntityMappingTests` 能统一检查；
- 选基类就是在回答「这张表要不要审计、要不要软删除、在平台库还是租户库」，决定一目了然；
- 审计日志、数据变更日志、软删除后重建唯一键这些行为对所有实体一致。

代价是基类组合是固定的几档，想要「有修改时间但不软删除」这类组合时没有现成基类，需要按下面的取舍选最接近的一档。

## 基类一览

<ArchEntityTreeDiagram />

| 基类 | 组合 | 新增的列 | 用途 |
| --- | --- | --- | --- |
| `AppEntity` | `IEntity<Guid>`、`IHasConcurrencyStamp` | `id`、`concurrency_stamp` | 关联表、无审计的行 |
| `AppRecord` | `AppEntity` + `IHasCreationTime` + `IHasCreator` | `created_at`、`created_by` | 只增不改的记录：日志、流水、投递记录、授予规则行 |
| `AppAuditedEntity` | `AppRecord` + `IHasModificationTime` + `IHasModifier` + `ISoftDeletable` + `IHasDeleter` | `modified_at`、`modified_by`、`is_deleted`、`deleted_at`、`deleted_by` | 缺省选择 |
| `AppAggregateRoot` | `AppAuditedEntity` + `IAggregateRoot<Guid>` | 无（领域事件缓冲不落库） | 有行为、要发领域事件的聚合 |
| `TenantScopedEntity` / `TenantScopedRecord` / `TenantScopedAuditedEntity` / `TenantScopedAggregateRoot` | 上面四个各自 + `IMultiTenant` | `tenant_id` | 只用于租户库实体 |

叫 `TenantScoped*` 是为了不与框架 `MultiTenancy.Database` 的租户目录实体 `TenantRecord` 重名。

### 怎么选

1. 先定库：数据属于某个租户、租户之间完全隔离（部门、岗位、聊天、租户自己的仓库）→ 租户库，用 `TenantScoped*`；平台统一管理、或者平台与租户两侧都有、要能「读共享」（用户、角色、参数、字典、模板）→ 平台库，用 `App*`。两种库的区别见[数据模型](./data-model)。
2. 再定审计：会被修改、删除的业务数据用 `*AuditedEntity`；只追加、不修改的日志与流水用 `*Record`；多对多的关联行用 `*Entity`。
3. 最后看行为：聚合要在状态变化时通知别的包，用 `*AggregateRoot`。

## 字段约定

| 字段 | 类型与列 | 谁维护 |
| --- | --- | --- |
| `Id` | `Guid`，UUID v7（经 `IIdGenerator<Guid>` 取），主键列 `id` | 操作里 `ids.NewId()` |
| `ConcurrencyStamp` | `string`，`concurrency_stamp` 长度 32 | 框架仓储：写入时生成，更新时比对，不一致即冲突 |
| `CreatedAt` / `ModifiedAt` / `DeletedAt` | `DateTimeOffset`，库内 UTC | 框架仓储 |
| `CreatedBy` / `ModifiedBy` / `DeletedBy` | `string?`，长度 512，值为主体 ID | Runtime 的 SqlSugar 回调（见下） |
| `IsDeleted` | `bool` | 框架仓储：删除即置位，查询自动排除 |
| `TenantId` | `string`，`tenant_id` 长度 64 | 框架仓储按当前租户写入并严格过滤 |

UUID v7 带时间顺序，作主键时插入基本落在索引尾部，比随机 GUID 的页分裂少，又不像自增 ID 那样暴露数量、跨库合并时冲突。

### 操作人字段的填充

框架没有操作人字段。Runtime 的 `AuditorStampMiddleware` 在管道的 Transaction 阶段把当前已认证主体的 ID 放进异步本地值（`AuditorStamp`），SqlSugar 的 `AopEvents.DataExecuting` 回调据此在插入、更新、软删除时填 `CreatedBy` / `ModifiedBy` / `DeletedBy`。

不经依赖注入，是因为 SqlSugar 的连接配置在装配时只建一份，回调里拿不到作用域服务，异步本地值是能读到当前主体的方式。作业与种子里的写入没有主体，操作人字段为空；要以某个主体写入时用 `AuditorStamp.Enter(主体 ID)` 开一段范围：

```csharp
using (AuditorStamp.Enter(userId))
{
    await repository.AddAsync(entity, cancellationToken);
}
```

## 平台数据：不实现 `IMultiTenant`

框架仓储对实现了 `IMultiTenant` 的实体做严格相等过滤：没有租户上下文时看不到任何行。平台管理员的调用没有租户上下文，所以平台库实体不能靠租户列区分平台与租户。

平台库实体（用户、会话、租户、套餐、角色与授权、菜单、参数、字典、模板、各类配置等）不实现 `IMultiTenant`。需要区分数据属于平台还是某个租户时，实体实现 `IOwnedByTenant`，以显式列 `OwnerTenantId` 记录属主，平台的值固定为 `platform`（`TenantIds.Platform`）。账号 `SysUser` 用 `HomeTenantId`（注册地，平台账号为 `platform`），会话 `SysUserSession` 用 `ActiveTenantId`（会话当前所在的租户，平台为空）；登录等还没有租户上下文的操作按这些列显式查询。

Runtime 的 `TenantScopedQuery` 为 `IOwnedByTenant` 提供两个查询扩展：

| 扩展 | 语义 | 用在 |
| --- | --- | --- |
| `OwnedByCurrentTenantOrPlatform(context)` | 读共享：当前租户的加平台的；没有租户时只有平台的 | 读参数、字典、模板，租户覆盖平台 |
| `OwnedByCurrentTenant(context)` | 写不共享：只认当前一侧 | 修改、删除 |

「读共享、写只本侧」是平台库实体的通用规则：租户能看到平台提供的缺省数据并在自己一侧覆盖，但改不到平台的那一份。

## 实体示例

```csharp
/// <summary>
/// 系统参数
/// </summary>
[SugarTable(TableName = "sys_config", TableDescription = "系统参数（平台库实体，不实现 IMultiTenant）")]
[EntityIndex(nameof(OwnerTenantId), nameof(Key), IsUnique = true, Name = "ux_sys_config_owner_tenant_id_key")]
public sealed class SysConfig : AppAuditedEntity, IOwnedByTenant
{
    [SugarColumn(ColumnName = "owner_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "属主租户 ID")]
    public string OwnerTenantId { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "key", Length = 512, IsNullable = false, ColumnDescription = "参数键")]
    public string Key { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "group", Length = 512, IsNullable = true, ColumnDescription = "分组（自由文本，用于列表归类）")]
    public string? Group { get; set; }

    [SugarColumn(ColumnName = "value", IsNullable = true, ColumnDescription = "参数值")]
    [LongText]
    public string? Value { get; set; }

    [SugarColumn(ColumnName = "data_type", IsNullable = false, ColumnDescription = "数据类型")]
    public ConfigDataType DataType { get; set; } = ConfigDataType.Text;

    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public SettingStatus Status { get; set; } = SettingStatus.Active;

    // 其余列同样写法（实际代码每个属性都有 <summary>）
}
```

写法规则：

- 类名以 `Sys` 开头。表名、列名不靠命名约定推出（缩写会被拆错，`SysOAuthApp` 会推成 `sys_o_auth_app`），实体显式写 `[SugarTable(TableName, TableDescription)]`，映射到列的属性写 `[SugarColumn(ColumnName, Length, IsNullable, ColumnDescription)]`；名字用小写下划线（`sys_oauth_app`、`owner_tenant_id`），可空与属性类型一致。基类的公共列在 Contracts 的基类上写好了。
- 字符串列在 `[SugarColumn]` 里写 `Length`，长文本不写长度、另标 `[LongText]`；不用 `[StringLength]` / `[MaxLength]` 给实体定长度。给已有行的表加列时，非可空的字符串与日期列要声明成可空。
- 索引名明确写出：`[SugarIndex("ix_<表>_<列>…", …)]`，唯一的 `ux_` 开头，按月分表的用 `{split_table}` 占位；软删除实体的唯一约束写 `[EntityIndex(…, IsUnique = true, Name = "ux_<表>_<列>…")]`，不软删除的用唯一 `[SugarIndex]`，见[索引与唯一性](./data-model#索引与唯一性)。
- 实体类的 `<remarks>` 讲这个实体为什么这样设计：为什么单独成表、落哪个库、结构与唯一性的取舍、为什么软删或只追加、已知限制。
- 架构测试 `EntityMappingTests` 守护上面几条：缺表名、列名、说明、长度，可空与类型不符，或索引名不合 `ix_` / `ux_` + 表名 + 列即失败。
- 枚举在库里存整数，JSON 里是字符串（各包 `JsonContext` 按字符串序列化）。只被一个实体用到的枚举写在那个实体的文件里（实体类之后，同一命名空间）；两个以上实体或跨包共用的单独成文件，如 `ConfigDataType` 在 `Contracts/Settings/`、`SettingStatus` 单独一个文件。
- 写入极频繁或只存密文与计数的实体（会话、用户设置、账号安全、OAuth 授权码与令牌、邮件短信的发送记录、聊天会话与成员等）在类上标 `[DiffLogIgnored]`，不进数据变更日志；其余全审计实体缺省都记前后值。

## 领域事件

领域事件让一个包在状态变化时通知别的包，而不需要知道谁在听：Organization 不引用 Chat，但部门成员变了，Chat 能同步部门群。

```text
聚合 Raise → 工作单元提交前写进发件箱（与业务写入同一事务）→ 后台投递 → 订阅方的消息处理器
```

`AppAggregateRoot` 带事件缓冲，派发流程：

1. 聚合在方法里 `Raise(事件)`。
2. 每种事件在发出方的 `Configure` 里用 `context.Services.AddDomainEvent(主题, 类型, JsonTypeInfo, 主体)` 显式登记，主题格式 `basicapp.<包>.<事件>`。
3. 工作单元在提交前经发件箱把事件打成 CloudEvents 信封，与业务写入同事务（宿主恒装 `OutboxFeature`），再由后台投递。
4. 聚合记了没登记的事件，提交时调用失败（`MESSAGING_VALIDATION_003`）。

```csharp
// IdentityFeature.Configure
context.Services.AddDomainEvent(Topics.IdentityUserCreated, Topics.IdentityUserCreated, PublicEventsJsonContext.Default.UserCreated, static e => e.UserId.ToString());
context.Services.AddPublicEvent(Topics.IdentityUserCreated);

// ChatFeature.Configure：订阅方
context.Services.AddMessageHandler<MembershipChangedHandler>(Topics.OrganizationMembershipChanged);
```

为什么经发件箱：如果在业务提交之后再发消息，进程在两者之间崩溃就会丢事件；先发再提交，提交失败又会发出不存在的事实。写进同一事务的发件箱表，保证「数据改了，事件一定会发出」。代价是投递有延迟、至少一次、可能乱序，所以处理器要按处理时的当前状态核对，重复处理无副作用。

主题常量集中在 Contracts 的 `Topics`，事件记录放在 Contracts 里发出方的目录（订阅方不引用发出方的包），序列化用 Contracts 的 `PublicEventsJsonContext`。信封带发生时的租户：平台代租户做的改动在平台一侧、不带租户，事件里另有注册地等字段。

### 公开事件

Contracts 的 `PublicEvents` 列出可以被插件与出站 Webhook 订阅的事件（见[插件](./plugins#订阅公开事件)与[开放平台](./open-api)）：

| 主题 | 发出 | 包内订阅方 |
| --- | --- | --- |
| `basicapp.identity.user-created` | Identity：管理员新建、导入、自助注册与开通租户时初始化管理员（`SysUser` 是聚合根）；种子建的不发 | — |
| `basicapp.identity.user-status-changed` | Identity：停用、启用、锁定、解锁与本人注销，状态真的变了才发 | — |
| `basicapp.organization.membership-changed` | Organization：加入或移出部门（`SysUserDepartment` 是聚合根） | Chat：同步部门群成员（见[在线聊天](./chat#部门群同步)） |
| `basicapp.tenancy.tenant-created` | Tenancy：平台开通租户（`SysTenant` 是聚合根），信封不带租户 | — |
| `basicapp.workflow.approval-completed` | Workflow：收到框架的实例完成事件后转发审批业务的顶层实例（不是领域事件、不经发件箱，消息 ID 取原消息的） | — |
| `basicapp.workflow.task-created` / `task-completed` / `task-returned` / `task-transferred` / `task-urged` / `task-removed` / `task-revoked` | Workflow：收到框架同名的任务事件后转发，载荷 `WorkflowTaskChanged`（同上，不经发件箱，消息 ID 取原消息的） | — |

另有不公开的内部主题，只给宿主里的别的包用：Organization 在部门改名或换负责人时记的 `basicapp.organization.department-changed`（`SysDepartment` 是聚合根，经发件箱），Chat 据此对齐部门群的名称与群主；Realtime 在连接登记变化时直接发布的 `basicapp.realtime.presence-changed`（没有业务写入，不经发件箱），Chat 据此推送在线状态。

`contracts export` 另出 `frontend/contracts/events.json`：每个公开事件的主题、CloudEvents 类型（与主题相同）、发出的包、说明与载荷的 JSON Schema，给插件开发者对照，CI 的契约漂移门禁一并比对。

### 新加一个公开事件

1. 在 Contracts 的 `Topics` 加主题常量，在发出方的目录加载荷记录，并登记进 `PublicEventsJsonContext`。
2. 在 `PublicEvents` 加一项：`Package` 写发出它的包，`NameKey` 取发出方 `<包>Messages` 里的键。
3. 发出方的 `<包>Messages` 加常量、10 个区域文件补显示名。
4. 发出方的 `Configure` 里 `AddDomainEvent(…)` 与 `AddPublicEvent(主题)`。

架构测试 `PublicEventNames_AreMessagesOfThePackageThatRegistersThem` 核对显示名的键属于那个包、10 个区域都有。可选模块关掉时它的事件不登记，也就不在订阅可选的列表里。

订阅方在自己的 `Configure` 里 `AddMessageHandler<THandler>(主题)` 登记。其余跨包协作走 Contracts 里的接口（如经 `IMessageSender` 排队邮件与短信），推送走 `IRealtimePush`。

## 常见问题

::: details 什么时候用 `AppRecord` 而不是 `AppAuditedEntity`？
数据只追加、生成后不改也不删（或只按保留期整批清理）时用 `AppRecord`：没有修改与软删除列，表更窄，也不会误进「回收站」语义。会被用户修改或删除的业务数据一律用 `AppAuditedEntity`。
:::

::: details 平台库实体为什么不直接用 `tenant_id` 列加一个 `platform` 值？
实现 `IMultiTenant` 的实体会被框架严格按当前租户过滤，平台管理员（没有租户上下文）就什么都看不到了；而且租户读不到平台提供的缺省数据。用不参与自动过滤的 `OwnerTenantId`，再在查询里显式选「读共享」或「写本侧」，两边的需求都能满足。
:::

::: details 改了并发戳冲突怎么处理？
更新时框架比对 `ConcurrencyStamp`，不一致返回冲突错误（409）。前端拿到后重新读取最新数据再提交；操作里不要吞掉这个错误。
:::

## 延伸阅读

- [数据模型](./data-model)：哪些实体在平台库、哪些在租户库
- [数据库配置](./database) · [多租户 SaaS](./multi-tenancy) · [新增能力包](./package)
- 框架站：[领域模型](https://framework.docs.xihanfun.com/persistence/domain)
