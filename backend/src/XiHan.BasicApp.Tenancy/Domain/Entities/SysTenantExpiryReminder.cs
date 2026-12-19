// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Tenancy.Domain.Entities;

/// <summary>
/// 租户到期提醒的一次结果（平台库）
/// </summary>
/// <remarks>
/// 到期提醒作业每跨过一个提醒点记一行，不改租户本身：作业不碰 <see cref="SysTenant"/> 的并发戳与差异日志，运营同时编辑租户也不会撞上
/// 按（租户, 到期时间, 提醒点）唯一：同一个到期时间的同一个提醒点只发一次。投递之前先写下这一行占住，并发的两次运行由唯一索引挡下第二次；续期改了到期时间即是新的一组，从头算
/// 每个提醒点只尝试一次：占住时先记成结果未知，投递完改成送达人数或没送达的原因（独立库未就绪、没有管理员），不反复重试；平台运营那一条照常发
/// 只补记结果、不删：租户删除后留着无害，详情只读当前到期时间的那几行
/// </remarks>
[SugarTable(TableName = "sys_tenant_expiry_reminder", TableDescription = "租户到期提醒的一次结果（平台库）")]
[SugarIndex("ux_sys_tenant_expiry_reminder_tenant_id_expires_at_days", nameof(TenantId), OrderByType.Asc, nameof(ExpiresAt), OrderByType.Asc, nameof(Days), OrderByType.Asc, true)]
public sealed class SysTenantExpiryReminder : AppRecord
{
    /// <summary>
    /// 租户 ID（目录键）
    /// </summary>
    [SugarColumn(ColumnName = "tenant_id", Length = 64, IsNullable = false, ColumnDescription = "租户 ID（目录键）")]
    public string TenantId { get; set; } = string.Empty;

    /// <summary>
    /// 提醒针对的到期时间（UTC）
    /// </summary>
    [SugarColumn(ColumnName = "expires_at", IsNullable = false, ColumnDescription = "提醒针对的到期时间（UTC）")]
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>
    /// 提醒点：到期前多少天
    /// </summary>
    [SugarColumn(ColumnName = "days", IsNullable = false, ColumnDescription = "提醒点：到期前多少天")]
    public int Days { get; set; }

    /// <summary>
    /// 租户那侧送达的人数
    /// </summary>
    /// <remarks>
    /// 没送达为 0，原因见 <see cref="ErrorCode"/>
    /// </remarks>
    [SugarColumn(ColumnName = "recipient_count", IsNullable = false, ColumnDescription = "租户那侧送达的人数")]
    public int RecipientCount { get; set; }

    /// <summary>
    /// 平台运营送达的人数
    /// </summary>
    [SugarColumn(ColumnName = "platform_recipient_count", IsNullable = false, ColumnDescription = "平台运营送达的人数")]
    public int PlatformRecipientCount { get; set; }

    /// <summary>
    /// 租户那侧没送达的错误码
    /// </summary>
    /// <remarks>
    /// 为空即已送达
    /// </remarks>
    [SugarColumn(ColumnName = "error_code", Length = 64, IsNullable = true, ColumnDescription = "租户那侧没送达的错误码")]
    public string? ErrorCode { get; set; }

    /// <summary>
    /// 租户那侧没送达的原因（进程缺省区域）
    /// </summary>
    [SugarColumn(ColumnName = "error_message", Length = 1024, IsNullable = true, ColumnDescription = "租户那侧没送达的原因（进程缺省区域）")]
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// 租户那侧没送达的消息键
    /// </summary>
    /// <remarks>
    /// 读取时按查看人的区域翻译
    /// </remarks>
    [SugarColumn(ColumnName = "error_message_key", Length = 256, IsNullable = true, ColumnDescription = "租户那侧没送达的消息键")]
    public string? ErrorMessageKey { get; set; }

    /// <summary>
    /// 租户那侧没送达的消息参数（JSON）
    /// </summary>
    [SugarColumn(ColumnName = "error_arguments", Length = 1024, IsNullable = true, ColumnDescription = "租户那侧没送达的消息参数（JSON）")]
    public string? ErrorArguments { get; set; }
}
