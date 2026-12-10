来源：https://basicapp.docs.xihanfun.com/backend/approval

# 约束规则与审批

本页讲两件相关的事：业务单据怎样经 `IWorkflowBusinessHandler` 接进审批流；以及 Access 包里的约束规则、会话角色激活与授权申请——授权申请是审批业务接入的参照实现，约束规则的「需审批」也经它落地。

::: info 本页范围
审批业务的契约在 Contracts 的 `Workflow/`，实现在 Workflow 包；约束规则、会话角色激活与授权申请都在 Access 包。流程定义、待办与审批中心见[工作流](./workflow)；Workflow 关掉时授权申请照常列出、不能提交。
:::

## 概念

### 单据与流程分离

一张请假单有两部分状态：单据本身（请假人、天数、待审批 / 已批准）和它的审批过程（走到哪个节点、谁办过、谁在等）。BasicApp 把两者分开存：单据在业务包自己的表里，审批过程在工作流引擎的表里，两边用**业务码**与**单据 ID** 连起来——业务码就是流程定义的名字，单据 ID 写进流程实例的关联 ID。

这样分的好处：

- **流程可以改版而不改代码**：审批几级、谁来批、超过多少钱加一级，都在流程定义里，运营新建一个版本即可。代码只关心「批准了」「驳回了」「撤回了」这几个结论。
- **业务包不依赖 Workflow**：契约在 Contracts，Workflow 关掉时业务包照常装配，只是发起审批会得到「审批未启用」，由业务自己决定怎么提示。
- **审批中心统一**：所有业务的待办、我已审批、抄送与我发起的都在同一个审批中心里，单据的展示由业务提供的单据组件负责。

代价是一致性要靠约定维持：单据的状态只能由结论回写来改，业务不能绕过流程自己把单据改成「已批准」，否则两边会对不上。

### 回写与幂等

流程走到带结论的结束节点时，Workflow 在**同一个事务**里调业务的结论回写 `OnOutcomeAsync`：实例完成与单据改状态一起提交或一起回滚，不会出现「流程结束了、单据还是待审批」。回写失败（比如批准后要授的角色已被删除），结束节点故障、实例停在已故障，管理员处理原因后在流程实例页重试，引擎会再调一次回写。

所以回写必须**幂等**：单据已经是目标状态时直接成功，状态已经变成别的（比如已撤回）时返回冲突。授权申请的写法就是这样。

