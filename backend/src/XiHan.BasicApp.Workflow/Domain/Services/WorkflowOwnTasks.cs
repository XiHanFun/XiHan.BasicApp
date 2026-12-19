// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Users;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Workflow.Domain.Services;

/// <summary>
/// 调用方名下的一条待办
/// </summary>
/// <param name="Caller">调用方</param>
/// <param name="Task">任务</param>
/// <param name="Instance">所属实例</param>
/// <param name="Snapshot">写审批记录用的快照</param>
public sealed record WorkflowOwnTask(WorkflowCaller Caller, UserTask Task, WorkflowInstance Instance, WorkflowTaskSnapshot Snapshot);

/// <summary>
/// 办理、转办与加签共用的取待办与目标核对（作用域）
/// </summary>
/// <remarks>
/// 只在调用方自己的待办里找，不存在、已办理与不归调用方合成一个 <see cref="WorkflowErrors.TaskNotFound"/>（不透露别人的待办是否存在）
/// </remarks>
/// <param name="tasks">任务服务</param>
/// <param name="engine">引擎</param>
public sealed class WorkflowOwnTasks(IWorkflowTaskService tasks, IWorkflowEngine engine)
{
    /// <summary>
    /// 取调用方名下的一条待办
    /// </summary>
    /// <param name="taskId">任务 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>待办、所属实例与快照</returns>
    public async Task<Result<WorkflowOwnTask>> FindAsync(Guid taskId, InvocationContext context)
    {
        var found = await FindManyAsync([taskId], context).ConfigureAwait(false);
        return found.TryGetValue(out var items) ? items[0] : found.Error!;
    }

    /// <summary>
    /// 取调用方名下的一批待办
    /// </summary>
    /// <remarks>
    /// 调用方的待办只读一次；读不出待办整体失败，其余逐项给结果
    /// </remarks>
    /// <param name="taskIds">任务 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>与 <paramref name="taskIds"/> 逐个对应的待办</returns>
    public async Task<Result<IReadOnlyList<Result<WorkflowOwnTask>>>> FindManyAsync(IReadOnlyList<Guid> taskIds, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 不是本系统的用户名下没有待办，逐项按找不到处理
        if (caller.EngineUser is not { } me)
        {
            return taskIds.Select(NotFound).ToList();
        }

        // 一次读完调用方的全部待办，再按 ID 逐个对上
        var pending = await PendingTasks.OfAssigneeAsync(tasks, me, context.CancellationToken).ConfigureAwait(false);
        if (!pending.TryGetValue(out var mine))
        {
            return pending.Error!;
        }

        var byId = mine.DistinctBy(static t => t.Id, StringComparer.Ordinal).ToDictionary(static t => t.Id, StringComparer.Ordinal);
        var items = new List<Result<WorkflowOwnTask>>(taskIds.Count);
        foreach (var taskId in taskIds)
        {
            if (!byId.TryGetValue(WorkflowIds.ToEngine(taskId), out var task))
            {
                items.Add(NotFound(taskId));
                continue;
            }

            // 一条的实例读不到只记这一项，不影响其余
            var found = await engine.FindInstanceAsync(task.InstanceId, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var maybe))
            {
                items.Add(found.Error!);
                continue;
            }

            if (!maybe.TryGetValue(out var instance))
            {
                items.Add(NotFound(taskId));
                continue;
            }

            // 办理之后待办就不在了，审批记录要写的内容先拍成快照
            var snapshot = new WorkflowTaskSnapshot(taskId, WorkflowIds.ToContract(instance.Id), instance.DefinitionId, instance.DefinitionName.Value, instance.Title, task.NodeId, task.Title ?? instance.Title, instance.CorrelationId, task.CreatedAt);
            items.Add(new WorkflowOwnTask(caller, task, instance, snapshot));
        }

        return items;
    }

    /// <summary>
    /// 找不到待办的结果
    /// </summary>
    /// <param name="taskId">任务 ID</param>
    /// <returns>不存在、已办理与不归调用方是同一个错误</returns>
    private static Result<WorkflowOwnTask> NotFound(Guid taskId)
        => Error.NotFound(WorkflowErrors.TaskNotFound, WorkflowMessages.TaskNotFound, MessageArguments.Of(("id", taskId)));

    /// <summary>
    /// 转办与加签的目标都要是这一侧可见的在用账号
    /// </summary>
    /// <param name="users">用户目录</param>
    /// <param name="side">侧</param>
    /// <param name="targets">目标</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>第一个不能作为受理人的目标即失败</returns>
    public static async Task<Result> RequireAssignableAsync(IUserDirectory users, string side, IReadOnlyCollection<Guid> targets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(targets);
        // 停用、已删除或不属于这一侧的账号收不到待办，不能作为目标
        var visible = await users.ActiveInSideAsync(side, targets, cancellationToken).ConfigureAwait(false);
        var missing = targets.FirstOrDefault(t => !visible.Contains(t));
        return targets.All(visible.Contains)
            ? Result.Success()
            : Error.Validation(WorkflowErrors.AssigneeUnavailable, WorkflowMessages.AssigneeUnavailable, MessageArguments.Of(("id", missing)));
    }
}
