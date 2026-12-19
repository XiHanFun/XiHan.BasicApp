// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Operations.Tasks;
using XiHan.BasicApp.Workflow.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;
using XiHan.Framework.Workflow.Abstractions.Activities;
using XiHan.Framework.Workflow.Abstractions.Assignees;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Tasks;
using XiHan.Framework.Workflow.Abstractions.Values;
using InstanceLookup = XiHan.BasicApp.Workflow.Operations.WorkflowInstances.WorkflowInstances;

namespace XiHan.BasicApp.Workflow.Operations.Approvals;

/// <summary>
/// 我已审批
/// </summary>
/// <remarks>
/// <c>POST /api/approvals:list-done</c>。只要登录、主体锁定为调用方：办理、退回、转办、加签的记录；关键字匹配任务标题、实例标题与关联 ID，按时间降序。每条带上实例现在的状态与结论
/// </remarks>
/// <param name="queries">审批记录的分页</param>
/// <param name="approvals">审批中心共用的补全</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class ListDoneApprovals(WorkflowRecordQueries queries, WorkflowApprovals approvals) : IOperation<PageRequest, PageResult<WorkflowApprovalRecordResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.list-done";

    /// <inheritdoc />
    public async ValueTask<Result<PageResult<WorkflowApprovalRecordResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var page = await queries.ListAsync(request, copied: false, context).ConfigureAwait(false);
        // 审批记录存的是办理时的快照，实例现在的状态、结论与发起人在这里补上
        return page.TryGetValue(out var records) ? await approvals.RecordsAsync(records, context).ConfigureAwait(false) : page.Error!;
    }
}

/// <summary>
/// 抄送我的
/// </summary>
/// <remarks>
/// <c>POST /api/approvals:list-cc</c>。只要登录、主体锁定为调用方：抄送给调用方的记录（同一实例同一节点对同一人只记一次）；关键字与顺序同我已审批
/// </remarks>
/// <param name="queries">审批记录的分页</param>
/// <param name="approvals">审批中心共用的补全</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class ListCcApprovals(WorkflowRecordQueries queries, WorkflowApprovals approvals) : IOperation<PageRequest, PageResult<WorkflowApprovalRecordResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.list-cc";

    /// <inheritdoc />
    public async ValueTask<Result<PageResult<WorkflowApprovalRecordResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var page = await queries.ListAsync(request, copied: true, context).ConfigureAwait(false);
        // 同「我已审批」：补上实例现在的状态、结论与发起人
        return page.TryGetValue(out var records) ? await approvals.RecordsAsync(records, context).ConfigureAwait(false) : page.Error!;
    }
}

/// <summary>
/// 我发起的
/// </summary>
/// <remarks>
/// <c>POST /api/approvals:list-started</c>。只要登录、发起人锁定为调用方、只取顶层实例；关键字匹配标题与关联 ID，筛选 <c>status</c>，按发起时间降序。运行中的带等着办的节点与人
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="lookup">人名与定义</param>
/// <param name="registry">审批业务登记表</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class ListStartedApprovals(IWorkflowEngine engine, IWorkflowTaskService tasks, WorkflowLookup lookup, WorkflowBusinessRegistry registry) : IOperation<PageRequest, PageResult<WorkflowApprovalInstanceResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.list-started";

    /// <inheritdoc />
    public async ValueTask<Result<PageResult<WorkflowApprovalInstanceResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 不是本系统的用户，不会发起过流程
        if (WorkflowCaller.Of(context).EngineUser is not { } me)
        {
            return new PageResult<WorkflowApprovalInstanceResponse>([], 0, request.Page);
        }

        var mapped = WorkflowQueryMapping.Started(request, me);
        if (!mapped.TryGetValue(out var query))
        {
            return mapped.Error!;
        }

        var listed = await engine.ListInstancesAsync(query, context.CancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var instances))
        {
            return listed.Error!;
        }

        var counted = await engine.CountInstancesAsync(query, context.CancellationToken).ConfigureAwait(false);
        if (!counted.TryGetValue(out var total))
        {
            return counted.Error!;
        }

        // 只有运行中的实例才有待办，逐个取来列出停在哪个节点、等谁办
        var pending = new Dictionary<string, IReadOnlyList<UserTask>>(StringComparer.Ordinal);
        foreach (var instance in instances.Where(static i => i.Status == WorkflowInstanceStatus.Running))
        {
            var waiting = await PendingTasks.OfInstanceAsync(tasks, instance.Id, context.CancellationToken).ConfigureAwait(false);
            if (!waiting.TryGetValue(out var list))
            {
                return waiting.Error!;
            }

            pending[instance.Id] = list;
        }

        var names = await lookup.NamesAsync(pending.Values.SelectMany(static t => t).Select(static t => t.AssigneeId), context).ConfigureAwait(false);
        var items = new List<WorkflowApprovalInstanceResponse>(instances.Count);
        foreach (var instance in instances)
        {
            var waiting = pending.GetValueOrDefault(instance.Id) ?? [];
            var nodeNames = new List<string>();
            foreach (var nodeId in waiting.Select(static t => t.NodeId).Distinct(StringComparer.Ordinal))
            {
                nodeNames.Add(await lookup.NodeNameAsync(instance.DefinitionId, nodeId, context.CancellationToken).ConfigureAwait(false));
            }

            items.Add(new WorkflowApprovalInstanceResponse(
                WorkflowIds.ToContract(instance.Id),
                instance.DefinitionName.Value,
                instance.DefinitionVersion,
                instance.Title,
                instance.Status,
                instance.Outcome,
                instance.CorrelationId,
                registry.Find(instance.DefinitionName.Value)?.Descriptor.NameKey,
                instance.CreatedAt,
                instance.EndedAt,
                instance.Fault?.Localize(),
                nodeNames,
                waiting.Select(static t => t.AssigneeId).Distinct(StringComparer.Ordinal).Select(id => names.GetValueOrDefault(id) ?? id).ToList()));
        }

        return new PageResult<WorkflowApprovalInstanceResponse>(items, total, request.Page);
    }
}

