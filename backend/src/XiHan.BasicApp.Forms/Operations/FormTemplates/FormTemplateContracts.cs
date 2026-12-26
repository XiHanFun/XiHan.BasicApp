// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Forms.Domain.Entities;
using XiHan.BasicApp.Forms.Domain.Services;

namespace XiHan.BasicApp.Forms.Operations.FormTemplates;

/// <summary>
/// 表单模板的列表项
/// </summary>
/// <remarks>
/// 不带草稿文档
/// </remarks>
/// <param name="Id">主键</param>
/// <param name="TemplateCode">模板编码</param>
/// <param name="TemplateName">模板名称</param>
/// <param name="Category">分类</param>
/// <param name="Description">说明</param>
/// <param name="Status">状态</param>
/// <param name="PublishedVersion">最新的已发布版本，0 即从没发布过</param>
/// <param name="Order">排序号</param>
/// <param name="ConcurrencyStamp">并发戳：修改、发布与启停时原样交回</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
/// <param name="ModifiedAt">修改时间（UTC）</param>
public sealed record FormTemplateResponse(
    Guid Id,
    string TemplateCode,
    string TemplateName,
    string? Category,
    string? Description,
    FormTemplateStatus Status,
    int PublishedVersion,
    int Order,
    string ConcurrencyStamp,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="template">模板</param>
    public static FormTemplateResponse From(SysFormTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return new FormTemplateResponse(template.Id, template.TemplateCode, template.TemplateName, template.Category, template.Description, template.Status, template.PublishedVersion, template.Order, template.ConcurrencyStamp, template.CreatedAt, template.ModifiedAt);
    }
}

/// <summary>
/// 表单模板的详情
/// </summary>
/// <param name="Id">主键</param>
/// <param name="TemplateCode">模板编码</param>
/// <param name="TemplateName">模板名称</param>
/// <param name="Category">分类</param>
/// <param name="Description">说明</param>
/// <param name="Status">状态</param>
/// <param name="DraftSchema">草稿：表单设计器的文档</param>
/// <param name="PublishedVersion">最新的已发布版本，0 即从没发布过</param>
/// <param name="Order">排序号</param>
/// <param name="ConcurrencyStamp">并发戳：修改、发布与启停时原样交回</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
/// <param name="ModifiedAt">修改时间（UTC）</param>
public sealed record FormTemplateDetailResponse(
    Guid Id,
    string TemplateCode,
    string TemplateName,
    string? Category,
    string? Description,
    FormTemplateStatus Status,
    string DraftSchema,
    int PublishedVersion,
    int Order,
    string ConcurrencyStamp,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="template">模板</param>
    public static FormTemplateDetailResponse From(SysFormTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return new FormTemplateDetailResponse(template.Id, template.TemplateCode, template.TemplateName, template.Category, template.Description, template.Status, template.DraftSchema, template.PublishedVersion, template.Order, template.ConcurrencyStamp, template.CreatedAt, template.ModifiedAt);
    }
}

/// <summary>
/// 表单模板的一个已发布版本（不带文档）
/// </summary>
/// <param name="Version">版本</param>
/// <param name="FieldCount">顶层字段数</param>
/// <param name="CreatedBy">发布人（主体 ID）</param>
/// <param name="CreatedAt">发布时间（UTC）</param>
public sealed record FormTemplateVersionResponse(int Version, int FieldCount, string? CreatedBy, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="version">版本</param>
    public static FormTemplateVersionResponse From(SysFormTemplateVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return new FormTemplateVersionResponse(version.Version, FormTemplateService.FieldsOf(version).Count, version.CreatedBy, version.CreatedAt);
    }
}

/// <summary>
/// 表单模板的版本列表
/// </summary>
/// <param name="Items">按版本降序</param>
public sealed record FormTemplateVersionsResponse(IReadOnlyList<FormTemplateVersionResponse> Items);

/// <summary>
/// 字段能用的选项来源
/// </summary>
/// <param name="Items">来源，按登记的先后</param>
public sealed record FormOptionSourcesResponse(IReadOnlyList<FormOptionSourceInfo> Items);

/// <summary>
/// 列选项来源的请求
/// </summary>
public sealed record ListFormOptionSourcesRequest;

