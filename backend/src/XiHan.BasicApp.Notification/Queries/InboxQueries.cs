// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Operations.Inbox;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Queries;

/// <summary>
/// 横幅、弹窗与强制阅读的取法
/// </summary>
public enum InboxShowcase
{
    /// <summary>
    /// 未读的横幅
    /// </summary>
    Banners = 0,

    /// <summary>
    /// 还没弹过的弹窗
    /// </summary>
    Popups = 1,

    /// <summary>
    /// 未读的强制阅读
    /// </summary>
    Mandatory = 2,
}

/// <summary>
/// 本人收件箱的查询
/// </summary>
/// <remarks>
/// 只看当前一侧、通知已发布且未删除、此刻在可见期内（开始时间已到、未到期）
/// 收件箱与通知在同一个租户库里，按通知 ID 联表
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="clock">时钟</param>
public sealed class InboxQueries(SqlSugarUnitOfWork unitOfWork, TimeProvider clock)
{
    private const string FieldStatus = "status";
    private const string FieldNotificationType = "notificationType";
    private const string FieldPending = "pending";
    private const string FieldPublishedAt = "publishedAt";

    /// <summary>
    /// 横幅、弹窗与强制阅读一次至多取多少条
    /// </summary>
    public const int MaxShowcase = 100;

    // 可空时间列与 OR 一起判空时 SqlSugar 会译丢条件，统一换成「为空取哨兵值」再比较
    private static readonly DateTimeOffset _sentinel = DateTimeOffset.UnixEpoch;

