// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Forms.Domain.Entities;

/// <summary>
/// 表单模板的已发布版本（租户库实体）
/// </summary>
/// <remarks>
/// 发布时由模板的草稿复制而来，只追加不改：流程定义锁定的、单据记下的都是它，模板之后再怎么改都按当时的文档渲染与校验
/// 顶层字段的摘要随版本存一份（<see cref="Fields"/>），设计流程时配字段权限不必再解析文档；模板删除后版本仍在，已有单据照常显示
/// </remarks>
[SugarTable(TableName = "sys_form_template_version", TableDescription = "表单模板的已发布版本（租户库实体）")]
[SugarIndex("ux_sys_form_template_version_tenant_id_template_id_version", nameof(TenantId), OrderByType.Asc, nameof(TemplateId), OrderByType.Asc, nameof(Version), OrderByType.Asc, true)]
public sealed class SysFormTemplateVersion : TenantScopedRecord
{
    /// <summary>
    /// 模板
    /// </summary>
    [SugarColumn(ColumnName = "template_id", IsNullable = false, ColumnDescription = "模板")]
    public Guid TemplateId { get; set; }

    /// <summary>
    /// 版本
    /// </summary>
    [SugarColumn(ColumnName = "version", IsNullable = false, ColumnDescription = "版本")]
    public int Version { get; set; }

    /// <summary>
    /// 表单设计器的文档
    /// </summary>
    [SugarColumn(ColumnName = "form_schema", IsNullable = false, ColumnDescription = "表单设计器的文档")]
    [LongText]
    public string Schema { get; set; } = string.Empty;

    /// <summary>
    /// 顶层字段的摘要（JSON 数组：数据键、种类、标签、是否为列表）
    /// </summary>
    [SugarColumn(ColumnName = "fields", IsNullable = false, ColumnDescription = "顶层字段的摘要（JSON 数组：数据键、种类、标签、是否为列表）")]
    [LongText]
    public string Fields { get; set; } = "[]";
}
