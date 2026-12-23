来源：https://basicapp.docs.xihanfun.com/backend/data-permission

# 数据权限与字段安全

本页说明数据范围与字段安全：它们管什么、怎样求值、在哪里套用、怎么登记与配置。适用于后端开发者与权限配置人员。行级与列级权限的一般概念见[RBAC、ABAC 与数据权限](/concepts/access-control)，本页只讲本应用的做法。

## 概念

### 三层各管什么

权限码、数据范围与字段安全回答三个不同的问题，同一次调用依次经过它们，任何一层都不替代另外两层：

| | 回答的问题 | 在哪执行 | 不满足时 |
| --- | --- | --- | --- |
| 权限码 | 能不能调用这个操作 | 管道的 Authorize 阶段（见[权限管理](./permission)） | 整个调用被拒绝 |
| 数据范围 | 能看到、能动哪些行 | 查询与按 ID 取单条处 | 范围外的行不出现；按 ID 取到范围外的行按找不到处理 |
| 字段安全 | 行里哪些字段能读、能改 | Handle 阶段的中间件与响应过滤 | 读到打码后的值；按受保护字段筛选、改只读字段被拒绝 |

例如销售经理有 `identity.users.read`，能打开用户列表；数据范围让列表里只有本部门及下级的人；字段安全让手机号显示成 `138****0000`。三者都在 Access 包实现，判定依据都来自令牌里的角色与当前租户。

### 用户与部门，还是业务维度

数据范围有两种表达，按要限制的东西选：

| | 用户与部门（内置） | 业务维度 |
| --- | --- | --- |
| 限制的依据 | 行的归属人、创建人或所在部门 | 行上的业务键：客户、合作方、门店、项目 |
| 范围从哪来 | 角色或用户覆盖的五种范围，部门按组织架构展开 | 管理员给角色或用户挑的键，加上维度按当前主体自己给出的范围 |
| 怎么套到查询上 | 各包在查询处显式调用 `DataScopeQuery` | 登记实体的列后，仓储与直查自动过滤 |
| 适合 | 「看自己部门的人和他们的单据」这类按组织划分的场景 | 「这个销售只管这几个客户」「外部账号只看自己公司」这类与组织无关的划分 |

