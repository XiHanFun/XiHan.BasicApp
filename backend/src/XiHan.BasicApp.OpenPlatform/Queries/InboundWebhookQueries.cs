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

    private static readonly DateTime _earliest = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// 分页列出
    /// </summary>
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
        foreach (var filter in request.Filters)
        {
            var value = filter.Value?.Trim() ?? string.Empty;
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
    public async ValueTask<Result<InboundWebhookDetailResponse>> GetAsync(Guid id, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var query = Client.Queryable<SysInboundWebhook>().Where(e => e.Id == id);
        query = InboundWebhookCodec.ReceivedAtOf(id) is { } at ? query.SplitTable(at.AddSeconds(-1), at.AddSeconds(1)) : query.SplitTable();
        var rows = await query.Take(1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return rows.Count == 0
            ? Error.NotFound(OpenPlatformErrors.InboundWebhookNotFound, OpenPlatformMessages.InboundWebhookNotFound, MessageArguments.Of(("id", id)))
            : InboundWebhookDetailResponse.From(rows[0]);
    }

    private ISqlSugarClient Client => unitOfWork.ConnectionFor(typeof(SysInboundWebhook));

    /// <summary>
    /// 解析逗号分隔的状态名
    /// </summary>
    /// <remarks>
    /// 有一个不认识即为空
    /// </remarks>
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

    private static Error Unsupported(PageFilter filter)
        => Error.Validation(OpenPlatformErrors.QueryUnsupported, OpenPlatformMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));

    private static DateTime Later(DateTime? current, DateTime value) => current is { } c && c > value ? c : value;

    private static DateTime Earlier(DateTime? current, DateTime value) => current is { } c && c < value ? c : value;
}
