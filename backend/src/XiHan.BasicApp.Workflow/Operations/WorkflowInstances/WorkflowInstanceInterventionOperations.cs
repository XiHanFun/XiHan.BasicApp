// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Operations.Tasks;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Activities;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowInstances;

/// <summary>
/// 改派待办
/// </summary>
/// <remarks>
/// <c>POST /api/workflow-instances/{id}:reassign</c>。管理员把实例的一条待办从当前受理人改给另一位：走框架的转办（操作者记为原受理人），新受理人收转办通知，写一条改派记录（归原受理人）
/// 待办不在这个实例里 <c>WORKFLOW_NOTFOUND_103</c>，新受理人不是这一侧的在用账号 <c>WORKFLOW_VALIDATION_106</c>，已是这个节点的受理人时引擎拒绝；审批业务先过改动前校验（种类 <c>Reassign</c>）
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="users">用户目录</param>
/// <param name="records">审批记录</param>
/// <param name="changes">审批业务的改动前校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WorkflowPermissions.InstancesExecute)]
public sealed class ReassignWorkflowInstanceTask(IWorkflowEngine engine, IWorkflowTaskService tasks, IUserDirectory users, WorkflowTaskRecords records, WorkflowBusinessChanges changes) : IOperation<ReassignWorkflowInstanceTaskRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-instances.reassign";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(ReassignWorkflowInstanceTaskRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await WorkflowInstances.FindAsync(engine, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var instance))
        {
            return found.Error!;
        }

        var pending = await PendingTasks.OfInstanceAsync(tasks, instance.Id, context.CancellationToken).ConfigureAwait(false);
        if (!pending.TryGetValue(out var open))
        {
            return pending.Error!;
        }

        // 待办要在这个实例里，受理人还得是本系统的用户：改派记录要归到原受理人名下
        var engineTaskId = WorkflowIds.ToEngine(request.TaskId);
        if (open.FirstOrDefault(t => string.Equals(t.Id, engineTaskId, StringComparison.Ordinal)) is not { AssigneeId: { } assigneeId } task || WorkflowIds.UserOf(assigneeId) is not { } from)
        {
            return Error.NotFound(WorkflowErrors.TaskNotFound, WorkflowMessages.TaskNotFound, MessageArguments.Of(("id", request.TaskId)));
        }

        var side = SideRows.SideOf(context);
        var assignable = await WorkflowOwnTasks.RequireAssignableAsync(users, side, [request.TargetUserId], context.CancellationToken).ConfigureAwait(false);
        if (assignable.IsFailure)
        {
            return assignable.Error!;
        }

        var allowed = await changes.CheckAsync(instance, WorkflowBusinessChangeKind.Reassign, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        // 走引擎的转办，操作者记成原受理人
        var transfer = new UserTaskTransfer(task.Id, assigneeId) { TargetAssigneeId = WorkflowIds.ToEngineUser(request.TargetUserId), Comment = request.Reason };
        var transferred = await tasks.TransferAsync([transfer], context.CancellationToken).ConfigureAwait(false);
        if (transferred[0].IsFailure)
        {
            return transferred[0].Error!;
        }

        // 记录归原受理人，目标是新受理人
        await records.AppendAsync(side, WorkflowInterventions.Snapshot(instance, task), [from], WorkflowTaskRecordAction.Reassigned, null, request.Reason, [request.TargetUserId], context.CancellationToken).ConfigureAwait(false);
        return new WorkflowTaskActionResponse(request.Id, instance.Status, null);
    }
}

