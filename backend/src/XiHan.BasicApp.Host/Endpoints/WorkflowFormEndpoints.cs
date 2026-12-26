// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Files;
using XiHan.BasicApp.Workflow;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Operations.Approvals;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;

namespace XiHan.BasicApp.Host.Endpoints;

/// <summary>
/// 流程表单的普通端点
/// </summary>
/// <remarks>
/// <c>POST /api/workflow-forms/attachments</c>：multipart 表单往一个文件字段上传附件（字段 <c>file</c>），只要登录、不要文件的新建权限
/// 发起时带流程名与版本，要能发起它；办理时带待办，要是自己的。字段须在那个节点可写、收这种类型；24 小时内没随单据提交的会被清掉。访问日志按 <c>workflow-forms.upload</c> 记录
/// 只在流程与表单两个模块都开着时映射
/// </remarks>
internal static class WorkflowFormEndpoints
{
    /// <summary>
    /// 映射流程表单端点
    /// </summary>
    /// <param name="endpoints">端点构建器</param>
    /// <returns>同一构建器</returns>
    public static IEndpointRouteBuilder MapWorkflowFormEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/workflow-forms/attachments", UploadAsync)
            .RequireXiHanAuthentication()
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<WorkflowFormAttachmentResponse>()
            .WithName("workflow-forms.upload")
            .WithSummary("Upload one attachment for a file field of a workflow form as multipart form data (field `file`).")
            .WithTags("workflow-launches")
            .AddEndpointFilter(new AuditedEndpointFilter("workflow-forms.upload", audited: true));
        return endpoints;
    }

    /// <summary>
    /// 往流程表单的一个文件字段上传附件
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <param name="uploads">谁能往表单里上传</param>
    /// <param name="options">文件配置</param>
    /// <param name="field">字段的数据键，子表里的从外到内用点连起来</param>
    /// <param name="taskId">正在办理的待办；发起时不带</param>
    /// <param name="name">要发起的流程；办理时不带</param>
    /// <param name="version">取发起表单时的那一版；办理时不带</param>
    /// <returns>附件，不能上传或表单里读不出文件时是对应的错误</returns>
    private static async Task<IResult> UploadAsync(HttpContext http, WorkflowFormUploads uploads, FilesOptions options, string? field = null, Guid? taskId = null, string? name = null, int? version = null)
    {
        var context = FileEndpoints.ContextOf(http);
        // 先看能不能传再读请求体，没资格的不白收一份文件；待办与流程都没带的按找不到流程处理
        var found = taskId is { } task
            ? await uploads.OfTaskAsync(task, context).ConfigureAwait(false)
            : await uploads.OfLaunchAsync(name ?? string.Empty, version ?? 0, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var target))
        {
            return FileEndpoints.Fail(context, found.Error!);
        }

        var read = await FileEndpoints.ReadFormFileAsync(http, options).ConfigureAwait(false);
        if (!read.TryGetValue(out var upload))
        {
            return FileEndpoints.Fail(context, read.Error!);
        }

        var content = upload.File.OpenReadStream();
        await using (content.ConfigureAwait(false))
        {
            var uploaded = await target.Records.UploadAttachmentAsync(target.Schema, target.Access, new FormAttachmentUpload(field ?? string.Empty, content, upload.File.FileName, upload.File.ContentType), context).ConfigureAwait(false);
            return uploaded.TryGetValue(out var file)
                ? Results.Json(new WorkflowFormAttachmentResponse(file.Id, null, null), WorkflowJsonContext.Default.WorkflowFormAttachmentResponse)
                : FileEndpoints.Fail(context, uploaded.Error!);
        }
    }
}
