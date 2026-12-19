// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Operations.Notifications;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Queries;

/// <summary>
/// 通知公告的查询：列表（当前一侧）、阅读统计、接收人与群发的逐租户投递
/// </summary>
/// <param name="rows">按侧读写</param>
/// <param name="directory">用户目录（接收人显示名；没有实现即只给 ID）</param>
public sealed class NotificationQueries(SideRows rows, IEnumerable<IUserDirectory> directory)
{
    private const string FieldNotificationType = "notificationType";
    private const string FieldPriority = "priority";
    private const string FieldTargetType = "targetType";
    private const string FieldIsPublished = "isPublished";
    private const string FieldCreatedAt = "createdAt";
    private const string FieldPublishedAt = "publishedAt";

    private readonly IUserDirectory? _directory = directory.FirstOrDefault();

    /// <summary>
    /// 分页列出通知公告
    /// </summary>
    /// <remarks>
    /// 关键字匹配标题与正文；筛选接受类型、优先级、目标的 <c>eq / in</c>，是否已发布的 <c>eq</c>，创建与发布时间的 <c>ge / le</c>；
    /// 排序接受创建时间、发布时间与优先级，缺省按创建时间倒序。数据范围（方案 5.9）按创建人套用：受限的主体只看得到自己与可见部门里的用户建的通知（收件箱不受影响）；系统投递的待办与账号安全提醒、平台群发在租户里的副本不列出
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页通知</returns>
    public async ValueTask<Result<PageResult<NotificationResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 系统投递的与群发在租户里的副本只进收件箱，不进通知公告管理；剩下的按创建人套数据范围
        var query = rows.Query<SysNotification>(SideRows.SideOf(context))
            .Where(n => !n.IsSystem && n.SourceNotificationId == null)
            .ApplyDataScopeByCreator(await DataScopeQuery.ResolveAsync(context).ConfigureAwait(false), static n => n.CreatedBy);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(n => n.Title.Contains(keyword) || n.Content!.Contains(keyword));
        }

        // 筛选逐个套上；字段、运算符没登记或值解析不出来都得 null，整次查询报错而不是悄悄忽略
        foreach (var filter in request.Filters)
        {
            var value = filter.Value ?? string.Empty;
            ISugarQueryable<SysNotification>? filtered = (filter.Field, filter.Operator) switch
            {
                (FieldNotificationType, "eq" or "in") when Enums.Of<NotificationType>(value) is { } types => query.Where(n => types.Contains(n.NotificationType)),
                (FieldPriority, "eq" or "in") when Enums.Of<NotificationPriority>(value) is { } priorities => query.Where(n => priorities.Contains(n.Priority)),
                (FieldTargetType, "eq" or "in") when Enums.Of<NotificationTargetType>(value) is { } targets => query.Where(n => targets.Contains(n.TargetType)),
                (FieldIsPublished, "eq") when bool.TryParse(value, out var published) => query.Where(n => n.IsPublished == published),
                (FieldCreatedAt, "ge") when DateTimeOffset.TryParse(value, out var from) => query.Where(n => n.CreatedAt >= from),
                (FieldCreatedAt, "le") when DateTimeOffset.TryParse(value, out var to) => query.Where(n => n.CreatedAt <= to),
                (FieldPublishedAt, "ge") when DateTimeOffset.TryParse(value, out var from) => query.Where(n => n.PublishedAt >= from),
                (FieldPublishedAt, "le") when DateTimeOffset.TryParse(value, out var to) => query.Where(n => n.PublishedAt <= to),
                _ => null,
            };
            if (filtered is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }

            query = filtered;
        }

        // 没指定排序即按创建时间倒序，指定了就按给的先后逐个套上
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(n => n.CreatedAt, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldCreatedAt => query.OrderBy(n => n.CreatedAt, direction),
                FieldPublishedAt => query.OrderBy(n => n.PublishedAt, direction),
                FieldPriority => query.OrderBy(n => n.Priority, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var page = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<NotificationResponse>(page.Select(NotificationResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 阅读统计（按收件箱里还留着的那些算）
    /// </summary>
    /// <remarks>
    /// 投给租户的按各租户投递记录上的汇总算（统计作业定期写回）
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">通知</param>
    /// <returns>统计</returns>
    public async Task<NotificationReadStatsResponse> ReadStatsAsync(InvocationContext context, SysNotification notification)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notification);
        // 投给租户的：收件箱在各租户那一侧，这里改用投递记录上的汇总
        if (NotificationTargets.IsTenantTarget(notification.TargetType))
        {
            return await TenantStatsAsync(context, notification).ConfigureAwait(false);
        }

        // 其余的直接数本侧收件箱，已删除的条目不计
        var inbox = await rows.Query<SysUserNotification>(SideRows.SideOf(context))
            .Where(u => u.NotificationId == notification.Id)
            .Select(static u => new InboxState { Status = u.Status, ConfirmedAt = u.ConfirmedAt })
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var read = inbox.Count(static u => u.Status == UserNotificationStatus.Read);
        return new NotificationReadStatsResponse(notification.Id, inbox.Count, read, inbox.Count - read, notification.NeedConfirm, inbox.Count(static u => u.ConfirmedAt is not null));
    }

    /// <summary>
    /// 分页列出群发的逐租户投递（按状态失败、已送达、排队中，再按租户 ID）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">已发布、投给租户的通知</param>
    /// <param name="request">分页与筛选</param>
    /// <returns>一页投递</returns>
    public async Task<PageResult<NotificationTenantDeliveryResponse>> TenantDeliveriesAsync(InvocationContext context, SysNotification notification, NotificationTenantDeliveriesRequest request)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(request);
        var page = request.Page ?? PageInfo.Default;
        var notificationId = notification.Id;
        var query = rows.Query<SysNotificationTenantDelivery>(SideRows.SideOf(context)).Where(d => d.NotificationId == notificationId);
        if (request.Status is { } status)
        {
            query = query.Where(d => d.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(d => d.TargetTenantId.Contains(keyword) || d.TargetTenantName.Contains(keyword));
        }

        var total = new RefAsync<int>();
        // 状态按枚举值倒序：失败的排在已送达、排队中前面，先看到要处理的
        var items = await query
            .OrderBy(d => d.Status, OrderByType.Desc)
            .OrderBy(d => d.TargetTenantId)
            .ToPageListAsync(page.Index, page.Size, total, context.CancellationToken).ConfigureAwait(false);
        // 失败原因存的是消息键与参数，这里按查看人的语言现翻
        return new PageResult<NotificationTenantDeliveryResponse>(
            items.Select(d => new NotificationTenantDeliveryResponse(d.TargetTenantId, d.TargetTenantName, d.Status, d.RecipientCount, d.ReadCount, d.ConfirmedCount, d.ErrorCode, StoredErrors.Text(context, d.ErrorMessageKey, d.ErrorArguments, d.ErrorMessage), d.CreatedAt, d.DeliveredAt, d.StatsAt)).ToList(),
            total.Value,
            page);
    }

    /// <summary>
    /// 群发的阅读统计：各租户投递记录上的汇总
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">投给租户的通知</param>
    /// <returns>合计的接收、已读与确认人数，连同各状态的租户数</returns>
    private async Task<NotificationReadStatsResponse> TenantStatsAsync(InvocationContext context, SysNotification notification)
    {
        var notificationId = notification.Id;
        var deliveries = await rows.Query<SysNotificationTenantDelivery>(SideRows.SideOf(context))
            .Where(d => d.NotificationId == notificationId)
            .Select(static d => new TenantDeliveryState { Status = d.Status, RecipientCount = d.RecipientCount, ReadCount = d.ReadCount, ConfirmedCount = d.ConfirmedCount, StatsAt = d.StatsAt })
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        // 只有已送达的租户才有接收与已读人数；排队中与失败的只计家数
        var delivered = deliveries.Where(static d => d.Status == NotificationTenantDeliveryStatus.Delivered).ToList();
        var recipients = delivered.Sum(static d => d.RecipientCount);
        var read = delivered.Sum(static d => d.ReadCount);
        var summary = new NotificationTenantSummary(
            deliveries.Count,
            deliveries.Count(static d => d.Status == NotificationTenantDeliveryStatus.Pending),
            delivered.Count,
            deliveries.Count(static d => d.Status == NotificationTenantDeliveryStatus.Failed),
            delivered.Max(static d => d.StatsAt));
        return new NotificationReadStatsResponse(notification.Id, recipients, read, recipients - read, notification.NeedConfirm, delivered.Sum(static d => d.ConfirmedCount), summary);
    }

    /// <summary>
    /// 分页列出接收人（送达时间倒序）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="notification">已发布的通知</param>
    /// <param name="filter">范围</param>
    /// <param name="page">分页</param>
    /// <returns>一页接收人</returns>
    public async Task<PageResult<NotificationRecipientResponse>> RecipientsAsync(InvocationContext context, SysNotification notification, NotificationRecipientFilter filter, PageInfo page)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(page);
        // 没确认的行确认时间是空，查未确认时把空值换成这个哨兵时间再比
        var sentinel = DateTimeOffset.UnixEpoch;
        var query = rows.Query<SysUserNotification>(SideRows.SideOf(context)).Where(u => u.NotificationId == notification.Id);
        query = filter switch
        {
            NotificationRecipientFilter.Unread => query.Where(u => u.Status == UserNotificationStatus.Unread),
            NotificationRecipientFilter.Read => query.Where(u => u.Status == UserNotificationStatus.Read),
            NotificationRecipientFilter.Unconfirmed => query.Where(u => SqlFunc.IsNull(u.ConfirmedAt, sentinel) == sentinel),
            _ => query,
        };
        var total = new RefAsync<int>();
        var items = await query.OrderBy(u => u.CreatedAt, OrderByType.Desc).ToPageListAsync(page.Index, page.Size, total, context.CancellationToken).ConfigureAwait(false);
        // 补上接收人的登录名与显示名；没有用户目录时只给 ID，名字留空
        var names = _directory is null
            ? new Dictionary<Guid, UserSummary>()
            : await _directory.FindAsync(items.Select(static u => u.UserId).ToList(), context.CancellationToken).ConfigureAwait(false);
        return new PageResult<NotificationRecipientResponse>(
            items.Select(u =>
            {
                names.TryGetValue(u.UserId, out var user);
                return new NotificationRecipientResponse(u.UserId, user?.UserName ?? string.Empty, user?.DisplayName ?? string.Empty, u.Status, u.ReadAt, u.ConfirmedAt, u.CreatedAt);
            }).ToList(),
            total.Value,
            page);
    }

    /// <summary>
    /// 统计用的投影
    /// </summary>
    private sealed class InboxState
    {
        /// <summary>
        /// 阅读状态
        /// </summary>
        public UserNotificationStatus Status { get; set; }

        /// <summary>
        /// 确认时间，没确认为空
        /// </summary>
        public DateTimeOffset? ConfirmedAt { get; set; }
    }

    /// <summary>
    /// 群发统计用的投影
    /// </summary>
    private sealed class TenantDeliveryState
    {
        /// <summary>
        /// 投递状态
        /// </summary>
        public NotificationTenantDeliveryStatus Status { get; set; }

        /// <summary>
        /// 接收人数
        /// </summary>
        public int RecipientCount { get; set; }

        /// <summary>
        /// 已读人数
        /// </summary>
        public int ReadCount { get; set; }

        /// <summary>
        /// 已确认人数
        /// </summary>
        public int ConfirmedCount { get; set; }

        /// <summary>
        /// 这家的人数最近一次写回的时间，没统计过为空
        /// </summary>
        public DateTimeOffset? StatsAt { get; set; }
    }
}
