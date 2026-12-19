// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using SqlSugar;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Auditing.Operations.OperationLogs;
using XiHan.BasicApp.Auditing.Operations.Traces;
using XiHan.BasicApp.Contracts;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Queries;

/// <summary>
/// 链路聚合查询
/// </summary>
/// <remarks>
/// 按维度在当前一侧的八类分表日志里各取至多「每类上限 + 1」条（多取一条判断截断），再取操作日志——维度是 trace-id 或用户时直接按列查，
/// 其余维度（登录名、会话、客户端地址）操作日志没有对应的列，就按其他日志里出现过的 trace-id 去取。合并后按发生时间正序
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
/// <param name="operations">操作日志查询</param>
public sealed class TraceQueries(SqlSugarUnitOfWork unitOfWork, OperationLogQueries operations)
{
    /// <summary>
    /// 按 trace-id 反查操作日志时最多带多少个 trace-id
    /// </summary>
    private const int MaxTraceIds = 500;

    private static readonly DateTime _earliest = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// 取时间线
    /// </summary>
    /// <param name="request">查询维度与取值、时间范围、日志类型与每类上限</param>
    /// <param name="context">调用上下文</param>
    /// <returns>时间线、各类条数与是否截断；维度取值或时间范围不合法为失败</returns>
    public async ValueTask<Result<TraceTimelineResponse>> TimelineAsync(TraceTimelineRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var value = request.Value.Trim();
        if (value.Length == 0)
        {
            return Error.Validation(AuditingErrors.TraceQueryInvalid, AuditingMessages.TraceValueRequired);
        }

        if (request.From is { } from && request.To is { } to && from > to)
        {
            return Error.Validation(AuditingErrors.TraceQueryInvalid, AuditingMessages.TraceRangeInvalid);
        }

        // 用户与会话两个维度的列是 GUID，先解析好；其余维度按文本比
        Guid? id = null;
        if (request.Dimension is TraceDimension.UserId or TraceDimension.SessionId)
        {
            if (!Guid.TryParse(value, out var parsed))
            {
                return Error.Validation(AuditingErrors.FilterValueInvalid, AuditingMessages.FilterValueInvalid, MessageArguments.Of(("field", "value"), ("value", value)));
            }

            id = parsed;
        }

        // 没选日志类型就是全部类型
        var wanted = request.LogTypes is { Count: > 0 } types ? types.ToHashSet() : Enum.GetValues<TraceLogType>().ToHashSet();
        var take = request.MaxPerType;
        var items = new List<TraceTimelineItem>();
        var counts = new List<TraceTypeCount>();
        var truncated = false;
        var traces = new HashSet<string>(StringComparer.Ordinal);

        // 取一类分表日志：记下出现过的 trace-id，选中的类型再并进时间线
        async Task CollectAsync<TEntity>(TraceLogType type, Func<TEntity, TraceTimelineItem> map)
            where TEntity : AuditLogRecord, new()
        {
            // 操作日志要靠其他日志里的 trace-id 反查时，其他类型即使没被选中也要取来收集 trace-id
            var needed = wanted.Contains(type);
            if (!needed && !(wanted.Contains(TraceLogType.Operation) && NeedsTraceLookup(request.Dimension)))
            {
                return;
            }

            // 比上限多取一条，取满了就说明被截断
            var rows = await FetchAsync<TEntity>(request, value, id, take + 1, context).ConfigureAwait(false);
            foreach (var row in rows)
            {
                if (traces.Count < MaxTraceIds && row.TraceId.Length > 0)
                {
                    traces.Add(row.TraceId);
                }
            }

            // 没被选中的类型只为收集 trace-id 而取，不进时间线
            if (!needed)
            {
                return;
            }

            truncated |= rows.Count > take;
            var kept = rows.Take(take).Select(map).ToList();
            items.AddRange(kept);
            counts.Add(new TraceTypeCount(type, kept.Count));
        }

        await CollectAsync<SysAccessLog>(TraceLogType.Access, AccessItem).ConfigureAwait(false);
        await CollectAsync<SysOpenApiLog>(TraceLogType.OpenApi, OpenApiItem).ConfigureAwait(false);
        await CollectAsync<SysLoginLog>(TraceLogType.Login, LoginItem).ConfigureAwait(false);
        await CollectAsync<SysExceptionLog>(TraceLogType.Exception, ExceptionItem).ConfigureAwait(false);
        await CollectAsync<SysDiffLog>(TraceLogType.Diff, DiffItem).ConfigureAwait(false);
        await CollectAsync<SysPermissionChangeLog>(TraceLogType.PermissionChange, PermissionChangeItem).ConfigureAwait(false);
        await CollectAsync<SysConditionHit>(TraceLogType.ConditionHit, ConditionHitItem).ConfigureAwait(false);
        await CollectAsync<SysOutboundCallLog>(TraceLogType.Outbound, OutboundItem).ConfigureAwait(false);

        // 操作日志放最后：登录名、会话与地址这几个维度要用前面收集到的 trace-id 去反查
        if (wanted.Contains(TraceLogType.Operation))
        {
            var rows = request.Dimension switch
            {
                TraceDimension.TraceId => await operations.ListByTracesAsync([value], take + 1, context).ConfigureAwait(false),
                TraceDimension.UserId => await operations.ListByUserAsync(id!.Value, request.From, request.To, take + 1, context).ConfigureAwait(false),
                _ => await operations.ListByTracesAsync(traces, take + 1, context).ConfigureAwait(false),
            };
            truncated |= rows.Count > take;
            // 按 trace-id 取时没带时间条件，这里再按时间范围筛一遍
            var kept = rows.Take(take).Where(r => Within(r.OccurredAt, request)).Select(OperationItem).ToList();
            items.AddRange(kept);
            counts.Add(new TraceTypeCount(TraceLogType.Operation, kept.Count));
        }

        var ordered = items.OrderBy(static i => i.OccurredAt).ThenBy(static i => i.LogType).ToList();
        return new TraceTimelineResponse(ordered, counts.OrderBy(static c => c.LogType).ToList(), truncated, ordered.Count);
    }

