来源：https://basicapp.docs.xihanfun.com/mastery/approval

# 单据接入审批

自己的单据实现一个接口就能走审批：提交时发起流程，通过后改单据状态，两边在同一个事务里。待办、转办、催办和审批轨迹都是现成的。

下面用报销单走一遍。示例省略了 `using` 和 XML 注释，落地时要补上。

## 1. 准备单据

自己带一个状态，审批结论就写在它上面：

```csharp [Domain/Entities/SysExpense.cs]
[SugarTable(TableName = "sys_expense", TableDescription = "报销单")]
public sealed class SysExpense : TenantScopedAuditedEntity
{
    [SugarColumn(ColumnName = "title", Length = 128, IsNullable = false, ColumnDescription = "事由")]
    public string Title { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "amount", Length = 18, DecimalDigits = 2, IsNullable = false, ColumnDescription = "金额")]
    public decimal Amount { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public ExpenseStatus Status { get; set; } = ExpenseStatus.Pending;
}

public enum ExpenseStatus { Pending = 1, Approved = 2, Rejected = 3, Withdrawn = 4 }
```

## 2. 审批通过后改单据状态

写一个处理器，流程有结论时会调用它。现成的例子是 `PermissionRequestApprovalHandler`：

```csharp [Infrastructure/ExpenseApprovalHandler.cs]
public sealed class ExpenseApprovalHandler(SideRows rows) : IWorkflowBusinessHandler
{
    public const string Code = "expense"; // 也是流程编码

    public WorkflowBusinessDescriptor Descriptor { get; } = new(
        Code,
        NameKey: "expense.business_name",
        FormComponent: "expense/expense-approval/index",
        Variables: [new("amount", "expense.variable_amount", "number")],
        Outcomes: [],
        DefaultDefinition: DefaultFlow);

    // 通过或驳回
    public ValueTask<Result> OnOutcomeAsync(WorkflowBusinessOutcome outcome, InvocationContext context)
        => FinishAsync(outcome.BusinessId, outcome.Outcome == "approved" ? ExpenseStatus.Approved : ExpenseStatus.Rejected, context);

    // 在审批中心撤回，或被管理员取消
    public ValueTask<Result> OnAbortedAsync(WorkflowBusinessAborted aborted, InvocationContext context)
        => FinishAsync(aborted.BusinessId, ExpenseStatus.Withdrawn, context);

    // 办理、转办、撤回之前，返回失败就办不了
    public ValueTask<Result> OnTaskCompletingAsync(WorkflowBusinessTask task, InvocationContext context) => new(Result.Success());
    public ValueTask<Result> OnChangingAsync(WorkflowBusinessChange change, InvocationContext context) => new(Result.Success());

    // 审批人看到的单据内容
    public async ValueTask<Result<string>> GetFormDataAsync(string businessId, InvocationContext context)
    {
        var found = await FindAsync(businessId, context).ConfigureAwait(false);
        return found.TryGetValue(out var expense)
            ? JsonSerializer.Serialize(ExpenseResponse.From(expense), ExpenseJsonContext.Default.ExpenseResponse)
            : found.Error!;
    }

    private async ValueTask<Result> FinishAsync(string businessId, ExpenseStatus status, InvocationContext context)
    {
        var found = await FindAsync(businessId, context).ConfigureAwait(false);
        // 重试时会再调一次，有结论的不动
        if (found.TryGetValue(out var expense) && expense.Status == ExpenseStatus.Pending)
        {
            expense.Status = status;
            await rows.UpdateAsync(expense, context.CancellationToken).ConfigureAwait(false);
        }

        return found.ToResult();
    }

    private async Task<Result<SysExpense>> FindAsync(string businessId, InvocationContext context)
    {
        var found = await rows.FindAsync<SysExpense>(SideRows.SideOf(context), Guid.Parse(businessId), context.CancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var expense) ? expense : Error.NotFound("EXPENSE_NOTFOUND_001", "expense.not_found");
    }

    // 第一次提交时自动建好并发布，之后在界面上改
    private const string DefaultFlow = """
    {
      "name": "expense", "displayName": "报销审批",
      "nodes": [
        { "id": "start", "activityType": "Start" },
        { "id": "approve", "activityType": "UserTask", "displayName": "管理员审批",
          "properties": { "AssigneeRules": [{ "type": "Role", "values": ["admin"] }] } },
        { "id": "approved", "activityType": "End", "properties": { "Outcome": "approved" } },
        { "id": "rejected", "activityType": "End", "properties": { "Outcome": "rejected" } }
      ],
      "transitions": [
        { "id": "t1", "sourceNodeId": "start", "targetNodeId": "approve" },
        { "id": "t2", "sourceNodeId": "approve", "targetNodeId": "approved", "condition": "outcome == 'approved'" },
        { "id": "t3", "sourceNodeId": "approve", "targetNodeId": "rejected", "isDefault": true }
      ]
    }
    """;
}
```