/// <summary>
/// 表单模板的一个已发布版本
/// </summary>
/// <param name="TemplateId">模板 ID</param>
/// <param name="TemplateCode">模板编码</param>
/// <param name="TemplateName">模板名称</param>
/// <param name="Version">版本</param>
/// <param name="Schema">表单设计器的文档</param>
/// <param name="Fields">顶层的数据字段</param>
/// <param name="CreatedBy">发布人（主体 ID）</param>
/// <param name="CreatedAt">发布时间（UTC）</param>
public sealed record FormTemplateVersionDetailResponse(
    Guid TemplateId,
    string TemplateCode,
    string TemplateName,
    int Version,
    string Schema,
    IReadOnlyList<FormFieldInfo> Fields,
    string? CreatedBy,
    DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="template">模板</param>
    /// <param name="version">版本</param>
    public static FormTemplateVersionDetailResponse From(SysFormTemplate template, SysFormTemplateVersion version)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(version);
        return new FormTemplateVersionDetailResponse(template.Id, template.TemplateCode, template.TemplateName, version.Version, version.Schema, FormTemplateService.FieldsOf(version), version.CreatedBy, version.CreatedAt);
    }
}

/// <summary>
/// 按 ID 取表单模板的请求
/// </summary>
/// <param name="Id">模板 ID</param>
public sealed record FormTemplateIdRequest(Guid Id);

/// <summary>
/// <c>form-templates.get-version</c> 的请求
/// </summary>
/// <param name="Id">模板 ID</param>
/// <param name="Version">版本</param>
public sealed record GetFormTemplateVersionRequest(Guid Id, [Range(1, int.MaxValue)] int Version);

/// <summary>
/// <c>form-templates.create</c> 的请求
/// </summary>
/// <remarks>
/// 写在调用方这一侧；不给文档即空白表单
/// </remarks>
/// <param name="TemplateCode">模板编码（本侧唯一、创建后不可改）</param>
/// <param name="TemplateName">模板名称</param>
/// <param name="Category">分类</param>
/// <param name="Description">说明</param>
/// <param name="DraftSchema">草稿：表单设计器的文档</param>
/// <param name="Order">排序号</param>
public sealed record CreateFormTemplateRequest(
    [Required, StringLength(100, MinimumLength = 1), RegularExpression(FormTemplateService.CodePattern)] string TemplateCode,
    [Required, StringLength(100, MinimumLength = 1)] string TemplateName,
    [StringLength(100)] string? Category = null,
    [StringLength(500)] string? Description = null,
    [StringLength(FormSchema.MaxLength)] string? DraftSchema = null,
    [Range(0, int.MaxValue)] int Order = 0);

/// <summary>
/// <c>form-templates.update</c> 的请求
/// </summary>
/// <remarks>
/// 改的是草稿与元数据，已发布的版本不变；编码不可改
/// </remarks>
/// <param name="Id">模板 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
/// <param name="TemplateName">模板名称</param>
/// <param name="DraftSchema">草稿：表单设计器的文档</param>
/// <param name="Category">分类</param>
/// <param name="Description">说明</param>
/// <param name="Order">排序号</param>
public sealed record UpdateFormTemplateRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp,
    [Required, StringLength(100, MinimumLength = 1)] string TemplateName,
    [Required, StringLength(FormSchema.MaxLength, MinimumLength = 1)] string DraftSchema,
    [StringLength(100)] string? Category = null,
    [StringLength(500)] string? Description = null,
    [Range(0, int.MaxValue)] int Order = 0);

/// <summary>
/// <c>form-templates.publish</c> 的请求
/// </summary>
/// <param name="Id">模板 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
public sealed record PublishFormTemplateRequest(Guid Id, [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp);

/// <summary>
/// <c>form-templates.set-status</c> 的请求
/// </summary>
/// <param name="Id">模板 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
/// <param name="Status">目标状态</param>
public sealed record SetFormTemplateStatusRequest(Guid Id, [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp, FormTemplateStatus Status);

/// <summary>
/// <c>form-templates.delete</c> 的请求：集合入参
/// </summary>
/// <param name="Ids">模板 ID，1 到 100 个</param>
public sealed record FormTemplateIdsRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);