/// <summary>
/// 审批详情
/// </summary>
/// <remarks>
/// <c>GET /api/approvals/{id}</c>。只要登录、按参与关系鉴权：发起人、当前受理人、办理过或被抄送过的人，或持有 <c>workflow.workflow-instances.read</c>，其余 403（详情带着业务单据）
/// 返回概要、审批业务的单据（单据组件与数据）、调用方在这个实例里的待办（允许的结论取定义节点的 <c>AllowedOutcomes</c>，带可退回的节点、能否退回给发起人与可减掉的受理人）、
/// 调用方能否撤销自己最近的审批意见与审批轨迹
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="lookup">人名与定义</param>
/// <param name="registry">审批业务登记表</param>
/// <param name="permissions">权限判定</param>
/// <param name="texts">文案</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class GetApproval(IWorkflowEngine engine, IWorkflowTaskService tasks, WorkflowTaskRecords records, WorkflowLookup lookup, WorkflowBusinessRegistry registry, IPermissionChecker permissions, WorkflowTexts texts) : IOperation<GetApprovalRequest, WorkflowApprovalDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.get";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowApprovalDetailResponse>> HandleAsync(GetApprovalRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        var found = await InstanceLookup.FindAsync(engine, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var instance))
        {
            return found.Error!;
        }

        var waiting = await PendingTasks.OfInstanceAsync(tasks, instance.Id, context.CancellationToken).ConfigureAwait(false);
        if (!waiting.TryGetValue(out var pending))
        {
            return waiting.Error!;
        }

        var history = await records.OfInstanceAsync(caller.Side, request.Id, context.CancellationToken).ConfigureAwait(false);
        var me = caller.EngineUser;
        // 参与过的人都能看：发起人、有待办的人、审批记录里有名字的人（含被抄送的）
        var participates = me is not null
            && (string.Equals(instance.StarterId, me, StringComparison.Ordinal)
                || pending.Any(t => string.Equals(t.AssigneeId, me, StringComparison.Ordinal))
                || history.Any(r => r.UserId == caller.UserId));
        // 没参与的要有查看流程实例的权限
        if (!participates)
        {
            var granted = await permissions.HasPermissionAsync(context.GetSecurity(), WorkflowPermissions.InstancesRead, context.CancellationToken).ConfigureAwait(false);
            if (!granted.TryGetValue(out var reads))
            {
                return granted.Error!;
            }

            if (!reads)
            {
                return Error.Denied(WorkflowErrors.ApprovalHidden, WorkflowMessages.ApprovalHidden);
            }
        }

        var definitionFound = await lookup.DefinitionAsync(instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!definitionFound.TryGetValue(out var definition))
        {
            return definitionFound.Error!;
        }

        var business = await BusinessAsync(instance, context).ConfigureAwait(false);
        if (!business.TryGetValue(out var form))
        {
            return business.Error!;
        }

        var nodes = await engine.NodeInstancesAsync(instance.Id, context.CancellationToken).ConfigureAwait(false);
        if (!nodes.TryGetValue(out var nodeInstances))
        {
            return nodes.Error!;
        }

        var names = await lookup.NamesAsync(
            [instance.StarterId, .. history.Select(static r => WorkflowIds.ToEngineUser(r.UserId)), .. history.SelectMany(static r => WorkflowTaskRecords.TargetsOf(r)).Select(WorkflowIds.ToEngineUser), .. pending.Select(static t => t.AssigneeId)],
            context).ConfigureAwait(false);
        var task = await TaskAsync(request.TaskId, me, pending, definition, nodeInstances, instance, context).ConfigureAwait(false);
        var timeline = await TimelineAsync(instance, history, nodeInstances, pending, definition, names, context).ConfigureAwait(false);
        var starter = WorkflowIds.UserOf(instance.StarterId);
        return new WorkflowApprovalDetailResponse(
            request.Id,
            instance.Title,
            instance.DefinitionName.Value,
            definition.TryGetValue(out var used) && !string.IsNullOrWhiteSpace(used.DisplayName) ? used.DisplayName : instance.DefinitionName.Value,
            instance.DefinitionVersion,
            instance.Status,
            instance.Outcome,
            instance.CorrelationId,
            starter,
            instance.StarterId is { } starterId ? names.GetValueOrDefault(starterId) : null,
            instance.CreatedAt,
            instance.StartedAt,
            instance.EndedAt,
            instance.Fault?.Localize(),
            instance.CancellationReason,
            me is not null && string.Equals(instance.StarterId, me, StringComparison.Ordinal) && instance.ParentInstanceId is null
                && instance.Status is WorkflowInstanceStatus.Running or WorkflowInstanceStatus.Suspended or WorkflowInstanceStatus.Faulted,
            me is not null && string.Equals(instance.StarterId, me, StringComparison.Ordinal) && instance.Status == WorkflowInstanceStatus.Running && pending.Count > 0,
            form.TryGetValue(out var shown) ? shown : null,
            task,
            timeline,
            me is not null && WorkflowTaskVotes.Revocable(instance, nodeInstances, me) is not null);
    }

    /// <summary>
    /// 审批业务的单据（单据已不存在时数据为空）
    /// </summary>
    /// <param name="instance">流程实例</param>
    /// <param name="context">调用上下文</param>
    /// <returns>业务单据；不是审批业务、没有单据 ID 或是子流程时为空</returns>
    private async Task<Result<Maybe<WorkflowApprovalBusinessResponse>>> BusinessAsync(WorkflowInstance instance, InvocationContext context)
    {
        // 只有审批业务的顶层实例才有单据
        if (instance.ParentInstanceId is not null || string.IsNullOrWhiteSpace(instance.CorrelationId) || registry.Find(instance.DefinitionName.Value) is not { } handler)
        {
            return Maybe.None<WorkflowApprovalBusinessResponse>();
        }

        var data = await handler.GetFormDataAsync(instance.CorrelationId, context).ConfigureAwait(false);
        if (data.IsFailure && !string.Equals(data.Error!.Kind, "NOTFOUND", StringComparison.Ordinal))
        {
            return data.Error!;
        }

        var descriptor = handler.Descriptor;
        return Maybe.Some(new WorkflowApprovalBusinessResponse(descriptor.Code, descriptor.NameKey, descriptor.FormComponent, instance.CorrelationId, data.IsSuccess ? data.ValueOrThrow() : null));
    }

    /// <summary>
    /// 调用方在这个实例里的待办
    /// </summary>
    /// <remarks>
    /// 给了任务 ID 取那一条，否则取第一条（从任何列表打开都能直接办）
    /// </remarks>
    /// <param name="taskId">指定的任务；为空时取第一条</param>
    /// <param name="me">调用方在引擎里的标识，没有时为空</param>
    /// <param name="pending">实例现有的待办</param>
    /// <param name="definition">实例所用的定义，可能已不存在</param>
    /// <param name="nodeInstances">节点执行历史</param>
    /// <param name="instance">流程实例</param>
    /// <param name="context">调用上下文</param>
    /// <returns>待办与能对它做的动作；没有自己的待办时为空</returns>
    private async Task<WorkflowApprovalTaskResponse?> TaskAsync(Guid? taskId, string? me, IReadOnlyList<UserTask> pending, Maybe<WorkflowDefinition> definition, IReadOnlyList<WorkflowNodeInstance> nodeInstances, WorkflowInstance instance, InvocationContext context)
    {
        if (me is null)
        {
            return null;
        }

        var engineTaskId = taskId is { } id ? WorkflowIds.ToEngine(id) : null;
        var task = pending.FirstOrDefault(t => string.Equals(t.AssigneeId, me, StringComparison.Ordinal) && (engineTaskId is null || string.Equals(t.Id, engineTaskId, StringComparison.Ordinal)));
        if (task is null)
        {
            return null;
        }

        var nodeName = await lookup.NodeNameAsync(instance.DefinitionId, task.NodeId, context.CancellationToken).ConfigureAwait(false);
        var used = definition.TryGetValue(out var value) ? value : null;
        var declared = used is not null && used.FindNode(task.NodeId).TryGetValue(out var node) ? node : null;
        if (task.Resubmit)
        {
            // 退回给发起人的待办只能重新提交：不给结论、退回目标与减签，节点名写「发起人」
            var starter = texts.Render(context, WorkflowMessages.ReturnStarterTarget);
            return new WorkflowApprovalTaskResponse(WorkflowIds.ToContract(task.Id), task.NodeId, starter, task.Title ?? starter, task.CreatedAt, [], task.FormData?.ToJsonString() ?? "{}", [], false, true, []);
        }

        // 普通待办：给出节点允许的结论、能退回到的节点与能减掉的人
        var allowed = declared is not null ? WorkflowLookup.AllowedOutcomes(declared) : [];
        IReadOnlyList<WorkflowReturnTargetResponse> returnTargets = used is null ? [] : [.. WorkflowReturnTargets.Of(used, nodeInstances, task).Select(static n => new WorkflowReturnTargetResponse(n.Id, n.Title))];
        var removableIds = WorkflowTaskVotes.Removable(nodeInstances.FirstOrDefault(n => string.Equals(n.Id, task.NodeInstanceId, StringComparison.Ordinal)), declared, me);
        var removableNames = await lookup.NamesAsync(removableIds, context).ConfigureAwait(false);
        IReadOnlyList<WorkflowApprovalAssigneeResponse> removable = [.. removableIds.Select(id => WorkflowIds.UserOf(id) is { } user ? new WorkflowApprovalAssigneeResponse(user, removableNames.GetValueOrDefault(id) ?? id) : null).OfType<WorkflowApprovalAssigneeResponse>()];
        return new WorkflowApprovalTaskResponse(WorkflowIds.ToContract(task.Id), task.NodeId, nodeName, task.Title ?? nodeName, task.CreatedAt, allowed, task.FormData?.ToJsonString() ?? "{}", returnTargets, instance.StarterId is not null, false, removable);
    }

    /// <summary>
    /// 审批轨迹
    /// </summary>
    /// <remarks>
    /// 发起 → 办理 / 退回 / 转办 / 加签 / 减签 / 撤销 / 重新提交 / 催办 / 代理 / 改派 / 跳转 / 抄送与无人时的自动处理（按时间）→ 结束或当前待办
    /// 找不到人时按策略自动通过或驳回：框架不给这种节点写办理历史，以「已完成、没有历史的用户任务节点」认出，结论取节点的 <c>EmptyAssigneeStrategy</c>；
    /// 超时完成的历史项没有办理人，同样算自动处理（结论 <c>timeout</c>）
    /// </remarks>
    /// <param name="instance">流程实例</param>
    /// <param name="history">审批记录</param>
    /// <param name="nodeInstances">节点执行历史</param>
    /// <param name="pending">实例现有的待办</param>
    /// <param name="definition">实例所用的定义，可能已不存在</param>
    /// <param name="names">引擎里的用户标识到显示名</param>
    /// <param name="context">调用上下文</param>
    /// <returns>按发生次序排好的轨迹</returns>
    private async Task<IReadOnlyList<WorkflowApprovalTimelineItem>> TimelineAsync(
        WorkflowInstance instance,
        IReadOnlyList<SysWorkflowTaskRecord> history,
        IReadOnlyList<WorkflowNodeInstance> nodeInstances,
        IReadOnlyList<UserTask> pending,
        Maybe<WorkflowDefinition> definition,
        IReadOnlyDictionary<string, string> names,
        InvocationContext context)
    {
        // 查不到名字的用户显示 ID
        string? NameOf(Guid user) => names.GetValueOrDefault(WorkflowIds.ToEngineUser(user)) ?? user.ToString();
        var timeline = new List<WorkflowApprovalTimelineItem>
        {
            new(WorkflowApprovalTimelineKind.Started, null, null, WorkflowIds.UserOf(instance.StarterId), instance.StarterId is { } starter ? names.GetValueOrDefault(starter) : null, null, null, [], null, instance.StartedAt ?? instance.CreatedAt),
        };

        // 开始节点只在退回给发起人时出现（退回的目标、重新提交与等重新提交的待办），轨迹里写「发起人」
        var startNode = definition.TryGetValue(out var shape) ? shape.Nodes.FirstOrDefault(static n => n.ActivityType.Value == ActivityTypes.Start)?.Id : null;
        var starterLabel = texts.Render(context, WorkflowMessages.ReturnStarterTarget);
        var targetNodes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var nodeId in history.Select(static r => r.TargetNodeId).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            targetNodes[nodeId] = string.Equals(nodeId, startNode, StringComparison.Ordinal)
                ? starterLabel
                : await lookup.NodeNameAsync(instance.DefinitionId, nodeId, context.CancellationToken).ConfigureAwait(false);
        }

        var events = history.Select(r => new WorkflowApprovalTimelineItem(
            r.Action switch
            {
                WorkflowTaskRecordAction.Completed => WorkflowApprovalTimelineKind.Completed,
                WorkflowTaskRecordAction.Transferred => WorkflowApprovalTimelineKind.Transferred,
                WorkflowTaskRecordAction.AddedAssignees => WorkflowApprovalTimelineKind.AddedAssignees,
                WorkflowTaskRecordAction.Returned => WorkflowApprovalTimelineKind.Returned,
                WorkflowTaskRecordAction.Urged => WorkflowApprovalTimelineKind.Urged,
                WorkflowTaskRecordAction.Delegated => WorkflowApprovalTimelineKind.Delegated,
                WorkflowTaskRecordAction.Reassigned => WorkflowApprovalTimelineKind.Reassigned,
                WorkflowTaskRecordAction.Jumped => WorkflowApprovalTimelineKind.Jumped,
                WorkflowTaskRecordAction.RemovedAssignees => WorkflowApprovalTimelineKind.RemovedAssignees,
                WorkflowTaskRecordAction.Revoked => WorkflowApprovalTimelineKind.Revoked,
                WorkflowTaskRecordAction.Resubmitted => WorkflowApprovalTimelineKind.Resubmitted,
                _ => WorkflowApprovalTimelineKind.CarbonCopied,
            },
            r.NodeId,
            string.Equals(r.NodeId, startNode, StringComparison.Ordinal) ? starterLabel : r.NodeName,
            r.UserId,
            NameOf(r.UserId),
            r.Outcome,
            r.Comment,
            WorkflowTaskRecords.TargetsOf(r).Select(t => NameOf(t)!).ToList(),
            null,
            r.CreatedAt,
            r.TargetNodeId is { } target ? targetNodes[target] : null)).ToList();
        // 自动处理的没有审批记录，要从节点执行历史里认
        foreach (var node in nodeInstances.Where(static n => n.ActivityType.Value == ActivityTypes.UserTask))
        {
            var nodeName = await lookup.NodeNameAsync(instance.DefinitionId, node.NodeId, context.CancellationToken).ConfigureAwait(false);
            // 办理历史里没写办理人的条目，是超时等自动给出的结论
            if (node.State[UserTaskPayloadKeys.History] is JsonArray entries)
            {
                foreach (var entry in entries.OfType<JsonObject>().Where(static e => WorkflowPayload.Text(e, UserTaskPayloadKeys.ActorId) is null))
                {
                    events.Add(new(WorkflowApprovalTimelineKind.AutoDecided, node.NodeId, nodeName, null, null, WorkflowPayload.Text(entry, UserTaskPayloadKeys.Outcome), WorkflowPayload.Text(entry, UserTaskPayloadKeys.Comment), [], null, node.EndedAt ?? node.StartedAt));
                }
            }
            else if (node.Status == WorkflowNodeInstanceStatus.Completed)
            {
                // 已完成却没有办理历史：当时没找到审批人，由节点的策略自动给了结论
                var strategy = definition.TryGetValue(out var used) && used.FindNode(node.NodeId).TryGetValue(out var declared) && declared.Properties.TryGetPropertyValue(UserTaskActivity.EmptyAssigneeStrategyProperty, out var raw) && raw is JsonValue value
                    ? WorkflowValues.AsString(value)
                    : null;
                var outcome = strategy switch
                {
                    nameof(EmptyAssigneeStrategy.AutoApprove) => UserTaskOutcomes.Approved,
                    nameof(EmptyAssigneeStrategy.AutoReject) => UserTaskOutcomes.Rejected,
                    _ => null,
                };
                events.Add(new(WorkflowApprovalTimelineKind.AutoDecided, node.NodeId, nodeName, null, null, outcome, null, [], null, node.EndedAt ?? node.StartedAt));
            }
        }

        // 审批记录与自动处理合在一起按时间排，后面接上结束，或还在等的待办
        timeline.AddRange(events.OrderBy(static e => e.Time));
        if (instance.IsFinal)
        {
            timeline.Add(new(WorkflowApprovalTimelineKind.Finished, null, null, null, null, instance.Outcome, instance.Status == WorkflowInstanceStatus.Faulted ? instance.Fault?.Localize() : instance.CancellationReason, [], instance.Status, instance.EndedAt));
        }

        foreach (var task in pending.OrderBy(static t => t.CreatedAt))
        {
            var nodeName = task.Resubmit ? starterLabel : await lookup.NodeNameAsync(instance.DefinitionId, task.NodeId, context.CancellationToken).ConfigureAwait(false);
            timeline.Add(new(WorkflowApprovalTimelineKind.Pending, task.NodeId, nodeName, WorkflowIds.UserOf(task.AssigneeId), names.GetValueOrDefault(task.AssigneeId) ?? task.AssigneeId, null, null, [], null, task.CreatedAt));
        }

        return timeline;
    }
}

