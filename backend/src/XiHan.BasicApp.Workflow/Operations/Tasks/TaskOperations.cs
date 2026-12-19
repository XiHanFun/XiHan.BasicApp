// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Activities;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Storage;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Workflow.Operations.Tasks;

/// <summary>
/// 我的待办
/// </summary>
/// <remarks>
/// <c>POST /api/tasks:list</c>。只要登录，受理人锁定为调用方；关键字匹配任务标题、实例标题、定义名与关联 ID，按到达时间降序，
/// 过滤与分页在存储里做。每条补上节点名、发起人与审批业务名
/// </remarks>
/// <param name="tasks">任务服务</param>
/// <param name="instanceStore">实例存储（一页的实例一次读完）</param>
/// <param name="lookup">人名与定义</param>
/// <param name="registry">审批业务登记表</param>
/// <param name="texts">文案</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http | Expose.Mcp | Expose.Ai, Policy = Policies.Authenticated)]
public sealed class ListTasks(IWorkflowTaskService tasks, IWorkflowInstanceStore instanceStore, WorkflowLookup lookup, WorkflowBusinessRegistry registry, WorkflowTexts texts) : IOperation<PageRequest, PageResult<WorkflowTaskResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tasks.list";

    /// <inheritdoc />
    public async ValueTask<Result<PageResult<WorkflowTaskResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (WorkflowCaller.Of(context).EngineUser is not { } me)
        {
            return new PageResult<WorkflowTaskResponse>([], 0, request.Page);
        }

        var mapped = WorkflowQueryMapping.Tasks(request, me);
        if (!mapped.TryGetValue(out var query))
        {
            return mapped.Error!;
        }

        var queried = await tasks.QueryAsync(query, context.CancellationToken).ConfigureAwait(false);
        if (!queried.TryGetValue(out var page))
        {
            return queried.Error!;
        }

        // 分区与引擎读实例同一口径：调用方这一次调用的租户；不存在或在别的分区的不在结果里
        var found = await instanceStore.FindManyAsync(context.GetSecurity().Tenant?.Id, [.. page.Items.Select(static t => t.InstanceId).Distinct(StringComparer.Ordinal)], context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var read))
        {
            return found.Error!;
        }

        var instances = read.ToDictionary(static i => i.Id, StringComparer.Ordinal);

        var starters = await lookup.NamesAsync(page.Items.Select(static t => t.StarterId), context).ConfigureAwait(false);
        var items = new List<WorkflowTaskResponse>(page.Items.Count);
        foreach (var task in page.Items)
        {
            var instance = instances.GetValueOrDefault(task.InstanceId);
            // 等重新提交的待办在开始节点上，节点名写「发起人」
            var nodeName = task.Resubmit ? texts.Render(context, WorkflowMessages.ReturnStarterTarget) : instance is null ? task.NodeId : await lookup.NodeNameAsync(instance.DefinitionId, task.NodeId, context.CancellationToken).ConfigureAwait(false);
            var business = instance is { ParentInstanceId: null } ? registry.Find(task.DefinitionName.Value)?.Descriptor.NameKey : null;
            items.Add(new WorkflowTaskResponse(
                WorkflowIds.ToContract(task.Id),
                WorkflowIds.ToContract(task.InstanceId),
                task.InstanceTitle ?? task.DefinitionName.Value,
                task.DefinitionName.Value,
                task.NodeId,
                nodeName,
                task.Title ?? nodeName,
                task.CorrelationId,
                task.CreatedAt,
                WorkflowIds.UserOf(task.StarterId),
                task.StarterId is { } starter ? starters.GetValueOrDefault(starter) : null,
                business,
                task.Resubmit));
        }

        return new PageResult<WorkflowTaskResponse>(items, page.Total, request.Page);
    }
}

