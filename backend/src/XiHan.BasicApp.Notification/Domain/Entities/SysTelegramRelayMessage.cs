// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Notification.Domain.Entities;

/// <summary>
/// Telegram 中转记录（平台库实体）
/// </summary>
/// <remarks>
/// 一行是机器人替人转的一条消息：转过去的提问，或带回来的回复，记着「收到的哪一条 ↔ 发出的哪一条」。按引用找回原消息、对方改了回复跟着改，都靠它
/// 先占一行再发，发出后补上 <see cref="SentMessageId"/>：限速按行数算，同一条消息也不会转两次
/// 只记消息的编号，不存内容；没有页面与操作，过了保留期由作业 <c>notification.messages.cleanup</c> 删除
/// </remarks>
[SugarTable(TableName = "sys_telegram_relay_message", TableDescription = "Telegram 中转记录（平台库实体）")]
[SugarIndex("ux_sys_telegram_relay_message_rule_id_chat_id_message_id", nameof(RuleId), OrderByType.Asc, nameof(ChatId), OrderByType.Asc, nameof(MessageId), OrderByType.Asc, true)]
[SugarIndex("ix_sys_telegram_relay_message_bot_id_sent_message_id", nameof(BotId), OrderByType.Asc, nameof(SentMessageId), OrderByType.Asc)]
[SugarIndex("ix_sys_telegram_relay_message_rule_id_created_at", nameof(RuleId), OrderByType.Asc, nameof(CreatedAt), OrderByType.Asc)]
[DiffLogIgnored]
public sealed class SysTelegramRelayMessage : AppRecord
{
    /// <summary>
    /// 中转规则 ID
    /// </summary>
    [SugarColumn(ColumnName = "rule_id", IsNullable = false, ColumnDescription = "中转规则 ID")]
    public Guid RuleId { get; set; }

    /// <summary>
    /// 机器人 ID
    /// </summary>
    [SugarColumn(ColumnName = "bot_id", IsNullable = false, ColumnDescription = "机器人 ID")]
    public Guid BotId { get; set; }

    /// <summary>
    /// 方向
    /// </summary>
    [SugarColumn(ColumnName = "direction", IsNullable = false, ColumnDescription = "方向")]
    public TelegramRelayDirection Direction { get; set; }

    /// <summary>
    /// 收到的消息所在的群
    /// </summary>
    [SugarColumn(ColumnName = "chat_id", IsNullable = false, ColumnDescription = "收到的消息所在的群")]
    public long ChatId { get; set; }

    /// <summary>
    /// 收到的消息 ID
    /// </summary>
    [SugarColumn(ColumnName = "message_id", IsNullable = false, ColumnDescription = "收到的消息 ID")]
    public long MessageId { get; set; }

    /// <summary>
    /// 发到的群
    /// </summary>
    [SugarColumn(ColumnName = "sent_chat_id", IsNullable = false, ColumnDescription = "发到的群")]
    public long SentChatId { get; set; }

    /// <summary>
    /// 发出的消息 ID
    /// </summary>
    /// <remarks>
    /// 为空即还在发，或没发出去
    /// </remarks>
    [SugarColumn(ColumnName = "sent_message_id", IsNullable = true, ColumnDescription = "发出的消息 ID")]
    public long? SentMessageId { get; set; }

    /// <summary>
    /// 带回来时引用的消息 ID
    /// </summary>
    /// <remarks>
    /// 只有带回的回复有：来源群里最初提问的那一条
    /// </remarks>
    [SugarColumn(ColumnName = "quoted_message_id", IsNullable = true, ColumnDescription = "带回来时引用的消息 ID")]
    public long? QuotedMessageId { get; set; }

    /// <summary>
    /// 是否还在等回复
    /// </summary>
    /// <remarks>
    /// 只有转过去的提问会等：等到第一条回复，或提示过没等到，就改成否
    /// </remarks>
    [SugarColumn(ColumnName = "is_waiting", IsNullable = false, ColumnDescription = "是否还在等回复")]
    public bool IsWaiting { get; set; }

    /// <summary>
    /// 等到什么时候
    /// </summary>
    /// <remarks>
    /// 只有转过去的提问有，过了它的回复不再带回
    /// </remarks>
    [SugarColumn(ColumnName = "expires_at", IsNullable = true, ColumnDescription = "等到什么时候")]
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>
    /// 带回的是哪一次 Update 的内容
    /// </summary>
    /// <remarks>
    /// 对方改回复时按它分先后，晚到的旧内容不会盖掉新的
    /// </remarks>
    [SugarColumn(ColumnName = "update_id", IsNullable = false, ColumnDescription = "带回的是哪一次 Update 的内容")]
    public long UpdateId { get; set; }
}

/// <summary>
/// 中转的方向
/// </summary>
public enum TelegramRelayDirection
{
    /// <summary>
    /// 转过去的提问
    /// </summary>
    Ask = 1,

    /// <summary>
    /// 带回来的回复
    /// </summary>
    Answer = 2,
}
