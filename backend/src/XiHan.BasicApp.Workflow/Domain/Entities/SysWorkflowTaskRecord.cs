// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Workflow.Domain.Entities;

/// <summary>
/// 审批记录（租户库实体）
/// </summary>
/// <remarks>
/// 引擎的表里没有办理、退回、转办、加签、减签、撤销、重新提交、催办、代理、改派、跳转与抄送这些动作的历史，「我已审批」「抄送我的」与审批轨迹都靠这张表；审批详情也按它判定参与关系，办理过或被抄送过的人能看
/// 每个归属用户一行（办理人、催办的发起人、代理的委托人、被改派或跳转作废的受理人，或每个被抄送人各一行）：两个列表直接按本人查，不用解析目标用户串；索引按「本人 + 动作 + 时间倒序」与「实例 + 时间」两种读法建
/// 任务、节点、实例与定义的名字按写入时的快照存（过长截断）：定义改了、实例清理了也照常显示，不必回查引擎
/// 办理、退回、转办、加签、减签、撤销、重新提交、催办的记录写在操作的事务里，与办理同进退；抄送与代理记录由任务创建事件的处理器写，依次审批的每一轮、会签的每个受理人都带着同一串抄送人，所以同一实例同一节点对同一人只记一次
/// 只追加不改，平台一侧的记录租户为 <c>platform</c>；没有删除，也没有清理作业
/// </remarks>
[SugarTable(TableName = "sys_workflow_task_record", TableDescription = "审批记录（租户库实体）")]
[SugarIndex("ix_sys_workflow_task_record_tenant_id_user_id_action", nameof(TenantId), OrderByType.Asc, nameof(UserId), OrderByType.Asc, nameof(Action), OrderByType.Asc, nameof(CreatedAt), OrderByType.Desc)]
[SugarIndex("ix_sys_workflow_task_record_tenant_id_instance_id", nameof(TenantId), OrderByType.Asc, nameof(InstanceId), OrderByType.Asc, nameof(CreatedAt), OrderByType.Asc)]
public sealed class SysWorkflowTaskRecord : TenantScopedRecord
{
    /// <summary>
    /// 流程实例
    /// </summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false, ColumnDescription = "流程实例")]
    public Guid InstanceId { get; set; }

    /// <summary>
    /// 任务（框架的用户任务书签）
    /// </summary>
    [SugarColumn(ColumnName = "task_id", IsNullable = false, ColumnDescription = "任务（框架的用户任务书签）")]
    public Guid TaskId { get; set; }

    /// <summary>
    /// 节点 ID
    /// </summary>
    [SugarColumn(ColumnName = "node_id", Length = 64, IsNullable = false, ColumnDescription = "节点 ID")]
    public string NodeId { get; set; } = string.Empty;

    /// <summary>
    /// 节点显示名的快照
    /// </summary>
    [SugarColumn(ColumnName = "node_name", Length = 200, IsNullable = false, ColumnDescription = "节点显示名的快照")]
    public string NodeName { get; set; } = string.Empty;

    /// <summary>
    /// 流程定义名
    /// </summary>
    [SugarColumn(ColumnName = "definition_name", Length = 128, IsNullable = false, ColumnDescription = "流程定义名")]
    public string DefinitionName { get; set; } = string.Empty;

    /// <summary>
    /// 实例标题的快照
    /// </summary>
    [SugarColumn(ColumnName = "instance_title", Length = 200, IsNullable = false, ColumnDescription = "实例标题的快照")]
    public string InstanceTitle { get; set; } = string.Empty;

    /// <summary>
    /// 任务标题的快照
    /// </summary>
    [SugarColumn(ColumnName = "title", Length = 500, IsNullable = false, ColumnDescription = "任务标题的快照")]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 关联 ID（审批业务的单据 ID）
    /// </summary>
    [SugarColumn(ColumnName = "correlation_id", Length = 128, IsNullable = true, ColumnDescription = "关联 ID（审批业务的单据 ID）")]
    public string? CorrelationId { get; set; }

    /// <summary>
    /// 记录归属的用户：办理人或受理人、催办的发起人、代理的委托人、被抄送人
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false, ColumnDescription = "记录归属的用户：办理人或受理人、催办的发起人、代理的委托人、被抄送人")]
    public Guid UserId { get; set; }

    /// <summary>
    /// 动作
    /// </summary>
    [SugarColumn(ColumnName = "action", IsNullable = false, ColumnDescription = "动作")]
    public WorkflowTaskRecordAction Action { get; set; }

    /// <summary>
    /// 办理的结论（办理与撤销有：撤销记的是撤掉的那一票）
    /// </summary>
    [SugarColumn(ColumnName = "outcome", Length = 64, IsNullable = true, ColumnDescription = "办理的结论（办理与撤销有：撤销记的是撤掉的那一票）")]
    public string? Outcome { get; set; }

    /// <summary>
    /// 意见
    /// </summary>
    [SugarColumn(ColumnName = "comment", Length = 2000, IsNullable = true, ColumnDescription = "意见")]
    public string? Comment { get; set; }

    /// <summary>
    /// 转办、加签、减签、催办、代理与改派的目标用户（逗号分隔的用户 ID）
    /// </summary>
    [SugarColumn(ColumnName = "target_user_ids", Length = 1000, IsNullable = true, ColumnDescription = "转办、加签、减签、催办、代理与改派的目标用户（逗号分隔的用户 ID）")]
    public string? TargetUserIds { get; set; }

    /// <summary>
    /// 退回的目标节点
    /// </summary>
    [SugarColumn(ColumnName = "target_node_id", Length = 100, IsNullable = true, ColumnDescription = "退回的目标节点")]
    public string? TargetNodeId { get; set; }

    /// <summary>
    /// 待办到达的时间
    /// </summary>
    /// <remarks>
    /// 任务的创建时间，办理用时从这里算到记录时间
    /// </remarks>
    [SugarColumn(ColumnName = "arrived_at", IsNullable = true, ColumnDescription = "待办到达的时间（办理用时的起点）")]
    public DateTimeOffset? ArrivedAt { get; set; }
}

/// <summary>
/// 审批记录的动作
/// </summary>
public enum WorkflowTaskRecordAction
{
    /// <summary>
    /// 办理（同意、驳回或业务自定义的结论）
    /// </summary>
    Completed = 1,

    /// <summary>
    /// 转办
    /// </summary>
    Transferred = 2,

    /// <summary>
    /// 加签
    /// </summary>
    AddedAssignees = 3,

    /// <summary>
    /// 抄送
    /// </summary>
    CarbonCopied = 4,

    /// <summary>
    /// 退回到前面的节点
    /// </summary>
    Returned = 20,

    /// <summary>
    /// 发起人催办（每条催办的待办一行）
    /// </summary>
    Urged = 21,

    /// <summary>
    /// 按受理人的审批代理转给代理人（归委托人，目标是代理人）
    /// </summary>
    Delegated = 22,

    /// <summary>
    /// 管理员把待办改派给别人（归原受理人，目标是新受理人）
    /// </summary>
    Reassigned = 23,

    /// <summary>
    /// 管理员把实例跳转到别的节点，在办的待办作废（归每条作废待办的受理人，带目标节点）
    /// </summary>
    Jumped = 24,

    /// <summary>
    /// 减签（归办理人，目标是被减掉的受理人）
    /// </summary>
    RemovedAssignees = 25,

    /// <summary>
    /// 撤销自己的审批意见（归办理人，结论是撤销的那一票）
    /// </summary>
    Revoked = 26,

    /// <summary>
    /// 发起人重新提交退回给自己的流程
    /// </summary>
    Resubmitted = 27,
}