/// <summary>
/// 撤回
/// </summary>
/// <remarks>
/// <c>POST /api/approvals/{id}:withdraw</c>。只要登录：只有发起人能撤回自己运行中、挂起或故障的顶层实例（子流程随父流程结束），即取消实例，之后回调审批业务的中止回写；
/// 回写在同一个事务里，失败即整个撤回回滚、实例照旧。撤回之前先问审批业务的改动前校验
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="aborts">中止回写</param>
/// <param name="texts">文案</param>
/// <param name="changes">审批业务的改动前校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class WithdrawApproval(IWorkflowEngine engine, WorkflowBusinessAborts aborts, WorkflowTexts texts, WorkflowBusinessChanges changes) : IOperation<WithdrawApprovalRequest, WithdrawApprovalResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.withdraw";

    /// <inheritdoc />
    public async ValueTask<Result<WithdrawApprovalResponse>> HandleAsync(WithdrawApprovalRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await InstanceLookup.FindAsync(engine, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var instance))
        {
            return found.Error!;
        }

        var me = WorkflowCaller.Of(context).EngineUser;
        // 只有发起人能撤回
        if (me is null || !string.Equals(instance.StarterId, me, StringComparison.Ordinal))
        {
            return Error.Denied(WorkflowErrors.WithdrawNotStarter, WorkflowMessages.WithdrawNotStarter);
        }

        // 子流程随父流程结束，不能单独撤
        if (instance.ParentInstanceId is not null)
        {
            return Error.Validation(WorkflowErrors.WithdrawSubWorkflow, WorkflowMessages.WithdrawSubWorkflow);
        }

        // 已结束的撤不了；故障也算在结束状态里，但允许发起人撤掉
        if (instance.IsFinal && instance.Status != WorkflowInstanceStatus.Faulted)
        {
            return Error.Conflict(WorkflowErrors.WithdrawFinished, WorkflowMessages.WithdrawFinished);
        }

        // 先问业务同不同意，再取消实例
        var allowed = await changes.CheckAsync(instance, WorkflowBusinessChangeKind.Withdraw, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? texts.Render(context, WorkflowMessages.WithdrawReason) : request.Reason.Trim();
        var canceled = await engine.CancelAsync([instance.Id], reason, context.CancellationToken).ConfigureAwait(false);
        if (!canceled[0].TryGetValue(out var after))
        {
            return canceled[0].Error!;
        }

        // 取消之后通知业务改单据；业务那边失败，整个撤回一起回滚
        var notified = await aborts.NotifyAsync(after, reason, context).ConfigureAwait(false);
        return notified.IsSuccess ? new WithdrawApprovalResponse(request.Id, after.Status) : notified.Error!;
    }
}

