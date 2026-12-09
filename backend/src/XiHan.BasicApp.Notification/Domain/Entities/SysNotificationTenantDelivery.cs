// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Notification.Domain.Entities;

/// <summary>
/// 平台群发到一个租户的投递（租户库实体，只在平台一侧）
/// </summary>
/// <remarks>
/// 平台发布投给租户的通知时按目标展开成这些行（排队中），不在请求里碰任何租户库；投递作业逐家经租户调用建副本、展开收件箱，回写结果
/// 与平台的通知同在平台一侧的库里，通知详情能联表看各租户的进度；副本 ID、送达人数与已读、确认的汇总都记在这里，汇总由统计作业定期按副本数一次收件箱写回
/// 每条通知每个租户至多一行；删除群发即转「撤回中」，由作业进各租户删副本与收件箱后记为已撤回
/// 状态改得频繁，不进差异日志
/// </remarks>
[SugarTable(TableName = "sys_notification_tenant_delivery", TableDescription = "平台群发到一个租户的投递（只在平台一侧）")]
[EntityIndex(nameof(TenantId), nameof(NotificationId), nameof(TargetTenantId), IsUnique = true, Name = "ux_sys_notification_tenant_delivery_notification_target")]
[SugarIndex("ix_sys_notification_tenant_delivery_tenant_id_status", nameof(TenantId), OrderByType.Asc, nameof(Status), OrderByType.Asc)]
[DiffLogIgnored]
public sealed class SysNotificationTenantDelivery : TenantScopedAuditedEntity
{
    /// <summary>
    /// 平台的通知 ID
    /// </summary>
    [SugarColumn(ColumnName = "notification_id", IsNullable = false, ColumnDescription = "平台的通知 ID")]
    public Guid NotificationId { get; set; }

    /// <summary>
    /// 目标租户 ID
    /// </summary>
    [SugarColumn(ColumnName = "target_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "目标租户 ID")]
    public string TargetTenantId { get; set; } = string.Empty;

    /// <summary>
    /// 目标租户的名称（发布时的快照）
    /// </summary>
    [SugarColumn(ColumnName = "target_tenant_name", Length = 100, IsNullable = false, ColumnDescription = "目标租户的名称（发布时的快照）")]
    public string TargetTenantName { get; set; } = string.Empty;

    /// <summary>
    /// 投递状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "投递状态")]
    public NotificationTenantDeliveryStatus Status { get; set; } = NotificationTenantDeliveryStatus.Pending;

    /// <summary>
    /// 租户里的副本 ID
    /// </summary>
    [SugarColumn(ColumnName = "copy_id", IsNullable = true, ColumnDescription = "租户里的副本 ID")]
    public Guid? CopyId { get; set; }

    /// <summary>
    /// 租户里的接收人数
    /// </summary>
    [SugarColumn(ColumnName = "recipient_count", IsNullable = false, ColumnDescription = "租户里的接收人数")]
    public int RecipientCount { get; set; }

    /// <summary>
    /// 已读人数（统计时的值）
    /// </summary>
    [SugarColumn(ColumnName = "read_count", IsNullable = false, ColumnDescription = "已读人数（统计时的值）")]
    public int ReadCount { get; set; }

    /// <summary>
    /// 已确认人数（统计时的值）
    /// </summary>
    [SugarColumn(ColumnName = "confirmed_count", IsNullable = false, ColumnDescription = "已确认人数（统计时的值）")]
    public int ConfirmedCount { get; set; }

    /// <summary>
    /// 最近一次失败的错误码
    /// </summary>
    [SugarColumn(ColumnName = "error_code", Length = 64, IsNullable = true, ColumnDescription = "最近一次失败的错误码")]
    public string? ErrorCode { get; set; }

    /// <summary>
    /// 最近一次失败的原因（进程缺省区域）
    /// </summary>
    [SugarColumn(ColumnName = "error_message", Length = 1024, IsNullable = true, ColumnDescription = "最近一次失败的原因（进程缺省区域）")]
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// 最近一次失败的消息键
    /// </summary>
    /// <remarks>
    /// 读取时按查看人的区域翻译
    /// </remarks>
    [SugarColumn(ColumnName = "error_message_key", Length = 256, IsNullable = true, ColumnDescription = "最近一次失败的消息键")]
    public string? ErrorMessageKey { get; set; }

    /// <summary>
    /// 最近一次失败的消息参数（JSON）
    /// </summary>
    [SugarColumn(ColumnName = "error_arguments", Length = 1024, IsNullable = true, ColumnDescription = "最近一次失败的消息参数（JSON）")]
    public string? ErrorArguments { get; set; }

    /// <summary>
    /// 送达时间
    /// </summary>
    [SugarColumn(ColumnName = "delivered_at", IsNullable = true, ColumnDescription = "送达时间")]
    public DateTimeOffset? DeliveredAt { get; set; }

    /// <summary>
    /// 已读与确认的统计时间
    /// </summary>
    [SugarColumn(ColumnName = "stats_at", IsNullable = true, ColumnDescription = "已读与确认的统计时间")]
    public DateTimeOffset? StatsAt { get; set; }
}

/// <summary>
/// 群发到一个租户的投递状态
/// </summary>
public enum NotificationTenantDeliveryStatus
{
    /// <summary>
    /// 排队中，等投递作业
    /// </summary>
    Pending = 0,

    /// <summary>
    /// 已送达：租户里建了副本、展开了收件箱
    /// </summary>
    Delivered = 1,

    /// <summary>
    /// 失败，可以重投
    /// </summary>
    /// <remarks>
    /// 租户进不去（停用、独立库未就绪）、没有接收人或渠道不可用
    /// </remarks>
    Failed = 2,

    /// <summary>
    /// 撤回中：群发已删除，等作业删租户里的副本
    /// </summary>
    Withdrawing = 3,

    /// <summary>
    /// 已撤回
    /// </summary>
    Withdrawn = 4,
}
