// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Queries;

/// <summary>
/// 报表数据集：操作日志
/// </summary>
/// <remarks>
/// 经操作日志列表的查询取数，只看调用方这一侧；时间区间按发生时间（不给日期取最近 7 天，一次最多 92 天）。字段安全套 <c>auditing.operation-logs</c>
/// 「资源」给操作所属资源的显示名（按调用方语言），报表按它分组；列表上的资源名细到单个对象，分不了组
/// </remarks>
/// <param name="logs">操作日志查询</param>
public sealed class OperationLogReportDataset(OperationLogQueries logs) : IReportDataset
{
    /// <summary>
    /// 数据集定义
    /// </summary>
    public static ReportDatasetDefinition Definition { get; } = new(
        "auditing.operation-logs",
        "操作日志",
        PermissionScope.Both,
        [AuditingPermissions.OperationLogsRead],
        [
            new("occurredAt", ReportFieldTypes.DateTime, "发生时间"),
            new("userName", ReportFieldTypes.Text, "操作人"),
            new("operationId", ReportFieldTypes.Text, "操作"),
            new("resource", ReportFieldTypes.Text, "资源"),
            new("succeeded", ReportFieldTypes.Boolean, "成功"),
            new("errorCode", ReportFieldTypes.Text, "错误码"),
            new("durationMs", ReportFieldTypes.Number, "耗时（毫秒）"),
            new("clientIp", ReportFieldTypes.Text, "客户端地址"),
            new("location", ReportFieldTypes.Text, "位置"),
        ],
        [
            new("from", ReportFieldTypes.Date, "起始日期"),
            new("to", ReportFieldTypes.Date, "结束日期"),
            new("operationId", ReportFieldTypes.Text, "操作"),
            new("succeeded", ReportFieldTypes.Boolean, "成功"),
        ],
        new ReportDatasetTimeRange("from", "to", MaxDays: 92, DefaultDays: 7),
        "auditing.operation-logs");

    /// <inheritdoc />
    public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        // 报表参数换成列表查询的筛选：时间区间总有，其余没给就不加条件
        var filters = new List<PageFilter>(query.TimeRange!.Filters("occurredAt"));
        if (query.Text("operationId") is { } operationId)
        {
            filters.Add(new PageFilter("operationId", "contains", operationId));
        }

        if (query.Flag("succeeded") is { } succeeded)
        {
            filters.Add(new PageFilter("succeeded", "eq", succeeded ? "true" : "false"));
        }

        // 逐页经操作日志列表取数，资源换成操作所属资源的显示名，报表才能按它分组
        return ReportDatasetRows.FromPagesAsync(query, AuditingJsonContext.Default.OperationLogResponse, async page =>
        {
            var listed = await logs.ListAsync(new PageRequest { Page = page, Filters = filters }, context).ConfigureAwait(false);
            return listed.TryGetValue(out var result)
                ? result with { Items = [.. result.Items.Select(log => log with { Resource = OperationLogQueries.ResourceNameOf(log.OperationId, context) })] }
                : listed;
        });
    }
}