/// <summary>
/// 撤回之后的实例
/// </summary>
/// <param name="InstanceId">流程实例</param>
/// <param name="Status">实例状态</param>
public sealed record WithdrawApprovalResponse(Guid InstanceId, WorkflowInstanceStatus Status);

/// <summary>
/// 催办
/// </summary>
/// <remarks>
/// <c>POST /api/approvals/{id}:urge</c>。只要登录：发起人催自己的流程当前每条待办的受理人尽快办理，受理人收到一条催办通知；
/// 同一条待办两次催办之间至少隔 <c>BasicApp:Workflow:UrgeCooldownMinutes</c>（缺省 30 分钟），冷却中的跳过，全部在冷却中时 <c>WORKFLOW_CONFLICT_130</c>；
/// 不是发起人 <c>WORKFLOW_DENIED_130</c>，实例没有在等人办理（不在运行或没有待办）<c>WORKFLOW_CONFLICT_131</c>。每条催办的待办记一条催办记录，归发起人，不进「我已审批」
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="options">工作流模块的配置</param>
/// <param name="clock">时钟</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class UrgeApproval(IWorkflowEngine engine, IWorkflowTaskService tasks, WorkflowTaskRecords records, WorkflowOptions options, TimeProvider clock) : IOperation<UrgeApprovalRequest, UrgeApprovalResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.urge";

    /// <inheritdoc />
    public async ValueTask<Result<UrgeApprovalResponse>> HandleAsync(UrgeApprovalRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await InstanceLookup.FindAsync(engine, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var instance))
        {
            return found.Error!;
        }

        var caller = WorkflowCaller.Of(context);
        // 只有发起人能催
        if (caller.EngineUser is not { } me || !string.Equals(instance.StarterId, me, StringComparison.Ordinal))
        {
            return Error.Denied(WorkflowErrors.UrgeNotStarter, WorkflowMessages.UrgeNotStarter);
        }

        var waiting = await PendingTasks.OfInstanceAsync(tasks, instance.Id, context.CancellationToken).ConfigureAwait(false);
        if (!waiting.TryGetValue(out var pending))
        {
            return waiting.Error!;
        }

        // 不在运行中或没人在等，没有可催的
        if (instance.Status != WorkflowInstanceStatus.Running || pending.Count == 0)
        {
            return Error.Conflict(WorkflowErrors.UrgeNotWaiting, WorkflowMessages.UrgeNotWaiting);
        }

        // 冷却时间内催过的待办跳过，只催其余的；全都在冷却时告诉发起人还要等几分钟
        var now = clock.GetUtcNow();
        var last = await records.UrgedAsync(caller.Side, request.Id, now - options.UrgeCooldown, context.CancellationToken).ConfigureAwait(false);
        var due = pending.Where(t => !last.ContainsKey(WorkflowIds.ToContract(t.Id))).ToList();
        if (due.Count == 0)
        {
            var wait = pending.Min(t => last[WorkflowIds.ToContract(t.Id)]) + options.UrgeCooldown - now;
            return Error.Conflict(WorkflowErrors.UrgeCoolingDown, WorkflowMessages.UrgeCoolingDown, MessageArguments.Of(("minutes", Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes)))));
        }

        var comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        var urged = await tasks.UrgeAsync([.. due.Select(t => new UserTaskUrge(t.Id, me) { Comment = comment })], context.CancellationToken).ConfigureAwait(false);
        foreach (var result in urged)
        {
            if (result.IsFailure)
            {
                return result.Error!;
            }
        }

        // 每条待办记一条催办，归发起人、目标是受理人；下次算冷却就看这些记录
        foreach (var task in due)
        {
            var snapshot = new WorkflowTaskSnapshot(WorkflowIds.ToContract(task.Id), request.Id, instance.DefinitionId, instance.DefinitionName.Value, instance.Title, task.NodeId, task.Title ?? instance.Title, instance.CorrelationId, task.CreatedAt);
            await records.AppendAsync(caller.Side, snapshot, [caller.UserId!.Value], WorkflowTaskRecordAction.Urged, null, comment, WorkflowIds.UserOf(task.AssigneeId) is { } assignee ? [assignee] : null, context.CancellationToken).ConfigureAwait(false);
        }

        return new UrgeApprovalResponse(request.Id, due.Count);
    }
}

