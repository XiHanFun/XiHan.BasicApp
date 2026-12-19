// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.BasicApp.OpenPlatform.Operations.InboundWebhooks;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Queries;

/// <summary>
/// 入站报文查询
/// </summary>
/// <remarks>
/// 关键字匹配类型、子路径、业务键、来源地址与操作 ID；筛选 <c>receivedAt</c>（ge / gt / le / lt，据此限定扫描的月表）、<c>kind</c>、<c>method</c>、<c>status</c>（eq / in）、
/// <c>businessKey</c>、<c>remoteAddress</c>、<c>operationId</c>、<c>traceId</c>；排序 <c>receivedAt</c>、<c>attempts</c>、<c>bodySize</c>、<c>kind</c>，缺省按接收时间倒序
/// 列表不取请求头、请求体与原值，详情才有；详情的请求体按内容类型打码后的展示
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
public sealed class InboundWebhookQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldReceivedAt = "receivedAt";

    /// <summary>
    /// 只限定了结束时间时扫描的起点，早于任何月表
    /// </summary>
    private static readonly DateTime _earliest = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// 分页列出
    /// </summary>
    /// <param name="request">分页请求（关键字、筛选、排序）</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页报文；筛选或排序不支持为失败</returns>
    public async ValueTask<Result<PageResult<InboundWebhookResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = Client.Queryable<SysInboundWebhook>();
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(e => e.Kind.Contains(keyword) || e.Subpath.Contains(keyword) || (e.BusinessKey != null && e.BusinessKey.Contains(keyword)) || (e.RemoteAddress != null && e.RemoteAddress.Contains(keyword)) || (e.OperationId != null && e.OperationId.Contains(keyword)));
        }

        DateTime? from = null;
        DateTime? to = null;
        // 逐条套上筛选，不认识的字段、运算符或取值直接报错，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var value = filter.Value?.Trim() ?? string.Empty;
            // 接收时间除了过滤行，还攒出起止范围，用来限定扫哪几张月表
            if (string.Equals(filter.Field, FieldReceivedAt, StringComparison.Ordinal))
            {
                if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) || filter.Operator is not ("ge" or "gt" or "le" or "lt"))
                {
                    return Unsupported(filter);
                }

                var utc = at.UtcDateTime;
                switch (filter.Operator)
                {
                    case "ge":
                        query = query.Where(e => e.ReceivedAt >= utc);
                        from = Later(from, utc);
                        break;
                    case "gt":
                        query = query.Where(e => e.ReceivedAt > utc);
                        from = Later(from, utc);
                        break;
                    case "le":
                        query = query.Where(e => e.ReceivedAt <= utc);
                        to = Earlier(to, utc);
                        break;
                    default:
                        query = query.Where(e => e.ReceivedAt < utc);
                        to = Earlier(to, utc);
                        break;
                }

                continue;
            }

            // 别的字段只认下面这几种组合
            ISugarQueryable<SysInboundWebhook>? filtered = (filter.Field, filter.Operator) switch
            {
                ("kind", "eq") => query.Where(e => e.Kind == value),
                ("method", "eq") => query.Where(e => e.Method == value),
                ("status", "eq" or "in") when StatusesOf(value) is { } statuses => query.Where(e => statuses.Contains(e.Status)),
                ("businessKey", "eq") => query.Where(e => e.BusinessKey == value),
                ("remoteAddress", "eq") => query.Where(e => e.RemoteAddress == value),
                ("operationId", "eq") => query.Where(e => e.OperationId == value),
                ("traceId", "eq") => query.Where(e => e.TraceId == value),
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
            return new PageResult<InboundWebhookResponse>([], 0, request.Page);
        }

        // 条件都在分表之前施加（下推到每张月表再 UNION ALL），排序与分页在之后；列表不取大字段
        query = from is null && to is null ? query.SplitTable() : query.SplitTable(from ?? _earliest, to ?? DateTime.UtcNow.AddYears(1));
        query = query.Select(e => new SysInboundWebhook
        {
            Id = e.Id,
            Kind = e.Kind,
            Method = e.Method,
            Path = e.Path,
            Subpath = e.Subpath,
            BodySize = e.BodySize,
            ContentType = e.ContentType,
            RemoteAddress = e.RemoteAddress,
            ReceivedAt = e.ReceivedAt,
            TraceId = e.TraceId,
            Status = e.Status,
            Attempts = e.Attempts,
            OperationId = e.OperationId,
            BusinessKey = e.BusinessKey,
            VerifiedAt = e.VerifiedAt,
            ProcessedAt = e.ProcessedAt,
            ErrorCode = e.ErrorCode,
            ErrorMessageKey = e.ErrorMessageKey,
            ErrorMessage = e.ErrorMessage,
            ErrorDetails = e.ErrorDetails,
        });
        // 没指定排序按接收时间倒序，时刻相同再按主键，翻页才不会重复或漏掉
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(e => e.ReceivedAt, OrderByType.Desc).OrderBy(e => e.Id, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            ISugarQueryable<SysInboundWebhook>? sorted = sort.Field switch
            {
                FieldReceivedAt => query.OrderBy(e => e.ReceivedAt, direction),
                "attempts" => query.OrderBy(e => e.Attempts, direction),
                "bodySize" => query.OrderBy(e => e.BodySize, direction),
                "kind" => query.OrderBy(e => e.Kind, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(OpenPlatformErrors.QueryUnsupported, OpenPlatformMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<InboundWebhookResponse>(rows.Select(InboundWebhookResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 取一条的详情
    /// </summary>
    /// <remarks>
    /// 主键里带着接收时刻，只查所在的月表
    /// </remarks>
    /// <param name="id">报文 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>详情；不存在为 <c>OPENPLATFORM_NOTFOUND_004</c></returns>
    public async ValueTask<Result<InboundWebhookDetailResponse>> GetAsync(Guid id, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var query = Client.Queryable<SysInboundWebhook>().Where(e => e.Id == id);
        // 前后放宽一秒：有的库时间精度不到毫秒，存下的值与主键里的时刻差不过一秒；主键里没有时刻的扫全部月表
        query = InboundWebhookCodec.ReceivedAtOf(id) is { } at ? query.SplitTable(at.AddSeconds(-1), at.AddSeconds(1)) : query.SplitTable();
        var rows = await query.Take(1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return rows.Count == 0
            ? Error.NotFound(OpenPlatformErrors.InboundWebhookNotFound, OpenPlatformMessages.InboundWebhookNotFound, MessageArguments.Of(("id", id)))
            : InboundWebhookDetailResponse.From(rows[0]);
    }

    /// <summary>
    /// 入站报文表所在的连接
    /// </summary>
    private ISqlSugarClient Client => unitOfWork.ConnectionFor(typeof(SysInboundWebhook));

    /// <summary>
    /// 解析逗号分隔的状态名
    /// </summary>
    /// <remarks>
    /// 有一个不认识即为空
    /// </remarks>
    /// <param name="value">逗号分隔的状态名，不区分大小写</param>
    /// <returns>各个状态；有不认识的或一个都没写为空</returns>
    private static List<InboundWebhookStatus>? StatusesOf(string value)
    {
        var statuses = new List<InboundWebhookStatus>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse<InboundWebhookStatus>(part, ignoreCase: true, out var status) || !Enum.IsDefined(status))
            {
                return null;
            }

            statuses.Add(status);
        }

        return statuses.Count == 0 ? null : statuses;
    }

    /// <summary>
    /// 筛选不支持的错误
    /// </summary>
    /// <param name="filter">筛选条件</param>
    /// <returns><c>OPENPLATFORM_VALIDATION_013</c></returns>
    private static Error Unsupported(PageFilter filter)
        => Error.Validation(OpenPlatformErrors.QueryUnsupported, OpenPlatformMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));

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
