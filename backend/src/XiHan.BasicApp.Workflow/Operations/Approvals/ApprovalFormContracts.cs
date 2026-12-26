// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Workflow.Operations.WorkflowLaunches;

namespace XiHan.BasicApp.Workflow.Operations.Approvals;

/// <summary>
/// 取审批的表单
/// </summary>
/// <param name="Id">实例 ID</param>
/// <param name="TaskId">按哪条待办的节点权限给（空即调用方在这个实例里的第一条待办）</param>
public sealed record GetApprovalFormRequest(Guid Id, Guid? TaskId);

/// <summary>
/// 取审批表单里一个附件的地址
/// </summary>
/// <param name="Id">实例 ID</param>
/// <param name="FileId">附件的文件 ID</param>
/// <param name="TaskId">按哪条待办的节点权限给（空即调用方在这个实例里的第一条待办）</param>
public sealed record PresignApprovalAttachmentRequest(Guid Id, Guid FileId, Guid? TaskId);

/// <summary>
/// 流程表单的一个附件
/// </summary>
/// <param name="FileId">文件 ID</param>
/// <param name="Url">限时地址（原样使用，不能再拼参数）；刚上传、还没随单据提交的为空</param>
/// <param name="ExpiresAt">地址的到期时间（UTC）；没有地址时为空</param>
public sealed record WorkflowFormAttachmentResponse(Guid FileId, string? Url, DateTimeOffset? ExpiresAt);

/// <summary>
/// 审批的表单
/// </summary>
/// <param name="Enabled">表单模块是否开着</param>
/// <param name="Form">实例的单据；流程没有绑定表单时为空</param>
public sealed record WorkflowApprovalFormResponse(bool Enabled, WorkflowApprovalFormDetailResponse? Form);

/// <summary>
/// 单据与调用方的字段权限
/// </summary>
/// <param name="TemplateCode">表单模板编码</param>
/// <param name="TemplateName">表单模板名称</param>
/// <param name="TemplateVersion">模板版本</param>
/// <param name="Schema">表单文档（JSON）</param>
/// <param name="Data">单据数据（JSON 对象文本），已去掉对调用方隐藏的字段</param>
/// <param name="Access">调用方的字段权限</param>
/// <param name="TaskId">按这条待办给的权限；没有待办（只读）时为空</param>
public sealed record WorkflowApprovalFormDetailResponse(
    string TemplateCode,
    string TemplateName,
    int TemplateVersion,
    string Schema,
    string Data,
    WorkflowFormAccessResponse Access,
    Guid? TaskId);
