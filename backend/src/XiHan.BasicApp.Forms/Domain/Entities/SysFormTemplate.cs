// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Forms.Domain.Entities;

/// <summary>
/// 表单模板（租户库实体）
/// </summary>
/// <remarks>
/// 模板是各侧自己的数据：落租户库，平台一侧的模板租户为 <c>platform</c>，两侧互不可见；流程定义与单据也在同一侧
/// 编辑的是草稿（<see cref="DraftSchema"/>），发布时复制成不可改的版本（<see cref="SysFormTemplateVersion"/>）：流程按「编码 + 版本」引用，单据记下所用的版本，改模板不影响进行中的流程与已有的单据
/// 编码在所属一侧唯一、创建后不可改，部分唯一索引让删掉后同编码可以重建；只有停用的模板能删（软删除），版本与单据都保留
/// 停用的模板取不到已发布版本：新流程不能绑、已绑的流程不能发起，已有单据照常显示；并发戳参与草稿修改与发布的乐观并发
/// </remarks>
[SugarTable(TableName = "sys_form_template", TableDescription = "表单模板（租户库实体）")]
[EntityIndex(nameof(TenantId), nameof(TemplateCode), IsUnique = true, Name = "ux_sys_form_template_tenant_id_template_code")]
public sealed class SysFormTemplate : TenantScopedAuditedEntity
{
    /// <summary>
    /// 模板编码
    /// </summary>
    /// <remarks>
    /// 字母或数字开头，只含字母、数字、<c>.</c>、<c>_</c>、<c>-</c>，不超过 100 个字符；所属一侧内唯一，创建后不可改
    /// </remarks>
    [SugarColumn(ColumnName = "template_code", Length = 512, IsNullable = false, ColumnDescription = "模板编码")]
    public string TemplateCode { get; set; } = string.Empty;

    /// <summary>
    /// 模板名称
    /// </summary>
    [SugarColumn(ColumnName = "template_name", Length = 512, IsNullable = false, ColumnDescription = "模板名称")]
    public string TemplateName { get; set; } = string.Empty;

    /// <summary>
    /// 分类
    /// </summary>
    [SugarColumn(ColumnName = "category", Length = 512, IsNullable = true, ColumnDescription = "分类")]
    public string? Category { get; set; }

    /// <summary>
    /// 说明
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 512, IsNullable = true, ColumnDescription = "说明")]
    public string? Description { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public FormTemplateStatus Status { get; set; } = FormTemplateStatus.Active;

    /// <summary>
    /// 草稿：表单设计器的文档
    /// </summary>
    /// <remarks>
    /// 大文本；保存时只做最小结构校验，发布时复制成新版本
    /// </remarks>
    [SugarColumn(ColumnName = "draft_schema", IsNullable = false, ColumnDescription = "草稿：表单设计器的文档")]
    [LongText]
    public string DraftSchema { get; set; } = string.Empty;

    /// <summary>
    /// 最新的已发布版本
    /// </summary>
    /// <remarks>
    /// 从 1 起，每次发布加一；0 即从没发布过
    /// </remarks>
    [SugarColumn(ColumnName = "published_version", IsNullable = false, ColumnDescription = "最新的已发布版本")]
    public int PublishedVersion { get; set; }

    /// <summary>
    /// 排序号
    /// </summary>
    [SugarColumn(ColumnName = "order", IsNullable = false, ColumnDescription = "排序号")]
    public int Order { get; set; }
}

/// <summary>
/// 表单模板的启停状态
/// </summary>
/// <remarks>
/// 停用的模板取不到已发布版本，只有停用的模板能删除
/// </remarks>
public enum FormTemplateStatus
{
    /// <summary>
    /// 启用
    /// </summary>
    Active = 0,

    /// <summary>
    /// 停用
    /// </summary>
    Disabled = 1,
}
