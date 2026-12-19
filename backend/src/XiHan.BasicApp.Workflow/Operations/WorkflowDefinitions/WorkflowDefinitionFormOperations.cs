// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowDefinitions;

/// <summary>
/// 设计器可绑定的表单模板
/// </summary>
/// <remarks>
/// <c>GET /api/workflow-definitions:list-form-templates</c>。当前一侧启用且已发布的表单模板与最新版本的字段，设计器「表单设置」选模板、给节点配字段权限用；
/// 表单模块关掉时 <c>enabled</c> 为假、列表为空
/// </remarks>
/// <param name="forms">流程与表单的衔接</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Permission = WorkflowPermissions.DefinitionsRead)]
public sealed class ListWorkflowFormTemplates(WorkflowForms forms) : IOperation<ListWorkflowFormTemplatesRequest, WorkflowFormTemplatesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-definitions.list-form-templates";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowFormTemplatesResponse>> HandleAsync(ListWorkflowFormTemplatesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 表单模块关着：如实告诉设计器未启用，不报错
        if (!forms.Records().TryGetValue(out var records))
        {
            return new WorkflowFormTemplatesResponse(false, []);
        }

        var listed = await records.ListPublishedAsync(context).ConfigureAwait(false);
        return listed.TryGetValue(out var items) ? new WorkflowFormTemplatesResponse(true, items) : listed.Error!;
    }
}