/// <summary>
/// 跳转流程实例
/// </summary>
/// <remarks>
/// <c>POST /api/workflow-instances/{id}:jump</c>。管理员把运行中、挂起或故障的实例跳到指定节点：取消在办的节点与待办、清掉汇合处的等待，从目标节点重新执行，目标按受理人规则重新找人
/// 目标只能是这个定义里的审批节点或并行网关（<c>WORKFLOW_VALIDATION_135</c>）；在办的每条待办写一条跳转记录（归它的受理人，带目标节点）；审批业务先过改动前校验（种类 <c>Jump</c>）
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="lookup">定义与节点名</param>
/// <param name="records">审批记录</param>
/// <param name="changes">审批业务的改动前校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WorkflowPermissions.InstancesExecute)]
public sealed class JumpWorkflowInstance(IWorkflowEngine engine, IWorkflowTaskService tasks, WorkflowLookup lookup, WorkflowTaskRecords records, WorkflowBusinessChanges changes) : IOperation<JumpWorkflowInstanceRequest, WorkflowTaskActionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-instances.jump";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowTaskActionResponse>> HandleAsync(JumpWorkflowInstanceRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await WorkflowInstances.FindAsync(engine, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var instance))
        {
            return found.Error!;
        }

        var definition = await lookup.DefinitionAsync(instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!definition.TryGetValue(out var maybe))
        {
            return definition.Error!;
        }

        var wanted = request.TargetNodeId.Trim();
        // 只能跳到这个定义里的审批节点或并行网关
        if (!maybe.TryGetValue(out var used) || !used.Nodes.Any(n => string.Equals(n.Id, wanted, StringComparison.Ordinal) && WorkflowInterventions.IsJumpTarget(n.ActivityType.Value)))
        {
            return Error.Validation(WorkflowErrors.JumpTargetInvalid, WorkflowMessages.JumpTargetInvalid, MessageArguments.Of(("node", wanted)));
        }

        var allowed = await changes.CheckAsync(instance, WorkflowBusinessChangeKind.Jump, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        // 跳转会作废现有的待办，先取下来，之后好逐条记录
        var pending = await PendingTasks.OfInstanceAsync(tasks, instance.Id, context.CancellationToken).ConfigureAwait(false);
        if (!pending.TryGetValue(out var open))
        {
            return pending.Error!;
        }

        var jump = new WorkflowJump(instance.Id, wanted) { Reason = request.Reason, ActorId = WorkflowCaller.Of(context).EngineUser };
        var jumped = await engine.JumpAsync([jump], context.CancellationToken).ConfigureAwait(false);
        if (!jumped[0].TryGetValue(out var after))
        {
            return jumped[0].Error!;
        }

        var side = SideRows.SideOf(context);
        // 每条作废的待办给原受理人记一条，带上跳到的节点
        foreach (var task in open)
        {
            if (WorkflowIds.UserOf(task.AssigneeId) is { } assignee)
            {
                await records.AppendAsync(side, WorkflowInterventions.Snapshot(instance, task), [assignee], WorkflowTaskRecordAction.Jumped, null, request.Reason, null, wanted, context.CancellationToken).ConfigureAwait(false);
            }
        }

        return new WorkflowTaskActionResponse(request.Id, after.Status, after.Status == WorkflowInstanceStatus.Faulted ? after.Fault?.Localize() : null);
    }
}

/// <summary>
/// 管理员干预的共用部分
/// </summary>
internal static class WorkflowInterventions
{
    /// <summary>
    /// 能作为跳转目标的活动：审批节点，或并行网关（整段并行重来）
    /// </summary>
    /// <param name="activityType">节点的活动类型</param>
    /// <returns>可以跳过去为真</returns>
    public static bool IsJumpTarget(string activityType)
        => string.Equals(activityType, ActivityTypes.UserTask, StringComparison.Ordinal) || string.Equals(activityType, ActivityTypes.Parallel, StringComparison.Ordinal);

    /// <summary>
    /// 取待办的快照，供写审批记录
    /// </summary>
    /// <param name="instance">流程实例</param>
    /// <param name="task">待办</param>
    /// <returns>任务快照</returns>
    public static WorkflowTaskSnapshot Snapshot(WorkflowInstance instance, UserTask task)
        => new(WorkflowIds.ToContract(task.Id), WorkflowIds.ToContract(instance.Id), instance.DefinitionId, instance.DefinitionName.Value, instance.Title, task.NodeId, task.Title ?? instance.Title, instance.CorrelationId);
}