    /// <summary>
    /// 操作日志是否要靠 trace-id 反查
    /// </summary>
    /// <param name="dimension">查询维度</param>
    /// <returns>操作日志没有这个维度对应的列为真</returns>
    private static bool NeedsTraceLookup(TraceDimension dimension) => dimension is not (TraceDimension.TraceId or TraceDimension.UserId);

    /// <summary>
    /// 时刻是否落在请求的时间范围内
    /// </summary>
    /// <param name="at">时刻</param>
    /// <param name="request">时间线请求</param>
    /// <returns>两端都含，没给的一端不限</returns>
    private static bool Within(DateTimeOffset at, TraceTimelineRequest request)
        => (request.From is not { } from || at >= from) && (request.To is not { } to || at <= to);

    /// <summary>
    /// 按维度取当前一侧的一类分表日志
    /// </summary>
    /// <param name="request">时间线请求，从中取维度与时间范围</param>
    /// <param name="value">维度取值的文本</param>
    /// <param name="id">维度取值的 GUID，只有用户与会话维度才有</param>
    /// <param name="take">最多取几条</param>
    /// <param name="context">调用上下文</param>
    /// <returns>日志，按发生时间正序</returns>
    private async Task<List<TEntity>> FetchAsync<TEntity>(TraceTimelineRequest request, string value, Guid? id, int take, InvocationContext context)
        where TEntity : AuditLogRecord, new()
    {
        var tenant = context.GetSecurity().Tenant?.Id ?? TenantIds.Platform;
        var query = unitOfWork.ConnectionFor(typeof(TEntity)).Queryable<TEntity>().Where(e => e.TenantId == tenant).Where(DimensionOf<TEntity>(request.Dimension, value, id));
        DateTime? from = request.From?.UtcDateTime;
        DateTime? to = request.To?.UtcDateTime;
        if (from is { } begin)
        {
            query = query.Where(e => e.OccurredAt >= begin);
        }

        if (to is { } end)
        {
            query = query.Where(e => e.OccurredAt <= end);
        }

        // 给了时间范围就只扫对应的月表，没给只能扫全部
        query = from is null && to is null ? query.SplitTable() : query.SplitTable(from ?? _earliest, to ?? DateTime.UtcNow.AddYears(1));
        return await query.OrderBy(e => e.OccurredAt, OrderByType.Asc).Take(take).ToListAsync(context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 查询维度对应的筛选条件
    /// </summary>
    /// <param name="dimension">查询维度</param>
    /// <param name="value">维度取值的文本</param>
    /// <param name="id">维度取值的 GUID，只有用户与会话维度才有</param>
    /// <returns>筛选表达式</returns>
    private static Expression<Func<TEntity, bool>> DimensionOf<TEntity>(TraceDimension dimension, string value, Guid? id)
        where TEntity : AuditLogRecord
        => dimension switch
        {
            TraceDimension.TraceId => e => e.TraceId == value,
            TraceDimension.UserId => e => e.UserId == id,
            TraceDimension.UserName => e => e.UserName == value,
            TraceDimension.SessionId => e => e.SessionId == id,
            _ => e => e.ClientIp == value,
        };

    /// <summary>
    /// 把库里读出的 UTC 时间转成带偏移的时刻
    /// </summary>
    /// <param name="value">库里读出的时间，口径是 UTC</param>
    /// <returns>同一时刻，偏移为零</returns>
    private static DateTimeOffset At(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>
    /// 拼一条时间线条目，公共列取自日志
    /// </summary>
    /// <param name="type">日志类型</param>
    /// <param name="log">日志</param>
    /// <param name="title">标题</param>
    /// <param name="summary">摘要，没有为空</param>
    /// <param name="status">状态</param>
    /// <param name="method">请求方法，没有为空</param>
    /// <param name="path">请求路径，没有为空</param>
    /// <param name="statusCode">HTTP 状态码，没有为空</param>
    /// <param name="durationMs">耗时（毫秒），没有为空</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem Item(TraceLogType type, AuditLogRecord log, string title, string? summary, TraceItemStatus status, string? method = null, string? path = null, int? statusCode = null, long? durationMs = null)
        => new(type, log.Id, At(log.OccurredAt), title, summary, status, log.TraceId, log.UserId, log.UserName, log.SessionId, log.ClientIp, method, path, statusCode, durationMs);

    /// <summary>
    /// 访问日志的时间线条目
    /// </summary>
    /// <remarks>
    /// 服务端故障算失败，其余没成功的（未认证、越权、找不到、业务失败）算警告
    /// </remarks>
    /// <param name="log">访问日志</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem AccessItem(SysAccessLog log)
        => Item(TraceLogType.Access, log, log.OperationId, log.ErrorCode ?? log.Path, log.Result switch
        {
            AccessResult.Success => TraceItemStatus.Success,
            AccessResult.ServerError => TraceItemStatus.Failure,
            _ => TraceItemStatus.Warning,
        }, log.Method, log.Path, log.StatusCode, log.DurationMs);

    /// <summary>
    /// 出站调用日志的时间线条目
    /// </summary>
    /// <param name="log">出站调用日志</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem OutboundItem(SysOutboundCallLog log)
        => Item(TraceLogType.Outbound, log, log.Host, log.Error ?? log.Client, log.Succeeded ? TraceItemStatus.Success : TraceItemStatus.Failure, log.Method, log.Url, log.StatusCode, log.DurationMs);

    /// <summary>
    /// 开放接口日志的时间线条目
    /// </summary>
    /// <param name="log">开放接口日志</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem OpenApiItem(SysOpenApiLog log)
        => Item(TraceLogType.OpenApi, log, log.Path, log.ErrorCode ?? log.ClientId, log.Succeeded ? TraceItemStatus.Success : TraceItemStatus.Failure, log.Method, log.Path, log.StatusCode, log.DurationMs);

    /// <summary>
    /// 登录日志的时间线条目
    /// </summary>
    /// <remarks>
    /// 登录失败算警告，不算失败
    /// </remarks>
    /// <param name="log">登录日志</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem LoginItem(SysLoginLog log)
        => Item(TraceLogType.Login, log, log.Event.ToString(), log.ErrorCode ?? log.Detail, log.Succeeded ? TraceItemStatus.Success : TraceItemStatus.Warning);

    /// <summary>
    /// 异常日志的时间线条目
    /// </summary>
    /// <param name="log">异常日志</param>
    /// <returns>时间线条目，摘要是截短的异常消息</returns>
    private static TraceTimelineItem ExceptionItem(SysExceptionLog log)
        => Item(TraceLogType.Exception, log, log.ExceptionType, log.Message.Length > 256 ? log.Message[..256] : log.Message, TraceItemStatus.Failure, log.Method, log.Path);

    /// <summary>
    /// 数据变更日志的时间线条目
    /// </summary>
    /// <param name="log">数据变更日志</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem DiffItem(SysDiffLog log)
        => Item(TraceLogType.Diff, log, log.EntityType, log.EntityId, TraceItemStatus.Info);

    /// <summary>
    /// 权限变更日志的时间线条目
    /// </summary>
    /// <remarks>
    /// 摘要按角色、目标用户、套餐的次序取第一个有值的
    /// </remarks>
    /// <param name="log">权限变更日志</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem PermissionChangeItem(SysPermissionChangeLog log)
        => Item(TraceLogType.PermissionChange, log, log.ChangeType.ToString(), log.RoleName ?? log.TargetUserName ?? log.EditionCode, TraceItemStatus.Info);

    /// <summary>
    /// 条件命中记录的时间线条目
    /// </summary>
    /// <remarks>
    /// 拦下请求的算警告，没拦的只是信息
    /// </remarks>
    /// <param name="log">条件命中记录</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem ConditionHitItem(SysConditionHit log)
        => Item(TraceLogType.ConditionHit, log, log.PolicyCode, log.PolicyName, log.IsBlocked ? TraceItemStatus.Warning : TraceItemStatus.Info, log.Method, log.Path);

    /// <summary>
    /// 操作日志的时间线条目
    /// </summary>
    /// <param name="log">操作日志的列表项</param>
    /// <returns>时间线条目</returns>
    private static TraceTimelineItem OperationItem(OperationLogResponse log)
        => new(TraceLogType.Operation, log.Id, log.OccurredAt, log.OperationId, log.ErrorCode ?? log.Resource, log.Succeeded ? TraceItemStatus.Success : TraceItemStatus.Failure, log.TraceId, log.UserId, log.UserName, log.SessionId, null, null, null, null, log.DurationMs);
}
