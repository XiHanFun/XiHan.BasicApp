// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Workflow;

/// <summary>
/// 一条待办有了变化
/// </summary>
/// <remarks>
/// 主题 <see cref="Topics.WorkflowTaskCreated"/>、<see cref="Topics.WorkflowTaskCompleted"/>、<see cref="Topics.WorkflowTaskReturned"/>、<see cref="Topics.WorkflowTaskTransferred"/>、<see cref="Topics.WorkflowTaskUrged"/>、<see cref="Topics.WorkflowTaskRemoved"/>、<see cref="Topics.WorkflowTaskRevoked"/> 共用，
/// 信封带实例所在的租户（平台一侧不带）。Workflow 收到框架的同名任务事件后转发，子流程的待办也转；各字段按事件取：
/// 到达是新受理人，办理带结论与意见，退回的节点是退回到的那个，转办的受理人是转给的人、操作人是转出的人，催办的操作人是催办人、意见是催办的话，撤下的受理人是待办原来的受理人，撤销的操作人与受理人都是撤销的人、意见是撤销的原因
/// </remarks>
/// <param name="DefinitionName">定义名</param>
/// <param name="InstanceId">实例 ID</param>
/// <param name="Title">实例标题</param>
/// <param name="CorrelationId">关联 ID（审批业务的单据 ID）</param>
/// <param name="NodeId">节点 ID；退回是退回到的节点</param>
/// <param name="TaskId">待办 ID</param>
/// <param name="AssigneeId">受理人</param>
/// <param name="ActorId">操作人；待办到达时为空</param>
/// <param name="Outcome">办理的结论；其余事件为空</param>
/// <param name="Comment">意见、原因或催办的话</param>
/// <param name="OccurredAt">发生时间（UTC）</param>
public sealed record WorkflowTaskChanged(
    string DefinitionName,
    Guid InstanceId,
    string? Title,
    string? CorrelationId,
    string? NodeId,
    Guid? TaskId,
    Guid? AssigneeId,
    Guid? ActorId,
    string? Outcome,
    string? Comment,
    DateTimeOffset OccurredAt);
