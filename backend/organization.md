来源：https://basicapp.docs.xihanfun.com/backend/organization

# 组织架构

本页说明 Organization 包（Tier 1，依赖 Identity 与 Tenancy）提供的部门、岗位与部门成员：它们怎么建模、能做什么、别的包怎样使用。适用于后端开发者与配置组织的管理员。

## 概念

### 组织是租户自己的

部门、岗位与部门成员都是租户库实体：每个租户一套，平台一侧没有组织架构，没有租户上下文的调用一律被拒（`ORGANIZATION_DENIED_001`）。账号却在平台库：一个人可以是某个租户注册的用户，也可以是别处注册、加入这个租户的外部成员，所以「部门成员」只记用户主键，不与用户表联表（租户隔离与平台库、租户库的划分见[多租户 SaaS](/concepts/multi-tenancy)）。

### 三张表各管什么

<AuthOrgStructureDiagram />

| 实体 | 表 | 管什么 |
| --- | --- | --- |
| 部门 `SysDepartment` | `sys_department` | 树上的节点：编码、名称、类型、直接上级、负责人、排序、启停与联系方式 |
| 部门闭包 `SysDepartmentHierarchy` | `sys_department_hierarchy` | 每对「祖先—后代」一行（含自身），带深度 |
| 岗位 `SysPosition` | `sys_position` | 租户内的岗位字典：总经理、经理、工程师…… |
| 部门成员 `SysUserDepartment` | `sys_user_department` | 用户 × 部门，带岗位、是否主部门、工号、职级、入职时间 |

**为什么用闭包表。** 「某部门及其全部下级」是这里最常见的查询：数据范围的本部门及下级、按部门投递通知、字段安全的部门规则都要它。只存上级时要逐层递归，层数越深查询越多；闭包表把所有祖先—后代关系预先存好，一次索引查询就能取到整棵子树，代价是移动部门时要重算这棵子树的闭包行、表的行数约等于部门数乘以平均深度。中后台的组织树读远多于改，这个取舍是划算的。

**为什么岗位挂在归属上。** 同一个人在不同部门可以担任不同岗位（研发中心的经理、项目组的工程师），岗位因此记在「人 × 部门」这一行上，而不是挂在人或部门上。

**为什么要有主部门。** 一个人可以属于几个部门，但用户列表要显示一个部门、流程要从一个部门往上找主管、权限条件的 `subject.mainDepartmentCode` 要一个确定的值，所以每个人恰有一个主部门：第一个归属自动是主部门，显式设主时其他归属取消主标记，移出主部门时剩下的第一条自动接上。

**编码是稳定的键。** 部门与岗位的编码在租户内唯一，建好后不能改（修改操作不带编码），名称随时可以改。流程受理人、权限条件与导入都按编码引用，改名不影响它们。

## 部门

部门编码在租户内唯一（`ORGANIZATION_CONFLICT_001`），字母或数字开头、只含字母、数字、`.`、`_`、`-`，最长 64，删除后可重建。部门类型可选部门（缺省）、集团、总部、公司、分公司、事业部、中心、科室、团队、小组、项目组、工作组、虚拟组织、办事处、子公司与其他，只作展示与筛选，不影响权限。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `departments.tree` | `organization.departments.read` | 部门树（`GET`，声明只读），带直接成员数，不分页。`keyword` 不分大小写匹配编码、名称、电话、邮箱、地址与说明，只留命中的部门，上级没命中的当作顶层 |
| `departments.get` | `organization.departments.read` | 详情 |
| `departments.create` | `organization.departments.create` | 创建并挂到上级（为空即顶层） |
| `departments.update` | `organization.departments.update` | 改名称、类型、负责人、排序、启停、联系方式等，不改编码与上级 |
| `departments.move` | `organization.departments.update` | 移到新上级：整棵子树重算闭包，拒绝移到自己或子孙之下（`ORGANIZATION_VALIDATION_002`） |
| `departments.delete` | `organization.departments.delete` | 批量；还有子部门或成员的逐项 `ORGANIZATION_CONFLICT_002`，删除即软删并摘除闭包行 |

- 负责人是本租户的用户（`leaderUserId`，不在本租户即 `ORGANIZATION_VALIDATION_001`）。前端编辑弹窗按关键字远程检索用户（需要 `identity.users.read`，看不了用户时这一栏不显示）。
- 停用的部门仍可查看、仍保留成员；组织目录取成员与负责人时跳过它，字段安全的部门规则也不认它。数据范围按归属关系展开，不看部门启停。
- 整租户的部门与各部门的直接成员数放在共享缓存里 60 秒，部门与归属写入即失效；部门树与选择器都读这份缓存。

## 岗位

岗位编码在租户内唯一（`ORGANIZATION_CONFLICT_003`），规则与部门编码相同；另有名称、排序、启停与说明。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `positions.list` / `get` | `organization.positions.read` | |
| `positions.create` / `update` | `organization.positions.create` / `update` | |
| `positions.delete` | `organization.positions.delete` | 批量；还被部门成员引用的逐项 `ORGANIZATION_CONFLICT_004` |

