来源：https://basicapp.docs.xihanfun.com/mastery/workflow

# 工作流

审批流程在画布上拖出来就能跑，改流程不用改代码、不用重新部署。审批人直接从部门、岗位、角色和上下级关系里找，人员调动后流程不用跟着改。

## 做一条给领导审批的流程

**先准备人。** 用租户账号登录，不要用 `superadmin`：平台一侧没有部门，选不到领导。还没有租户就照[快速上手](/start/quick-start)开一个，套餐选企业版。

1. 在「平台管理 › 系统权限 › 用户管理」给领导建一个账号。
2. 打开旁边的「部门管理」，点「新增根部门」，把领导填进「负责人」。
3. 在部门详情的「部门成员」里点「添加成员」，把自己加进来。第一次加入的部门就是主部门，找领导只看主部门。

**再画流程。**

4. 打开「流程中心 › 流程定义」，点「新建定义」，流程编码填 `leave`，流程名称填「请假」，「审批业务」不选。
5. 在这一行点「设计」，拖入一个「人工任务」和两个「结束」，照下表连线：

| 从 | 到 | 连线的条件 |
| --- | --- | --- |
| 开始 | 人工任务「领导审批」 | 不填 |
| 领导审批 | 结束「已通过」 | `outcome == 'approved'` |
| 领导审批 | 结束「已驳回」 | `outcome == 'rejected'` |

6. 选中「领导审批」，「受理人规则」加一条「发起人的上级」。两个结束节点的「流程结果」分别选通过和驳回。
7. 保存，回到列表点「推演」，发起人不填就是你自己。结果里「领导审批」的受理人是领导的名字，规则就配对了。推演不会真的发起。
8. 点「发布」。

**跑一遍。** 在这一行点「发起」。换领导的账号登录，在「流程中心 › 审批中心 › 待我审批」里点「办理」，再点「同意」。换回自己的账号，「我发起的」里这条已经完成，结果是通过。

想让员工自己填表发起，接着看[表单与发起中心](/mastery/forms)；想让业务单据走审批，看[单据接入审批](/mastery/approval)。

## 发起了，领导却没收到

到「流程中心 › 流程实例」看这条的状态。「已故障」时打开详情看故障信息：

| 看到什么 | 怎么办 |
| --- | --- |
| 没有解析出指派人 | 发起人没有部门，或部门没设负责人、负责人已停用。补好后点「重试」 |
| 没有匹配的出边 | 少画了一条线，常见的是没画驳回。这一条只能取消，用「新版本」补上再发起 |
| 引用了未知变量 | 条件里用的变量发起时没传。在流程属性的「启动变量」里加上，勾选必填 |

在「流程定义」里点「发起」时，当场就出的错（如没找到审批人）会直接提示原因。走到后面的节点才出的错不会提示，要到这里看。

## 审批人设成部门负责人

看你要的是谁：

| 要找的人 | 选哪条规则 |
| --- | --- |
| 发起人自己的领导 | 发起人的上级，填 2 就是领导的领导。发起人自己是负责人时，自动往上找 |
| 固定某个部门的负责人，如财务部 | 部门负责人 |
| 一级级往上都要批 | 发起人的逐级上级，通过规则选「依次审批」 |
| 某个部门里的任何人 | 部门成员，不含下级部门 |
| 持有某角色、某岗位的人 | 角色、岗位 |

可以加多条，找到的人合并去重。再定三件事：

- **通过规则**：任一人通过、全部通过（会签），或依次审批。
- **没有受理人时**：缺省报错。建议选「转交兜底受理人」，兜底规则填管理员角色，流程就不会因为部门没设负责人而停住。
- **超时（秒）**：到点没人办，以 `timeout` 为结果往下走，要给它画一条条件为 `outcome == 'timeout'` 的线。

## 超过 3 天再加一级

在流程属性的「启动变量」里加 `days`，勾选必填。把「领导审批」通过后的线改接到一个「条件分支」，从它连出两条：

