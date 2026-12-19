// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Auditing.Domain.Entities;

namespace XiHan.BasicApp.Auditing.Operations.OutboundCallLogs;

/// <summary>
/// 出站调用日志列表项
/// </summary>
/// <remarks>
/// 不含正文摘要，详情才有
/// </remarks>
/// <param name="Id">主键</param>
/// <param name="OccurredAt">发起时间</param>
/// <param name="TraceId">trace-id</param>
/// <param name="UserId">用户</param>
/// <param name="UserName">登录名</param>
/// <param name="SessionId">会话</param>
/// <param name="Client">发起调用的具名 HttpClient</param>
/// <param name="Method">请求方法</param>
/// <param name="Host">目标主机</param>
/// <param name="Url">请求地址（查询串已打码）</param>
/// <param name="StatusCode">响应状态码；没拿到响应为空</param>
/// <param name="Succeeded">是否拿到了 2xx 的响应</param>
/// <param name="DurationMs">耗时（毫秒）</param>
/// <param name="Error">没拿到响应时的异常</param>
/// <param name="BusinessKey">业务键</param>
public sealed record OutboundCallLogResponse(
    Guid Id,
    DateTimeOffset OccurredAt,
    string TraceId,
    Guid? UserId,
    string? UserName,
    Guid? SessionId,
    string Client,
    string Method,
    string Host,
    string Url,
    int? StatusCode,
    bool Succeeded,
    long DurationMs,
    string? Error,
    string? BusinessKey)
{
    /// <summary>
    /// 由实体投影
    /// </summary>
    /// <param name="log">出站调用日志</param>
    /// <returns>列表项</returns>
    public static OutboundCallLogResponse From(SysOutboundCallLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        return new OutboundCallLogResponse(
            log.Id,
            new DateTimeOffset(DateTime.SpecifyKind(log.OccurredAt, DateTimeKind.Utc)),
            log.TraceId,
            log.UserId,
            log.UserName,
            log.SessionId,
            log.Client,
            log.Method,
            log.Host,
            log.Url,
            log.StatusCode,
            log.Succeeded,
            log.DurationMs,
            log.Error,
            log.BusinessKey);
    }
}

/// <summary>
/// 出站调用日志详情
/// </summary>
/// <remarks>
/// 列表项的各列之外带请求与响应正文的摘要
/// </remarks>
/// <param name="Id">主键</param>
/// <param name="OccurredAt">发起时间</param>
/// <param name="TraceId">trace-id</param>
/// <param name="UserId">用户</param>
/// <param name="UserName">登录名</param>
/// <param name="SessionId">会话</param>
/// <param name="Client">发起调用的具名 HttpClient</param>
/// <param name="Method">请求方法</param>
/// <param name="Host">目标主机</param>
/// <param name="Url">请求地址（查询串已打码）</param>
/// <param name="StatusCode">响应状态码；没拿到响应为空</param>
/// <param name="Succeeded">是否拿到了 2xx 的响应</param>
/// <param name="DurationMs">耗时（毫秒）</param>
/// <param name="Error">没拿到响应时的异常</param>
/// <param name="BusinessKey">业务键</param>
/// <param name="RequestBody">请求正文摘要（打码、截断）</param>
/// <param name="ResponseBody">响应正文摘要（打码、截断）</param>
public sealed record OutboundCallLogDetailResponse(
    Guid Id,
    DateTimeOffset OccurredAt,
    string TraceId,
    Guid? UserId,
    string? UserName,
    Guid? SessionId,
    string Client,
    string Method,
    string Host,
    string Url,
    int? StatusCode,
    bool Succeeded,
    long DurationMs,
    string? Error,
    string? BusinessKey,
    string? RequestBody,
    string? ResponseBody)
{
    /// <summary>
    /// 由实体投影
    /// </summary>
    /// <param name="log">出站调用日志</param>
    /// <returns>详情，比列表项多请求与响应正文</returns>
    public static OutboundCallLogDetailResponse From(SysOutboundCallLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        var item = OutboundCallLogResponse.From(log);
        return new OutboundCallLogDetailResponse(
            item.Id,
            item.OccurredAt,
            item.TraceId,
            item.UserId,
            item.UserName,
            item.SessionId,
            item.Client,
            item.Method,
            item.Host,
            item.Url,
            item.StatusCode,
            item.Succeeded,
            item.DurationMs,
            item.Error,
            item.BusinessKey,
            log.RequestBody,
            log.ResponseBody);
    }
}

/// <summary>
/// <c>outbound-call-logs.get</c> 的请求
/// </summary>
/// <param name="Id">日志主键</param>
public sealed record GetOutboundCallLogRequest(Guid Id);
