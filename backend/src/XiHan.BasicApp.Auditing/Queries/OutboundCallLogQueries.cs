// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Auditing.Operations.OutboundCallLogs;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Auditing.Queries;

/// <summary>
/// 出站调用日志查询
/// </summary>
/// <remarks>
/// 关键字匹配地址、目标主机、业务键与客户端；另有筛选 <c>client</c>、<c>method</c>、<c>host</c>、<c>businessKey</c>、<c>statusCode</c>、<c>succeeded</c>、
/// <c>durationMs</c>（ge / le）；另有排序 <c>durationMs</c>、<c>statusCode</c>、<c>host</c>。列表项不含正文摘要，详情才有
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
public sealed class OutboundCallLogQueries(SqlSugarUnitOfWork unitOfWork) : AuditLogQueries<SysOutboundCallLog, OutboundCallLogResponse, OutboundCallLogDetailResponse>(unitOfWork)
{
    /// <inheritdoc />
    protected override ISugarQueryable<SysOutboundCallLog> ApplyKeyword(ISugarQueryable<SysOutboundCallLog> query, string keyword)
        => query.Where(e => e.Url.Contains(keyword) || e.Host.Contains(keyword) || e.Client.Contains(keyword) || (e.BusinessKey != null && e.BusinessKey.Contains(keyword)));

    /// <inheritdoc />
    protected override Result<ISugarQueryable<SysOutboundCallLog>> ApplyFilter(ISugarQueryable<SysOutboundCallLog> query, string field, string op, string value)
        => (field, op) switch
        {
            ("client", "eq") => Result.Success(query.Where(e => e.Client == value)),
            ("method", "eq") => Result.Success(query.Where(e => e.Method == value)),
            ("host", "eq") => Result.Success(query.Where(e => e.Host == value)),
            ("businessKey", "eq") => Result.Success(query.Where(e => e.BusinessKey == value)),
            ("statusCode", "eq") => int.TryParse(value, out var status) ? Result.Success(query.Where(e => e.StatusCode == status)) : InvalidValue(field, value),
            ("succeeded", "eq") => bool.TryParse(value, out var succeeded) ? Result.Success(query.Where(e => e.Succeeded == succeeded)) : InvalidValue(field, value),
            ("durationMs", "ge") => long.TryParse(value, out var min) ? Result.Success(query.Where(e => e.DurationMs >= min)) : InvalidValue(field, value),
            ("durationMs", "le") => long.TryParse(value, out var max) ? Result.Success(query.Where(e => e.DurationMs <= max)) : InvalidValue(field, value),
            _ => Unsupported(),
        };

    /// <inheritdoc />
    protected override ISugarQueryable<SysOutboundCallLog>? ApplySort(ISugarQueryable<SysOutboundCallLog> query, string field, OrderByType direction)
        => field switch
        {
            "durationMs" => query.OrderBy(e => e.DurationMs, direction),
            "statusCode" => query.OrderBy(e => e.StatusCode, direction),
            "host" => query.OrderBy(e => e.Host, direction),
            _ => null,
        };

    /// <inheritdoc />
    protected override OutboundCallLogResponse MapItem(SysOutboundCallLog entity) => OutboundCallLogResponse.From(entity);

    /// <inheritdoc />
    protected override OutboundCallLogDetailResponse MapDetail(SysOutboundCallLog entity) => OutboundCallLogDetailResponse.From(entity);
}
