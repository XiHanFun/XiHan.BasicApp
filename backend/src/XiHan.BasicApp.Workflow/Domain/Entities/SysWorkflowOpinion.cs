// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Workflow.Domain.Entities;

/// <summary>
/// 常用意见（租户库实体）
/// </summary>
/// <remarks>
/// 审批人自己存的几句常用意见，办理时点一下填进意见框。每人至多 50 条、内容不重复，按排序值、再按创建时间排
/// 租户库实体，平台一侧租户为 <c>platform</c>；每人只看得到、改得了自己的，删除即软删
/// </remarks>
[SugarTable(TableName = "sys_workflow_opinion", TableDescription = "常用意见（租户库实体）")]
[SugarIndex("ix_sys_workflow_opinion_tenant_id_user_id_sort", nameof(TenantId), OrderByType.Asc, nameof(UserId), OrderByType.Asc, nameof(Sort), OrderByType.Asc)]
public sealed class SysWorkflowOpinion : TenantScopedAuditedEntity
{
    /// <summary>
    /// 所属用户
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false, ColumnDescription = "所属用户")]
    public Guid UserId { get; set; }

    /// <summary>
    /// 意见内容
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 500, IsNullable = false, ColumnDescription = "意见内容")]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// 排序值（小的在前）
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false, ColumnDescription = "排序值（小的在前）")]
    public int Sort { get; set; }
}