用户与部门之所以要在查询处显式套用，是因为哪一列代表「归属」只有业务包知道：用户列表按用户主键，会话按会话所属用户，文件按上传人，部门成员还要再加部门列。由业务包明确写出，比按列名猜更不容易出错；代价是新写的列表忘了套就不受限，所以要用集成测试守住（见[扩展与二次开发](#扩展与二次开发)）。业务维度的键列在登记时写一次，之后所有读写都自动带上，适合规则固定、到处要套的场景。

## 数据范围

### 五种范围

| 值 | 含义 |
| --- | --- |
| `SelfOnly` | 只看自己（新建租户角色的缺省） |
| `DepartmentOnly` | 本人归属的全部部门（不止主部门） |
| `DepartmentAndChildren` | 本人归属的部门及其全部下级 |
| `All` | 不受限 |
| `Custom` | 指定的部门，每个部门可选是否含下级 |

部门的上下级取自组织架构的闭包表，展开一次查询即可得到全部下级，不逐层递归（见[组织架构](./organization)）。

### 来源与合并

<AuthDataScopeDiagram />

- 角色经 `roles.create` / `roles.update` 设置 `dataScope` 与自定义部门（`sys_role_data_scope`）。平台角色只能是 `All`（`ACCESS_VALIDATION_004`）；`Custom` 至少一个部门（`ACCESS_VALIDATION_005`）。
- 用户级覆盖（`sys_user_data_scope`，只在租户侧）设置后整体取代该用户各角色的数据范围，不取并集。
- 没有覆盖时按角色取并集，任一为 `All` 即不受限。角色只认令牌里的角色，且须属于本侧、处于启用状态；不展开继承，也不看委托。
- 令牌里没有一个本侧启用的角色时不受限。只靠直授拿权限的用户属于这种情况，要限制他们就给设用户级覆盖。
- 受限时把部门集合展开成用户集合，总含本人；部门里的人与下级部门都逐页读完，成员上千也不会少算。
- 平台主体与没有装配 Access 的宿主不受用户与部门的限制。
- 插件主体（插件回调宿主操作时的身份，认证方案 `Plugin`）在租户侧缺省什么都看不到，平台给插件批准了 `data-scope:all` 才不受限（见[插件](./plugins#加载后的权限与主体)）。
- 判定在一次调用里只算一次，列表、按 ID 取单条与登记的实体共用同一份结果。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `user-data-scopes.get` | `access.user-data-scopes.read` | 一个用户的覆盖 |
| `user-data-scopes.set` | `access.user-data-scopes.update` | 覆盖为一种范围（`Custom` 要列出部门），不带范围即清除覆盖 |

两个权限码只在租户侧，用户须注册在当前租户或是它的外部成员。

### 在查询中套用

列表以 `DataScopeQuery.ResolveAsync(context)` 取判定，按「归属人列」或再加「部门列」生成 `owner IN (...) [OR department IN (...)]`：

```csharp
// Organization 的部门成员列表：归属人列是成员的用户 ID，部门列是所在部门
var query = (await TenantScopedQuery.ForAsync<SysUserDepartment>(unitOfWork.ConnectionFor(typeof(SysUserDepartment)), context))
    .ApplyDataScope(await DataScopeQuery.ResolveAsync(context), static m => m.UserId, static m => m.DepartmentId);
```

没有归属人列的实体用 `ApplyDataScopeByCreator`，按审计列 `CreatedBy`（创建人的用户 ID）生成 `created_by IN (...)`；没有创建人的行（系统写入）受限时看不到：

```csharp
// Files 的文件库列表：按上传人
var query = rows.Query<SysFile>(SideRows.SideOf(context))
    .ApplyDataScopeByCreator(await DataScopeQuery.ResolveAsync(context), static f => f.CreatedBy);
```

按 ID 取单条或批量处理时用判定的 `Allows(userId)`，不在范围内按找不到处理，不暴露「这一行存在但你看不到」。

目前套用的地方：

| 包 | 位置 |
| --- | --- |
| Identity | 用户列表、`users.get`、`users.detail`、修改、重置密码，以及删除、停用、锁定、解锁、重置双因素、登录策略等批量操作；在线会话列表；API 凭证列表与它的设限流、启停 |
| Organization | 部门成员列表 |
| Files | 文件库列表（按上传人；下载与签名地址按文件的访问级别） |
| Notification | 通知管理列表（按创建人；收件箱不受影响） |

导出中心的任务列表只列本人提交的任务；导出的数据由导出中心以发起人的身份逐页调用列表操作取得，随之套数据范围与字段安全。

### 业务维度

用户与部门之外的范围（客户归属、合作方、门店、项目）做成维度：业务包登记维度与实体的列，管理员给角色或用户挑取值，仓储与直查自动过滤，操作里不写判断。

**登记维度。** 实现 `IDataScopeDimension`（Contracts），在 Feature 里登记：

```csharp
context.Services.AddDataScopeDimension<CustomerDimension>();
```

- `Code` 是维度编码：小写字母开头，由小写字母、数字、点与连字符组成，最长 64，不能是内置的 `user`、`department`。
- `LabelKey` 是维度名称的消息键。
- `SearchAsync` 给选择器出取值：按关键字搜，或按已选的键回显显示名，只返回当前一侧看得到的。
- `RestrictAsync`（可选）按当前主体直接给出范围，与管理员挑的取交集，没挑过即取它。

Identity 自带一个维度 `identity.external-party`（外部主体），键是主体主键：外部账号经 `RestrictAsync` 一律只看自己主体的行，员工缺省不受限，管理员可以给角色或用户挑几个主体。业务包把实体上「所属外部主体」那一列登记到这个维度即生效（外部账号见[认证](./authentication#外部账号与外部主体)）。

**登记实体。** 把实体的一列登记到维度，键类型可以是字符串、`Guid`、`long`、`int` 及其可空形式；维度给的键转不成列的类型即视为不匹配：

```csharp
context.Services.AddDataScopedEntity<CrmOrder, Guid>("crm.customer", static o => o.CustomerId);
```

- 仓储的读、改、删与 `TenantScopedQuery.ForAsync` 都只看键在范围内的行，范围外的行按不存在处理；导出中心逐页调用列表操作，随之受限。
- 一个实体登记多列时各列都要满足。内置的 `user`、`department` 也能这样登记，同一实体两个都登记是「且」；要「归属人或部门」用 `ApplyDataScope`。
- 后台调用（没有当前调用）不受限。调用里确要看范围外的行用 `DataScopeFilter.Suspend(context, 原因)`，原因记进日志与这次调用的审计细节（`basicapp.data-scope.bypass`）。

**取值与合并。**

- 角色经 `roles.update` 的 `dimensions`、用户覆盖经 `user-data-scopes.set` 的 `dimensions` 整体替换（`sys_data_scope_dimension_value`）；某个维度没有取值即不受它限制。每个维度最多 200 个键，键 1 到 128 个字符。
- 有用户级覆盖时取覆盖的取值；否则取生效角色的：一个维度只有每个角色都挑了取值才受限，键取并集。这与用户、部门「取最宽」的合并一致：只要有一个角色在这个维度上不受限，用户就不受限。
- 几个角色的键合起来可以上千：取值行、自定义部门、部门成员与下级部门都逐页读完，不受一次查询 1000 行的上限截断；过滤条件里的键由 SqlSugar 内联成字面量、不占参数，Oracle 上超过 999 项的 `IN` 列表分段以 `OR` 相连，五种库都能执行。
- 平台角色也能挑维度（数据范围仍只能全部），平台账号同样受限。
- 插件主体在租户侧缺省什么都看不到，业务维度一样。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `data-scope-dimensions.list` | `access.data-scope-dimensions.read` | 登记了的维度（编码与名称） |
| `data-scope-dimensions.options` | `access.data-scope-dimensions.read` | 一个维度的取值：按关键字搜，或按键回显，最多 50 条 |

| 错误码 | 含义 |
| --- | --- |
| `ACCESS_NOTFOUND_014` | 查取值的维度没有登记 |
| `ACCESS_VALIDATION_061` | 给角色或用户挑的维度没有登记 |
| `ACCESS_VALIDATION_062` | 键为空白、超过 128 个字符，或一个维度超过 200 个 |
| `ACCESS_VALIDATION_063` | 没有用户级覆盖却给了维度取值 |

前端在角色的数据范围抽屉与用户的数据范围抽屉里，每个登记了的维度出一个可搜索的多选框；没有登记维度或没有读取权限时整块不出现。

## 字段安全

### 规则

字段安全规则（`sys_field_security_rule`）是「侧 × 目标 × 实体 × 字段」，同一侧同一目标同一字段只有一条（`ACCESS_CONFLICT_006`）。规则只在所属一侧生效。

| 维度 | 取值 |
| --- | --- |
| 目标类型 | `Role`（此刻直接持有该角色的用户）、`User`（本人）、`Department`（该部门及其下级的成员，只在租户侧） |
| 读取方式（`FieldMaskStrategy`） | `None` 明文、`Hidden` 返回空值、`FullMask` 按原长替换成 `*`、`PartialMask` 保留前后几位、`Hash` SHA-256 前 16 位小写十六进制、`Redact` 有值时显示固定文本 |
| 能否改写 | 只读，或可改；读受保护且可改即「只写」：看不到原值但能填新值 |

几种读取方式的取舍：

| 读取方式 | 适合 |
| --- | --- |
| `PartialMask` | 要能核对、又不必看全的值：手机号、证件号、银行卡号 |
| `Hash` | 要判断「两条是不是同一个值」却不能看原值：比对重复的证件号 |
| `FullMask` / `Redact` | 只需知道「有没有填」 |
| `Hidden` | 这类用户完全不该知道的字段；只用于响应里可空的字段 |

### 命中与合并

- 用户规则认本人；角色规则认此刻持有的角色（令牌里的角色与有效指派的交集，只认直接持有，不看继承）；部门规则认所在部门及其上级（停用的部门不算）。
- 同一字段多条命中：读取方式取最严（从宽到严依次是 `None`、`PartialMask`、`Hash`、`FullMask`、`Redact`、`Hidden`），部分脱敏的保留位数取最少，固定文本取第一条，任一只读即只读。
- 启用的规则按（侧、实体）放在共享缓存里 60 秒，写入在提交之后失效；一次调用里同一实体只求值一次。

### 套用

规则由 Access 统一套用，HTTP、gRPC、MCP 与内部调用（导出、AI 工具）拿到的都是套过的结果：

| 环节 | 位置 | 行为 |
| --- | --- | --- |
| 查询门控 | `FieldSecurityMiddleware`（Handle 阶段） | 按读受保护的字段筛选或排序即 `ACCESS_DENIED_006`；登记的关键字字段里有读受保护的，关键字搜索同样拒绝 |
| 写入 | `FieldSecurityMiddleware` | 新建时填了只读字段、修改时改了只读字段即 `ACCESS_DENIED_007`；修改时交回原值、脱敏值或空值即保留库里的原值 |
| 响应 | `FieldSecurityResponseFilter`（框架的 `IOperationResponseFilter`，操作成功、编码之前） | 读、建、改的响应里的记录按读取方式打码 |

查询门控是为了堵住旁路：字段打了码，但如果还能按它筛选或排序，逐次缩小条件就能把原值试出来。修改时交回脱敏值保留原值，前端因此可以把拿到的整条记录原样提交，不会把 `138****0000` 写回库里。

没有规则的调用原样放行。登录、刷新、个人中心这类本人自己的资料没有登记，不套用。用户目录的关键字搜索由 Identity 自己收窄：只搜没受保护的登录名与显示名，两个都受保护时返回空页。

### 登记实体与操作

各包在 `Configure` 里用 Contracts 的 `AddFieldSecurity` 登记：

```csharp
services.AddFieldSecurity("organization", OrganizationJsonContext.Default, fields => fields
    .Entity<PositionResponse>("organization.positions", "organization.positions.title", "organization.positions.fields.")
        .Reads(ListPositions.Id, GetPosition.Id)
        .Creates(CreatePosition.Id)
        .Updates<UpdatePositionRequest>(UpdatePosition.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysPosition>(context, request.Id, PositionResponse.From))
        .Keyword("code", "name"));
```

- 实体码是 `<包>.<资源>`；字段由响应类型的 JSON 元数据生成，与接口字段同名，可空性取自注解。主键、租户、并发戳、软删除等框架列以及嵌套对象与集合不进目录。
- 字段显示名的文案键是前缀加 snake_case 的字段名；前端没有这个键时，依次到实体所在页面（实体文案键的前两段）与通用字段词表（`access.field_security.common_fields`）里找同名的。页面上另有叫法的用 `Title("字段", "文案键")` 指过去。
- 每个实体与字段都要找得到显示名，漏了的由集成测试 `FieldSecurityTitlesTests` 逐条报出。
- 记录不在响应根上时用 `ReadsAt(操作, "属性")`；修改操作要给出取改动前记录的委托（`Runtime` 的 `FieldSecurityOriginal.FindAsync`）。
- 两个包登记同一实体码即装配失败；求值时遇到没登记的实体码直接抛异常，不当作「没有规则」放过。

目前登记的实体：

| 包 | 实体码 |
| --- | --- |
| Identity | `identity.users`、`identity.sessions` |
| Tenancy | `tenancy.tenants`、`tenancy.editions` |
| Organization | `organization.positions` |
| Access | `access.roles`、`access.permissions`、`access.constraint-rules`、`access.policies` |
| Settings | `settings.configs`、`settings.dicts`、`settings.dict-items`、`settings.numbering-rules`、`settings.numbering-allocations` |
| Notification | `notification.notifications`、`notification.message-templates`、`notification.emails`、`notification.sms`、`notification.email-configs`、`notification.sms-configs`、`notification.bot-configs`、`notification.telegram-bots` |
| Files | `files.files`、`files.file-storages`、`files.storage-configs` |
| Auditing | `auditing.access-logs`、`auditing.open-api-logs`、`auditing.operation-logs`、`auditing.login-logs`、`auditing.exception-logs`、`auditing.diff-logs`、`auditing.condition-hits`、`auditing.outbound-call-logs` |
| OpenPlatform | `openplatform.oauth-apps` |
| Maintenance | `maintenance.versions`、`maintenance.migrations` |
| Printing | `printing.print-templates` |
| Reporting | `reporting.reports` |
| Workflow | `workflow.workflow-definitions`、`workflow.workflow-instances` |
| Forms | `forms.form-templates` |
| CodeGeneration | `codegeneration.codegen-datasources`、`codegeneration.codegen-tables`、`codegeneration.codegen-templates` |
| AI | `ai.ai-providers`、`ai.ai-prompts`、`ai.ai-assistants`、`ai.knowledge-documents` |

可选模块关掉时，它登记的实体不进目录。

### 管理操作

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `field-security.entities` | `access.field-security.read` | 已登记的实体与可配置字段 |
| `field-security.list` / `get` | `access.field-security.read` | |
| `field-security.create` / `update` | `access.field-security.create` / `update` | |
| `field-security.delete` | `access.field-security.delete` | 批量，逐项结果 |

权限码两侧都有。页面 `access.field-security`（`/access/field-security`）。

校验错误：

| 错误码 | 情形 |
| --- | --- |
| `ACCESS_VALIDATION_014` / `015` | 实体或字段不在目录 |
| `ACCESS_VALIDATION_016` | 读取方式不适用：非文本字段只能明文或隐藏，响应里不可空的字段不能隐藏 |
| `ACCESS_VALIDATION_017` | 明文且可改，什么都没限制 |
| `ACCESS_VALIDATION_018` | 部分脱敏的保留位数不在 0–32，或前后都是 0 |
| `ACCESS_VALIDATION_019` | 固定文本缺失或超过 100 个字符 |
| `ACCESS_VALIDATION_020` | 部门目标只在租户侧 |
| `ACCESS_VALIDATION_021` | 目标角色或部门已停用 |

目标不在这一侧时按找不到报（`ACCESS_NOTFOUND_001` / `002` / `003`）。删除角色时连带删除以它为目标的规则；新建、修改、删除记权限变更日志（`FieldSecurity`）。

## 前端

前端不实现安全边界，只改善可用性：受保护的列显示后端给的打码值，只读字段在表单里置灰。见[前端权限与脱敏](../frontend/permission)。

## 进阶与大型项目建议

- **部门很大时少用「全公司都列出来」的自定义范围。** 受限的判定会把可见部门展开成全部成员再生成 `IN` 条件，几万人的范围意味着几万个键。真要看全公司就给 `All`；按组织划分又很细时，考虑把归属改成业务维度（键是部门或门店编码，数量少得多）。
- **给被过滤的列建索引。** 归属人列、部门列、创建人列与登记到维度的列都会出现在每一条受限查询的条件里，实体上用 `[SugarIndex]` 加索引（规则见[实体](./entity)）。
- **用户级覆盖当例外用。** 覆盖会整体取代角色，设了之后改角色的数据范围对这个人不再生效，容易被遗忘。日常靠角色，覆盖只给少数特殊岗位，并定期在用户的数据范围抽屉里复查。
- **只有直授、没有角色的用户不受数据范围限制。** 这类账号多时给它们统一设覆盖，或改为挂一个只读角色再直授补差。
- **多实例时配 Redis。** 字段安全规则放在共享缓存里；没有 Redis 时每个实例各有一份，改了规则其他实例最多晚 60 秒生效（见[缓存](./caching)）。
- **字段安全不是隐藏字段的唯一手段。** 某类用户永远不该看到的字段，优先在响应类型里就不返回，或拆成单独的操作配单独的权限码；字段安全适合「同一接口、不同人看到的详细程度不同」。
- **审计绕过。** `DataScopeFilter.Suspend` 的原因写进日志与这次调用的审计细节（键 `basicapp.data-scope.bypass`），据此可以复查谁在什么操作里看过范围外的数据；评审代码时把每一处 `Suspend` 都当作需要说明理由的例外。

## 扩展与二次开发

**新列表套数据范围。** 在 `Queries/` 里起手时接上判定，按 ID 取单条的操作用 `Allows`：

```csharp
var scope = await DataScopeQuery.ResolveAsync(context);
var query = (await TenantScopedQuery.ForAsync<CrmOrder>(unitOfWork.ConnectionFor(typeof(CrmOrder)), context))
    .ApplyDataScope(scope, static o => o.OwnerId, static o => o.DepartmentId);

// 按 ID 取单条
if (!found.TryGetValue(out var order) || !scope.Allows(order.OwnerId))
{
    return Error.NotFound(CrmErrors.OrderNotFound, CrmMessages.OrderNotFound);
}
```

**登记业务维度。** 实现 `IDataScopeDimension` 并用 `AddDataScopeDimension` 登记，再用 `AddDataScopedEntity` 把实体的列接上；维度的名称要补 10 个区域文件里的消息键。外部主体那样「按当前主体自动收窄」的维度在 `RestrictAsync` 里返回范围即可。

**确要越过范围时。** 例如统计报表要按全租户算总数，又不把明细返回给调用者：

```csharp
using (DataScopeFilter.Suspend(context, "crm.orders.summary 统计全租户订单总额"))
{
    total = await orders.SumAsync(/* ... */);
}
```

**登记字段安全。** 新的列表、详情、新建、修改操作写好后在 `<包>FieldSecurity.cs` 里用 `AddFieldSecurity` 登记，响应类型要在包的 JSON 源生成上下文里。字段的显示名补进前端 10 个区域文件的 `<前缀><snake_case 字段名>`，页面上已有的叫法用 `Title` 指过去，写完跑 `FieldSecurityTitlesTests`。

**测试。** 集成测试 `DataScopeTests`、`DataScopeDimensionsTests` 与 `FieldSecurityTests` 是现成的写法参照：建角色、设范围、换用户登录后断言列表行数与打码结果。新的受限列表至少补一条「范围外的行看不到、按 ID 取是找不到」的用例。

## 常见问题

::: details 给角色设了「本部门」，用户却还是什么都看得到？
依次排查：这个用户是否还有别的角色是 `All`（并集取最宽）；令牌里是否根本没有本侧启用的角色（只靠直授，不受限）；是否在平台侧登录；这个列表有没有套数据范围（见上面「目前套用的地方」）。停用角色即时生效；新指派的角色要在下次续签令牌、进了令牌之后才参与判定。
:::

::: details 按 ID 打开某条记录提示找不到，但列表里刚看过？
列表与按 ID 取的数据范围是同一份判定。常见原因是业务包的列表套了部门列（「归属人或部门」放行），详情却只用 `Allows` 按归属人判定：归属人在范围外、部门在范围内的行就只在列表里出现。两处要按同样的列判定。
:::

::: details 打码的字段在编辑表单里提交后会不会被改成星号？
不会。修改时交回脱敏值、原值或空值都按「没改」处理，保留库里的原值；只有填了新值且字段可改才会写入。
:::

::: details 按某个字段筛选时报 `ACCESS_DENIED_006`？
这个字段对当前用户是读受保护的，按它筛选或排序会泄露原值，所以被拒绝。去掉这个筛选条件，或请管理员调整字段安全规则。
:::

::: details 改了字段安全规则没马上生效？
规则缓存 60 秒，写入提交后即失效；多实例没有配 Redis 时其他实例要等缓存过期。角色规则只认令牌里的角色，新指派的角色要等下次续签令牌。
:::

## 延伸阅读

- [RBAC、ABAC 与数据权限](/concepts/access-control)
- [权限管理](./permission) · [访问策略与权限条件](./access-policy) · [组织架构](./organization) · [多租户](./multi-tenancy)
- [前端权限与脱敏](../frontend/permission)
