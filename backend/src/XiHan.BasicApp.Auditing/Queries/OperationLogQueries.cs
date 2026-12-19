// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Auditing.Operations.OperationLogs;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Auditing.Database.Trail;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Queries;

/// <summary>
/// 操作日志查询
/// </summary>
/// <remarks>
/// SqlSugar 直查框架 <c>Auditing.Database</c> 的 <c>AuditRecord</c> 表，它不分表、不实现 <c>IMultiTenant</c>
/// 租户主体只看本租户的记录，平台主体只看没有租户的记录。关键字匹配操作 ID、资源与错误码；筛选 <c>occurredAt</c>（ge / gt / le / lt）、<c>operationId</c>（eq / contains）、
/// <c>succeeded</c>、<c>errorCode</c>、<c>traceId</c>、<c>userId</c>；排序 <c>occurredAt</c>（缺省倒序）、<c>operationId</c>
/// 列表要页码与总数，框架查询契约 <c>IAuditTrail</c> 只有按写入序号的续页，所以列表页走表本身（ADR-0028 写明表结构归应用登记）
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
public sealed class OperationLogQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldOccurredAt = "occurredAt";
    private const string FieldOperationId = "operationId";

    /// <summary>
    /// 分页列出操作日志
    /// </summary>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页操作日志与总数；筛选或排序不支持、筛选值不合法为失败</returns>
    public async ValueTask<Result<PageResult<OperationLogResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = Scope(context);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(r => r.Action.Contains(keyword) || (r.Resource != null && r.Resource.Contains(keyword)) || (r.ErrorCode != null && r.ErrorCode.Contains(keyword)));
        }

        // 筛选逐个叠加，有一个不支持或不合法就整个失败，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没指定排序就按时间倒序，同一时刻再按写入序号
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(r => r.Timestamp, OrderByType.Desc).OrderBy(r => r.Sequence, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldOccurredAt => query.OrderBy(r => r.Timestamp, direction),
                FieldOperationId => query.OrderBy(r => r.Action, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(AuditingErrors.QueryUnsupported, AuditingMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<OperationLogResponse>(rows.Select(r => Item(r, context)).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 按主键取一条操作日志
    /// </summary>
    /// <remarks>
    /// 不在当前一侧即找不到
    /// </remarks>
    /// <param name="id">审计记录主键</param>
    /// <param name="context">调用上下文</param>
    /// <returns>操作日志详情，找不到为失败</returns>
    public async ValueTask<Result<OperationLogDetailResponse>> GetAsync(Guid id, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var record = await Scope(context).Where(r => r.Id == id).FirstAsync(context.CancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return Error.NotFound(AuditingErrors.LogNotFound, AuditingMessages.LogNotFound, MessageArguments.Of(("id", id)));
        }

        // 详情是列表项再加上 User-Agent、写入序号与细节原文
        var item = Item(record, context);
        return new OperationLogDetailResponse(item.Id, item.OccurredAt, item.TraceId, item.UserId, item.UserName, item.SessionId, item.OperationId, item.Description, item.Succeeded, item.ErrorCode, item.ErrorMessage, item.Resource, item.DurationMs, item.ClientIp, item.Browser, item.Os, item.Device, item.Location, DetailText(record.DetailsJson, "userAgent"), record.Sequence, record.DetailsJson);
    }

    /// <summary>
    /// 按 trace-id 取当前一侧的记录（链路聚合用），按写入序号正序
    /// </summary>
    /// <param name="traceIds">要查的 trace-id</param>
    /// <param name="from">起始时间（含），为空不限</param>
    /// <param name="to">截止时间（含），为空不限</param>
    /// <param name="take">最多取几条</param>
    /// <param name="context">调用上下文</param>
    /// <returns>列表项，没有给 trace-id 为空列表</returns>
    public async Task<IReadOnlyList<OperationLogResponse>> ListByTracesAsync(IReadOnlyCollection<string> traceIds, DateTimeOffset? from, DateTimeOffset? to, int take, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(traceIds);
        ArgumentNullException.ThrowIfNull(context);
        if (traceIds.Count == 0)
        {
            return [];
        }

        var ids = traceIds.ToArray();
        var rows = await Between(Scope(context).Where(r => ids.Contains(r.TraceId)), from, to).OrderBy(r => r.Sequence, OrderByType.Asc).Take(take).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return rows.Select(r => Item(r, context)).ToList();
    }

    /// <summary>
    /// 按用户取当前一侧的记录（链路聚合用），按写入序号正序
    /// </summary>
    /// <param name="userId">用户 ID</param>
    /// <param name="from">起始时间（含），为空不限</param>
    /// <param name="to">截止时间（含），为空不限</param>
    /// <param name="take">最多取几条</param>
    /// <param name="context">调用上下文</param>
    /// <returns>列表项</returns>
    public async Task<IReadOnlyList<OperationLogResponse>> ListByUserAsync(Guid userId, DateTimeOffset? from, DateTimeOffset? to, int take, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 审计记录的主体标识存成带连字符的文本，先转成同样的写法再比
        var principal = userId.ToString("D");
        var rows = await Between(Scope(context).Where(r => r.PrincipalId == principal), from, to).OrderBy(r => r.Sequence, OrderByType.Asc).Take(take).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        return rows.Select(r => Item(r, context)).ToList();
    }

    /// <summary>
    /// 操作所属资源的显示名
    /// </summary>
    /// <remarks>
    /// 与接口文档的资源标签同名，按调用方的区域取；没有标签的（插件的操作）给资源段本身
    /// </remarks>
    /// <param name="operationId">操作 ID</param>
    /// <param name="context">当前调用</param>
    /// <returns>资源的显示名</returns>
    internal static string ResourceNameOf(string operationId, InvocationContext context)
    {
        var resource = OperationId.ResourceOf(operationId);
        return Localized("openapi.tags." + resource.Replace('-', '_') + ".name", context) ?? resource;
    }

    /// <summary>
    /// 当前一侧的操作日志
    /// </summary>
    /// <remarks>
    /// 平台一侧的记录没有租户，按租户列为空取
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>只含这一侧记录的查询</returns>
    private ISugarQueryable<AuditRecord> Scope(InvocationContext context)
    {
        var client = unitOfWork.ConnectionFor(typeof(AuditRecord));
        return context.GetSecurity().Tenant?.Id is { } tenant
            ? client.Queryable<AuditRecord>().Where(r => r.TenantId == tenant)
            : client.Queryable<AuditRecord>().Where(r => r.TenantId == null);
    }

    /// <summary>
    /// 给查询加上时间范围
    /// </summary>
    /// <remarks>
    /// 要在取前几条之前加上，范围外的才不会占掉名额
    /// </remarks>
    /// <param name="query">已施加前面各条件的查询</param>
    /// <param name="from">起始时间（含），为空不限</param>
    /// <param name="to">截止时间（含），为空不限</param>
    /// <returns>加上时间范围的查询</returns>
    private static ISugarQueryable<AuditRecord> Between(ISugarQueryable<AuditRecord> query, DateTimeOffset? from, DateTimeOffset? to)
    {
        if (from is { } begin)
        {
            query = query.Where(r => r.Timestamp >= begin);
        }

        if (to is { } end)
        {
            query = query.Where(r => r.Timestamp <= end);
        }

        return query;
    }

    /// <summary>
    /// 给查询加上一个筛选
    /// </summary>
    /// <param name="query">已施加前面各条件的查询</param>
    /// <param name="filter">筛选</param>
    /// <returns>加上条件的查询；字段或运算符不支持、值不合法为失败</returns>
    private static Result<ISugarQueryable<AuditRecord>> Apply(ISugarQueryable<AuditRecord> query, PageFilter filter)
    {
        var value = filter.Value?.Trim() ?? string.Empty;
        // 发生时间按区间筛，值先解析成时刻，没写时区的当 UTC
        if (string.Equals(filter.Field, FieldOccurredAt, StringComparison.Ordinal))
        {
            if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
            {
                return Invalid(filter, value);
            }

            return filter.Operator switch
            {
                "ge" => Result.Success(query.Where(r => r.Timestamp >= at)),
                "gt" => Result.Success(query.Where(r => r.Timestamp > at)),
                "le" => Result.Success(query.Where(r => r.Timestamp <= at)),
                "lt" => Result.Success(query.Where(r => r.Timestamp < at)),
                _ => Unsupported(filter),
            };
        }

        // 其余字段连同运算符一起认，没列出的组合就是不支持
        return (filter.Field, filter.Operator) switch
        {
            (FieldOperationId, "eq") => Result.Success(query.Where(r => r.Action == value)),
            (FieldOperationId, "contains") => Result.Success(query.Where(r => r.Action.Contains(value))),
            ("succeeded", "eq") => bool.TryParse(value, out var succeeded) ? Result.Success(query.Where(r => r.Succeeded == succeeded)) : Invalid(filter, value),
            ("errorCode", "eq") => Result.Success(query.Where(r => r.ErrorCode == value)),
            ("traceId", "eq") => Result.Success(query.Where(r => r.TraceId == value)),
            ("userId", "eq") => Guid.TryParse(value, out var userId) ? Result.Success(ByPrincipal(query, userId)) : Invalid(filter, value),
            _ => Unsupported(filter),
        };
    }

    /// <summary>
    /// 把审计记录投影成列表项
    /// </summary>
    /// <remarks>
    /// 登录名、会话、耗时与写入时记下的客户端信息取细节；描述是操作的本地化标题（与 OpenAPI 摘要同一个键，取不到为空）；
    /// 有消息键的错误按调用方语言重新渲染（错误细节列就是模板参数），字面错误用落库时的文本
    /// </remarks>
    /// <param name="record">审计记录</param>
    /// <param name="context">调用上下文</param>
    /// <returns>列表项</returns>
    private static OperationLogResponse Item(AuditRecord record, InvocationContext context)
    {
        string? userName = null;
        Guid? sessionId = null;
        long? durationMs = null;
        string? clientIp = null;
        string? browser = null;
        string? os = null;
        string? device = null;
        string? location = null;
        // 客户端信息、会话与耗时都在细节 JSON 里，少了哪一项就留空
        if (record.DetailsJson is { Length: > 0 } json)
        {
            using var details = JsonDocument.Parse(json);
            var root = details.RootElement;
            userName = Text(root, "userName");
            clientIp = Text(root, "clientIp");
            browser = Text(root, "browser");
            os = Text(root, "os");
            device = Text(root, "device");
            location = Text(root, "location");

            if (root.TryGetProperty("sessionId", out var session) && session.ValueKind == JsonValueKind.String && Guid.TryParse(session.GetString(), out var parsed))
            {
                sessionId = parsed;
            }

            if (root.TryGetProperty("durationMs", out var duration) && duration.TryGetInt64(out var ms))
            {
                durationMs = ms;
            }
        }

        var message = record.Succeeded
            ? null
            : record.ErrorMessageKey is { } key ? context.Localize(key, ArgumentsOf(record.ErrorDetailsJson)) : record.ErrorMessage;
        return new OperationLogResponse(
            record.Id,
            record.Timestamp,
            record.TraceId,
            Guid.TryParse(record.PrincipalId, out var userId) ? userId : null,
            userName,
            sessionId,
            record.Action,
            TitleOf(record.Action, context),
            record.Succeeded,
            record.ErrorCode,
            message,
            record.Resource,
            durationMs,
            clientIp,
            browser,
            os,
            device,
            location);
    }

    /// <summary>
    /// 操作的本地化标题
    /// </summary>
    /// <remarks>
    /// 键为操作 ID（<c>-</c> 换成 <c>_</c>）加 <c>.title</c>，按调用方的区域取，回退链用尽仍没有即为空
    /// </remarks>
    /// <param name="operationId">操作 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>本地化标题，没有为空</returns>
    private static string? TitleOf(string operationId, InvocationContext context)
        => Localized(operationId.Replace('-', '_') + ".title", context);

    /// <summary>
    /// 按调用方的区域取一条消息
    /// </summary>
    /// <param name="key">消息键</param>
    /// <param name="context">调用上下文</param>
    /// <returns>消息文本；没装本地化、定不出区域或没有这个键都为空</returns>
    private static string? Localized(string key, InvocationContext context)
    {
        var localizer = context.Services.GetService<IMessageLocalizer>();
        var locale = localizer?.Options.Resolve(context);
        return localizer is not null && locale is not null && localizer.Resolve(key, locale, null).TryGetValue(out var text) ? text.Text : null;
    }

    /// <summary>
    /// 取 JSON 对象里的一个文本属性
    /// </summary>
    /// <param name="root">JSON 对象</param>
    /// <param name="name">属性名</param>
    /// <returns>没有这个属性或它不是文本为空</returns>
    private static string? Text(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// 取细节里的一项文本
    /// </summary>
    /// <param name="json">细节列的 JSON，可为空</param>
    /// <param name="name">属性名</param>
    /// <returns>没有细节或没有这一项为空</returns>
    private static string? DetailText(string? json, string name)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        using var details = JsonDocument.Parse(json);
        return Text(details.RootElement, name);
    }

    /// <summary>
    /// 把落库的错误细节还原成消息模板参数
    /// </summary>
    /// <param name="json">错误细节列的 JSON 对象，可为空</param>
    /// <returns>参数名到值，没有细节为空</returns>
    private static Dictionary<string, object?>? ArgumentsOf(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            // 标量还原成原来的类型，嵌套的对象与数组留着 JSON 原文
            arguments[property.Name] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.TryGetInt64(out var integer) ? integer : property.Value.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => property.Value.GetRawText(),
            };
        }

        return arguments;
    }

    /// <summary>
    /// 按用户筛审计记录
    /// </summary>
    /// <remarks>
    /// 主体标识列存的是带连字符的文本，先转成同样的写法再比
    /// </remarks>
    /// <param name="query">已施加前面各条件的查询</param>
    /// <param name="userId">用户 ID</param>
    /// <returns>加上用户条件的查询</returns>
    private static ISugarQueryable<AuditRecord> ByPrincipal(ISugarQueryable<AuditRecord> query, Guid userId)
    {
        var principal = userId.ToString("D");
        return query.Where(r => r.PrincipalId == principal);
    }

    /// <summary>
    /// 筛选值不合法的错误
    /// </summary>
    /// <param name="filter">出错的筛选</param>
    /// <param name="value">去掉首尾空白的筛选值</param>
    /// <returns>带字段与值的校验错误</returns>
    private static Error Invalid(PageFilter filter, string value)
        => Error.Validation(AuditingErrors.FilterValueInvalid, AuditingMessages.FilterValueInvalid, MessageArguments.Of(("field", filter.Field), ("value", value)));

    /// <summary>
    /// 不支持这个筛选的错误
    /// </summary>
    /// <param name="filter">出错的筛选</param>
    /// <returns>带字段与运算符的校验错误</returns>
    private static Error Unsupported(PageFilter filter)
        => Error.Validation(AuditingErrors.QueryUnsupported, AuditingMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
}
