// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Queries;

/// <summary>
/// 报表数据集：通知公告
/// </summary>
/// <remarks>
/// 经通知公告列表的查询取数，这一侧的范围与数据范围同通知管理页；时间区间按创建时间（不给日期取最近 90 天，一次最多 366 天）。字段安全套 <c>notification.notifications</c>
/// </remarks>
/// <param name="notifications">通知公告查询</param>
public sealed class NotificationReportDataset(NotificationQueries notifications) : IReportDataset
{
    /// <summary>
    /// 数据集定义
    /// </summary>
    public static ReportDatasetDefinition Definition { get; } = new(
        "notification.notifications",
        "通知公告",
        PermissionScope.Both,
        [NotificationPermissions.NotificationsRead],
        [
            new("title", ReportFieldTypes.Text, "标题"),
            new("notificationType", ReportFieldTypes.Text, "类型"),
            new("priority", ReportFieldTypes.Text, "优先级"),
            new("targetType", ReportFieldTypes.Text, "发送范围"),
            new("isPublished", ReportFieldTypes.Boolean, "已发布"),
            new("publishedAt", ReportFieldTypes.DateTime, "发布时间"),
            new("recipientCount", ReportFieldTypes.Number, "接收人数"),
            new("needConfirm", ReportFieldTypes.Boolean, "需确认"),
            new("createdAt", ReportFieldTypes.DateTime, "创建时间"),
        ],
        [
            new("from", ReportFieldTypes.Date, "起始日期"),
            new("to", ReportFieldTypes.Date, "结束日期"),
            new("notificationType", ReportFieldTypes.Text, "类型", Multiple: true, Options: Enum.GetNames<NotificationType>()),
            new("isPublished", ReportFieldTypes.Boolean, "已发布"),
        ],
        new ReportDatasetTimeRange("from", "to", MaxDays: 366, DefaultDays: 90),
        "notification.notifications");

    /// <inheritdoc />
    public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        // 时间区间换成创建时间的起止两条筛选；通知公告列表的终点只接受含端点的 le
        var filters = new List<PageFilter>(query.TimeRange!.Filters("createdAt", inclusiveEnd: true));
        // 给了值的参数才变成筛选，没给的不限
        if (query.Texts("notificationType") is { Count: > 0 } types)
        {
            filters.Add(new PageFilter("notificationType", "in", string.Join(',', types)));
        }

        if (query.Flag("isPublished") is { } published)
        {
            filters.Add(new PageFilter("isPublished", "eq", published ? "true" : "false"));
        }

        // 取数走通知公告列表，这一侧的范围与数据范围都由它套上
        return ReportDatasetRows.FromPagesAsync(query, NotificationJsonContext.Default.NotificationResponse, page => notifications.ListAsync(new PageRequest { Page = page, Filters = filters }, context));
    }
}
