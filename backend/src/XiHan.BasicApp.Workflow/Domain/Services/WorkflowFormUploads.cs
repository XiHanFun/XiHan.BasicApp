// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Workflow.Operations.WorkflowLaunches;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Definitions;

namespace XiHan.BasicApp.Workflow.Domain.Services;

/// <summary>
/// 调用方正在填的一张表单
/// </summary>
/// <param name="Records">表单与单据</param>
/// <param name="Schema">模板版本的文档</param>
/// <param name="Access">调用方的字段权限</param>
public sealed record WorkflowFormTarget(IFormRecords Records, string Schema, FormAccess Access);

/// <summary>
/// 谁能往流程表单里上传附件（作用域）
/// </summary>
/// <remarks>
/// 只要登录、不要文件权限：发起时要能发起这个流程，办理时要是自己的待办；哪些字段可写由节点的字段权限决定，由表单模块核对
/// </remarks>
/// <param name="catalog">定义目录</param>
/// <param name="forms">流程与表单的衔接</param>
/// <param name="business">审批业务登记表</param>
/// <param name="ownTasks">调用方的待办</param>
/// <param name="lookup">人名与定义</param>
public sealed class WorkflowFormUploads(IWorkflowDefinitionCatalog catalog, WorkflowForms forms, WorkflowBusinessRegistry business, WorkflowOwnTasks ownTasks, WorkflowLookup lookup)
{
    /// <summary>
    /// 发起时填的表单
    /// </summary>
    /// <param name="name">流程名</param>
    /// <param name="version">取发起表单时的那一版</param>
    /// <param name="context">调用上下文</param>
    /// <returns>表单；不能发起时的错误同 <c>workflow-launches.get-form</c></returns>
    public async Task<Result<WorkflowFormTarget>> OfLaunchAsync(string name, int version, InvocationContext context)
    {
        var found = await WorkflowLaunches.FindAsync(catalog, forms, business, name, version, context).ConfigureAwait(false);
        return found.TryGetValue(out var launch) ? new WorkflowFormTarget(launch.Records, launch.Form.Schema, launch.Access) : found.Error!;
    }

    /// <summary>
    /// 办理时填的表单
    /// </summary>
    /// <param name="taskId">调用方的待办</param>
    /// <param name="context">调用上下文</param>
    /// <returns>表单；不是自己的待办 <c>WORKFLOW_NOTFOUND_103</c>，这个实例没有单据 <c>WORKFLOW_NOTFOUND_122</c></returns>
    public async Task<Result<WorkflowFormTarget>> OfTaskAsync(Guid taskId, InvocationContext context)
    {
        var owned = await ownTasks.FindAsync(taskId, context).ConfigureAwait(false);
        if (!owned.TryGetValue(out var task))
        {
            return owned.Error!;
        }

        var opened = forms.Records();
        if (!opened.TryGetValue(out var records))
        {
            return opened.Error!;
        }

        var recorded = await records.FindRecordAsync(task.Snapshot.InstanceId, context).ConfigureAwait(false);
        if (!recorded.TryGetValue(out var maybeRecord))
        {
            return recorded.Error!;
        }

        if (!maybeRecord.TryGetValue(out var record))
        {
            return Error.NotFound(WorkflowErrors.FormRecordMissing, WorkflowMessages.FormRecordMissing);
        }

        var found = await lookup.DefinitionAsync(task.Instance.DefinitionId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var definition))
        {
            return found.Error!;
        }

        // 与办理时收数据的权限相同；定义已不存在时没有权限可依据，全部只读
        var access = definition.TryGetValue(out var used) ? WorkflowFormDocument.AccessAt(used, task.Snapshot.NodeId) : FormAccess.ReadOnly;
        return access.TryGetValue(out var fields) ? new WorkflowFormTarget(records, record.Schema, fields) : access.Error!;
    }
}
