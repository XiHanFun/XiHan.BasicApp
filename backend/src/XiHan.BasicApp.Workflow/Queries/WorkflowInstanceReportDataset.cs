// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Workflow.Operations.WorkflowInstances;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;

namespace XiHan.BasicApp.Workflow.Queries;

/// <summary>
/// 报表数据集：流程实例
/// </summary>
/// <remarks>
/// 与流程实例列表同一条路：筛选经 <see cref="WorkflowQueryMapping.Instances"/> 交给引擎，只看这一侧（含子流程）；时间区间按发起时间（不给日期取最近 30 天，一次最多 366 天）
/// 字段安全套 <c>workflow.workflow-instances</c>
/// </remarks>
/// <param name="engine">引擎</param>
/// <param name="users">用户目录（发起人显示名）</param>
public sealed class WorkflowInstanceReportDataset(IWorkflowEngine engine, IUserDirectory users) : IReportDataset
{
    /// <summary>
    /// 数据集定义
    /// </summary>
    public static ReportDatasetDefinition Definition { get; } = new(
        "workflow.workflow-instances",
        "流程实例",
        PermissionScope.Both,
        [WorkflowPermissions.InstancesRead],
        [
            new("title", ReportFieldTypes.Text, "标题"),
            new("definitionName", ReportFieldTypes.Text, "流程"),
            new("definitionVersion", ReportFieldTypes.Number, "流程版本"),
            new("status", ReportFieldTypes.Text, "状态"),
            new("starterName", ReportFieldTypes.Text, "发起人"),
            new("outcome", ReportFieldTypes.Text, "结果"),
            new("createdAt", ReportFieldTypes.DateTime, "发起时间"),
            new("endedAt", ReportFieldTypes.DateTime, "结束时间"),
        ],
        [
            new("from", ReportFieldTypes.Date, "起始日期"),
            new("to", ReportFieldTypes.Date, "结束日期"),
            new("status", ReportFieldTypes.Text, "状态", Multiple: true, Options: Enum.GetNames<WorkflowInstanceStatus>()),
            new("definitionName", ReportFieldTypes.Text, "流程"),
        ],
        new ReportDatasetTimeRange("from", "to", MaxDays: 366, DefaultDays: 30),
        "workflow.workflow-instances");

    /// <inheritdoc />
    public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        // 报表参数换成实例列表的筛选：发起时间一定有，状态与流程给了才加
        var filters = new List<PageFilter>(query.TimeRange!.Filters("createdAt", inclusiveEnd: true));
        if (query.Texts("status") is { Count: > 0 } statuses)
        {
            filters.Add(new PageFilter("status", "in", string.Join(',', statuses)));
        }

        if (query.Text("definitionName") is { } definitionName)
        {
            filters.Add(new PageFilter("definitionName", "eq", definitionName));
        }

        return ReportDatasetRows.FromPagesAsync(query, WorkflowJsonContext.Default.WorkflowInstanceResponse, page => PageAsync(new PageRequest { Page = page, Filters = filters }, context));
    }

    /// <summary>
    /// 按实例列表同一口径取一页
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页实例与总数；筛选条件不合法或引擎查询失败时失败</returns>
    private async ValueTask<Result<PageResult<WorkflowInstanceResponse>>> PageAsync(PageRequest request, InvocationContext context)
    {
        var mapped = WorkflowQueryMapping.Instances(request);
        if (!mapped.TryGetValue(out var query))
        {
            return mapped.Error!;
        }

        var listed = await engine.ListInstancesAsync(query, context.CancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var instances))
        {
            return listed.Error!;
        }

        var counted = await engine.CountInstancesAsync(query, context.CancellationToken).ConfigureAwait(false);
        if (!counted.TryGetValue(out var total))
        {
            return counted.Error!;
        }

        var starters = await WorkflowInstances.StartersAsync(users, instances, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<WorkflowInstanceResponse>([.. instances.Select(i => WorkflowInstanceResponse.From(i, starters))], total, request.Page);
    }
}
