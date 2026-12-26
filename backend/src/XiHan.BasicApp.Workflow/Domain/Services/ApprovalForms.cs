// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Forms;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Tasks;
using InstanceLookup = XiHan.BasicApp.Workflow.Operations.WorkflowInstances.WorkflowInstances;

namespace XiHan.BasicApp.Workflow.Domain.Services;

/// <summary>
/// 调用方看到的审批表单
/// </summary>
/// <param name="Enabled">表单模块是否开着</param>
/// <param name="Record">单据；模块关着或这个实例没有单据时为空</param>
/// <param name="Access">调用方的字段权限；没有单据时为全部只读</param>
/// <param name="Task">依据的待办；调用方在这个实例里没有待办时为空</param>
public sealed record ApprovalFormView(bool Enabled, FormRecordInfo? Record, FormAccess Access, UserTask? Task);

/// <summary>
/// 审批里谁能看表单、能看哪些字段（作用域）
/// </summary>
/// <remarks>
/// 看表单与打开表单里的附件共用这一份判断，两处不会给出不同的结果
/// 调用方在这个实例里有待办时按那个节点的字段权限给；没有待办即全部只读，发起人隐藏开始节点隐藏的字段，
/// 办理过的人隐藏办理过的任一节点隐藏的字段，只凭查看权限的人看全部
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="lookup">人名与定义</param>
/// <param name="forms">流程与表单的衔接</param>
/// <param name="permissions">权限判定</param>
public sealed class ApprovalForms(IWorkflowEngine engine, IWorkflowTaskService tasks, WorkflowTaskRecords records, WorkflowLookup lookup, WorkflowForms forms, IPermissionChecker permissions)
{
    /// <summary>
    /// 取调用方看到的审批表单
    /// </summary>
    /// <param name="instanceId">流程实例</param>
    /// <param name="taskId">按哪条待办给字段权限；为空取调用方自己的第一条</param>
    /// <param name="context">调用上下文</param>
    /// <returns>表单；没参与过又没有查看权限的 <c>WORKFLOW_DENIED_101</c></returns>
    public async Task<Result<ApprovalFormView>> FindAsync(Guid instanceId, Guid? taskId, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        var found = await InstanceLookup.FindAsync(engine, instanceId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var instance))
        {
            return found.Error!;
        }

        var waiting = await PendingTasks.OfInstanceAsync(tasks, instance.Id, context.CancellationToken).ConfigureAwait(false);
        if (!waiting.TryGetValue(out var pending))
        {
            return waiting.Error!;
        }

        var history = await records.OfInstanceAsync(caller.Side, instanceId, context.CancellationToken).ConfigureAwait(false);
        // 与审批详情同一套参与关系：发起人、有待办的人、审批记录里有名字的人（含被抄送的）
        var me = caller.EngineUser;
        var starter = me is not null && string.Equals(instance.StarterId, me, StringComparison.Ordinal);
        List<UserTask> mine = me is null ? [] : pending.Where(t => string.Equals(t.AssigneeId, me, StringComparison.Ordinal)).ToList();
        var handled = history.Where(r => r.UserId == caller.UserId).Select(static r => r.NodeId).Distinct(StringComparer.Ordinal).ToList();
        // 三样都不沾边的，要有查看流程实例的权限
        if (!starter && mine.Count == 0 && handled.Count == 0)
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

        // 表单模块关着：如实说未启用，不报错
        if (!forms.Records().TryGetValue(out var formRecords))
        {
            return new ApprovalFormView(false, null, FormAccess.ReadOnly, null);
        }

        var recorded = await formRecords.FindRecordAsync(instanceId, context).ConfigureAwait(false);
        if (!recorded.TryGetValue(out var maybeRecord))
        {
            return recorded.Error!;
        }

        // 这个实例没有单据，例如流程没绑定表单
        if (!maybeRecord.TryGetValue(out var record))
        {
            return new ApprovalFormView(true, null, FormAccess.ReadOnly, null);
        }

        var definitionFound = await lookup.DefinitionAsync(instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!definitionFound.TryGetValue(out var definition))
        {
            return definitionFound.Error!;
        }

        // 指定了待办就按那一条所在的节点给字段权限，没指定取自己的第一条
        var task = taskId is { } given
            ? mine.FirstOrDefault(t => string.Equals(t.Id, WorkflowIds.ToEngine(given), StringComparison.Ordinal))
            : mine.FirstOrDefault();
        var access = AccessOf(definition, task, starter, handled);
        return access.TryGetValue(out var fields) ? new ApprovalFormView(true, record, fields, task) : access.Error!;
    }

    /// <summary>
    /// 调用方的字段权限
    /// </summary>
    /// <param name="definition">实例所用的定义，可能已不存在</param>
    /// <param name="task">调用方的待办，没有时为空</param>
    /// <param name="starter">调用方是不是发起人</param>
    /// <param name="handled">调用方办理过的节点</param>
    /// <returns>字段权限；节点上的写法不对时失败</returns>
    private static Result<FormAccess> AccessOf(Maybe<WorkflowDefinition> definition, UserTask? task, bool starter, IReadOnlyList<string> handled)
    {
        // 定义已不存在，没有字段权限可依据，全部只读
        if (!definition.TryGetValue(out var used))
        {
            return FormAccess.ReadOnly;
        }

        // 有待办：按待办所在节点的权限，可写的字段能填
        if (task is not null)
        {
            return WorkflowFormDocument.AccessAt(used, task.NodeId);
        }

        // 没有待办：全部只读，再藏住当时就看不见的字段。发起人依据开始节点，其余的人依据自己办理过的节点
        IEnumerable<WorkflowNode> seen = starter
            ? WorkflowFormDocument.StartNode(used) is { } start ? [start] : []
            : handled.Select(id => used.FindNode(id)).Where(static n => n.HasValue).Select(static n => n.ValueOrThrow());
        var hidden = new Dictionary<string, FormFieldAccess>(StringComparer.Ordinal);
        foreach (var node in seen)
        {
            var access = WorkflowFormDocument.AccessOf(node);
            if (!access.TryGetValue(out var fields))
            {
                return access.Error!;
            }

            foreach (var (key, value) in fields.Fields.Where(static f => f.Value == FormFieldAccess.Hidden))
            {
                hidden[key] = value;
            }
        }

        return new FormAccess(FormFieldAccess.Read, hidden);
    }
}
