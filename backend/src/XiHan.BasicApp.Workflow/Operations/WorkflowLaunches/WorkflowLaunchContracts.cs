// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Forms;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowLaunches;

/// <summary>
/// 列出调用方可发起的流程
/// </summary>
public sealed record ListWorkflowLaunchesRequest;

/// <summary>
/// 发起中心
/// </summary>
/// <param name="Enabled">表单模块是否开着（关掉时没有可发起的流程）</param>
/// <param name="Items">调用方可发起的流程，按分类、标题排</param>
public sealed record WorkflowLaunchesResponse(bool Enabled, IReadOnlyList<WorkflowLaunchResponse> Items);

/// <summary>
/// 一个可发起的流程
/// </summary>
/// <param name="Name">定义名</param>
/// <param name="Version">最新的已发布版本</param>
/// <param name="Title">显示名（没写即定义名）</param>
/// <param name="Description">说明</param>
/// <param name="Category">分类</param>
/// <param name="TemplateCode">表单模板编码</param>
/// <param name="TemplateName">表单模板名称</param>
public sealed record WorkflowLaunchResponse(string Name, int Version, string Title, string? Description, string? Category, string TemplateCode, string TemplateName);

/// <summary>
/// 取发起表单
/// </summary>
/// <param name="Name">定义名</param>
public sealed record GetWorkflowLaunchFormRequest(
    [property: Required, StringLength(128, MinimumLength = 1), RegularExpression("^[a-z0-9][a-z0-9._-]{0,127}$")] string Name);

/// <summary>
/// 发起表单
/// </summary>
/// <param name="Name">定义名</param>
/// <param name="Version">定义版本（发起时原样带回）</param>
/// <param name="Title">显示名</param>
/// <param name="Description">说明</param>
/// <param name="Category">分类</param>
/// <param name="TemplateCode">表单模板编码</param>
/// <param name="TemplateName">表单模板名称</param>
/// <param name="TemplateVersion">绑定的模板版本</param>
/// <param name="Schema">表单文档（JSON）</param>
/// <param name="Access">开始节点的字段权限</param>
public sealed record WorkflowLaunchFormResponse(
    string Name,
    int Version,
    string Title,
    string? Description,
    string? Category,
    string TemplateCode,
    string TemplateName,
    int TemplateVersion,
    string Schema,
    WorkflowFormAccessResponse Access);

/// <summary>
/// 字段权限
/// </summary>
/// <param name="Default">没列出的字段的权限</param>
/// <param name="Fields">字段键到权限</param>
public sealed record WorkflowFormAccessResponse(FormFieldAccess Default, IReadOnlyDictionary<string, FormFieldAccess> Fields)
{
    /// <summary>
    /// 由字段权限换算
    /// </summary>
    /// <param name="access">字段权限</param>
    /// <returns>响应</returns>
    public static WorkflowFormAccessResponse From(FormAccess access)
    {
        ArgumentNullException.ThrowIfNull(access);
        return new(access.Default, access.Fields);
    }
}

/// <summary>
/// 填表发起
/// </summary>
/// <param name="Name">定义名</param>
/// <param name="Version">定义版本（取发起表单时给的；其间这个版本停用了即不可发起）</param>
/// <param name="DisplayName">实例标题，空即取定义的显示名</param>
/// <param name="Data">表单数据（JSON 对象文本），空即全用缺省值</param>
public sealed record StartWorkflowLaunchRequest(
    [property: Required, StringLength(128, MinimumLength = 1), RegularExpression("^[a-z0-9][a-z0-9._-]{0,127}$")] string Name,
    [property: Range(1, int.MaxValue)] int Version,
    [property: StringLength(256)] string? DisplayName,
    [property: StringLength(1_000_000)] string? Data);
