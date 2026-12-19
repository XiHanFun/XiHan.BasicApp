// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

namespace XiHan.BasicApp.OpenPlatform.Operations.InboundWebhooks;

/// <summary>
/// 入站报文列表项
/// </summary>
/// <remarks>
/// 不含请求头与请求体，详情才有
/// </remarks>
/// <param name="Id">报文标识</param>
/// <param name="Kind">接收方类型</param>
/// <param name="Method">请求方法</param>
/// <param name="Path">请求路径（不含查询串）</param>
/// <param name="Subpath">类型之后的子路径</param>
/// <param name="ReceivedAt">接收时间</param>
/// <param name="Status">状态（最近一次验签或处理的结果）</param>
/// <param name="Attempts">处理次数；首次处理为 1，每次重放加 1，还没处理为 0</param>
/// <param name="BusinessKey">接收方派发时给出的业务键</param>
/// <param name="OperationId">最近一次处理调用的操作 ID</param>
/// <param name="RemoteAddress">来源地址</param>
/// <param name="ContentType">内容类型</param>
/// <param name="BodySize">请求体字节数</param>
/// <param name="ErrorCode">失败的错误码；验签不通过或处理失败时有</param>
/// <param name="ErrorMessage">失败原因（按调用方区域）</param>
/// <param name="VerifiedAt">最近一次验签的时间</param>
/// <param name="ProcessedAt">最近一次处理完成的时间</param>
/// <param name="TraceId">最近一次处理所在的 trace-id</param>
public sealed record InboundWebhookResponse(
    Guid Id,
    string Kind,
    string Method,
    string Path,
    string Subpath,
    DateTimeOffset ReceivedAt,
    InboundWebhookStatus Status,
    int Attempts,
    string? BusinessKey,
    string? OperationId,
    string? RemoteAddress,
    string? ContentType,
    long BodySize,
    string? ErrorCode,
    string? ErrorMessage,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset? ProcessedAt,
    string? TraceId)
{
    /// <summary>
    /// 由实体投影
    /// </summary>
    /// <param name="row">报文行</param>
    /// <returns>列表项</returns>
    public static InboundWebhookResponse From(SysInboundWebhook row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new InboundWebhookResponse(
            row.Id,
            row.Kind,
            row.Method,
            row.Path,
            row.Subpath,
            // 库里按 UTC 存、读回来不带时区，先标成 UTC 再转，免得被当成本地时间
            new DateTimeOffset(DateTime.SpecifyKind(row.ReceivedAt, DateTimeKind.Utc)),
            row.Status,
            row.Attempts,
            row.BusinessKey,
            row.OperationId,
            row.RemoteAddress,
            row.ContentType,
            row.BodySize,
            row.ErrorCode,
            InboundWebhookCodec.ErrorOf(row)?.LocalizedMessage(),
            row.VerifiedAt,
            row.ProcessedAt,
            row.TraceId);
    }
}

/// <summary>
/// 入站报文详情
/// </summary>
/// <remarks>
/// 列表项的各列之外带查询串、请求头与请求体；签名、密钥、令牌这类值已打码
/// </remarks>
/// <param name="Id">报文标识</param>
/// <param name="Kind">接收方类型</param>
/// <param name="Method">请求方法</param>
/// <param name="Path">请求路径（不含查询串）</param>
/// <param name="Subpath">类型之后的子路径</param>
/// <param name="ReceivedAt">接收时间</param>
/// <param name="Status">状态（最近一次验签或处理的结果）</param>
/// <param name="Attempts">处理次数；首次处理为 1，每次重放加 1，还没处理为 0</param>
/// <param name="BusinessKey">接收方派发时给出的业务键</param>
/// <param name="OperationId">最近一次处理调用的操作 ID</param>
/// <param name="RemoteAddress">来源地址</param>
/// <param name="ContentType">内容类型</param>
/// <param name="BodySize">请求体字节数</param>
/// <param name="ErrorCode">失败的错误码；验签不通过或处理失败时有</param>
/// <param name="ErrorMessage">失败原因（按调用方区域）</param>
/// <param name="VerifiedAt">最近一次验签的时间</param>
/// <param name="ProcessedAt">最近一次处理完成的时间</param>
/// <param name="TraceId">最近一次处理所在的 trace-id</param>
/// <param name="QueryString">查询串（带开头的 ?，已打码）；没有时为空串</param>
/// <param name="Headers">请求头（同名的多个值各一项，已打码）</param>
/// <param name="Body">请求体（JSON、表单里要打码的字段已打码）；没有请求体为空</param>
/// <param name="BodyBase64">请求体不是 UTF-8 文本、以 Base64 给出</param>
public sealed record InboundWebhookDetailResponse(
    Guid Id,
    string Kind,
    string Method,
    string Path,
    string Subpath,
    DateTimeOffset ReceivedAt,
    InboundWebhookStatus Status,
    int Attempts,
    string? BusinessKey,
    string? OperationId,
    string? RemoteAddress,
    string? ContentType,
    long BodySize,
    string? ErrorCode,
    string? ErrorMessage,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset? ProcessedAt,
    string? TraceId,
    string QueryString,
    IReadOnlyList<InboundWebhookHeader> Headers,
    string? Body,
    bool BodyBase64)
{
    /// <summary>
    /// 由实体投影
    /// </summary>
    /// <param name="row">报文行</param>
    /// <returns>详情</returns>
    public static InboundWebhookDetailResponse From(SysInboundWebhook row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var item = InboundWebhookResponse.From(row);
        var headers = InboundWebhookCodec.ReadHeaders(row.Headers).Select(static h => new InboundWebhookHeader(h.Key, h.Value)).ToList();
        return new InboundWebhookDetailResponse(
            item.Id,
            item.Kind,
            item.Method,
            item.Path,
            item.Subpath,
            item.ReceivedAt,
            item.Status,
            item.Attempts,
            item.BusinessKey,
            item.OperationId,
            item.RemoteAddress,
            item.ContentType,
            item.BodySize,
            item.ErrorCode,
            item.ErrorMessage,
            item.VerifiedAt,
            item.ProcessedAt,
            item.TraceId,
            row.QueryString,
            headers,
            row.Body,
            row.BodyBase64);
    }
}

/// <summary>
/// 一个请求头
/// </summary>
/// <param name="Name">名字</param>
/// <param name="Value">值；签名、密钥、令牌这类是 <c>***</c></param>
public sealed record InboundWebhookHeader(string Name, string Value);

/// <summary>
/// 按 ID 取一条报文的请求
/// </summary>
/// <param name="Id">报文标识</param>
public sealed record InboundWebhookIdRequest(Guid Id);

/// <summary>
/// 批量重放的请求
/// </summary>
/// <param name="Ids">报文标识，1 到 100 个</param>
public sealed record ReplayInboundWebhooksRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);