/// <summary>
/// 办理待办
/// </summary>
/// <remarks>
/// <c>POST /api/tasks/{id}:complete</c>。只要登录、办理人锁定为调用方；审批业务的顶层实例先回调业务的办理前校验（如不能审批自己的申请），校验不过待办保持不变
/// 办理与审批记录、走到结束节点时业务的结论回写都在同一个事务里；办理后实例故障时照常返回，带上故障原因
/// 定义绑定了表单的实例：附加变量只能是这个节点可写的表单字段，经表单校验后写回单据（<c>FORMS_*</c>），改动的字段作为流程变量
/// </remarks>
/// <param name="own">调用方名下的待办</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="registry">审批业务登记表</param>
/// <param name="lookup">人名与定义</param>
/// <param name="forms">流程与表单的衔接</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class CompleteTask(WorkflowOwnTasks own, IWorkflowTaskService tasks, WorkflowTaskRecords records, WorkflowBusinessRegistry registry, WorkflowLookup lookup, WorkflowForms forms) : IOperation<CompleteTaskRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tasks.complete";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(CompleteTaskRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var variables = WorkflowJsonText.ReadObject(request.Variables, "variables");
        if (!variables.TryGetValue(out var values))
        {
            return variables.Error!;
        }

        var found = await own.FindAsync(request.Id, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var task))
        {
            return found.Error!;
        }

        var outcome = request.Outcome.Trim();
        // 审批业务先把关（如不能审批自己的申请），不许就不办，待办不变
        var allowed = await registry.CompletingAsync(task, outcome, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var definition = await lookup.DefinitionAsync(task.Instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!definition.TryGetValue(out var used))
        {
            return definition.Error!;
        }

        // 绑定了表单的，填的字段校验后写回单据，改动的字段换成流程变量
        var formed = await forms.CompletingAsync(task, used, outcome, values, context).ConfigureAwait(false);
        if (!formed.TryGetValue(out var submitted))
        {
            return formed.Error!;
        }

        // 由引擎办理并往下走；走到结束节点时，业务的结论回写也在这一步里
        var completed = await tasks.CompleteAsync([new UserTaskCompletion(task.Task.Id, task.Caller.EngineUser!) { Outcome = outcome, Comment = request.Comment, Variables = submitted.TryGetValue(out var given) ? given : null }], context.CancellationToken).ConfigureAwait(false);
        if (!completed[0].TryGetValue(out var after))
        {
            return completed[0].Error!;
        }

        // 办理成了才写记录；流程之后故障不影响这次办理，只把原因带给前端
        await records.AppendAsync(task.Caller.Side, task.Snapshot, [task.Caller.UserId!.Value], WorkflowTaskRecordAction.Completed, outcome, request.Comment, null, context.CancellationToken).ConfigureAwait(false);
        return new WorkflowTaskActionResponse(WorkflowIds.ToContract(after.Id), after.Status, after.Status == WorkflowInstanceStatus.Faulted ? after.Fault?.Localize() : null);
    }
}

/// <summary>
/// 转办
/// </summary>
/// <remarks>
/// <c>POST /api/tasks/{id}:transfer</c>。只要登录；目标要是当前一侧可见的在用账号，已经是这个节点的受理人时 <c>WORKFLOW_CONFLICT_004</c>。审批业务的顶层实例先问业务的改动前校验。写一条转办记录
/// </remarks>
/// <param name="own">调用方名下的待办</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="users">用户目录</param>
/// <param name="changes">审批业务的改动前校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class TransferTask(WorkflowOwnTasks own, IWorkflowTaskService tasks, WorkflowTaskRecords records, IUserDirectory users, WorkflowBusinessChanges changes) : IOperation<TransferTaskRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tasks.transfer";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(TransferTaskRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await own.FindAsync(request.Id, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var task))
        {
            return found.Error!;
        }

        // 业务许可转办、接手人是这一侧的在用账号，两样都过了才交给引擎
        var allowed = await changes.CheckAsync(task.Instance, WorkflowBusinessChangeKind.Transfer, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var assignable = await WorkflowOwnTasks.RequireAssignableAsync(users, task.Caller.Side, [request.TargetUserId], context.CancellationToken).ConfigureAwait(false);
        if (assignable.IsFailure)
        {
            return assignable.Error!;
        }

        var transferred = await tasks.TransferAsync([new UserTaskTransfer(task.Task.Id, task.Caller.EngineUser!) { TargetAssigneeId = WorkflowIds.ToEngineUser(request.TargetUserId), Comment = request.Comment }], context.CancellationToken).ConfigureAwait(false);
        if (transferred[0].IsFailure)
        {
            return transferred[0].Error!;
        }

        // 记录归转出的人，目标是接手的人
        await records.AppendAsync(task.Caller.Side, task.Snapshot, [task.Caller.UserId!.Value], WorkflowTaskRecordAction.Transferred, null, request.Comment, [request.TargetUserId], context.CancellationToken).ConfigureAwait(false);
        return new WorkflowTaskActionResponse(task.Snapshot.InstanceId, task.Instance.Status, null);
    }
}