/// <summary>
/// 撤销自己的审批意见
/// </summary>
/// <remarks>
/// <c>POST /api/approvals/{id}:revoke</c>。只要登录：撤销调用方在这个流程里最近的一次办理，别人的意见保留。那个节点还在等别人时只收回这一票、调用方重新拿到待办；
/// 节点已经完成时要这一票是最后一票、下一步还没人办理，下一步的待办撤下、节点重新等待。没有可撤销的 <c>WORKFLOW_CONFLICT_136</c>，
/// 下一步已经有人办理或撤销后结论不变 <c>WORKFLOW_CONFLICT_006</c>。审批业务的顶层实例先问业务的改动前校验。写一条撤销记录，结论是撤掉的那一票
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="changes">审批业务的改动前校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class RevokeApproval(IWorkflowEngine engine, IWorkflowTaskService tasks, WorkflowTaskRecords records, WorkflowBusinessChanges changes) : IOperation<RevokeApprovalRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.revoke";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(RevokeApprovalRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await InstanceLookup.FindAsync(engine, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var instance))
        {
            return found.Error!;
        }

        var nodes = await engine.NodeInstancesAsync(instance.Id, context.CancellationToken).ConfigureAwait(false);
        if (!nodes.TryGetValue(out var nodeInstances))
        {
            return nodes.Error!;
        }

        // 找自己最近的一票，看它现在还能不能收回
        var caller = WorkflowCaller.Of(context);
        if (caller.EngineUser is not { } me || WorkflowTaskVotes.Revocable(instance, nodeInstances, me) is not { } revocable)
        {
            return Error.Conflict(WorkflowErrors.RevokeNothing, WorkflowMessages.RevokeNothing);
        }

        var allowed = await changes.CheckAsync(instance, WorkflowBusinessChangeKind.Revoke, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        var revoked = await tasks.RevokeAsync([new UserTaskRevocation(revocable.Node.Id, me) { Comment = comment }], context.CancellationToken).ConfigureAwait(false);
        if (!revoked[0].TryGetValue(out var after))
        {
            return revoked[0].Error!;
        }

        // 记录挂在撤掉的那次办理的待办上（标题同那条办理记录）
        var history = await records.OfInstanceAsync(caller.Side, request.Id, context.CancellationToken).ConfigureAwait(false);
        var handled = history.LastOrDefault(r => r.UserId == caller.UserId && r.Action == WorkflowTaskRecordAction.Completed && string.Equals(r.NodeId, revocable.Node.NodeId, StringComparison.Ordinal));
        var snapshot = new WorkflowTaskSnapshot(handled?.TaskId ?? WorkflowIds.ToContract(revocable.Node.Id), request.Id, instance.DefinitionId, instance.DefinitionName.Value, instance.Title, revocable.Node.NodeId, handled?.Title ?? instance.Title, instance.CorrelationId);
        await records.AppendAsync(caller.Side, snapshot, [caller.UserId!.Value], WorkflowTaskRecordAction.Revoked, revocable.Outcome, comment, null, context.CancellationToken).ConfigureAwait(false);
        return new WorkflowTaskActionResponse(request.Id, after.Status, after.Status == WorkflowInstanceStatus.Faulted ? after.Fault?.Localize() : null);
    }
}

