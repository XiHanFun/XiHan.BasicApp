// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.OpenPlatform.Domain.Entities;

/// <summary>
/// Webhook 投递：一个事件推给一个订阅的记录
/// </summary>
/// <remarks>
/// 落平台库、随订阅按 <see cref="OwnerTenantId"/> 分侧；在入队的那次调用里写下、随业务一起提交，之后每次尝试的结果回写同一行，只留最近一次的响应摘要
/// 量随事件次数线性增长，按 <see cref="CreatedAt"/> 按月分表：主键是 UUID v7、带着入队时刻，按主键回写与重推只碰所在的那张月表
/// 公开事件转来的投递，主键由事件 ID 与订阅派生（时刻取事件的发生时间）：同一条消息重投时先按主键查、已有的不再写，不会重复入队
/// 请求体（事件信封）原样存下，重试与重推发出的是同一份字节；签名每次按发出时的时间戳与订阅当时的密钥重算
/// 重推另起一行（记下重推自哪条），原来那行留作历史
/// </remarks>
[SugarTable(TableName = "sys_webhook_delivery_{year}{month}{day}", TableDescription = "Webhook 投递：一个事件推给一个订阅的记录")]
[SplitTable(SplitType.Month)]
[SugarIndex("ix_{split_table}_owner_tenant_id_created_at", nameof(OwnerTenantId), OrderByType.Asc, nameof(CreatedAt), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_subscription_id", nameof(SubscriptionId), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_event_id", nameof(EventId), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_business_key", nameof(BusinessKey), OrderByType.Asc)]
public sealed class SysWebhookDelivery : AppEntity, IOwnedByTenant
{
    /// <inheritdoc />
    [SugarColumn(ColumnName = "owner_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "属主租户 ID")]
    public string OwnerTenantId { get; set; } = string.Empty;

    /// <summary>
    /// 订阅
    /// </summary>
    [SugarColumn(ColumnName = "subscription_id", IsNullable = false, ColumnDescription = "订阅")]
    public Guid SubscriptionId { get; set; }

    /// <summary>
    /// 事件 ID
    /// </summary>
    /// <remarks>
    /// 接收方按它去重：重试与重推都带同一个
    /// </remarks>
    [SugarColumn(ColumnName = "event_id", Length = 128, IsNullable = false, ColumnDescription = "事件 ID")]
    public string EventId { get; set; } = string.Empty;

    /// <summary>
    /// 事件类型
    /// </summary>
    [SugarColumn(ColumnName = "event_type", Length = 128, IsNullable = false, ColumnDescription = "事件类型")]
    public string EventType { get; set; } = string.Empty;

    /// <summary>
    /// 目标地址
    /// </summary>
    /// <remarks>
    /// 入队时定下：订阅的地址，或这一次覆盖的地址
    /// </remarks>
    [SugarColumn(ColumnName = "target_url", Length = 2000, IsNullable = false, ColumnDescription = "目标地址")]
    public string TargetUrl { get; set; } = string.Empty;

    /// <summary>
    /// 请求体（事件信封 JSON）
    /// </summary>
    [SugarColumn(ColumnName = "payload", IsNullable = false, ColumnDescription = "请求体（事件信封 JSON）")]
    [LongText]
    public string Payload { get; set; } = string.Empty;

    /// <summary>
    /// 业务键
    /// </summary>
    /// <remarks>
    /// 公开事件取信封的主题标识（如用户 ID）
    /// </remarks>
    [SugarColumn(ColumnName = "business_key", Length = 128, IsNullable = true, ColumnDescription = "业务键")]
    public string? BusinessKey { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public WebhookDeliveryStatus Status { get; set; } = WebhookDeliveryStatus.Pending;

    /// <summary>
    /// 已尝试次数
    /// </summary>
    [SugarColumn(ColumnName = "attempts", IsNullable = false, ColumnDescription = "已尝试次数")]
    public int Attempts { get; set; }

    /// <summary>
    /// 下一次尝试的时间
    /// </summary>
    /// <remarks>
    /// 等待中才有
    /// </remarks>
    [SugarColumn(ColumnName = "next_at", IsNullable = true, ColumnDescription = "下一次尝试的时间")]
    public DateTimeOffset? NextAt { get; set; }

    /// <summary>
    /// 最近一次尝试的时间
    /// </summary>
    [SugarColumn(ColumnName = "last_attempt_at", IsNullable = true, ColumnDescription = "最近一次尝试的时间")]
    public DateTimeOffset? LastAttemptAt { get; set; }

    /// <summary>
    /// 最近一次响应的状态码
    /// </summary>
    [SugarColumn(ColumnName = "response_status", IsNullable = true, ColumnDescription = "最近一次响应的状态码")]
    public int? ResponseStatus { get; set; }

    /// <summary>
    /// 最近一次尝试的耗时（毫秒）
    /// </summary>
    [SugarColumn(ColumnName = "elapsed_ms", IsNullable = true, ColumnDescription = "最近一次尝试的耗时（毫秒）")]
    public int? ElapsedMs { get; set; }

    /// <summary>
    /// 最近一次响应体（截断）
    /// </summary>
    [SugarColumn(ColumnName = "response_body", Length = 2000, IsNullable = true, ColumnDescription = "最近一次响应体（截断）")]
    public string? ResponseBody { get; set; }

    /// <summary>
    /// 最近一次失败的原因
    /// </summary>
    /// <remarks>
    /// 成功即清空
    /// </remarks>
    [SugarColumn(ColumnName = "failure", IsNullable = true, ColumnDescription = "最近一次失败的原因")]
    public WebhookDeliveryFailure? Failure { get; set; }

    /// <summary>
    /// 最近一次失败的说明（异常信息）
    /// </summary>
    [SugarColumn(ColumnName = "error_message", Length = 1024, IsNullable = true, ColumnDescription = "最近一次失败的说明（异常信息）")]
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// 重推自哪条投递
    /// </summary>
    [SugarColumn(ColumnName = "redelivery_of", IsNullable = true, ColumnDescription = "重推自哪条投递")]
    public Guid? RedeliveryOf { get; set; }

    /// <summary>
    /// 入队时间（UTC）
    /// </summary>
    /// <remarks>
    /// 与主键里的时刻一致，按它分表
    /// </remarks>
    [SugarColumn(ColumnName = "created_at", IsNullable = false, ColumnDescription = "入队时间（UTC）")]
    [SplitField]
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Webhook 投递的状态
/// </summary>
public enum WebhookDeliveryStatus
{
    /// <summary>
    /// 等待投递（首次或重试）
    /// </summary>
    Pending = 0,

    /// <summary>
    /// 投递成功
    /// </summary>
    Succeeded = 1,

    /// <summary>
    /// 重试用完仍失败，或订阅在重试中自动停用
    /// </summary>
    Failed = 2,

    /// <summary>
    /// 轮到它时订阅已停用或删除，没有发出
    /// </summary>
    Canceled = 3,
}

/// <summary>
/// Webhook 投递一次尝试失败的原因
/// </summary>
public enum WebhookDeliveryFailure
{
    /// <summary>
    /// 响应不是 2xx
    /// </summary>
    Status = 0,

    /// <summary>
    /// 响应体没有约定文本
    /// </summary>
    Text = 1,

    /// <summary>
    /// 超时
    /// </summary>
    Timeout = 2,

    /// <summary>
    /// 连不上或连接中断
    /// </summary>
    Network = 3,

    /// <summary>
    /// 目标地址被出站策略拦下（内网、回环、云元数据）
    /// </summary>
    Blocked = 4,

    /// <summary>
    /// 签名密钥解不开（数据保护的密钥丢了）
    /// </summary>
    Secret = 5,
}
