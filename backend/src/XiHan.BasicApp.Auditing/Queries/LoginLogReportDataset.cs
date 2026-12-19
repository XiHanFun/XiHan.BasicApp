// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Queries;

/// <summary>
/// 报表数据集：登录日志
/// </summary>
/// <remarks>
/// 经登录日志列表的查询取数，只看调用方这一侧；时间区间按发生时间（不给日期取最近 7 天，一次最多 92 天），同时限定扫描的月表。字段安全套 <c>auditing.login-logs</c>
/// </remarks>
/// <param name="logs">登录日志查询</param>
public sealed class LoginLogReportDataset(LoginLogQueries logs) : IReportDataset
{
    /// <summary>
    /// 数据集定义
    /// </summary>
    public static ReportDatasetDefinition Definition { get; } = new(
        "auditing.login-logs",
        "登录日志",
        PermissionScope.Both,
        [AuditingPermissions.LoginLogsRead],
        [
            new("occurredAt", ReportFieldTypes.DateTime, "发生时间"),
            new("userName", ReportFieldTypes.Text, "登录名"),
            new("event", ReportFieldTypes.Text, "事件"),
            new("succeeded", ReportFieldTypes.Boolean, "成功"),
            new("errorCode", ReportFieldTypes.Text, "错误码"),
            new("clientIp", ReportFieldTypes.Text, "客户端地址"),
            new("browser", ReportFieldTypes.Text, "浏览器"),
            new("os", ReportFieldTypes.Text, "操作系统"),
            new("device", ReportFieldTypes.Text, "设备"),
        ],
        [
            new("from", ReportFieldTypes.Date, "起始日期"),
            new("to", ReportFieldTypes.Date, "结束日期"),
            new("event", ReportFieldTypes.Text, "事件", Multiple: true, Options: Enum.GetNames<LoginEvent>()),
            new("succeeded", ReportFieldTypes.Boolean, "成功"),
            new("userName", ReportFieldTypes.Text, "登录名"),
        ],
        new ReportDatasetTimeRange("from", "to", MaxDays: 92, DefaultDays: 7),
        "auditing.login-logs");

    /// <inheritdoc />
    public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        // 报表参数换成列表查询的筛选：时间区间总有，其余没给就不加条件
        var filters = new List<PageFilter>(query.TimeRange!.Filters("occurredAt"));
        if (query.Texts("event") is { Count: > 0 } events)
        {
            filters.Add(new PageFilter("event", "in", string.Join(',', events)));
        }

        if (query.Flag("succeeded") is { } succeeded)
        {
            filters.Add(new PageFilter("succeeded", "eq", succeeded ? "true" : "false"));
        }

        if (query.Text("userName") is { } userName)
        {
            filters.Add(new PageFilter("userName", "contains", userName));
        }

        // 逐页经登录日志列表取数，看得到哪些行与列表页一致
        return ReportDatasetRows.FromPagesAsync(query, AuditingJsonContext.Default.LoginLogResponse, page => logs.ListAsync(new PageRequest { Page = page, Filters = filters }, context));
    }
}
