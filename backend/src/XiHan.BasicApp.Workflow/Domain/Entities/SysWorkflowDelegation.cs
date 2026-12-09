// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Workflow.Domain.Entities;

/// <summary>
/// 审批代理（租户库实体）
/// </summary>
/// <remarks>
/// 委托人在一段时间里不方便办理时设一个代理人：这段时间里新到委托人名下的待办自动转给代理人，审批记录里记一条代理（委托人与代理人都留着）
/// 只管新到的待办，已经在委托人名下的不动；代理人自己再设了代理也不往下传。同一个人的几段代理时间不能重叠，到点即失效，不必手工关
/// 租户库实体，平台一侧租户为 <c>platform</c>；每人只看得到、改得了自己的，删除即软删
/// </remarks>
[SugarTable(TableName = "sys_workflow_delegation", TableDescription = "审批代理（租户库实体）")]
[SugarIndex("ix_sys_workflow_delegation_tenant_id_user_id_starts_at", nameof(TenantId), OrderByType.Asc, nameof(UserId), OrderByType.Asc, nameof(StartsAt), OrderByType.Asc)]
public sealed class SysWorkflowDelegation : TenantScopedAuditedEntity
{
    /// <summary>
    /// 委托人
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false, ColumnDescription = "委托人")]
    public Guid UserId { get; set; }

    /// <summary>
    /// 代理人
    /// </summary>
    [SugarColumn(ColumnName = "delegate_user_id", IsNullable = false, ColumnDescription = "代理人")]
    public Guid DelegateUserId { get; set; }

    /// <summary>
    /// 开始时间
    /// </summary>
    [SugarColumn(ColumnName = "starts_at", IsNullable = false, ColumnDescription = "开始时间")]
    public DateTimeOffset StartsAt { get; set; }

    /// <summary>
    /// 结束时间（不含）
    /// </summary>
    [SugarColumn(ColumnName = "ends_at", IsNullable = false, ColumnDescription = "结束时间（不含）")]
    public DateTimeOffset EndsAt { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}