只做通知、做不到状态核对的处理器（如给审批人发站内信）走另一条路：消息投递是「至少一次」，处理器第一次处理某条消息时在同一个事务里写一条回执（租户 + 消息 ID 唯一），再收到同一条就跳过，见[工作流 › 通知](./workflow#通知)。

<ModuleApprovalSequenceDiagram />

### 职责分离与约束规则

RBAC 只回答「这个角色有哪些权限」，回答不了「出纳和会计不能是同一个人」「一个人最多持有三个角色」。约束规则补上这一层：

- **静态职责分离（SSD）**：互斥的角色不能同时**持有**。适合「申请人与审批人」这类无论何时都不该集于一身的职责。
- **动态职责分离（DSD）**：可以同时持有，但同一个会话里不能同时**激活**。适合一个人身兼两职、但每次登录只以一种身份办事的场景。
- **权限互斥**、**基数**与**条件**：分别管直接授予的权限码组合、角色成员数或用户角色数的上限，以及按属性条件判定的指派。

违规时可以直接拦下、转为审批、或者照常执行只记一笔。泛化的 RBAC 与 ABAC 概念见[访问控制](/concepts/access-control)。

## 审批业务接入

### 快速开始

以「请假单」为例。先实现 `IWorkflowBusinessHandler`：

```csharp{3-9,24-28}
public sealed class LeaveApprovalHandler(LeaveStore store) : IWorkflowBusinessHandler
{
    public WorkflowBusinessDescriptor Descriptor { get; } = new(
        "hr.leave",                       // 业务码，也是流程定义名
        "hr.leave.business_name",         // 显示名的文案键
        "hr/leave-approval/index",        // 审批详情里加载的单据组件
        [new("days", "hr.leave.variable_days", "number")],
        [],                               // 允许的结论，空即 approved / rejected
        DefaultDefinition);               // 缺省流程（WorkflowJson），可为空

    public ValueTask<Result> OnTaskCompletingAsync(WorkflowBusinessTask task, InvocationContext context)
        => ValueTask.FromResult(Result.Success());

    public ValueTask<Result> OnChangingAsync(WorkflowBusinessChange change, InvocationContext context)
        => ValueTask.FromResult(Result.Success());

    public async ValueTask<Result> OnOutcomeAsync(WorkflowBusinessOutcome outcome, InvocationContext context)
    {
        var found = await store.FindAsync(Guid.Parse(outcome.BusinessId), context);
        if (!found.TryGetValue(out var leave))
        {
            return found.Error!;
        }

        var target = outcome.Outcome == "approved" ? LeaveStatus.Approved : LeaveStatus.Rejected;
        if (leave.Status == target)
        {
            return Result.Success();      // 重试时会再调一次：已是目标状态即成功
        }

        if (leave.Status != LeaveStatus.Pending)
        {
            return Error.Conflict(HrErrors.LeaveNotPending, HrMessages.LeaveNotPending);
        }

        leave.Status = target;
        return await store.UpdateAsync(leave, context);
    }

    public async ValueTask<Result> OnAbortedAsync(WorkflowBusinessAborted aborted, InvocationContext context)
        => await store.MarkWithdrawnAsync(Guid.Parse(aborted.BusinessId), context);

    public async ValueTask<Result<string>> GetFormDataAsync(string businessId, InvocationContext context)
        => await store.FormJsonAsync(Guid.Parse(businessId), context);
}
```

在 `HrFeature.Configure` 里登记：

```csharp
context.Services.AddWorkflowBusiness<LeaveApprovalHandler>();
```

提交单据时在同一个操作里发起审批。`IWorkflowBusinessService` 由 Workflow 实现，模块关掉时没有实现，所以以 `IEnumerable<>` 注入：

```csharp
public sealed class LeaveService(LeaveStore store, IEnumerable<IWorkflowBusinessService> workflows)
{
    public async Task<Result<Guid>> SubmitAsync(SubmitLeaveRequest request, InvocationContext context)
    {
        if (workflows.FirstOrDefault() is not { } workflow)
        {
            return Error.Unavailable(HrErrors.ApprovalDisabled, HrMessages.ApprovalDisabled);
        }

        var leave = await store.AddAsync(request, context);
        var started = await workflow.StartAsync(
            new WorkflowBusinessStartRequest("hr.leave", leave.Id.ToString(), $"请假 {request.Days} 天", new JsonObject { ["days"] = request.Days }),
            context);
        return started.Map(_ => leave.Id);
    }
}
```

最后在前端模块里提供单据组件 `src/modules/hr/views/leave-approval/index.vue`：审批详情把 `businessId`、`data`（`GetFormDataAsync` 给的 JSON 解析后的对象）、`mode`（`approve` 或 `view`）与 `nodeId` 传给它。授权申请的单据组件 `access/permission-request-approval/index` 可作样板。

### 回调与时机

| 成员 | 何时调 | 要求 |
| --- | --- | --- |
| `Descriptor` | 登记表构造时（启动核对先构造一次） | 业务码即流程定义名，合 `^[a-z0-9][a-z0-9._-]{0,127}$`；不合文法或同一业务码登记两次，宿主启动即失败。插件在运行期贡献的业务不合文法或与已有业务码重名时跳过 |
| `OnTaskCompletingAsync` | 审批人办理（同意、驳回）之前 | 只读校验，失败即拒绝这次办理，待办保留 |
| `OnChangingAsync` | 退回、转办、加签、发起人撤回，以及管理员的取消、终止、重试、挂起、恢复、改派与跳转之前 | 只读校验，失败即拒绝；批量操作里那一项记失败、不交给引擎 |
| `OnOutcomeAsync` | 顶层实例走到带结论的结束节点 | 与实例完成同一事务；失败即结束节点故障，重试时再调，要幂等 |
| `OnAbortedAsync` | 管理员取消、终止，或发起人在审批中心撤回之后 | 批量取消、终止时回写失败记为那一项失败（实例照样已中止）；发起人撤回是单条，回写失败即整个撤回回滚；业务自己经 `WithdrawAsync` 撤回的不回调 |
| `GetFormDataAsync` | 打开审批详情 | 返回 JSON 文本；单据不存在返回 NotFound |

各回调都在引擎这次操作的调用里执行，与流程写入同一个事务，调用方的身份、租户与区域照常可用。

### 发起、撤回与进度

`IWorkflowBusinessService` 的三个方法都在调用方的事务里：

- **发起** `StartAsync`：业务码即定义名，单据 ID 写进关联 ID。当前分区还没有这个名字的定义时按缺省定义建并发布（平台与每个租户各一份）；业务描述没给缺省定义，就必须先在流程定义页手工建。同一单据已有进行中的实例 `WORKFLOW_CONFLICT_005`；发起即故障（如首个审批节点找不到人）`WORKFLOW_CONFLICT_101`，调用方随之回滚，不留半截审批。不给 `StarterId` 时发起人是调用方。
- **撤回** `WithdrawAsync`：取消该单据进行中的顶层实例，不回调中止回写；没有进行中的返回 `false`。修改重提（如授权申请改内容后重新提交）就是先撤回、再发起。
- **进度** `ProgressAsync`：一次至多 1000 张单据（`WORKFLOW_VALIDATION_110`），每张取最近一次的顶层实例，运行中的带等着办的节点与人；没有发起过的不在结果里。

### 结论与缺省流程

名字等于业务码的定义，每个结束节点都要写结论，且只能取业务允许的结论（缺省 `approved` / `rejected`）；流程里不能有终止节点：终止的实例不经结论回写，单据会停在待审批。这两条在发布定义时校验（`WORKFLOW_VALIDATION_101`、`102`）。名字等于业务码的顶层实例没有关联 ID 时，走到结束节点回写不了，结束节点故障（`WORKFLOW_VALIDATION_109`）。

缺省定义写成 WorkflowJson 文本，授权申请的是「开始 → 管理员审批（角色 `admin`，排除发起人）→ 已通过 / 已驳回」：

```json
{
  "name": "permission-request",
  "nodes": [
    { "id": "start", "activityType": "Start" },
    { "id": "admin-approve", "activityType": "UserTask", "properties": { "AssigneeRules": [{ "type": "Role", "values": ["admin"] }], "ExcludeStarter": true } },
    { "id": "end-approved", "activityType": "End", "properties": { "Outcome": "approved" } },
    { "id": "end-rejected", "activityType": "End", "properties": { "Outcome": "rejected" } }
  ],
  "transitions": [
    { "id": "t-start", "sourceNodeId": "start", "targetNodeId": "admin-approve" },
    { "id": "t-approved", "sourceNodeId": "admin-approve", "targetNodeId": "end-approved", "condition": "outcome == 'approved'" },
    { "id": "t-rejected", "sourceNodeId": "admin-approve", "targetNodeId": "end-rejected", "condition": "outcome == 'rejected'" }
  ]
}
```

### 审批结束的公开事件

审批业务的顶层实例走到结论后，Workflow 把框架的实例完成事件转成公开事件 `basicapp.workflow.approval-completed`（载荷 `ApprovalCompleted`：业务码、单据 ID、实例 ID、结论、发起人与时间；信封带审批所在的租户），给插件、Webhook 订阅等其余关心结果的一方。业务自己的回写已经在实例完成的同一事务里做过，不要再靠这个事件改单据。

## 约束规则

### 五种类型

| 类型 | 判定时机 | 含义 |
| --- | --- | --- |
| `Ssd` 静态职责分离 | 指派角色、改指派有效期、委托角色、设上级 | 同一用户持有的角色（没过期的指派与角色委托，按继承展开）里，同一组不能超过上限个 |
| `Dsd` 动态职责分离 | 会话激活角色 | 可以同时持有，但同一会话激活的角色（按继承展开）里，同一组不能超过上限个 |
| `MutualExclusion` 权限互斥 | 给角色或用户直接授予权限码 | 同一角色或用户直接持有的权限码里，同一组不能超过上限个 |
| `Cardinality` 基数 | 指派角色、改指派有效期、委托角色 | 角色的成员数上限，或用户持有的角色数上限 |
| `Condition` 条件 | 指派或委托规则项里的角色 | 按条件引擎判定被指派的用户与发起这次变更的请求，不满足即违规 |

- 规则存在 `SysConstraintRule`，规则项（角色 ID、权限码或用户 ID，带组号）存在 `SysConstraintRuleItem`，每条规则 1 到 200 项（职责分离与互斥至少 2 项）；按侧（平台 / 租户）分开。
- 编码在本侧唯一、不含空白；条件类的条件写法同[访问策略](./access-policy)的条件属性。
- 规则带优先级（越大越先求值）与有效期；启用的规则按侧缓存 60 秒，写入在提交之后失效。

### 违规处理

| 方式 | 行为 |
| --- | --- |
| `Deny` | 拦下变更，`ACCESS_CONFLICT_012` |
| `RequireApproval` | 变更先不做，转为审批：给用户指派角色（`roles.assign`）与直授权限（`user-grants.grant`）时替该用户发起授权申请，审批通过后按原内容生效；别的变更没有审批的载体，拦下（`ACCESS_CONFLICT_018`） |
| `Warning` | 照常执行，记一条权限变更日志（`ConstraintViolation`） |
| `Log` | 照常执行，同样记日志，只是级别不同 |

`ConstraintEnforcer` 只拦这次变更新带进来的违规，不因为已有数据已经违规而拒绝无关的变更。批量授予权限时逐个过权限互斥，被拦的那一项失败、其余照常。同时触犯拒绝类与需审批类时按拒绝。

需审批的细节：

- **转审批**：批量结果里那一项记为 `ACCESS_CONFLICT_019`（已转审批），说明里写着触犯的规则；前端把它当提示而不是失败。申请人是被变更的用户，发起人是做这次变更的管理员，原因写明触犯的规则，流程标题带上申请人。同一用户同一对象已有待审批的申请时那一项记 `ACCESS_CONFLICT_013`；Workflow 关掉时记 `ACCESS_UNAVAILABLE_002`，说明里写明是哪条规则要求审批。
- **审批通过**：指派与直授由这条申请批准，需审批类的违规放行，权限变更日志里那条 `ConstraintViolation` 末尾记 `request:<申请 ID>`；拒绝类照旧拦。申请人自己提交的申请同样如此。
- **流程路由**：替别人发起的申请带流程变量 `constraintRule`（规则编码），新建流程定义版本时可以按它把这类例外转给专门的审批人。
- **拦下的变更**：给角色授权限、设上级角色、委托角色与改指派有效期没有审批的载体，触犯需审批类即 `ACCESS_CONFLICT_018`；导入用户时角色列触犯的行同样记为失败，提示导入后到用户页单独指派。
- **动态职责分离**：在激活会话角色时判定，没有可审批的变更，规则不能选需审批（`ACCESS_VALIDATION_057`）。

### 操作

| 操作 | 权限码 |
| --- | --- |
| `constraint-rules.list` / `get` | `access.constraint-rules.read` |
| `constraint-rules.create` / `update` | `access.constraint-rules.create` / `update` |
| `constraint-rules.set-status` | `access.constraint-rules.update`（启用时重新校验规则项） |
| `constraint-rules.delete` | `access.constraint-rules.delete`（批量，连同规则项） |

权限码两侧都有，写操作进操作日志。页面 `access.constraint-rules`（`/access/constraint-rules`）。

## 会话角色激活

- `SysSessionRole` 记每个会话激活了哪些角色（会话 × 角色一行）。登录、刷新、切换租户与模仿时由 Contracts 的 `ISessionRoleActivator`（Access 实现）选定激活集：持有的角色按排序号、再按编码逐个尝试，加上它会违反拦截类 DSD 规则的不激活。
- 令牌的 `role` 声明只带激活的角色，权限判定与数据范围都按它。
- 开会话与续签时有角色被 DSD 停掉或已不再持有，另记一条登录日志（`RoleActivation`）。
- 停用与到期的行保留作查询，原因如 `dsd:<规则编码>`、`not-held`。

| 操作 | 权限 | 说明 |
| --- | --- | --- |
| `auth.session-roles` | 登录即可 | 此刻持有的角色与本会话激活的角色 |
| `auth.activate-roles` | 登录即可 | 换激活集：会话续用、刷新令牌轮换；要激活的须此刻持有（`ACCESS_VALIDATION_050`），违反 DSD 即 `ACCESS_CONFLICT_012`；记登录日志（`RoleActivation`）；模仿态的会话不能切换 |
| `session-roles.list` / `get` | `access.session-roles.read` | 管理员查看各会话的激活记录 |

前端的「切换角色」在用户菜单里。

## 授权申请

用户为自己申请一个角色或一个权限码（二选一：都给是 `ACCESS_VALIDATION_056`，都不给是 `ACCESS_VALIDATION_051`），提交即在同一个事务里发起审批业务 `permission-request` 的流程；审批通过即按期望的有效期指派角色或直授权限，驳回或中止即完结。管理员的指派与直授触犯需审批的约束规则时，也会替用户发起一条（见[违规处理](#违规处理)）。

它是[审批业务接入](#审批业务接入)的参照实现（`PermissionRequestApprovalHandler`）。表 `sys_permission_request` 在租户库，平台一侧的申请租户为 `platform`。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `permission-requests.list` / `get` | `access.permission-requests.read` | 这一侧全部的申请，带审批进度。关键字匹配申请人（经用户目录在这一侧按登录名与显示名搜，含停用的账号，取前 200 个）、申请原因与备注；可按申请人、角色、权限码与状态筛选，缺省按提交时间降序 |
| `permission-requests.candidates` | `access.permission-requests.create` 或 `.update` 其一（策略 `access.permission-request-candidates`） | 只读；申请弹窗的候选：这一侧启用的角色与可授予的权限（租户侧按套餐收窄，与 `permissions.list` 同一口径）。申请人不必能读角色列表与权限目录 |
| `permission-requests.create` | `access.permission-requests.create` | 申请人要是这一侧的在用账号；角色存在且启用、权限码在这一侧的目录里，期望失效时间晚于现在；同一对象只能有一条待审批的申请（`ACCESS_CONFLICT_013`） |
| `permission-requests.update` | `access.permission-requests.update` | 修改自己待审批的申请并重新提交：撤回旧流程、按新内容重新发起，已有的审批意见作废 |
| `permission-requests.withdraw` | `access.permission-requests.withdraw` | 批量；撤回自己待审批的申请，同时撤回流程 |
| `permission-requests.set-status` | `access.permission-requests.status` | 批量；管理员把别人待审批的申请置为已驳回或已撤回（不能置为已批准，`ACCESS_VALIDATION_054`），同时撤回流程 |

权限码两侧都有，写操作进操作日志。

- **缺省流程**：当前分区第一次提交时建并发布「管理员审批」：角色 `admin` 审批，不含发起人（替别人发起的申请，申请人本人也不能审批）。可在流程定义里新建版本调整。找不到审批人（如这一侧只有申请人一个管理员）即发起故障 `WORKFLOW_CONFLICT_101`，申请随之回滚。
- **审批与手工处理**：处理人不能处理自己的申请（`ACCESS_DENIED_009`），且要能授出申请的对象：角色要 `access.roles.assign`，权限要 `access.user-grants.grant`（`ACCESS_DENIED_010`）。这两条是在办理前校验里做的。
- **通过**：重核对象仍可用，角色经指派写入、权限经直授写入，都过约束规则（拒绝类违规即失败，需审批类由这条申请批准）；任一步失败即结束节点故障、申请保持待审批（`ACCESS_CONFLICT_015`），处理后在流程实例里重试。已经是已批准时幂等返回。直授的权限立即生效，角色在申请人下次换发令牌时生效。
- **中止**：管理员取消、终止流程或发起人在审批中心撤回时，待审批的申请置为已撤回。
- **状态**：`Pending` 待审批、`Approved` 已批准、`Rejected` 已驳回、`Withdrawn` 已撤回。期望失效时间已过的另带 `isExpectedExpired` 标记，不是状态。
- **模仿会话**：对授权申请的写操作一律 409 `ACCESS_CONFLICT_016`：提交、修改重提、撤回、手工处理，以及这张审批单上的同意 / 驳回、退回、转办、加签、减签、撤销、重新提交、发起人撤回，管理员的取消、终止、重试、挂起、恢复、改派与跳转（批量里那一项记失败、流程不动）。这是经办理前校验与改动前校验实现的，其他业务的流程不拦。
- **页面**：「授权申请」页（页面码 `access.delegations`、路由 `/access/delegations`，菜单权限 `access.permission-requests.read`）：「申请」页签在前，「委托」页签按 `access.delegations.read` 显示。审批中心里的单据组件是 `access/permission-request-approval/index`。

## 模块开关

约束规则、会话角色激活与授权申请属于 Access，Access 不是可选模块，始终装配。它们与 Workflow 开关（`BasicApp:Modules:Workflow:Enabled`）的关系：

| Workflow | 授权申请 | 约束规则的「需审批」 | 接入的业务包 |
| --- | --- | --- | --- |
| 开 | 正常提交与审批 | 替用户发起授权申请 | `IWorkflowBusinessService` 有实现，登记表收下全部业务 |
| 关 | 列表照常、进度为空并标「审批未启用」（`approvalEnabled` 为假），提交与重新提交 503 `ACCESS_UNAVAILABLE_002` | 那一项记 `ACCESS_UNAVAILABLE_002`，说明里写明是哪条规则要求审批 | `IEnumerable<IWorkflowBusinessService>` 为空，业务自己返回「审批未启用」；处理器照常登记但没有消费方 |

## 进阶与大型项目建议

- **单据状态机只认回写**：把「待审批 → 已批准 / 已驳回 / 已撤回」的转换都收进 `OnOutcomeAsync` 与 `OnAbortedAsync`，业务的其他操作只读这个状态。需要人工纠正时，走流程实例的重试或取消，而不是直接改单据。
- **回写里只做本库的事**：回写在实例锁与事务里执行，调外部系统（发邮件、调 ERP）会拉长事务并在重试时重复。外部动作订阅公开事件 `basicapp.workflow.approval-completed` 去做，按消息 ID 幂等。
- **办理前校验要轻**：`OnTaskCompletingAsync` 每次办理都调，只做只读的权限与状态核对；它失败时待办保留，用户看到的是错误提示。
- **流程变量当路由依据**：发起时把影响审批路线的字段（金额、天数、部门）作为变量带上，并在 `Descriptor.Variables` 里声明，设计器就能在连线条件里选到。约束规则替用户发起的申请带 `constraintRule`，就是这种用法。
- **约束规则先用 `Warning` 试运行**：新规则先以 `Warning` 上线，观察权限变更日志里的 `ConstraintViolation`，确认不会误伤再改成 `Deny` 或 `RequireApproval`。
- **大租户的规则数量**：启用的规则按侧缓存 60 秒，规则项每条至多 200 个。规则很多时把相近的约束合并成一条多组的规则，比堆很多条单组规则更好维护。

## 扩展与二次开发

| 想做的事 | 怎么做 |
| --- | --- |
| 自建包接审批 | 照[快速开始](#快速开始)：实现处理器、`AddWorkflowBusiness<T>()`、提交时 `StartAsync`、前端提供单据组件；业务包新建的步骤见[新增能力包](./package) |
| 一个业务多种结论（如「退回修改」） | 在 `Descriptor.Outcomes` 列出全部结论（含 `approved` / `rejected` 之外的），节点的 `AllowedOutcomes` 与结束节点的 `Outcome` 用同一组值，回写按结论分派 |
| 插件的单据走审批 | 旁挂清单写 `workflow.business` 扩展点，回调由插件的操作实现，见[插件](./plugins#审批业务) |
| 新的约束类型 | 约束的判定在 Access 的 `ConstraintEnforcer` 里，属于产品内核，二次开发一般用 `Condition` 类型配条件表达式覆盖需求，不改内核 |

## 常见问题

**提交后流程立即故障、单据也没存下？** 这是 `WORKFLOW_CONFLICT_101`：首个审批节点找不到人，整单回滚。授权申请的缺省流程排除了发起人，这一侧只有申请人自己是管理员时就会这样；加一位管理员或新建流程版本换审批人。

**审批通过了，单据还是待审批？** 看流程实例是否停在已故障：回写失败时结束节点故障，原因写在实例详情里（授权申请是 `ACCESS_CONFLICT_015`，参数里带着指派或直授给的错误码）。处理原因后重试实例。

**为什么约束规则「需审批」对设上级角色不起作用？** 设上级、给角色授权、委托与改指派有效期没有审批的载体，触犯需审批类规则直接拦下（`ACCESS_CONFLICT_018`），只有给用户指派角色与直授权限会转为授权申请。

## 延伸阅读

- [工作流](./workflow) · [权限管理](./permission) · [访问策略与权限条件](./access-policy) · [插件](./plugins)
- [访问控制](/concepts/access-control)
