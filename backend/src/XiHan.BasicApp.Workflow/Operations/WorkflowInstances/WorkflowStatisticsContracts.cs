// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowInstances;

/// <summary>
/// 审批效率统计的范围
/// </summary>
/// <param name="From">起（含）：实例按发起时间、办理按办理时间落在范围里</param>
/// <param name="To">止（不含），与起至多相隔 366 天</param>
/// <param name="DefinitionName">只看这个流程（定义名）；不填看全部</param>
public sealed record WorkflowStatisticsRequest(
    DateTimeOffset From,
    DateTimeOffset To,
    [property: StringLength(128), RegularExpression("^[a-z0-9][a-z0-9._-]{0,127}$")] string? DefinitionName = null);

/// <summary>
/// 审批效率统计
/// </summary>
/// <param name="Summary">总览</param>
/// <param name="Nodes">各节点的办理情况，平均用时长的在前</param>
/// <param name="Approvers">各审批人的办理情况，办得多的在前</param>
public sealed record WorkflowStatisticsResponse(WorkflowStatisticsSummary Summary, IReadOnlyList<WorkflowNodeStatistics> Nodes, IReadOnlyList<WorkflowApproverStatistics> Approvers);

/// <summary>
/// 审批效率总览
/// </summary>
/// <param name="Started">范围里发起的流程（不含子流程）</param>
/// <param name="Completed">其中已完成的</param>
/// <param name="Running">其中还在运行或挂起的</param>
/// <param name="Canceled">其中取消或终止的</param>
/// <param name="Faulted">其中故障的</param>
/// <param name="Handled">范围里的办理次数（办理、退回、转办）</param>
/// <param name="AverageSeconds">平均办理用时（秒，从待办到达算起）；没有能算的为空</param>
/// <param name="InProgress">此刻还在运行或挂起的流程（不看范围，不含子流程）</param>
public sealed record WorkflowStatisticsSummary(long Started, long Completed, long Running, long Canceled, long Faulted, int Handled, long? AverageSeconds, long InProgress);

/// <summary>
/// 一个节点的办理情况
/// </summary>
/// <param name="DefinitionName">定义名</param>
/// <param name="NodeId">节点 ID</param>
/// <param name="NodeName">节点显示名（最近一条记录的快照）</param>
/// <param name="Handled">办理次数（办理、退回、转办）</param>
/// <param name="Returned">其中退回的</param>
/// <param name="Transferred">其中转办的</param>
/// <param name="AverageSeconds">平均办理用时（秒）</param>
/// <param name="MaxSeconds">最长办理用时（秒）</param>
public sealed record WorkflowNodeStatistics(string DefinitionName, string NodeId, string NodeName, int Handled, int Returned, int Transferred, long? AverageSeconds, long? MaxSeconds);

/// <summary>
/// 一位审批人的办理情况
/// </summary>
/// <param name="UserId">用户 ID</param>
/// <param name="UserName">用户名；账号已不在为空</param>
/// <param name="DisplayName">显示名；账号已不在为空</param>
/// <param name="Handled">办理次数（办理、退回、转办）</param>
/// <param name="Returned">其中退回的</param>
/// <param name="Transferred">其中转办的</param>
/// <param name="AverageSeconds">平均办理用时（秒）</param>
public sealed record WorkflowApproverStatistics(Guid UserId, string? UserName, string? DisplayName, int Handled, int Returned, int Transferred, long? AverageSeconds);
