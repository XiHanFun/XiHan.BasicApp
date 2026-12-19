// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Operations.WorkflowLaunches;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Tasks;
using InstanceLookup = XiHan.BasicApp.Workflow.Operations.WorkflowInstances.WorkflowInstances;

namespace XiHan.BasicApp.Workflow.Operations.Approvals;

/// <summary>
/// 审批的表单
/// </summary>
/// <remarks>
/// <c>GET /api/approvals/{id}:get-form</c>。只要登录，与 <c>approvals.get</c> 同样按参与关系鉴权（其余 <c>WORKFLOW_DENIED_101</c>）
/// 调用方在这个实例里有待办时按那个节点的字段权限给（可写的字段办理时随附加变量提交）；没有待办即全部只读，
/// 发起人隐藏开始节点隐藏的字段，办理过的人隐藏办理过的任一节点隐藏的字段，只凭查看权限的人看全部。对调用方隐藏的字段不出现在数据里
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="tasks">任务服务</param>
/// <param name="records">审批记录</param>
/// <param name="lookup">人名与定义</param>
/// <param name="forms">流程与表单的衔接</param>
/// <param name="permissions">权限判定</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class GetApprovalForm(IWorkflowEngine engine, IWorkflowTaskService tasks, WorkflowTaskRecords records, WorkflowLookup lookup, WorkflowForms forms, IPermissionChecker permissions) : IOperation<GetApprovalFormRequest, WorkflowApprovalFormResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.get-form";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowApprovalFormResponse>> HandleAsync(GetApprovalFormRequest request, InvocationContext context)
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

        // 表单模块关着：如实告诉前端未启用，不报错
        if (!forms.Records().TryGetValue(out var formRecords))
        {
            return new WorkflowApprovalFormResponse(false, null);
        }

        var recorded = await formRecords.FindRecordAsync(request.Id, context).ConfigureAwait(false);
        if (!recorded.TryGetValue(out var maybeRecord))
        {
            return recorded.Error!;
        }

        // 这个实例没有单据，例如流程没绑定表单
        if (!maybeRecord.TryGetValue(out var record))
        {
            return new WorkflowApprovalFormResponse(true, null);
        }

        var definitionFound = await lookup.DefinitionAsync(instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!definitionFound.TryGetValue(out var definition))
        {
            return definitionFound.Error!;
        }

        // 指定了待办就按那一条所在的节点给字段权限，没指定取自己的第一条
        var task = request.TaskId is { } taskId
            ? mine.FirstOrDefault(t => string.Equals(t.Id, WorkflowIds.ToEngine(taskId), StringComparison.Ordinal))
            : mine.FirstOrDefault();
        var access = AccessOf(definition, task, starter, handled);
        if (!access.TryGetValue(out var fields))
        {
            return access.Error!;
        }

        return new WorkflowApprovalFormResponse(true, new WorkflowApprovalFormDetailResponse(
            record.TemplateCode,
            record.TemplateName,
            record.TemplateVersion,
            record.Schema,
            fields.Visible(record.Data).ToJsonString(),
            WorkflowFormAccessResponse.From(fields),
            task is null ? null : WorkflowIds.ToContract(task.Id)));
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
            return used.FindNode(task.NodeId).TryGetValue(out var node) ? WorkflowFormDocument.AccessOf(node) : FormAccess.ReadOnly;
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
