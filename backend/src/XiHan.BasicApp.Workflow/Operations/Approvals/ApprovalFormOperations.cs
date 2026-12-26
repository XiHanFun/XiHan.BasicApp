// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Operations.WorkflowLaunches;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Operations.Approvals;

/// <summary>
/// 审批的表单
/// </summary>
/// <remarks>
/// <c>GET /api/approvals/{id}:get-form</c>。只要登录，与 <c>approvals.get</c> 同样按参与关系鉴权（其余 <c>WORKFLOW_DENIED_101</c>）
/// 调用方在这个实例里有待办时按那个节点的字段权限给（可写的字段办理时随附加变量提交）；没有待办即全部只读，
/// 发起人隐藏开始节点隐藏的字段，办理过的人隐藏办理过的任一节点隐藏的字段，只凭查看权限的人看全部。对调用方隐藏的字段不出现在数据里
/// </remarks>
/// <param name="approvals">谁能看表单</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class GetApprovalForm(ApprovalForms approvals) : IOperation<GetApprovalFormRequest, WorkflowApprovalFormResponse>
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
        var found = await approvals.FindAsync(request.Id, request.TaskId, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var view))
        {
            return found.Error!;
        }

        // 模块关着，或这个实例没有单据：没有表单可给，不算失败
        if (view.Record is not { } record)
        {
            return new WorkflowApprovalFormResponse(view.Enabled, null);
        }

        return new WorkflowApprovalFormResponse(true, new WorkflowApprovalFormDetailResponse(
            record.TemplateCode,
            record.TemplateName,
            record.TemplateVersion,
            record.Schema,
            view.Access.Visible(record.Data).ToJsonString(),
            WorkflowFormAccessResponse.From(view.Access),
            view.Task is null ? null : WorkflowIds.ToContract(view.Task.Id)));
    }
}

/// <summary>
/// 审批表单里一个附件的地址
/// </summary>
/// <remarks>
/// <c>GET /api/approvals/{id}:presign-attachment?fileId=</c>。只要登录、不要文件权限：能看这张单据、附件所在的字段没有对调用方隐藏即可，判断同 <c>approvals.get-form</c>
/// 地址有时限，每次打开时现取。附件不在单据里或在隐藏的字段里是表单的 <c>FORMS_NOTFOUND_004</c>，这个实例没有单据 <c>WORKFLOW_NOTFOUND_122</c>，表单模块关掉时 <c>WORKFLOW_UNAVAILABLE_121</c>
/// </remarks>
/// <param name="approvals">谁能看表单</param>
/// <param name="forms">流程与表单的衔接</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class PresignApprovalAttachment(ApprovalForms approvals, WorkflowForms forms) : IOperation<PresignApprovalAttachmentRequest, WorkflowFormAttachmentResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "approvals.presign-attachment";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowFormAttachmentResponse>> HandleAsync(PresignApprovalAttachmentRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先看调用方能不能看这张单据，再说附件在不在
        var found = await approvals.FindAsync(request.Id, request.TaskId, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var view))
        {
            return found.Error!;
        }

        var opened = forms.Records();
        if (!opened.TryGetValue(out var records))
        {
            return opened.Error!;
        }

        if (view.Record is not { } record)
        {
            return Error.NotFound(WorkflowErrors.FormRecordMissing, WorkflowMessages.FormRecordMissing);
        }

        var signed = await records.SignAttachmentAsync(record, view.Access, request.FileId, context).ConfigureAwait(false);
        return signed.TryGetValue(out var link) ? new WorkflowFormAttachmentResponse(request.FileId, link.Url, link.ExpiresAt) : signed.Error!;
    }
}