/// <summary>
/// 加签
/// </summary>
/// <remarks>
/// <c>POST /api/tasks/{id}:add-assignees</c>。只要登录；加的人都要是当前一侧可见的在用账号，按节点的完成策略一起办（或签任一人、会签全部、依次排在后面）。审批业务的顶层实例先问业务的改动前校验。写一条加签记录
/// </remarks>
/// <param name="own">调用方名下的待办</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="users">用户目录</param>
/// <param name="changes">审批业务的改动前校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class AddTaskAssignees(WorkflowOwnTasks own, IWorkflowTaskService tasks, WorkflowTaskRecords records, IUserDirectory users, WorkflowBusinessChanges changes) : IOperation<AddTaskAssigneesRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tasks.add-assignees";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(AddTaskAssigneesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await own.FindAsync(request.Id, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var task))
        {
            return found.Error!;
        }

        // 业务许可加签、加的人都是这一侧的在用账号，才交给引擎
        var allowed = await changes.CheckAsync(task.Instance, WorkflowBusinessChangeKind.AddAssignees, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var targets = request.UserIds.Distinct().ToList();
        var assignable = await WorkflowOwnTasks.RequireAssignableAsync(users, task.Caller.Side, targets, context.CancellationToken).ConfigureAwait(false);
        if (assignable.IsFailure)
        {
            return assignable.Error!;
        }

        var added = await tasks.AddAssigneesAsync([new UserTaskAddition(task.Task.Id, task.Caller.EngineUser!) { AssigneeIds = targets.Select(WorkflowIds.ToEngineUser).ToList(), Comment = request.Comment }], context.CancellationToken).ConfigureAwait(false);
        if (added[0].IsFailure)
        {
            return added[0].Error!;
        }

        // 一次加几个人只写一条记录，目标列出全部
        await records.AppendAsync(task.Caller.Side, task.Snapshot, [task.Caller.UserId!.Value], WorkflowTaskRecordAction.AddedAssignees, null, request.Comment, targets, context.CancellationToken).ConfigureAwait(false);
        return new WorkflowTaskActionResponse(task.Snapshot.InstanceId, task.Instance.Status, null);
    }
}