    /// <summary>
    /// 分页列出本人的收件箱
    /// </summary>
    /// <remarks>
    /// 关键字匹配标题与正文；筛选接受阅读状态与类型的 <c>eq / in</c>、<c>pending eq true</c>（未读或需要确认而未确认）；
    /// 排序只接受发布时间，缺省倒序
    /// </remarks>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页收件箱</returns>
    public async ValueTask<Result<PageResult<InboxItemResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 从本人此刻看得到的条目开始，逐个加上关键字与筛选
        var query = Visible(context);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where((u, n) => n.Title.Contains(keyword) || n.Content!.Contains(keyword));
        }

        foreach (var filter in request.Filters)
        {
            var value = filter.Value ?? string.Empty;
            var sentinel = _sentinel;
            ISugarQueryable<SysUserNotification, SysNotification>? filtered = (filter.Field, filter.Operator) switch
            {
                (FieldStatus, "eq" or "in") when FilterEnums.Of<UserNotificationStatus>(value) is { } statuses => query.Where((u, n) => statuses.Contains(u.Status)),
                (FieldNotificationType, "eq" or "in") when FilterEnums.Of<NotificationType>(value) is { } types => query.Where((u, n) => types.Contains(n.NotificationType)),
                (FieldPending, "eq") when bool.TryParse(value, out var pending) && pending => query.Where((u, n) => u.Status == UserNotificationStatus.Unread || (n.NeedConfirm && SqlFunc.IsNull(u.ConfirmedAt, sentinel) == sentinel)),
                _ => null,
            };
            // 字段、运算符或取值有一样不支持就报错，不忽略掉、给出没筛过的结果
            if (filtered is null)
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }

            query = filtered;
        }

        var ascending = false;
        foreach (var sort in request.Sorts)
        {
            // 只支持按发布时间排
            if (!string.Equals(sort.Field, FieldPublishedAt, StringComparison.Ordinal))
            {
                return Error.Validation(NotificationErrors.QueryUnsupported, NotificationMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            ascending = !sort.Descending;
        }

        var total = new RefAsync<int>();
        // 同一时刻发布的再按主键排，翻页不重不漏
        var page = await Project(query.OrderBy((u, n) => n.PublishedAt, ascending ? OrderByType.Asc : OrderByType.Desc).OrderBy((u, n) => u.Id, OrderByType.Desc))
            .ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<InboxItemResponse>(page.Select(static r => r.ToResponse()).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 横幅、弹窗或强制阅读（发布时间倒序，至多 <see cref="MaxShowcase"/> 条）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="showcase">取法</param>
    /// <returns>条目</returns>
    public async Task<IReadOnlyList<InboxItemResponse>> ShowcaseAsync(InvocationContext context, InboxShowcase showcase)
    {
        ArgumentNullException.ThrowIfNull(context);
        var sentinel = _sentinel;
        var query = Visible(context);
        // 横幅与强制阅读看有没有读过；弹窗看有没有弹过，已读但没弹过的仍会弹一次
        query = showcase switch
        {
            InboxShowcase.Banners => query.Where((u, n) => n.IsBanner && u.Status == UserNotificationStatus.Unread),
            InboxShowcase.Popups => query.Where((u, n) => n.IsPopup && SqlFunc.IsNull(u.PopupShownAt, sentinel) == sentinel),
            _ => query.Where((u, n) => n.IsMandatory && u.Status == UserNotificationStatus.Unread),
        };
        var rows = await Project(query.OrderBy((u, n) => n.PublishedAt, OrderByType.Desc)).Take(MaxShowcase).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return rows.Select(static r => r.ToResponse()).ToList();
    }

    /// <summary>
    /// 最近发布的几条公告（发布时间倒序）
    /// </summary>
    /// <remarks>
    /// 只取通知公告：系统投递的待办与账号安全提醒不算
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="limit">至多几条</param>
    /// <returns>条目</returns>
    public async Task<IReadOnlyList<InboxItemResponse>> AnnouncementsAsync(InvocationContext context, int limit)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rows = await Project(Visible(context).Where((u, n) => !n.IsSystem).OrderBy((u, n) => n.PublishedAt, OrderByType.Desc)).Take(limit).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return rows.Select(static r => r.ToResponse()).ToList();
    }

    /// <summary>
    /// 此刻可见的未读条目 ID
    /// </summary>
    /// <remarks>
    /// 全部已读只标这些：开始时间还没到的留着未读，到时再出现
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>条目 ID</returns>
    public async Task<IReadOnlyList<Guid>> VisibleUnreadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return await Visible(context).Where((u, n) => u.Status == UserNotificationStatus.Unread).Select((u, n) => u.Id).ToListAsync(context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 本人此刻看得到的收件箱条目，已联上通知
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>还没执行的查询，调用方接着加条件、排序与取数</returns>
    private ISugarQueryable<SysUserNotification, SysNotification> Visible(InvocationContext context)
    {
        var side = SideRows.SideOf(context);
        // 不是本应用的用户就用空 ID，什么也查不到
        var me = NotificationService.CallerOf(context) ?? Guid.Empty;
        var now = clock.GetUtcNow();
        // 没填开始时间当作早已开始，没填到期时间当作不会到期
        var past = now.AddYears(-100);
        var future = now.AddYears(100);
        return unitOfWork.ConnectionFor(typeof(SysUserNotification)).Queryable<SysUserNotification>()
            .InnerJoin<SysNotification>((u, n) => u.NotificationId == n.Id)
            .Where((u, n) => u.TenantId == side && !u.IsDeleted && u.UserId == me && n.TenantId == side && !n.IsDeleted && n.IsPublished)
            .Where((u, n) => SqlFunc.IsNull(n.StartsAt, past) <= now && SqlFunc.IsNull(n.ExpiresAt, future) > now);
    }

    /// <summary>
    /// 只取要返回的列
    /// </summary>
    /// <param name="query">联好通知的收件箱查询</param>
    /// <returns>投影后的查询</returns>
    private static ISugarQueryable<InboxRow> Project(ISugarQueryable<SysUserNotification, SysNotification> query) => query.Select((u, n) => new InboxRow
    {
        Id = u.Id,
        NotificationId = n.Id,
        Title = n.Title,
        Content = n.Content,
        ContentFormat = n.ContentFormat,
        NotificationType = n.NotificationType,
        Priority = n.Priority,
        TargetType = n.TargetType,
        Status = u.Status,
        PublishedAt = n.PublishedAt,
        ReadAt = u.ReadAt,
        ConfirmedAt = u.ConfirmedAt,
        NeedConfirm = n.NeedConfirm,
        IsMandatory = n.IsMandatory,
        IsBanner = n.IsBanner,
        IsPopup = n.IsPopup,
        Icon = n.Icon,
        Link = n.Link,
        ExpiresAt = n.ExpiresAt,
    });

    /// <summary>
    /// 联表的投影（SqlSugar 要可写属性）
    /// </summary>
    private sealed class InboxRow
    {
        /// <summary>
        /// 收件箱这一条的 ID
        /// </summary>
        public Guid Id { get; set; }

        /// <summary>
        /// 通知 ID
        /// </summary>
        public Guid NotificationId { get; set; }

        /// <summary>
        /// 标题
        /// </summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>
        /// 正文
        /// </summary>
        public string? Content { get; set; }

        /// <summary>
        /// 正文格式
        /// </summary>
        public NotificationContentFormat ContentFormat { get; set; }

        /// <summary>
        /// 类型
        /// </summary>
        public NotificationType NotificationType { get; set; }

        /// <summary>
        /// 优先级
        /// </summary>
        public NotificationPriority Priority { get; set; }

        /// <summary>
        /// 发给谁，转成响应里的「发给全部账号」
        /// </summary>
        public NotificationTargetType TargetType { get; set; }

        /// <summary>
        /// 阅读状态
        /// </summary>
        public UserNotificationStatus Status { get; set; }

        /// <summary>
        /// 发布时间
        /// </summary>
        public DateTimeOffset? PublishedAt { get; set; }

        /// <summary>
        /// 阅读时间，没读为空
        /// </summary>
        public DateTimeOffset? ReadAt { get; set; }

        /// <summary>
        /// 确认时间，没确认为空
        /// </summary>
        public DateTimeOffset? ConfirmedAt { get; set; }

        /// <summary>
        /// 需要确认
        /// </summary>
        public bool NeedConfirm { get; set; }

        /// <summary>
        /// 强制阅读
        /// </summary>
        public bool IsMandatory { get; set; }

        /// <summary>
        /// 横幅
        /// </summary>
        public bool IsBanner { get; set; }

        /// <summary>
        /// 登录后弹窗
        /// </summary>
        public bool IsPopup { get; set; }

        /// <summary>
        /// 图标
        /// </summary>
        public string? Icon { get; set; }

        /// <summary>
        /// 链接
        /// </summary>
        public string? Link { get; set; }

        /// <summary>
        /// 到期时间，不会到期为空
        /// </summary>
        public DateTimeOffset? ExpiresAt { get; set; }

        /// <summary>
        /// 转成响应
        /// </summary>
        /// <returns>收件箱的一条</returns>
        public InboxItemResponse ToResponse() => new(
            Id, NotificationId, Title, Content, ContentFormat, NotificationType, Priority, Status, PublishedAt ?? DateTimeOffset.MinValue, ReadAt, ConfirmedAt,
            TargetType == NotificationTargetType.All, NeedConfirm, IsMandatory, IsBanner, IsPopup, Icon, Link, ExpiresAt);
    }
}