/// <summary>
/// 审批中心的列表补全（作用域）
/// </summary>
/// <param name="engine">引擎</param>
/// <param name="lookup">人名与定义</param>
/// <param name="registry">审批业务登记表</param>
public sealed class WorkflowApprovals(IWorkflowEngine engine, WorkflowLookup lookup, WorkflowBusinessRegistry registry)
{
    /// <summary>
    /// 给一页审批记录补上实例的状态、结论、发起人与审批业务名
    /// </summary>
    /// <param name="page">一页审批记录</param>
    /// <param name="context">调用上下文</param>
    /// <returns>补全后的一页；读实例失败时返回那个失败</returns>
    public async Task<Result<PageResult<WorkflowApprovalRecordResponse>>> RecordsAsync(PageResult<SysWorkflowTaskRecord> page, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        var instances = new Dictionary<Guid, WorkflowInstance>();
        // 同一页常有同一个实例的多条记录，每个实例只读一次；实例已不存在的，状态等留空
        foreach (var id in page.Items.Select(static r => r.InstanceId).Distinct())
        {
            var found = await engine.FindInstanceAsync(WorkflowIds.ToEngine(id), context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var maybe))
            {
                return found.Error!;
            }

            if (maybe.TryGetValue(out var instance))
            {
                instances[id] = instance;
            }
        }

        var starters = await lookup.NamesAsync(instances.Values.Select(static i => i.StarterId), context).ConfigureAwait(false);
        var items = page.Items.Select(r =>
        {
            var instance = instances.GetValueOrDefault(r.InstanceId);
            return new WorkflowApprovalRecordResponse(
                r.Id,
                r.InstanceId,
                r.TaskId,
                r.InstanceTitle,
                r.DefinitionName,
                r.NodeId,
                r.NodeName,
                r.Title,
                r.CorrelationId,
                r.Action,
                r.Outcome,
                r.Comment,
                r.CreatedAt,
                instance is { ParentInstanceId: null } ? registry.Find(r.DefinitionName)?.Descriptor.NameKey : null,
                WorkflowIds.UserOf(instance?.StarterId),
                instance?.StarterId is { } starter ? starters.GetValueOrDefault(starter) : null,
                instance?.Status,
                instance?.Outcome);
        }).ToList();
        return new PageResult<WorkflowApprovalRecordResponse>(items, page.Total, page.Page);
    }
}
