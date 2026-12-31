// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Notification.Domain.Entities;

/// <summary>
/// Telegram 中转规则（平台库实体，平台托管）
/// </summary>
/// <remarks>
/// 我们的机器人同时在两个群里：把来源群里指定的人或机器人说的话转到目标群，等那边指定的人或机器人回复，再引用原消息带回来
/// 机器人由平台托管，所以不分侧，租户看不到
/// 两边听谁的都必填、存逗号分隔的规整文本（用户名去掉 @ 转小写，或用户 ID）：不提供「听所有人」，免得群里谁说话都被带到别的群
/// 启用的规则整份读穿共享缓存（处理每条群消息都要看），增删改在工作单元结束之后失效
/// </remarks>
[SugarTable(TableName = "sys_telegram_relay_rule", TableDescription = "Telegram 中转规则（平台库实体，平台托管）")]
public sealed class SysTelegramRelayRule : AppAuditedEntity
{
    /// <summary>
    /// 机器人 ID
    /// </summary>
    [SugarColumn(ColumnName = "bot_id", IsNullable = false, ColumnDescription = "机器人 ID")]
    public Guid BotId { get; set; }

    /// <summary>
    /// 来源群的 chat ID
    /// </summary>
    [SugarColumn(ColumnName = "source_chat_id", IsNullable = false, ColumnDescription = "来源群的 chat ID")]
    public long SourceChatId { get; set; }

    /// <summary>
    /// 来源群里听谁的（逗号分隔）
    /// </summary>
    [SugarColumn(ColumnName = "source_senders", Length = 500, IsNullable = false, ColumnDescription = "来源群里听谁的（逗号分隔）")]
    public string SourceSenders { get; set; } = string.Empty;

    /// <summary>
    /// 只转哪些（关键词或正则）
    /// </summary>
    /// <remarks>
    /// 按不分大小写的正则匹配，为空即全转
    /// </remarks>
    [SugarColumn(ColumnName = "pattern", Length = 500, IsNullable = true, ColumnDescription = "只转哪些（关键词或正则）")]
    public string? Pattern { get; set; }

    /// <summary>
    /// 目标群的 chat ID
    /// </summary>
    [SugarColumn(ColumnName = "target_chat_id", IsNullable = false, ColumnDescription = "目标群的 chat ID")]
    public long TargetChatId { get; set; }

    /// <summary>
    /// 目标群里等谁回（逗号分隔）
    /// </summary>
    [SugarColumn(ColumnName = "target_senders", Length = 500, IsNullable = false, ColumnDescription = "目标群里等谁回（逗号分隔）")]
    public string TargetSenders { get; set; } = string.Empty;

    /// <summary>
    /// 发过去的写法（模板）
    /// </summary>
    /// <remarks>
    /// 与消息模板同一套语法，变量有 <c>text</c>、<c>name</c>、<c>username</c>
    /// </remarks>
    [SugarColumn(ColumnName = "template", Length = 1000, IsNullable = false, ColumnDescription = "发过去的写法（模板）")]
    public string Template { get; set; } = string.Empty;

    /// <summary>
    /// 等回复的分钟数
    /// </summary>
    [SugarColumn(ColumnName = "wait_minutes", IsNullable = false, ColumnDescription = "等回复的分钟数")]
    public int WaitMinutes { get; set; }

    /// <summary>
    /// 没等到时是否在来源群里回一句
    /// </summary>
    [SugarColumn(ColumnName = "notify_on_timeout", IsNullable = false, ColumnDescription = "没等到时是否在来源群里回一句")]
    public bool NotifyOnTimeout { get; set; }

    /// <summary>
    /// 没引用的回复是否也算
    /// </summary>
    /// <remarks>
    /// 算给最近一条还没等到回复的，同时有几条在等时可能对错
    /// </remarks>
    [SugarColumn(ColumnName = "accept_unquoted", IsNullable = false, ColumnDescription = "没引用的回复是否也算")]
    public bool AcceptUnquoted { get; set; }

    /// <summary>
    /// 是否启用
    /// </summary>
    [SugarColumn(ColumnName = "is_enabled", IsNullable = false, ColumnDescription = "是否启用")]
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}
