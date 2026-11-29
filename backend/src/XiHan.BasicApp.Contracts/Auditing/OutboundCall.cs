// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Auditing;

/// <summary>
/// 一次出站 HTTP 调用
/// </summary>
/// <remarks>
/// 由 Runtime 的出站调用日志处理器（具名 <c>HttpClient</c> 自愿挂上）在调用结束时填好，交给 <see cref="IOutboundCallLog"/> 落库
/// 地址的查询串、正文里的敏感字段已经打码，正文只留有上限的摘要；调用方（侧、用户、会话、trace-id）由写入方按发起时所在的调用补上
/// </remarks>
public sealed record OutboundCall
{
    /// <summary>
    /// 发起调用的具名 <c>HttpClient</c>
    /// </summary>
    public required string Client { get; init; }

    /// <summary>
    /// 请求方法
    /// </summary>
    public required string Method { get; init; }

    /// <summary>
    /// 目标主机（含非缺省端口）
    /// </summary>
    public required string Host { get; init; }

    /// <summary>
    /// 请求地址（查询串里的敏感参数已打码）
    /// </summary>
    public required string Url { get; init; }

    /// <summary>
    /// 响应状态码
    /// </summary>
    /// <remarks>
    /// 没拿到响应（连接失败、超时、取消）为空
    /// </remarks>
    public int? StatusCode { get; init; }

    /// <summary>
    /// 耗时（毫秒）
    /// </summary>
    public required long DurationMs { get; init; }

    /// <summary>
    /// 请求正文摘要
    /// </summary>
    /// <remarks>
    /// 只记文本类正文，敏感字段打码、截断；没有正文或不是文本为空
    /// </remarks>
    public string? RequestBody { get; init; }

    /// <summary>
    /// 响应正文摘要
    /// </summary>
    /// <remarks>
    /// 同 <see cref="RequestBody"/>；流式响应（如 <c>text/event-stream</c>）与长度未知或过大的不读，免得拖住调用方
    /// </remarks>
    public string? ResponseBody { get; init; }

    /// <summary>
    /// 没拿到响应时的异常（类型与消息）
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// 业务键
    /// </summary>
    /// <remarks>
    /// 取自发起调用时 <c>Activity</c> 的 baggage <see cref="OutboundCalls.BusinessKeyBaggage"/>，按业务对象检索一串出站调用用
    /// </remarks>
    public string? BusinessKey { get; init; }

    /// <summary>
    /// 发起时间
    /// </summary>
    public required DateTimeOffset StartedAt { get; init; }
}

/// <summary>
/// 出站调用日志的约定
/// </summary>
public static class OutboundCalls
{
    /// <summary>
    /// 业务键所在的 <c>Activity</c> baggage 名
    /// </summary>
    /// <remarks>
    /// 发起调用前 <c>Activity.Current?.SetBaggage(OutboundCalls.BusinessKeyBaggage, "订单号")</c>，这一串出站调用的日志都带上它
    /// </remarks>
    public const string BusinessKeyBaggage = "basicapp.business-key";
}
