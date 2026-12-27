// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.BasicApp.Contracts.Notification;

namespace XiHan.BasicApp.Notification.Domain.Entities;

/// <summary>
/// Telegram 会话的语言（平台库实体，平台托管）
/// </summary>
/// <remarks>
/// 群或私聊里用 <c>/language</c> 设过语言的才有一行，没有即用机器人的缺省语言；清除就是删掉这一行
/// 发给这个会话的消息与命令回复都按它挑语言，不跟随发消息那个人的客户端语言，一个群里的人看到的是同一种
/// 按机器人与会话读穿共享缓存（处理每条消息都要查），改动即失效
/// </remarks>
[SugarTable(TableName = "sys_telegram_chat", TableDescription = "Telegram 会话的语言（平台库实体，平台托管）")]
[SugarIndex("ux_sys_telegram_chat_bot_id_chat_id", nameof(BotId), OrderByType.Asc, nameof(ChatId), OrderByType.Asc, true)]
public sealed class SysTelegramChat : AppEntity
{
    /// <summary>
    /// 机器人 ID
    /// </summary>
    [SugarColumn(ColumnName = "bot_id", IsNullable = false, ColumnDescription = "机器人 ID")]
    public Guid BotId { get; set; }

    /// <summary>
    /// 会话的 chat ID
    /// </summary>
    [SugarColumn(ColumnName = "chat_id", IsNullable = false, ColumnDescription = "会话的 chat ID")]
    public long ChatId { get; set; }

    /// <summary>
    /// 语言
    /// </summary>
    /// <remarks>
    /// 取值见 <see cref="MessageLanguages"/>
    /// </remarks>
    [SugarColumn(ColumnName = "language", Length = MessageLanguages.MaxLength, IsNullable = false, ColumnDescription = "语言")]
    public string Language { get; set; } = string.Empty;
}
