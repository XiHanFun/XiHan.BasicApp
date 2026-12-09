// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Workflow.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowInstances;

/// <summary>
/// 审批效率统计
/// </summary>
/// <remarks>
/// <c>GET /api/workflow-instances:statistics</c>。当前一侧在一段时间里发起的流程按状态计数，办理（办理、退回、转办）按节点与审批人汇总次数与用时，
/// 再加此刻在办的流程数；范围不对（止不晚于起或超过 366 天）<c>WORKFLOW_VALIDATION_139</c>，办理记录超过 10 万条 <c>WORKFLOW_VALIDATION_140</c>
/// </remarks>
/// <param name="queries">统计查询</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Permission = WorkflowPermissions.InstancesRead)]
public sealed class GetWorkflowStatistics(WorkflowStatisticsQueries queries) : IOperation<WorkflowStatisticsRequest, WorkflowStatisticsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-instances.statistics";

    /// <inheritdoc />
    public ValueTask<Result<WorkflowStatisticsResponse>> HandleAsync(WorkflowStatisticsRequest request, InvocationContext context)
        => queries.GetAsync(request, context);
}
