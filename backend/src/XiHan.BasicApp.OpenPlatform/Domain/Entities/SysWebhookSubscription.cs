// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.OpenPlatform.Domain.Entities;

/// <summary>
/// Webhook 订阅：事件发生时往外推送的目标
/// </summary>
/// <remarks>
/// 落平台库、按 <see cref="OwnerTenantId"/> 分侧：公开事件按信封里的租户找订阅，没有租户上下文的后台投递也要按主键找到它；管理员管本侧全部，订阅方在个人中心只管自己的
/// 每个订阅自带签名密钥：256 位随机数，经 <c>ISecretProtector</c> 加密存（投递时要用原文签名，不能只存散列），只在新建与重置时返回一次
/// 事件类型只能选 Contracts 的公开事件，存成空格分隔的主题；投递记录按主键引用订阅、不建外键，删除是软删除，已有的投递记录照样能显示订阅名
/// 连续失败按尝试计：一次尝试没有成功即加一、成功即清零，达到阈值自动停用并给所属账号发站内通知；计数用原子更新，不经并发戳，免得并发的投递互相覆盖
/// </remarks>
[SugarTable(TableName = "sys_webhook_subscription", TableDescription = "Webhook 订阅：事件发生时往外推送的目标")]
[SugarIndex("ix_sys_webhook_subscription_owner_tenant_id_status", nameof(OwnerTenantId), OrderByType.Asc, nameof(Status), OrderByType.Asc)]
[SugarIndex("ix_sys_webhook_subscription_user_id", nameof(UserId), OrderByType.Asc)]
public sealed class SysWebhookSubscription : AppAuditedEntity, IOwnedByTenant
{
    /// <inheritdoc />
    [SugarColumn(ColumnName = "owner_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "属主租户 ID")]
    public string OwnerTenantId { get; set; } = string.Empty;

    /// <summary>
    /// 所属账号
    /// </summary>
    /// <remarks>
    /// 订阅方自管时就是本人；自动停用的通知发给它
    /// </remarks>
    [SugarColumn(ColumnName = "user_id", IsNullable = false, ColumnDescription = "所属账号")]
    public Guid UserId { get; set; }

    /// <summary>
    /// 所属的外部主体（预留）
    /// </summary>
    [SugarColumn(ColumnName = "owner_party_id", IsNullable = true, ColumnDescription = "所属的外部主体（预留）")]
    public Guid? OwnerPartyId { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 100, IsNullable = false, ColumnDescription = "名称")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 推送地址
    /// </summary>
    [SugarColumn(ColumnName = "url", Length = 2000, IsNullable = false, ColumnDescription = "推送地址")]
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// 订阅的事件类型（空格分隔的公开事件主题）
    /// </summary>
    [SugarColumn(ColumnName = "event_types", Length = 2000, IsNullable = false, ColumnDescription = "订阅的事件类型（空格分隔的公开事件主题）")]
    public string EventTypes { get; set; } = string.Empty;

    /// <summary>
    /// 状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public WebhookSubscriptionStatus Status { get; set; } = WebhookSubscriptionStatus.Enabled;

    /// <summary>
    /// 签名密钥（密文）
    /// </summary>
    [SugarColumn(ColumnName = "signing_secret", Length = 512, IsNullable = false, ColumnDescription = "签名密钥（密文）")]
    public string SigningSecret { get; set; } = string.Empty;

    /// <summary>
    /// 成功判定的约定文本
    /// </summary>
    /// <remarks>
    /// 为空即响应 2xx 算成功；不为空时还要响应体包含它
    /// </remarks>
    [SugarColumn(ColumnName = "success_text", Length = 256, IsNullable = true, ColumnDescription = "成功判定的约定文本")]
    public string? SuccessText { get; set; }

    /// <summary>
    /// 连续失败次数
    /// </summary>
    [SugarColumn(ColumnName = "consecutive_failures", IsNullable = false, ColumnDescription = "连续失败次数")]
    public int ConsecutiveFailures { get; set; }

    /// <summary>
    /// 自动停用的连续失败阈值
    /// </summary>
    [SugarColumn(ColumnName = "failure_threshold", IsNullable = false, ColumnDescription = "自动停用的连续失败阈值")]
    public int FailureThreshold { get; set; } = 10;

    /// <summary>
    /// 自动停用的时间
    /// </summary>
    [SugarColumn(ColumnName = "auto_disabled_at", IsNullable = true, ColumnDescription = "自动停用的时间")]
    public DateTimeOffset? AutoDisabledAt { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}

/// <summary>
/// Webhook 订阅的状态
/// </summary>
public enum WebhookSubscriptionStatus
{
    /// <summary>
    /// 启用
    /// </summary>
    Enabled = 0,

    /// <summary>
    /// 停用
    /// </summary>
    Disabled = 1,

    /// <summary>
    /// 连续失败达到阈值，自动停用
    /// </summary>
    AutoDisabled = 2,
}
