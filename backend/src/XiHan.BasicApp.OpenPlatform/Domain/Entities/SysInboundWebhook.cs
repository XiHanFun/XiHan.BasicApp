// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.OpenPlatform.Domain.Entities;

/// <summary>
/// 入站 Webhook 报文：第三方回调收到的一条原始报文
/// </summary>
/// <remarks>
/// 框架入站 Webhook 适配器的持久化存储：报文在验签之前写下，验签与处理的结果回写到同一行，伪造与验签失败的也留着供排查，处理失败或没处理完的按标识重放
/// 落平台库、不分侧：端点在任何租户上下文之外收报文，租户由接收方派发时才定，存储拿不到；只在平台一侧查看与重放
/// 主键就是适配器生成的报文标识（UUID v7），量随回调次数线性增长，按 <see cref="ReceivedAt"/> 按月分表：标识里带着接收时刻，按标识回写与重放只碰所在的那张月表；过了保留期的行由作业 <c>openplatform.inbound-webhooks.cleanup</c> 成批删掉
/// 展示与重放分开存：请求头与查询串里签名、密钥、令牌这类值打码后存进 <see cref="Headers"/> 与 <see cref="QueryString"/>，原值连同路径经 <c>ISecretProtector</c> 加密存进 <see cref="Original"/>；请求体存原文（UTF-8 文本，否则 Base64），里面有要打码的字段时展示的是打码后的，原文进 <see cref="Original"/>
/// 请求体的上限由各接收方声明，超过的报文适配器不收、不进存储，存下的都是完整原文，重放才能重新验签
/// 写入独立于任何调用的事务（端点本身不在调用里，重放的回写也不随重放操作回滚）；结果只留最近的一次：状态、错误与处理次数随每次验签与处理覆盖
/// </remarks>
[SugarTable(TableName = "sys_inbound_webhook_{year}{month}{day}", TableDescription = "入站 Webhook 报文：第三方回调收到的一条原始报文")]
[SplitTable(SplitType.Month)]
[SugarIndex("ix_{split_table}_received_at", nameof(ReceivedAt), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_kind_received_at", nameof(Kind), OrderByType.Asc, nameof(ReceivedAt), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_status_received_at", nameof(Status), OrderByType.Asc, nameof(ReceivedAt), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_business_key", nameof(BusinessKey), OrderByType.Asc)]
public sealed class SysInboundWebhook : AppEntity
{
    /// <summary>
    /// 接收方类型
    /// </summary>
    [SugarColumn(ColumnName = "kind", Length = 64, IsNullable = false, ColumnDescription = "接收方类型")]
    public string Kind { get; set; } = string.Empty;

    /// <summary>
    /// 请求方法
    /// </summary>
    [SugarColumn(ColumnName = "method", Length = 16, IsNullable = false, ColumnDescription = "请求方法")]
    public string Method { get; set; } = string.Empty;

    /// <summary>
    /// 请求路径（含 PathBase，不含查询串）
    /// </summary>
    [SugarColumn(ColumnName = "path", Length = 2048, IsNullable = false, ColumnDescription = "请求路径（含 PathBase，不含查询串）")]
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// 类型之后的子路径
    /// </summary>
    [SugarColumn(ColumnName = "subpath", Length = 1024, IsNullable = false, ColumnDescription = "类型之后的子路径")]
    public string Subpath { get; set; } = string.Empty;

    /// <summary>
    /// 查询串（已打码）
    /// </summary>
    [SugarColumn(ColumnName = "query_string", Length = 2048, IsNullable = false, ColumnDescription = "查询串（已打码）")]
    public string QueryString { get; set; } = string.Empty;

    /// <summary>
    /// 请求头（已打码，JSON 数组）
    /// </summary>
    [SugarColumn(ColumnName = "headers", IsNullable = false, ColumnDescription = "请求头（已打码，JSON 数组）")]
    [LongText]
    public string Headers { get; set; } = "[]";

    /// <summary>
    /// 重放用的原值（密文）
    /// </summary>
    /// <remarks>
    /// 路径、子路径、查询串与请求头的原文；请求体打过码时另带请求体原文
    /// </remarks>
    [SugarColumn(ColumnName = "original", IsNullable = false, ColumnDescription = "重放用的原值（密文）")]
    [LongText]
    public string Original { get; set; } = string.Empty;

    /// <summary>
    /// 请求体（展示用，有要打码的字段时已打码）
    /// </summary>
    [SugarColumn(ColumnName = "body", IsNullable = true, ColumnDescription = "请求体（展示用，有要打码的字段时已打码）")]
    [LongText]
    public string? Body { get; set; }

    /// <summary>
    /// 请求体是否以 Base64 存（不是 UTF-8 文本）
    /// </summary>
    [SugarColumn(ColumnName = "body_base64", IsNullable = false, ColumnDescription = "请求体是否以 Base64 存（不是 UTF-8 文本）")]
    public bool BodyBase64 { get; set; }

    /// <summary>
    /// 请求体字节数
    /// </summary>
    [SugarColumn(ColumnName = "body_size", IsNullable = false, ColumnDescription = "请求体字节数")]
    public long BodySize { get; set; }

    /// <summary>
    /// 内容类型
    /// </summary>
    [SugarColumn(ColumnName = "content_type", Length = 256, IsNullable = true, ColumnDescription = "内容类型")]
    public string? ContentType { get; set; }

    /// <summary>
    /// 来源地址
    /// </summary>
    [SugarColumn(ColumnName = "remote_address", Length = 64, IsNullable = true, ColumnDescription = "来源地址")]
    public string? RemoteAddress { get; set; }

    /// <summary>
    /// 接收时间（UTC）
    /// </summary>
    [SugarColumn(ColumnName = "received_at", IsNullable = false, ColumnDescription = "接收时间（UTC）")]
    [SplitField]
    public DateTime ReceivedAt { get; set; }

    /// <summary>
    /// 最近一次处理所在的 trace-id
    /// </summary>
    /// <remarks>
    /// 收到时是请求的 trace-id，重放后换成重放那次调用的
    /// </remarks>
    [SugarColumn(ColumnName = "trace_id", Length = 64, IsNullable = true, ColumnDescription = "最近一次处理所在的 trace-id")]
    public string? TraceId { get; set; }

    /// <summary>
    /// 状态（最近一次验签或处理的结果）
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态（最近一次验签或处理的结果）")]
    public InboundWebhookStatus Status { get; set; } = InboundWebhookStatus.Received;

    /// <summary>
    /// 处理次数（首次处理为 1，每次重放加 1）
    /// </summary>
    [SugarColumn(ColumnName = "attempts", IsNullable = false, ColumnDescription = "处理次数（首次处理为 1，每次重放加 1）")]
    public int Attempts { get; set; }

    /// <summary>
    /// 最近一次处理调用的操作 ID
    /// </summary>
    [SugarColumn(ColumnName = "operation_id", Length = 128, IsNullable = true, ColumnDescription = "最近一次处理调用的操作 ID")]
    public string? OperationId { get; set; }

    /// <summary>
    /// 接收方派发时给出的业务键
    /// </summary>
    [SugarColumn(ColumnName = "business_key", Length = 128, IsNullable = true, ColumnDescription = "接收方派发时给出的业务键")]
    public string? BusinessKey { get; set; }

    /// <summary>
    /// 最近一次验签的时间
    /// </summary>
    [SugarColumn(ColumnName = "verified_at", IsNullable = true, ColumnDescription = "最近一次验签的时间")]
    public DateTimeOffset? VerifiedAt { get; set; }

    /// <summary>
    /// 最近一次处理完成的时间
    /// </summary>
    [SugarColumn(ColumnName = "processed_at", IsNullable = true, ColumnDescription = "最近一次处理完成的时间")]
    public DateTimeOffset? ProcessedAt { get; set; }

    /// <summary>
    /// 失败的错误码
    /// </summary>
    /// <remarks>
    /// 验签不通过或处理失败时有，成功即清空
    /// </remarks>
    [SugarColumn(ColumnName = "error_code", Length = 64, IsNullable = true, ColumnDescription = "失败的错误码")]
    public string? ErrorCode { get; set; }

    /// <summary>
    /// 失败的消息键
    /// </summary>
    /// <remarks>
    /// 读取时按查看人的区域翻译
    /// </remarks>
    [SugarColumn(ColumnName = "error_message_key", Length = 256, IsNullable = true, ColumnDescription = "失败的消息键")]
    public string? ErrorMessageKey { get; set; }

    /// <summary>
    /// 失败的字面文案（错误没有消息键时）
    /// </summary>
    [SugarColumn(ColumnName = "error_message", Length = 1024, IsNullable = true, ColumnDescription = "失败的字面文案（错误没有消息键时）")]
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// 失败的消息参数（JSON 对象）
    /// </summary>
    [SugarColumn(ColumnName = "error_details", IsNullable = true, ColumnDescription = "失败的消息参数（JSON 对象）")]
    [LongText]
    public string? ErrorDetails { get; set; }
}

/// <summary>
/// 入站 Webhook 报文的状态
/// </summary>
/// <remarks>
/// 只反映最近一次的验签或处理：重放时先回到验签的结果，处理完再落到成功或失败
/// </remarks>
public enum InboundWebhookStatus
{
    /// <summary>
    /// 已存下、还没验签
    /// </summary>
    Received = 0,

    /// <summary>
    /// 验签不通过
    /// </summary>
    Rejected = 1,

    /// <summary>
    /// 验签通过、还没有处理结果（交给后台还没处理完，或进程停止时还在队列里）
    /// </summary>
    Verified = 2,

    /// <summary>
    /// 处理成功
    /// </summary>
    Succeeded = 3,

    /// <summary>
    /// 处理失败
    /// </summary>
    Failed = 4,
}