/// <summary>
/// 退回
/// </summary>
/// <remarks>
/// <c>POST /api/tasks/{id}:return</c>。只要登录、办理人锁定为调用方：把实例退回到前面的节点重新办理，不填目标即上一步；
/// 能退回到的节点见 <see cref="WorkflowReturnTargets"/>（审批详情的待办里列出），没有时 <c>WORKFLOW_VALIDATION_130</c>、目标不在其中时 <c>WORKFLOW_VALIDATION_131</c>；
/// 退回取消实例里所有在办的节点，目标节点按规则重新找人。<c>toStarter</c> 退回给发起人：发起人收到一条只能重新提交的待办，流程不结束；
/// 与目标节点同时给、流程没有发起人时 <c>WORKFLOW_VALIDATION_002</c>。审批业务的顶层实例先问业务的改动前校验。写一条退回记录（退回给发起人的目标节点是开始节点）；退回后实例故障时照常返回，带上故障原因
/// </remarks>
/// <param name="own">调用方名下的待办</param>
/// <param name="tasks">任务服务</param>
/// <param name="engine">引擎</param>
/// <param name="lookup">人名与定义</param>
/// <param name="records">审批记录</param>
/// <param name="changes">审批业务的改动前校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ReturnTask(WorkflowOwnTasks own, IWorkflowTaskService tasks, IWorkflowEngine engine, WorkflowLookup lookup, WorkflowTaskRecords records, WorkflowBusinessChanges changes) : IOperation<ReturnTaskRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tasks.return";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(ReturnTaskRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await own.FindAsync(request.Id, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var task))
        {
            return found.Error!;
        }

        // 审批业务先把关，不许退回就停在这里
        var allowed = await changes.CheckAsync(task.Instance, WorkflowBusinessChangeKind.Return, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var definition = await lookup.DefinitionAsync(task.Instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!definition.TryGetValue(out var maybe))
        {
            return definition.Error!;
        }

        // 能退回到哪里，要从定义与走过的节点里推出来
        var history = await engine.NodeInstancesAsync(task.Instance.Id, context.CancellationToken).ConfigureAwait(false);
        if (!history.TryGetValue(out var nodeInstances))
        {
            return history.Error!;
        }

        var wanted = request.TargetNodeId?.Trim();
        string? targetId;
        if (request.ToStarter)
        {
            // 退回给发起人由引擎核对（同时给了目标节点、没有发起人都是校验错误）；记录的目标是开始节点
            targetId = maybe.TryGetValue(out var definitionUsed) ? definitionUsed.Nodes.FirstOrDefault(static n => n.ActivityType.Value == ActivityTypes.Start)?.Id : null;
        }
        else
        {
            // 没指定目标就退到上一步（候选的第一个）；指定了得在候选里
            var candidates = maybe.TryGetValue(out var used) ? WorkflowReturnTargets.Of(used, nodeInstances, task.Task) : [];
            var target = string.IsNullOrEmpty(wanted) ? (candidates.Count > 0 ? candidates[0] : null) : candidates.FirstOrDefault(n => string.Equals(n.Id, wanted, StringComparison.Ordinal));
            if (target is null)
            {
                return string.IsNullOrEmpty(wanted)
                    ? Error.Validation(WorkflowErrors.ReturnTargetMissing, WorkflowMessages.ReturnTargetMissing)
                    : Error.Validation(WorkflowErrors.ReturnTargetInvalid, WorkflowMessages.ReturnTargetInvalid, MessageArguments.Of(("node", wanted)));
            }

            targetId = target.Id;
        }

        var returning = new UserTaskReturn(task.Task.Id, task.Caller.EngineUser!)
        {
            TargetNodeId = request.ToStarter ? (string.IsNullOrEmpty(wanted) ? null : wanted) : targetId,
            ToStarter = request.ToStarter,
            Comment = request.Comment,
        };
        var returned = await tasks.ReturnAsync([returning], context.CancellationToken).ConfigureAwait(false);
        if (!returned[0].TryGetValue(out var after))
        {
            return returned[0].Error!;
        }

        // 记录带上退回到的节点，审批轨迹据此显示
        await records.AppendAsync(task.Caller.Side, task.Snapshot, [task.Caller.UserId!.Value], WorkflowTaskRecordAction.Returned, null, request.Comment, null, targetId, context.CancellationToken).ConfigureAwait(false);
        return new WorkflowTaskActionResponse(WorkflowIds.ToContract(after.Id), after.Status, after.Status == WorkflowInstanceStatus.Faulted ? after.Fault?.Localize() : null);
    }
}

