// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Forms.Domain.Entities;

/// <summary>
/// 单据（租户库实体）
/// </summary>
/// <remarks>
/// 按表单发起流程时建、与发起同一个事务：一个流程实例一张单据（部分唯一索引），流程的状态与结论在引擎里，这里只存表单数据
/// 数据是整份的 JSON（大文本），流程变量里同样有一份供条件与受理人表达式用；办理人改了可写字段时两边在同一个事务里一起写
/// 记下所用的模板版本与模板编码、名称的快照：模板改了、停用或删了，单据仍按当时的版本渲染与校验
/// </remarks>
[SugarTable(TableName = "sys_form_record", TableDescription = "单据（租户库实体）")]
[EntityIndex(nameof(TenantId), nameof(WorkflowInstanceId), IsUnique = true, Name = "ux_sys_form_record_tenant_id_workflow_instance_id")]
[SugarIndex("ix_sys_form_record_tenant_id_template_id", nameof(TenantId), OrderByType.Asc, nameof(TemplateId), OrderByType.Asc, nameof(CreatedAt), OrderByType.Desc)]
public sealed class SysFormRecord : TenantScopedAuditedEntity
{
    /// <summary>
    /// 模板
    /// </summary>
    [SugarColumn(ColumnName = "template_id", IsNullable = false, ColumnDescription = "模板")]
    public Guid TemplateId { get; set; }

    /// <summary>
    /// 模板编码（快照）
    /// </summary>
    [SugarColumn(ColumnName = "template_code", Length = 512, IsNullable = false, ColumnDescription = "模板编码（快照）")]
    public string TemplateCode { get; set; } = string.Empty;

    /// <summary>
    /// 模板名称（快照）
    /// </summary>
    [SugarColumn(ColumnName = "template_name", Length = 512, IsNullable = false, ColumnDescription = "模板名称（快照）")]
    public string TemplateName { get; set; } = string.Empty;

    /// <summary>
    /// 所用的模板版本
    /// </summary>
    [SugarColumn(ColumnName = "template_version", IsNullable = false, ColumnDescription = "所用的模板版本")]
    public int TemplateVersion { get; set; }

    /// <summary>
    /// 标题
    /// </summary>
    [SugarColumn(ColumnName = "title", Length = 512, IsNullable = false, ColumnDescription = "标题")]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 表单数据（JSON 对象）
    /// </summary>
    [SugarColumn(ColumnName = "form_data", IsNullable = false, ColumnDescription = "表单数据（JSON 对象）")]
    [LongText]
    public string Data { get; set; } = "{}";

    /// <summary>
    /// 流程实例
    /// </summary>
    [SugarColumn(ColumnName = "workflow_instance_id", IsNullable = false, ColumnDescription = "流程实例")]
    public Guid WorkflowInstanceId { get; set; }

    /// <summary>
    /// 流程定义名
    /// </summary>
    [SugarColumn(ColumnName = "workflow_definition_name", Length = 512, IsNullable = false, ColumnDescription = "流程定义名")]
    public string WorkflowDefinitionName { get; set; } = string.Empty;

    /// <summary>
    /// 提交人
    /// </summary>
    [SugarColumn(ColumnName = "submitter_id", IsNullable = false, ColumnDescription = "提交人")]
    public Guid SubmitterId { get; set; }
}
