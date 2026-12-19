// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Tasks;
using InstanceLookup = XiHan.BasicApp.Workflow.Operations.WorkflowInstances.WorkflowInstances;

namespace XiHan.BasicApp.Workflow.Domain.Services;

/// <summary>
/// 一段审批代理的内容
/// </summary>
/// <param name="DelegateUserId">代理人</param>
/// <param name="StartsAt">开始时间</param>
/// <param name="EndsAt">结束时间（不含）</param>
/// <param name="Remark">备注</param>
public sealed record WorkflowDelegationDraft(Guid DelegateUserId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Remark);

/// <summary>
/// 审批代理（作用域）
/// </summary>
/// <remarks>
/// 维护本人的代理设置，并在新待办到达时按设置转给代理人
/// 转交走框架的转办（委托人是操作者），审批业务的改动前校验照常问一次（种类 <c>Transfer</c>）；代理人不能作为受理人、业务不许转办或代理人已是这个节点的受理人时不转，待办留在委托人名下、照常通知
/// </remarks>
/// <param name="rows">按侧读写</param>
/// <param name="ids">ID 生成</param>
/// <param name="users">用户目录</param>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="changes">审批业务的改动前校验</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public sealed partial class WorkflowDelegations(
    SideRows rows,
    IIdGenerator<Guid> ids,
    IUserDirectory users,
    IWorkflowEngine engine,
    IWorkflowTaskService tasks,
    WorkflowTaskRecords records,
    WorkflowBusinessChanges changes,
    TimeProvider clock,
    ILogger<WorkflowDelegations> logger)
{
    /// <summary>
    /// 本人的全部代理设置（开始时间倒序）
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">委托人</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>没设过时为空</returns>
    public async Task<IReadOnlyList<SysWorkflowDelegation>> ListAsync(string side, Guid userId, CancellationToken cancellationToken)
        => await rows.Query<SysWorkflowDelegation>(side)
            .Where(d => d.UserId == userId)
            .OrderByDescending(static d => d.StartsAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 取本人的一条代理设置
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">委托人</param>
    /// <param name="id">代理设置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不存在与不是本人的都按找不到处理</returns>
    public async Task<Result<SysWorkflowDelegation>> FindOwnedAsync(string side, Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var found = await rows.FindAsync<SysWorkflowDelegation>(side, id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var delegation) && delegation.UserId == userId
            ? delegation
            : Error.NotFound(WorkflowErrors.DelegationNotFound, WorkflowMessages.DelegationNotFound, MessageArguments.Of(("id", id)));
    }

    /// <summary>
    /// 新建
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">委托人</param>
    /// <param name="draft">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新建的代理设置；时段、代理人或重叠核对不过时失败</returns>
    public async Task<Result<SysWorkflowDelegation>> CreateAsync(string side, Guid userId, WorkflowDelegationDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var valid = await ValidateAsync(side, userId, null, draft, cancellationToken).ConfigureAwait(false);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        var delegation = new SysWorkflowDelegation { Id = ids.NewId(), TenantId = side, UserId = userId };
        Apply(delegation, draft);
        await rows.InsertAsync(delegation, cancellationToken).ConfigureAwait(false);
        return delegation;
    }

    /// <summary>
    /// 修改
    /// </summary>
    /// <param name="delegation">代理设置</param>
    /// <param name="draft">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>时段、代理人或重叠核对不过时失败，原设置不变</returns>
    public async Task<Result> UpdateAsync(SysWorkflowDelegation delegation, WorkflowDelegationDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(delegation);
        ArgumentNullException.ThrowIfNull(draft);
        var valid = await ValidateAsync(delegation.TenantId, delegation.UserId, delegation.Id, draft, cancellationToken).ConfigureAwait(false);
        if (valid.IsFailure)
        {
            return valid;
        }

        Apply(delegation, draft);
        await rows.UpdateAsync(delegation, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 删除本人的几条（逐项成败）
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">委托人</param>
    /// <param name="delegationIds">代理设置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删掉的与没删成的；已经转出去的待办不收回</returns>
    public async Task<BatchResult> DeleteAsync(string side, Guid userId, IReadOnlyList<Guid> delegationIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(delegationIds);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in delegationIds.Distinct())
        {
            var found = await FindOwnedAsync(side, userId, id, cancellationToken).ConfigureAwait(false);
            // 不存在或不是本人的只记这一项失败，其余照删
            if (!found.TryGetValue(out var delegation))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
                continue;
            }

            await rows.SoftDeleteAsync(delegation, cancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 新到的待办按委托人当下生效的代理设置转给代理人
    /// </summary>
    /// <remarks>
    /// 由任务创建事件的处理器调用，与它写回执在同一个事务里。转了写一条代理记录（归委托人，目标是代理人），代理人另收转办事件的通知
    /// </remarks>
    /// <param name="task">任务快照</param>
    /// <param name="assignee">受理人（委托人）</param>
    /// <param name="context">调用上下文</param>
    /// <returns>转了即 <c>true</c>，没有生效的代理或转不了即 <c>false</c>（待办留在委托人名下）</returns>
    public async Task<bool> DelegateAsync(WorkflowTaskSnapshot task, Guid assignee, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var now = clock.GetUtcNow();
        // 委托人此刻生效的代理：同一人的时段不重叠，至多一条
        var active = await rows.Query<SysWorkflowDelegation>(side)
            .Where(d => d.UserId == assignee && d.StartsAt <= now && d.EndsAt > now)
            .Take(1)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        if (active.Count == 0)
        {
            return false;
        }

        var delegation = active[0];
        // 依次核对代理人在用、实例还在、业务许可转办，再交给引擎；任何一步不成都记日志，待办留给委托人
        var assignable = await WorkflowOwnTasks.RequireAssignableAsync(users, side, [delegation.DelegateUserId], context.CancellationToken).ConfigureAwait(false);
        if (assignable.IsFailure)
        {
            LogNotDelegated(logger, task.TaskId, assignable.Error!.Code);
            return false;
        }

        var found = await InstanceLookup.FindAsync(engine, task.InstanceId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var instance))
        {
            LogNotDelegated(logger, task.TaskId, found.Error!.Code);
            return false;
        }

        var allowed = await changes.CheckAsync(instance, WorkflowBusinessChangeKind.Transfer, context).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            LogNotDelegated(logger, task.TaskId, allowed.Error!.Code);
            return false;
        }

        // 操作者记为委托人，与本人手动转办走同一条路
        var transfer = new UserTaskTransfer(WorkflowIds.ToEngine(task.TaskId), WorkflowIds.ToEngineUser(assignee)) { TargetAssigneeId = WorkflowIds.ToEngineUser(delegation.DelegateUserId) };
        var transferred = await tasks.TransferAsync([transfer], context.CancellationToken).ConfigureAwait(false);
        if (transferred[0].IsFailure)
        {
            LogNotDelegated(logger, task.TaskId, transferred[0].Error!.Code);
            return false;
        }

        // 转办通知靠这条记录认出待办是代理来的，通知里写明委托人
        await records.AppendAsync(side, task, [assignee], WorkflowTaskRecordAction.Delegated, null, delegation.Remark, [delegation.DelegateUserId], context.CancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// 核对一段代理能不能保存
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">委托人</param>
    /// <param name="exceptId">正在修改的那条，查重叠时不跟自己比；新建时为空</param>
    /// <param name="draft">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一条不满足就返回哪一条的错误</returns>
    private async Task<Result> ValidateAsync(string side, Guid userId, Guid? exceptId, WorkflowDelegationDraft draft, CancellationToken cancellationToken)
    {
        // 时段要成立、还没过去，也不能交给自己
        if (draft.EndsAt <= draft.StartsAt)
        {
            return Error.Validation(WorkflowErrors.DelegationPeriodInvalid, WorkflowMessages.DelegationPeriodInvalid);
        }

        if (draft.EndsAt <= clock.GetUtcNow())
        {
            return Error.Validation(WorkflowErrors.DelegationEnded, WorkflowMessages.DelegationEnded);
        }

        if (draft.DelegateUserId == userId)
        {
            return Error.Validation(WorkflowErrors.DelegationToSelf, WorkflowMessages.DelegationToSelf);
        }

        // 代理人要是这一侧的在用账号，不然到时候也转不过去
        var assignable = await WorkflowOwnTasks.RequireAssignableAsync(users, side, [draft.DelegateUserId], cancellationToken).ConfigureAwait(false);
        if (assignable.IsFailure)
        {
            return assignable;
        }

        // 同一个人的时段不能重叠，否则新到的待办不知道该转给谁
        var (startsAt, endsAt) = (draft.StartsAt, draft.EndsAt);
        var overlaps = await rows.Query<SysWorkflowDelegation>(side)
            .Where(d => d.UserId == userId && d.StartsAt < endsAt && d.EndsAt > startsAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return overlaps.Any(d => d.Id != exceptId)
            ? Error.Conflict(WorkflowErrors.DelegationOverlaps, WorkflowMessages.DelegationOverlaps)
            : Result.Success();
    }

    /// <summary>
    /// 把内容写到代理设置上
    /// </summary>
    /// <param name="delegation">代理设置</param>
    /// <param name="draft">内容；备注只有空白时存为空</param>
    private static void Apply(SysWorkflowDelegation delegation, WorkflowDelegationDraft draft)
    {
        delegation.DelegateUserId = draft.DelegateUserId;
        delegation.StartsAt = draft.StartsAt;
        delegation.EndsAt = draft.EndsAt;
        delegation.Remark = string.IsNullOrWhiteSpace(draft.Remark) ? null : draft.Remark.Trim();
    }

    /// <summary>
    /// 记一条待办没能转给代理人
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="taskId">任务</param>
    /// <param name="code">转不了的错误码</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Task {TaskId} stays with its assignee instead of going to the delegate ({Code}).")]
    private static partial void LogNotDelegated(ILogger logger, Guid taskId, string code);
}