## 3. 提交时发起

```csharp [Operations/Expenses/Submit.cs]
public sealed record SubmitExpenseRequest(string Title, decimal Amount);

public sealed record ExpenseResponse(Guid Id, string Title, decimal Amount, ExpenseStatus Status, DateTimeOffset CreatedAt)
{
    public static ExpenseResponse From(SysExpense e) => new(e.Id, e.Title, e.Amount, e.Status, e.CreatedAt);
}

[Operation(Id, Expose = Expose.Http, Permission = ExpensePermissions.ExpensesCreate)]
public sealed class SubmitExpense(SideRows rows, IIdGenerator<Guid> ids, IEnumerable<IWorkflowBusinessService> workflows)
    : IOperation<SubmitExpenseRequest, ExpenseResponse>
{
    public const string Id = "expenses.create";

    public async ValueTask<Result<ExpenseResponse>> HandleAsync(SubmitExpenseRequest request, InvocationContext context)
    {
        // 工作流模块关掉时取不到
        if (workflows.FirstOrDefault() is not { } workflow)
        {
            return Error.Unavailable("EXPENSE_UNAVAILABLE_001", "expense.approval_unavailable");
        }

        var expense = new SysExpense { Id = ids.NewId(), TenantId = SideRows.SideOf(context), Title = request.Title, Amount = request.Amount };
        await rows.InsertAsync(expense, context.CancellationToken).ConfigureAwait(false);
        var started = await workflow.StartAsync(
            new WorkflowBusinessStartRequest(
                ExpenseApprovalHandler.Code, expense.Id.ToString(), $"报销：{expense.Title}",
                new JsonObject { ["amount"] = expense.Amount }),
            context).ConfigureAwait(false);

        // 失败时单据一起回滚
        return started.IsSuccess ? ExpenseResponse.From(expense) : started.Error!;
    }
}
```

在 `ExpenseFeature.Configure` 登记，并给 `ExpenseJsonContext` 加上这两个 record：

```csharp
context.Services.AddWorkflowBusiness<ExpenseApprovalHandler>();
```

提交一张，用管理员账号在「审批中心 › 待我审批」点「办理」「同意」，单据状态就变成 `Approved`。不对时看提示：

| 看到什么 | 原因 |
| --- | --- |
| 审批业务 'expense' 没有登记 | 漏了 `AddWorkflowBusiness` |
| 审批流程发起即故障 | 没有人持有 `admin` 角色 |
| 找不到单据视图组件 | 前端组件路径和 `FormComponent` 对不上 |

换审批人、按金额加一级（条件写 `amount > 5000`），都在「流程定义」里给「报销审批」点「新版本」改。结束节点都要选「流程结果」，不能用「终止」。

## 驳回后改了再提交

先把状态改回审批中，再用同一个单据 ID 发起。漏了改状态，下一次的结论就写不回来：

```csharp
expense.Amount = request.Amount;
expense.Status = ExpenseStatus.Pending;
await rows.UpdateAsync(expense, context.CancellationToken).ConfigureAwait(false);
// 接着调 StartAsync，参数和第一次提交时一样
```

上一次审批还没结束就发起，会提示「已有未结束的实例」，要先撤回。

## 审批人能看到单据内容

建 `FormComponent` 指向的组件，`data` 是 `GetFormDataAsync` 返回的内容：

```vue [frontend/src/modules/expense/views/expense-approval/index.vue]
<script setup lang="ts">
defineProps<{ businessId: string, data: { title: string, amount: number }, mode: 'approve' | 'view' }>()
</script>

<template>
  <p>{{ data.title }}：{{ data.amount }}</p>
</template>
```

要让审批人补填内容，用 `defineExpose({ getVariables })` 交出返回对象的函数，办理时一并提交。

## 撤回和显示进度

```csharp
// 在业务页撤回：不会回调 OnAbortedAsync，单据状态自己改
await workflow.WithdrawAsync(ExpenseApprovalHandler.Code, id.ToString(), "不报了", context).ConfigureAwait(false);
```

列表上要显示卡在谁那里，把这一页的单据 ID 交给 `ProgressAsync`，一次取齐。

## 相关

- 画流程、选审批人、处理故障：[工作流](/mastery/workflow)
- 不写代码，用表单做一张申请单：[表单与发起中心](/mastery/forms)