- 到人工任务「人事审批」，条件 `days > 3`。
- 到「已通过」，勾选「默认分支」。

发起时在「启动变量」里填 `{ "days": 5 }`，漏填会提示「变量 'days' 必填」。条件里还能写 `&&`、`||` 和 `len`、`contains`、`round` 等函数。待办标题用双花括号取变量：

```text
请假 {{ days }} 天
```

除了审批，还有「HTTP 请求」「延时」「并行分支」「子流程」「等待信号」等节点可用。

## 驳回后怎么改了再提交

「驳回」会让流程走到「已驳回」结束，要重新发起一条。只是想让他改一改，领导应该点**「退回」**，目标选「发起人（改过后重新提交）」。发起人会收到通知，在「待我审批」里看到标着「待重新提交」的一条，打开改好，点「重新提交」，流程从头再走。

其他办理动作：转办、加签、减签；点错了，在下一步还没人办之前可以「撤销审批」。发起人可以「撤回申请」和「催办」，两次催办至少隔 30 分钟（`BasicApp:Workflow:UrgeCooldownMinutes`）。休假前在「代理设置」里指定代理人，新到的待办会自动转给他。

## 修改已经发布的流程

已发布的不能改。点「新版本」得到一份草稿，改好再发布：之后发起的用新版本，正在跑的按原来的走完。审批人离职了，在「流程实例」里用「改派」换人。

<ModuleWorkflowLifecycleDiagram />

## 加一种自己的受理人规则

内置的「部门成员」不含下级部门。想要「部门及下级部门成员」，在自己的包里实现 `IAssigneeProvider`：

```csharp [Infrastructure/DepartmentTreeAssigneeProvider.cs]
public sealed class DepartmentTreeAssigneeProvider(IOrganizationDirectory organization, IUserDirectory users) : IAssigneeProvider
{
    public string RuleType => "DepartmentTree";

    // 发布流程时校验参数
    public Result Validate(AssigneeRule rule)
        => rule.Values.Count > 0
            ? Result.Success()
            : Error.Validation("MYPACKAGE_VALIDATION_001", "mypackage.assignee_department_required");

    // 流程走到节点时解析，返回用户 ID
    public async ValueTask<Result<IReadOnlyList<string>>> ResolveAsync(AssigneeResolution resolution, CancellationToken cancellationToken)
    {
        var context = resolution.Activity.Invocation;
        var all = await organization.DepartmentsAsync(context).ConfigureAwait(false);

        // 选中的部门，再逐层补上下级
        var picked = all.Where(d => resolution.Rule.Values.Contains(d.Code)).ToList();
        for (var i = 0; i < picked.Count; i++)
        {
            var parent = picked[i].Id;
            picked.AddRange(all.Where(d => d.ParentId == parent && !picked.Contains(d)).ToList());
        }

        var members = await organization.DepartmentMembersAsync(context, [.. picked.Select(d => d.Code)]).ConfigureAwait(false);

        // 只留当前一侧在用的账号
        var side = resolution.Instance.TenantId ?? TenantIds.Platform;
        var active = await users.ActiveInSideAsync(side, members, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<string>>([.. members.Where(active.Contains).Select(id => id.ToString())]);
    }
}
```

工程里加上 `<XiHanFrameworkReference Include="XiHan.Framework.Workflow.Abstractions" />`，在 `Configure` 里登记：

```csharp
context.Services.AddAssigneeProvider<DepartmentTreeAssigneeProvider>();
```

再让设计器认识它，名称写在 10 个区域文件的 `workflow.designer.rule.department_tree`：

```ts [frontend/src/modules/workflow/views/definitions/designer/assignee-rules.ts]
{ type: 'DepartmentTree', labelKey: 'department_tree', editor: 'departments' },
```

漏了后端登记，发布流程时会在节点上标出「指派规则类型 'DepartmentTree' 未登记」。查数据出错时要返回失败，不要返回空列表：空列表会被当成「没有受理人」来处理。
