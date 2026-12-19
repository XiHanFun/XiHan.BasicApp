// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.BasicApp.OpenPlatform.Operations.WebhookDeliveries;
using XiHan.BasicApp.OpenPlatform.Operations.WebhookSubscriptions;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Queries;

/// <summary>
/// Webhook 订阅与投递的查询
/// </summary>
/// <remarks>
/// 只看调用所在一侧的。订阅：关键字匹配名称、地址与备注；筛选 <c>status</c>（eq / in）、<c>eventType</c>（eq，订阅了它的）、<c>userId</c>（eq）；排序 <c>name</c>、<c>createdAt</c>，缺省按创建时间倒序
/// 投递：关键字匹配事件 ID、事件类型、业务键与目标地址；筛选 <c>createdAt</c>（ge / gt / le / lt，据此限定扫描的月表）、<c>status</c>（eq / in）、<c>eventType</c>、<c>eventId</c>、<c>businessKey</c>、<c>subscriptionId</c>（eq）；
/// 排序 <c>createdAt</c>、<c>attempts</c>，缺省按入队时间倒序；列表不取请求体与响应体，详情才有
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
/// <param name="users">用户目录</param>
public sealed class WebhookQueries(SqlSugarUnitOfWork unitOfWork, IUserDirectory users)
{
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 只限定了结束时间时扫描的起点，早于任何月表
    /// </summary>
    private static readonly DateTime _earliest = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// 分页列出本侧的订阅
    /// </summary>
    /// <param name="request">分页请求（关键字、筛选、排序）</param>
    /// <param name="context">调用上下文，决定看哪一侧</param>
    /// <returns>一页订阅；筛选或排序不支持为失败</returns>
    public async ValueTask<Result<PageResult<WebhookSubscriptionResponse>>> ListSubscriptionsAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = (await TenantScopedQuery.ForAsync<SysWebhookSubscription>(context).ConfigureAwait(false)).OwnedByCurrentTenant(context);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(s => s.Name.Contains(keyword) || s.Url.Contains(keyword) || (s.Remark != null && s.Remark.Contains(keyword)));
        }

        // 逐条套上筛选，不认识的字段、运算符或取值直接报错，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var value = filter.Value?.Trim() ?? string.Empty;
            ISugarQueryable<SysWebhookSubscription>? filtered = (filter.Field, filter.Operator) switch
            {
                ("status", "eq" or "in") when EnumsOf<WebhookSubscriptionStatus>(value) is { } statuses => query.Where(s => statuses.Contains(s.Status)),
                // 订阅的事件类型存成空格分隔的一串，按包含匹配
                ("eventType", "eq") when value.Length > 0 => query.Where(s => s.EventTypes.Contains(value)),
                ("userId", "eq") when Guid.TryParse(value, out var userId) => query.Where(s => s.UserId == userId),
                _ => null,
            };
            if (filtered is null)
            {
                return Unsupported(filter);
            }

            query = filtered;
        }

        // 没指定排序按创建时间倒序，时刻相同再按主键，翻页才不会重复或漏掉
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(s => s.CreatedAt, OrderByType.Desc).OrderBy(s => s.Id, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            ISugarQueryable<SysWebhookSubscription>? sorted = sort.Field switch
            {
                "name" => query.OrderBy(s => s.Name, direction),
                FieldCreatedAt => query.OrderBy(s => s.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return SortUnsupported(sort.Field);
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        // 订阅表里只有账号 ID，登录名按这一页的账号一次取齐
        var names = await UserNamesAsync(rows.Select(static s => s.UserId), context).ConfigureAwait(false);
        return new PageResult<WebhookSubscriptionResponse>([.. rows.Select(s => WebhookSubscriptionResponse.From(s, names.GetValueOrDefault(s.UserId)))], total.Value, request.Page);
    }

    /// <summary>
    /// 一个订阅连同所属账号的登录名
    /// </summary>
    /// <param name="subscription">订阅</param>
    /// <param name="context">调用上下文</param>
    /// <returns>订阅的响应；这一侧看不到那个账号时登录名为空</returns>
    public async Task<WebhookSubscriptionResponse> ProjectAsync(SysWebhookSubscription subscription, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(context);
        var names = await UserNamesAsync([subscription.UserId], context).ConfigureAwait(false);
        return WebhookSubscriptionResponse.From(subscription, names.GetValueOrDefault(subscription.UserId));
    }

    /// <summary>
    /// 分页列出本侧的投递
    /// </summary>
    /// <param name="request">分页请求（关键字、筛选、排序）</param>
    /// <param name="context">调用上下文，决定看哪一侧</param>
    /// <returns>一页投递；筛选或排序不支持为失败</returns>
    public async ValueTask<Result<PageResult<WebhookDeliveryResponse>>> ListDeliveriesAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = (await TenantScopedQuery.ForAsync<SysWebhookDelivery>(context).ConfigureAwait(false)).OwnedByCurrentTenant(context);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(d => d.EventId.Contains(keyword) || d.EventType.Contains(keyword) || d.TargetUrl.Contains(keyword) || (d.BusinessKey != null && d.BusinessKey.Contains(keyword)));
        }

        DateTime? from = null;
        DateTime? to = null;
        // 逐条套上筛选，不认识的字段、运算符或取值直接报错，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var value = filter.Value?.Trim() ?? string.Empty;
            // 入队时间除了过滤行，还攒出起止范围，用来限定扫哪几张月表
            if (string.Equals(filter.Field, FieldCreatedAt, StringComparison.Ordinal))
            {
                if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) || filter.Operator is not ("ge" or "gt" or "le" or "lt"))
                {
                    return Unsupported(filter);
                }

                var utc = at.UtcDateTime;
                switch (filter.Operator)
                {
                    case "ge":
                        query = query.Where(d => d.CreatedAt >= utc);
                        from = Later(from, utc);
                        break;
                    case "gt":
                        query = query.Where(d => d.CreatedAt > utc);
                        from = Later(from, utc);
                        break;
                    case "le":
                        query = query.Where(d => d.CreatedAt <= utc);
                        to = Earlier(to, utc);
                        break;
                    default:
                        query = query.Where(d => d.CreatedAt < utc);
                        to = Earlier(to, utc);
                        break;
                }

                continue;
            }

            // 别的字段只认下面这几种组合
            ISugarQueryable<SysWebhookDelivery>? filtered = (filter.Field, filter.Operator) switch
            {
                ("status", "eq" or "in") when EnumsOf<WebhookDeliveryStatus>(value) is { } statuses => query.Where(d => statuses.Contains(d.Status)),
                ("eventType", "eq") => query.Where(d => d.EventType == value),
                ("eventId", "eq") => query.Where(d => d.EventId == value),
                ("businessKey", "eq") => query.Where(d => d.BusinessKey == value),
                ("subscriptionId", "eq") when Guid.TryParse(value, out var subscriptionId) => query.Where(d => d.SubscriptionId == subscriptionId),
                _ => null,
            };
            if (filtered is null)
            {
                return Unsupported(filter);
            }

            query = filtered;
        }

        // 起止颠倒不会有结果，不用查库
        if (from is { } begin && to is { } end && begin > end)
        {
            return new PageResult<WebhookDeliveryResponse>([], 0, request.Page);
        }

        // 条件都在分表之前施加（下推到每张月表再 UNION ALL），排序与分页在之后；列表不取大字段
        query = from is null && to is null ? query.SplitTable() : query.SplitTable(from ?? _earliest, to ?? DateTime.UtcNow.AddYears(1));
        query = query.Select(d => new SysWebhookDelivery
        {
            Id = d.Id,
            OwnerTenantId = d.OwnerTenantId,
            SubscriptionId = d.SubscriptionId,
            EventId = d.EventId,
            EventType = d.EventType,
            TargetUrl = d.TargetUrl,
            BusinessKey = d.BusinessKey,
            Status = d.Status,
            Attempts = d.Attempts,
            NextAt = d.NextAt,
            LastAttemptAt = d.LastAttemptAt,
            ResponseStatus = d.ResponseStatus,
            ElapsedMs = d.ElapsedMs,
            Failure = d.Failure,
            ErrorMessage = d.ErrorMessage,
            RedeliveryOf = d.RedeliveryOf,
            CreatedAt = d.CreatedAt,
        });
        // 没指定排序按入队时间倒序，时刻相同再按主键，翻页才不会重复或漏掉
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(d => d.CreatedAt, OrderByType.Desc).OrderBy(d => d.Id, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            ISugarQueryable<SysWebhookDelivery>? sorted = sort.Field switch
            {
                FieldCreatedAt => query.OrderBy(d => d.CreatedAt, direction),
                "attempts" => query.OrderBy(d => d.Attempts, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return SortUnsupported(sort.Field);
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        // 订阅名称按这一页一次取齐，已删除的订阅也显示得出来
        var names = await SubscriptionNamesAsync(rows.Select(static d => d.SubscriptionId), context.CancellationToken).ConfigureAwait(false);
        return new PageResult<WebhookDeliveryResponse>([.. rows.Select(d => WebhookDeliveryResponse.From(d, names.GetValueOrDefault(d.SubscriptionId)))], total.Value, request.Page);
    }

    /// <summary>
    /// 本侧一条投递的详情
    /// </summary>
    /// <remarks>
    /// 主键里带着入队时刻，只查所在的月表；别的侧的当作不存在
    /// </remarks>
    /// <param name="id">投递 ID</param>
    /// <param name="context">调用上下文，决定看哪一侧</param>
    /// <returns>详情；不存在为 <c>OPENPLATFORM_NOTFOUND_006</c></returns>
    public async ValueTask<Result<WebhookDeliveryDetailResponse>> GetDeliveryAsync(Guid id, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var side = WebhookSubscriptionService.SideOf(context);
        var query = Client<SysWebhookDelivery>().Queryable<SysWebhookDelivery>().Where(d => d.Id == id && d.OwnerTenantId == side);
        // 主键带着入队时刻就只扫那一段的月表，没有的扫全部月表
        query = WebhookProtocol.TimeOf(id) is { } at ? query.SplitTable(at - WebhookDispatcher.Slack, at + WebhookDispatcher.Slack) : query.SplitTable();
        var rows = await query.Take(1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return WebhookDispatcher.NotFound(id);
        }

        var names = await SubscriptionNamesAsync([rows[0].SubscriptionId], context.CancellationToken).ConfigureAwait(false);
        return WebhookDeliveryDetailResponse.From(rows[0], names.GetValueOrDefault(rows[0].SubscriptionId));
    }

    /// <summary>
    /// 实体所在的连接
    /// </summary>
    /// <returns>连接</returns>
    private ISqlSugarClient Client<TEntity>() => unitOfWork.ConnectionFor(typeof(TEntity));

    /// <summary>
    /// 订阅的名称（删了的也取，投递记录要显示）
    /// </summary>
    /// <param name="subscriptionIds">订阅 ID，可以重复</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>订阅 ID 到名称</returns>
    private async Task<Dictionary<Guid, string>> SubscriptionNamesAsync(IEnumerable<Guid> subscriptionIds, CancellationToken cancellationToken)
    {
        var ids = subscriptionIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        // 直接查表，不经 TenantScopedQuery，已删除的订阅才取得到
        var rows = await Client<SysWebhookSubscription>().Queryable<SysWebhookSubscription>().Where(s => ids.Contains(s.Id)).Select(s => new { s.Id, s.Name }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(static r => r.Id, static r => r.Name);
    }

    /// <summary>
    /// 所属账号的登录名
    /// </summary>
    /// <param name="userIds">账号 ID，可以重复</param>
    /// <param name="context">调用上下文，决定看哪一侧</param>
    /// <returns>账号 ID 到登录名；这一侧看不到的不在里面</returns>
    private async Task<Dictionary<Guid, string>> UserNamesAsync(IEnumerable<Guid> userIds, InvocationContext context)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var found = await users.FindInSideAsync(WebhookSubscriptionService.SideOf(context), ids, context.CancellationToken).ConfigureAwait(false);
        return found.ToDictionary(static p => p.Key, static p => p.Value.UserName);
    }

    /// <summary>
    /// 解析逗号分隔的枚举名
    /// </summary>
    /// <remarks>
    /// 有一个不认识即为空
    /// </remarks>
    /// <param name="value">逗号分隔的枚举名，不区分大小写</param>
    /// <returns>各个取值；有不认识的或一个都没写为空</returns>
    private static List<TEnum>? EnumsOf<TEnum>(string value)
        where TEnum : struct, Enum
    {
        var values = new List<TEnum>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse<TEnum>(part, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return null;
            }

            values.Add(parsed);
        }

        return values.Count == 0 ? null : values;
    }

    /// <summary>
    /// 筛选不支持的错误
    /// </summary>
    /// <param name="filter">筛选条件</param>
    /// <returns><c>OPENPLATFORM_VALIDATION_013</c></returns>
    private static Error Unsupported(PageFilter filter)
        => Error.Validation(OpenPlatformErrors.QueryUnsupported, OpenPlatformMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));

    /// <summary>
    /// 排序字段不支持的错误
    /// </summary>
    /// <param name="field">排序字段</param>
    /// <returns><c>OPENPLATFORM_VALIDATION_013</c></returns>
    private static Error SortUnsupported(string field)
        => Error.Validation(OpenPlatformErrors.QueryUnsupported, OpenPlatformMessages.SortUnsupported, MessageArguments.Of(("field", field)));

    /// <summary>
    /// 两个下界里较晚的
    /// </summary>
    /// <param name="current">已有的下界，还没有为空</param>
    /// <param name="value">新的下界</param>
    /// <returns>较晚的那个</returns>
    private static DateTime Later(DateTime? current, DateTime value) => current is { } c && c > value ? c : value;

    /// <summary>
    /// 两个上界里较早的
    /// </summary>
    /// <param name="current">已有的上界，还没有为空</param>
    /// <param name="value">新的上界</param>
    /// <returns>较早的那个</returns>
    private static DateTime Earlier(DateTime? current, DateTime value) => current is { } c && c < value ? c : value;
}
