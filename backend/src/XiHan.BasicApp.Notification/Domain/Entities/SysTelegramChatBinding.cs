// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Notification.Domain.Entities;

/// <summary>
/// Telegram 群绑定（平台库实体，随所属侧）
/// </summary>
/// <remarks>
/// 把一个群绑到某一侧的一个业务主体（业务包登记的类型 + 键）：机器人由平台托管、群会话也是平台级的，绑定却属于发起它的那一侧，所以落平台库、按 <c>OwnerTenantId</c> 分侧，各侧只看得到、只确认与解绑自己的
/// 一行走完整个流程：生成绑定码即建行（只存码的 SHA-256，明文只在生成时返回一次），群里 <c>/bind</c> 用掉码、记下群与发起人并转为待确认，管理员确认后生效；码用过即清掉散列，过期的码不再认
/// 同一个机器人里一个群只能有一条待确认或已生效的绑定：在 <c>/bind</c> 与确认时核对，不建唯一索引（没用码的行还没有群，各库对空值的唯一约束不一样）；同时用一个码由并发戳挡住第二个
/// 主体的显示名生成时存快照：列表不必逐条回调业务包，主体改名后列表仍显示生成时的名字
/// 生效的绑定按机器人与群读穿共享缓存（处理每条群消息都要查），确认与解绑在工作单元结束之后失效；解绑即软删除
/// </remarks>
[SugarTable(TableName = "sys_telegram_chat_binding", TableDescription = "Telegram 群绑定（平台库实体，随所属侧）")]
[SugarIndex("ix_sys_telegram_chat_binding_bot_id_chat_id", nameof(BotId), OrderByType.Asc, nameof(ChatId), OrderByType.Asc)]
[SugarIndex("ix_sys_telegram_chat_binding_bot_id_code_hash", nameof(BotId), OrderByType.Asc, nameof(CodeHash), OrderByType.Asc)]
public sealed class SysTelegramChatBinding : AppAuditedEntity, IOwnedByTenant
{
    /// <inheritdoc />
    [SugarColumn(ColumnName = "owner_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "属主租户 ID")]
    public string OwnerTenantId { get; set; } = string.Empty;

    /// <summary>
    /// 机器人 ID
    /// </summary>
    [SugarColumn(ColumnName = "bot_id", IsNullable = false, ColumnDescription = "机器人 ID")]
    public Guid BotId { get; set; }

    /// <summary>
    /// 主体类型（业务包登记的）
    /// </summary>
    [SugarColumn(ColumnName = "owner_kind", Length = 64, IsNullable = false, ColumnDescription = "主体类型（业务包登记的）")]
    public string OwnerKind { get; set; } = string.Empty;

    /// <summary>
    /// 主体键
    /// </summary>
    [SugarColumn(ColumnName = "owner_key", Length = 128, IsNullable = false, ColumnDescription = "主体键")]
    public string OwnerKey { get; set; } = string.Empty;

    /// <summary>
    /// 主体显示名（生成时的快照）
    /// </summary>
    [SugarColumn(ColumnName = "owner_name", Length = 256, IsNullable = false, ColumnDescription = "主体显示名（生成时的快照）")]
    public string OwnerName { get; set; } = string.Empty;

    /// <summary>
    /// 状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public TelegramChatBindingStatus Status { get; set; } = TelegramChatBindingStatus.CodeIssued;

    /// <summary>
    /// 绑定码的 SHA-256（十六进制小写）
    /// </summary>
    /// <remarks>
    /// 用过即清空
    /// </remarks>
    [SugarColumn(ColumnName = "code_hash", Length = 64, IsNullable = true, ColumnDescription = "绑定码的 SHA-256（十六进制小写）")]
    public string? CodeHash { get; set; }

    /// <summary>
    /// 绑定码的到期时间
    /// </summary>
    [SugarColumn(ColumnName = "code_expires_at", IsNullable = false, ColumnDescription = "绑定码的到期时间")]
    public DateTimeOffset CodeExpiresAt { get; set; }

    /// <summary>
    /// 群的 chat ID
    /// </summary>
    /// <remarks>
    /// 群里发了 <c>/bind</c> 才有
    /// </remarks>
    [SugarColumn(ColumnName = "chat_id", IsNullable = true, ColumnDescription = "群的 chat ID")]
    public long? ChatId { get; set; }

    /// <summary>
    /// 群名称（发 <c>/bind</c> 时的）
    /// </summary>
    [SugarColumn(ColumnName = "chat_title", Length = 256, IsNullable = true, ColumnDescription = "群名称（发 /bind 时的）")]
    public string? ChatTitle { get; set; }

    /// <summary>
    /// 发 <c>/bind</c> 的 Telegram 用户 ID
    /// </summary>
    [SugarColumn(ColumnName = "requested_by", IsNullable = true, ColumnDescription = "发 /bind 的 Telegram 用户 ID")]
    public long? RequestedBy { get; set; }

    /// <summary>
    /// 群里发 <c>/bind</c> 的时间
    /// </summary>
    [SugarColumn(ColumnName = "requested_at", IsNullable = true, ColumnDescription = "群里发 /bind 的时间")]
    public DateTimeOffset? RequestedAt { get; set; }

    /// <summary>
    /// 确认生效的时间
    /// </summary>
    [SugarColumn(ColumnName = "confirmed_at", IsNullable = true, ColumnDescription = "确认生效的时间")]
    public DateTimeOffset? ConfirmedAt { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}

/// <summary>
/// Telegram 群绑定的状态
/// </summary>
public enum TelegramChatBindingStatus
{
    /// <summary>
    /// 已生成绑定码，等群里发 <c>/bind</c>
    /// </summary>
    CodeIssued = 1,

    /// <summary>
    /// 群里已发 <c>/bind</c>，等管理员确认
    /// </summary>
    AwaitingConfirmation = 2,

    /// <summary>
    /// 已生效
    /// </summary>
    Active = 3,
}