岗位登记了字段安全（实体码 `organization.positions`，见[数据权限与字段安全](./data-permission#登记实体与操作)）。

## 部门成员

`SysUserDepartment`：用户 × 部门（同一用户同一部门一条，重复加入即 `ORGANIZATION_CONFLICT_005`），带岗位、是否主部门、工号、职级、入职时间（UTC）、部门内排序与备注。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `memberships.list` | `organization.memberships.read` | 按部门、用户或岗位筛选，可按主部门筛选、按排序 / 创建时间 / 入职时间排序，按数据范围收窄；不支持关键字（用户名在平台库，分库时不能联表；传了即 `ORGANIZATION_VALIDATION_003`） |
| `memberships.create` | `organization.memberships.create` | 用户须在当前租户（注册在这里或[外部成员](./multi-tenancy#外部成员)）；用户的第一个归属自动是主部门，显式设主时其他归属取消主标记 |
| `memberships.update` | `organization.memberships.update` | 改岗位、主部门、工号、职级、入职时间、备注 |
| `memberships.delete` | `organization.memberships.delete` | 批量移出 |

租户侧经 `users.import` 导入用户时，导入行的 `departmentCode` 会把新用户加进这个部门并设为主部门：导入人要有 `organization.memberships.create`，缺了整批拒绝；编码在本租户不存在的行记为失败。

全部权限码只在租户侧，写操作进操作日志。页面 `organization.departments`（`/organization/departments`）与 `organization.positions`（`/organization/positions`）。

## 成员变动事件

加入与移出部门时记领域事件 `basicapp.organization.membership-changed`（`Contracts` 的 `MembershipChanged`：用户、部门、加入还是移出、发生时间），随写入进发件箱，信封带租户；改岗位、主部门等不发。导入用户时的加入同样发出。

- Chat 据此同步部门群成员，见[在线聊天](./chat#部门群同步)。
- 它是公开事件：插件可以申请订阅（见[插件](./plugins#订阅公开事件)），出站 Webhook 也能订阅（见[开放平台](./open-api#出站-webhook)）。

部门改名或换负责人时另记 `basicapp.organization.department-changed`（`DepartmentChanged`：部门与发生时间），只改别的资料不发。Chat 据此对齐部门群的名称与群主（群主就是部门负责人）。它只给别的包用，不是公开事件，插件与 Webhook 订阅不到。

`departments.get`、`departments.tree`、`positions.get`、`positions.list` 与 `memberships.list` 同时是 MCP / AI 工具。

## 使用方

| 使用方 | 用法 |
| --- | --- |
| Access 数据范围 | 本部门 / 本部门及下级 / 自定义部门（见[数据权限与字段安全](./data-permission)） |
| Access 字段安全 | 部门目标的规则认所在部门及其上级 |
| Access 条件属性 | `subject.departmentCodes`、`subject.mainDepartmentCode`、`subject.positionCodes`（见[访问策略与权限条件](./access-policy#条件属性)） |
| Identity 用户列表 | 显示主部门；按部门筛选（含下级），经 `Contracts` 的 `IRecipientSource` |
| Notification | 按部门定向投递（含下级） |
| Workflow | 按部门成员、部门负责人、岗位、发起人的主管与逐级主管找受理人，经下面的组织目录（见[工作流](./workflow#受理人)） |

## 组织目录

`Contracts` 的 `IOrganizationDirectory`（Organization 实现）给别的包读组织数据，不必引用 Organization 包：

| 方法 | 返回 |
| --- | --- |
| `DepartmentMembersAsync` | 按编码取部门成员（只取启用的部门、不含下级部门） |
| `DepartmentLeadersAsync` | 按编码取部门负责人（只取启用且设了负责人的部门） |
| `PositionHoldersAsync` | 按编码取岗位任职（只取启用的岗位与启用部门里的任职） |
| `LeaderPathAsync` | 从用户的主部门（没有标主部门时取最早加入的）往上到根的部门链，每级带启用状态与负责人 |
| `DepartmentsAsync` / `PositionsAsync` | 选人用的清单：全部部门（含停用的，调用方按上级组树）、启用的岗位 |
| `PrimaryDepartmentNamesAsync` | 一批用户的主部门名称 |

只读调用所在租户，平台一侧为空；不做权限与数据范围判定，候选人要不要再与可见的在用账号求交由调用方定。「第 N 级主管」怎么数（跳过谁、去不去重）也由调用方在 `LeaderPathAsync` 的链上按自己的规则算。

## 演示数据 {#演示数据}

`BasicApp:Seed:EnableDemoData` 打开时，种子 `organization.demo` 按 `Contracts` 的演示名册 `DemoRoster` 写：

- 主演示租户 `demo`：四级部门树（总部下有研发中心及前端、后端、测试三组，产品部，市场部及华东、华南大区，销售、人力资源、财务与运维部，外加一个停用的已撤并部门），十个岗位（含一个停用的），各部门负责人，每个成员的主部门任职与几条兼任。流程演示用到的几个账号：

  | 账号 | 部门 / 岗位 | 负责人 |
  | --- | --- | --- |
  | `admin` | 总部 / 总经理 | 总部 |
  | `manager` | 研发中心 / 经理（兼任产品部经理） | 研发中心 |
  | `lead` | 研发中心 / 工程师 | — |
  | `hr` | 人力资源部 / 专员 | — |

- 其余正常状态的演示租户各建一个总部与两个部门，成员排进去；已停用与已到期的租户进不去，不写。

只首写：部门与岗位按编码、任职按成员（含已删除的），写过就不再碰。

## 前端

`src/modules/organization`：部门页是 SchemaPage 树表（关键字搜索、详情抽屉里的成员维护；编辑时改了上级，保存后调 `departments.move`），岗位页是 SchemaPage 列表。成员列表显示岗位、工号、职级与入职日期（按本地日期显示）。搜索时上级部门的候选与详情里的子部门仍取整棵树。

## 进阶与大型项目建议

- **深度与移动。** 闭包表的行数随深度增长，移动一个大部门会重写整棵子树的闭包行；组织调整集中做、避开业务高峰。树的深度保持在业务真实需要的层级，用部门类型表达「事业部、中心、小组」，不要为了分类多套几层。
- **先定编码规范。** 编码建好不能改，又被流程、权限条件与导入引用，上线前定好规则（如按组织代码或成本中心），不要用会变的名称拼音。
- **停用而不是删除。** 有历史单据与流程记录的部门先停用；删除要求先清空子部门与成员，删除后编码可以被重新使用，容易与历史数据混淆。
- **与人事系统同步。** 批量建人走用户导入（带 `departmentCode`），之后的调岗用 `memberships.*` 操作或开放接口调用；对方要感知变动时订阅成员变动事件，不要直接读写租户库的表。
- **多实例配 Redis。** 部门树缓存在共享缓存里，没有 Redis 时各实例各缓存一份，最多晚 60 秒看到别的实例写入的变化（见[缓存](./caching)）。
- **主部门要维护准确。** 流程的逐级主管、用户列表的部门列与 `subject.mainDepartmentCode` 都依赖它；兼职的人把实际汇报线所在的部门设为主部门。

## 扩展与二次开发

**在自己的包里读组织。** 经 `Contracts` 的接口读，不引用 Organization 包；可选依赖时注入 `IEnumerable<IOrganizationDirectory>`，与 Identity 的用户列表同一写法：

```csharp
public sealed class CrmAssignment(IEnumerable<IOrganizationDirectory> organization)
{
    public async Task<IReadOnlyList<Guid>> SalesLeadersAsync(InvocationContext context)
        => organization.FirstOrDefault() is { } directory
            ? await directory.DepartmentLeadersAsync(context, ["sales"])
            : [];
}
```

**响应成员变动。** 在包的 Feature 里登记消息处理器，订阅 `Topics.OrganizationMembershipChanged`：

```csharp
context.Services.AddMessageHandler<CrmMembershipChangedHandler>(Topics.OrganizationMembershipChanged);
```

处理器是竞争消费，信封带租户；Chat 的 `MembershipChangedHandler` 是现成的参照（消息处理见[消息通知](./messaging)）。

**按部门限制自己的数据。** 业务行上存部门主键时，在列表里用 `ApplyDataScope` 带上部门列，或把这一列登记到内置维度 `department`（见[数据权限与字段安全](./data-permission#在查询中套用)）。

**测试。** 集成测试 `OrganizationTests` 覆盖部门、岗位与成员在租户内的读写、部门树的关键字搜索与演示数据；外部成员与运维支持成员加入部门的规则在 `ExternalMembersTests`、`SupportMembersTests` 里。新的组织规则补在这几个类里，经 `BasicAppTestServer` 走真实 HTTP。

## 常见问题

::: details 删除部门提示 `ORGANIZATION_CONFLICT_002`？
部门下还有子部门或成员。先把子部门移走或删除、把成员移出，再删除；只是不再使用的部门可以直接停用。
:::

::: details 加成员时提示用户不属于当前租户？
用户要注册在当前租户，或已经是这个租户生效中的外部成员（见[多租户](./multi-tenancy#外部成员)）。平台账号不能加入租户的部门。
:::

::: details 成员列表为什么不能按姓名搜索？
用户在平台库、部门成员在租户库，两者可能不在同一个数据库里，不能联表搜索。先在用户列表里找到人，再按用户筛选成员。
:::

::: details 停用了部门，为什么数据范围里还算它？
数据范围按人与部门的归属关系展开，不看部门启停；停用只影响组织目录（流程找受理人、选人清单）与字段安全的部门规则。要让这些人不再出现在某人的可见范围里，把他们移出这个部门。
:::

## 延伸阅读

- [多租户 SaaS](/concepts/multi-tenancy) · [RBAC、ABAC 与数据权限](/concepts/access-control)
- [数据权限与字段安全](./data-permission) · [访问策略与权限条件](./access-policy) · [多租户](./multi-tenancy) · [工作流](./workflow)
