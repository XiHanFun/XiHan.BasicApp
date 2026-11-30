// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;

namespace XiHan.BasicApp.Notification.Operations.TelegramChatBindings;

/// <summary>
/// 一条 Telegram 群绑定
/// </summary>
/// <param name="Id">绑定 ID</param>
/// <param name="BotId">机器人 ID</param>
/// <param name="BotName">机器人名称（机器人已删除为空）</param>
/// <param name="OwnerKind">主体类型</param>
/// <param name="OwnerKindLabel">主体类型的名称（类型已不登记即类型本身）</param>
/// <param name="OwnerKey">主体键</param>
/// <param name="OwnerName">主体显示名（生成绑定码时的快照）</param>
/// <param name="Status">状态</param>
/// <param name="CodeExpiresAt">绑定码的到期时间</param>
/// <param name="ChatId">群的 chat ID（群里发了 <c>/bind</c> 才有）</param>
/// <param name="ChatTitle">群名称</param>
/// <param name="RequestedBy">发 <c>/bind</c> 的 Telegram 用户 ID</param>
/// <param name="RequestedAt">群里发 <c>/bind</c> 的时间</param>
/// <param name="ConfirmedAt">确认生效的时间</param>
/// <param name="Remark">备注</param>
/// <param name="CreatedAt">生成时间</param>
public sealed record TelegramChatBindingResponse(
    Guid Id,
    Guid BotId,
    string? BotName,
    string OwnerKind,
    string OwnerKindLabel,
    string OwnerKey,
    string OwnerName,
    TelegramChatBindingStatus Status,
    DateTimeOffset CodeExpiresAt,
    long? ChatId,
    string? ChatTitle,
    long? RequestedBy,
    DateTimeOffset? RequestedAt,
    DateTimeOffset? ConfirmedAt,
    string? Remark,
    DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="b">绑定</param>
    /// <param name="botName">机器人名称</param>
    /// <param name="kindLabel">主体类型的名称</param>
    /// <returns>响应</returns>
    public static TelegramChatBindingResponse From(SysTelegramChatBinding b, string? botName, string kindLabel)
    {
        ArgumentNullException.ThrowIfNull(b);
        return new(b.Id, b.BotId, botName, b.OwnerKind, kindLabel, b.OwnerKey, b.OwnerName, b.Status, b.CodeExpiresAt, b.ChatId, b.ChatTitle, b.RequestedBy, b.RequestedAt, b.ConfirmedAt, b.Remark, b.CreatedAt);
    }
}

/// <summary>
/// <c>telegram-chat-bindings.create</c> 的请求
/// </summary>
/// <param name="BotId">机器人 ID</param>
/// <param name="OwnerKind">主体类型</param>
/// <param name="OwnerKey">主体键</param>
/// <param name="ValidMinutes">绑定码的有效分钟数（1 到 10080，缺省 60）</param>
/// <param name="Remark">备注</param>
public sealed record CreateTelegramChatBindingRequest(
    Guid BotId,
    [Required, StringLength(TelegramBindingOwnerServiceCollectionExtensions.MaxKindLength, MinimumLength = 1)] string OwnerKind,
    [Required, StringLength(TelegramBindingOwnerServiceCollectionExtensions.MaxKeyLength, MinimumLength = 1)] string OwnerKey,
    [Range(1, 10_080)] int ValidMinutes = 60,
    [StringLength(500)] string? Remark = null)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    /// <returns>内容</returns>
    public TelegramChatBindingDraft ToDraft() => new(BotId, OwnerKind, OwnerKey, ValidMinutes, Remark);
}

/// <summary>
/// 生成的绑定码
/// </summary>
/// <remarks>
/// 明文只在这里出现一次，库里只存散列
/// </remarks>
/// <param name="Id">绑定 ID</param>
/// <param name="Code">绑定码（形如 <c>ABCD-EFGH-JKLM</c>）</param>
/// <param name="Command">在群里发送的命令（知道机器人用户名时点名，如 <c>/bind@ops_bot ABCD-EFGH-JKLM</c>）</param>
/// <param name="ExpiresAt">到期时间</param>
public sealed record TelegramChatBindingCodeResponse(Guid Id, string Code, string Command, DateTimeOffset ExpiresAt);

/// <summary>
/// <c>telegram-chat-bindings.options</c> 的请求
/// </summary>
public sealed record TelegramChatBindingOptionsRequest;

/// <summary>
/// 生成绑定码时的选项
/// </summary>
/// <param name="OwnerKinds">登记了的主体类型（按类型排序）</param>
/// <param name="Bots">机器人（按排序与名称）</param>
public sealed record TelegramChatBindingOptionsResponse(IReadOnlyList<TelegramBindingOwnerKindResponse> OwnerKinds, IReadOnlyList<TelegramBindingBotResponse> Bots);

/// <summary>
/// 一类主体
/// </summary>
/// <param name="Kind">主体类型</param>
/// <param name="Label">名称</param>
public sealed record TelegramBindingOwnerKindResponse(string Kind, string Label);

/// <summary>
/// 一个能绑群的机器人
/// </summary>
/// <param name="Id">机器人 ID</param>
/// <param name="Name">名称</param>
/// <param name="IsEnabled">是否启用</param>
public sealed record TelegramBindingBotResponse(Guid Id, string Name, bool IsEnabled);

/// <summary>
/// <c>telegram-chat-bindings.owners</c> 的请求
/// </summary>
/// <param name="OwnerKind">主体类型</param>
/// <param name="Keyword">关键字</param>
/// <param name="Keys">要回显的键；给了即只按它查</param>
public sealed record SearchTelegramChatBindingOwnersRequest(
    [Required, StringLength(TelegramBindingOwnerServiceCollectionExtensions.MaxKindLength, MinimumLength = 1)] string OwnerKind,
    [StringLength(64)] string? Keyword = null,
    [MaxLength(50)] IReadOnlyList<string>? Keys = null);

/// <summary>
/// 主体的候选
/// </summary>
/// <param name="Items">候选</param>
public sealed record TelegramChatBindingOwnersResponse(IReadOnlyList<TelegramBindingOwnerResponse> Items);

/// <summary>
/// 一个主体
/// </summary>
/// <param name="Key">键</param>
/// <param name="Label">显示名</param>
public sealed record TelegramBindingOwnerResponse(string Key, string Label);