/// <summary>
/// 批量同意
/// </summary>
/// <remarks>
/// <c>POST /api/tasks:approve</c>。只要登录、只办调用方自己的待办，每条按结论 <c>approved</c> 与同一句意见办理，逐项返回 <c>BatchResult</c>
/// 审批业务的办理前校验、表单校验（不带表单数据，绑定了表单的节点还有没填的必填可写字段即 <c>FORMS_VALIDATION_003</c>，请单独办理）、
/// 引擎的校验（节点不许 <c>approved</c> 等）不过的那一项记失败、待办不变；办理后实例故障的仍算成功（待办已办理），故障在流程实例里处理
/// </remarks>
/// <param name="own">调用方名下的待办</param>
/// <param name="tasks">任务服务</param>
/// <param name="lookup">实例所用的定义</param>
/// <param name="records">审批记录</param>
/// <param name="registry">审批业务登记表</param>
/// <param name="forms">流程与表单的衔接</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ApproveTasks(WorkflowOwnTasks own, IWorkflowTaskService tasks, WorkflowLookup lookup, WorkflowTaskRecords records, WorkflowBusinessRegistry registry, WorkflowForms forms) : IOperation<ApproveTasksRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tasks.approve";

    /// <summary>
    /// 批量同意用的结论
    /// </summary>
    private const string Approved = "approved";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(ApproveTasksRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var ids = request.Ids.Distinct().ToList();
        // 自己的待办一次读完，再逐条办理；哪条不过只记那一条，其余照办
        var found = await own.FindManyAsync(ids, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var items))
        {
            return found.Error!;
        }

        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        for (var i = 0; i < ids.Count; i++)
        {
            Result approved = items[i].TryGetValue(out var task) ? await ApproveAsync(task, request.Comment, context).ConfigureAwait(false) : items[i].Error!;
            if (approved.IsSuccess)
            {
                succeeded.Add(ids[i]);
            }
            else
            {
                failed.Add(BatchFailure.From(ids[i], approved.Error!));
            }
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 同意一条待办
    /// </summary>
    /// <param name="task">调用方的待办</param>
    /// <param name="comment">意见，整批共用同一句</param>
    /// <param name="context">调用上下文</param>
    /// <returns>业务、表单或引擎不许时返回那个失败</returns>
    private async Task<Result> ApproveAsync(WorkflowOwnTask task, string? comment, InvocationContext context)
    {
        // 与单条办理同一套步骤：业务把关、表单校验、交给引擎、写记录
        var allowed = await registry.CompletingAsync(task, Approved, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        var definition = await lookup.DefinitionAsync(task.Instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!definition.TryGetValue(out var used))
        {
            return definition.Error!;
        }

        // 批量不带表单数据：节点还有必填没填的在这里拦下，要打开单条填好再办
        var formed = await forms.CompletingAsync(task, used, Approved, Maybe.None<JsonObject>(), context).ConfigureAwait(false);
        if (!formed.TryGetValue(out var submitted))
        {
            return formed.Error!;
        }

        var completed = await tasks.CompleteAsync([new UserTaskCompletion(task.Task.Id, task.Caller.EngineUser!) { Outcome = Approved, Comment = comment, Variables = submitted.TryGetValue(out var given) ? given : null }], context.CancellationToken).ConfigureAwait(false);
        if (completed[0].IsFailure)
        {
            return completed[0].Error!;
        }

        await records.AppendAsync(task.Caller.Side, task.Snapshot, [task.Caller.UserId!.Value], WorkflowTaskRecordAction.Completed, Approved, comment, null, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}

/// <summary>
/// 减签
/// </summary>
/// <remarks>
/// <c>POST /api/tasks/{id}:remove-assignees</c>。只要登录、办理人锁定为调用方：减掉同一节点还没办理的受理人（可选的人见审批详情待办里的 <c>removableAssignees</c>），他们的待办撤下；
/// 依次审批只能减还没轮到的人，会签按剩下的人数重算通过人数。减掉的人不是这个节点还没办理的受理人、是自己、减完没人，或减完会签立即有结论时 <c>WORKFLOW_VALIDATION_002</c>
/// 审批业务的顶层实例先问业务的改动前校验。写一条减签记录，目标是减掉的人
/// </remarks>
/// <param name="own">调用方名下的待办</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="changes">审批业务的改动前校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class RemoveTaskAssignees(WorkflowOwnTasks own, IWorkflowTaskService tasks, WorkflowTaskRecords records, WorkflowBusinessChanges changes) : IOperation<RemoveTaskAssigneesRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tasks.remove-assignees";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(RemoveTaskAssigneesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await own.FindAsync(request.Id, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var task))
        {
            return found.Error!;
        }

        // 业务许可减签才交给引擎；这几个人能不能减由引擎核对
        var allowed = await changes.CheckAsync(task.Instance, WorkflowBusinessChangeKind.RemoveAssignees, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var targets = request.UserIds.Distinct().ToList();
        var removed = await tasks.RemoveAssigneesAsync([new UserTaskRemoval(task.Task.Id, task.Caller.EngineUser!) { AssigneeIds = targets.Select(WorkflowIds.ToEngineUser).ToList(), Comment = request.Comment }], context.CancellationToken).ConfigureAwait(false);
        if (removed[0].IsFailure)
        {
            return removed[0].Error!;
        }

        // 一次减几个人只写一条记录，目标列出全部
        await records.AppendAsync(task.Caller.Side, task.Snapshot, [task.Caller.UserId!.Value], WorkflowTaskRecordAction.RemovedAssignees, null, request.Comment, targets, context.CancellationToken).ConfigureAwait(false);
        return new WorkflowTaskActionResponse(task.Snapshot.InstanceId, task.Instance.Status, null);
    }
}

/// <summary>
/// 重新提交
/// </summary>
/// <remarks>
/// <c>POST /api/tasks/{id}:resubmit</c>。只要登录、办理人锁定为调用方：发起人重新提交退回给自己的待办，可带改过的流程变量，流程从开始节点重新走；
/// 不是退回给发起人的待办时 <c>WORKFLOW_VALIDATION_002</c>。审批业务的顶层实例先问业务的改动前校验（不走办理前校验：发起人本来就不审批自己的申请）
/// 定义绑定了表单的实例：附加变量只能是开始节点可写的表单字段，经表单校验后写回单据（<c>FORMS_*</c>），改动的字段作为流程变量
/// 写一条重新提交记录；之后实例故障时照常返回，带上故障原因
/// </remarks>
/// <param name="own">调用方名下的待办</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="changes">审批业务的改动前校验</param>
/// <param name="lookup">实例所用的定义</param>
/// <param name="forms">流程与表单的衔接</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ResubmitTask(WorkflowOwnTasks own, IWorkflowTaskService tasks, WorkflowTaskRecords records, WorkflowBusinessChanges changes, WorkflowLookup lookup, WorkflowForms forms) : IOperation<ResubmitTaskRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tasks.resubmit";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(ResubmitTaskRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var variables = WorkflowJsonText.ReadObject(request.Variables, "variables");
        if (!variables.TryGetValue(out var values))
        {
            return variables.Error!;
        }

        var found = await own.FindAsync(request.Id, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var task))
        {
            return found.Error!;
        }

        var allowed = await changes.CheckAsync(task.Instance, WorkflowBusinessChangeKind.Resubmit, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var definition = await lookup.DefinitionAsync(task.Instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!definition.TryGetValue(out var used))
        {
            return definition.Error!;
        }

        // 不是退回给发起人的待办由引擎拒绝，不碰单据
        var formed = task.Task.Resubmit ? await forms.CompletingAsync(task, used, UserTaskOutcomes.Resubmitted, values, context).ConfigureAwait(false) : values;
        if (!formed.TryGetValue(out var submitted))
        {
            return formed.Error!;
        }

        var resubmitted = await tasks.ResubmitAsync([new UserTaskResubmission(task.Task.Id, task.Caller.EngineUser!) { Comment = request.Comment, Variables = submitted.TryGetValue(out var given) ? given : null }], context.CancellationToken).ConfigureAwait(false);
        if (!resubmitted[0].TryGetValue(out var after))
        {
            return resubmitted[0].Error!;
        }

        await records.AppendAsync(task.Caller.Side, task.Snapshot, [task.Caller.UserId!.Value], WorkflowTaskRecordAction.Resubmitted, null, request.Comment, null, context.CancellationToken).ConfigureAwait(false);
        return new WorkflowTaskActionResponse(WorkflowIds.ToContract(after.Id), after.Status, after.Status == WorkflowInstanceStatus.Faulted ? after.Fault?.Localize() : null);
    }
}
