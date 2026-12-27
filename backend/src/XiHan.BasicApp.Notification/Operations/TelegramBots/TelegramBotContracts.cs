// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Operations.TelegramBots;

/// <summary>
/// 一个 Telegram 机器人（令牌不回显）
/// </summary>
/// <param name="Id">机器人 ID</param>
/// <param name="Name">名称</param>
/// <param name="HasToken">是否存了令牌</param>
/// <param name="AdminUsers">管理员用户 ID（逗号分隔）</param>
/// <param name="AllowedGroupChatIds">群组白名单（逗号分隔）</param>
/// <param name="AllowedCommands">命令白名单（逗号分隔）</param>
/// <param name="EnableFallbackReply">是否兜底回复</param>
/// <param name="EnableTranslation">是否在群里中英互译</param>
/// <param name="BroadcastChatIds">广播群（逗号分隔）</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Order">排序</param>
/// <param name="Remark">备注</param>
/// <param name="Language">缺省语言</param>
/// <param name="CreatedAt">创建时间</param>
/// <param name="ModifiedAt">修改时间</param>
public sealed record TelegramBotResponse(Guid Id, string Name, bool HasToken, string? AdminUsers, string? AllowedGroupChatIds, string? AllowedCommands, bool EnableFallbackReply, bool EnableTranslation, string? BroadcastChatIds, bool IsEnabled, int Order, string? Remark, string Language, DateTimeOffset CreatedAt, DateTimeOffset? ModifiedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="b">机器人</param>
    /// <returns>响应</returns>
    public static TelegramBotResponse From(SysTelegramBot b)
    {
        ArgumentNullException.ThrowIfNull(b);
        return new(b.Id, b.Name, !string.IsNullOrEmpty(b.Token), b.AdminUsers, b.AllowedGroupChatIds, b.AllowedCommands, b.EnableFallbackReply, b.EnableTranslation, b.BroadcastChatIds, b.IsEnabled, b.Order, b.Remark, b.Language ?? MessageLanguages.Default, b.CreatedAt, b.ModifiedAt);
    }
}

/// <summary>
/// <c>telegram-bots.create</c> 的请求
/// </summary>
/// <param name="Name">名称（唯一）</param>
/// <param name="Token">令牌（形如 <c>123456:ABC…</c>）</param>
/// <param name="AdminUsers">管理员用户 ID（逗号分隔）</param>
/// <param name="AllowedGroupChatIds">群组白名单（逗号分隔）</param>
/// <param name="AllowedCommands">命令白名单（逗号分隔）</param>
/// <param name="EnableFallbackReply">是否兜底回复</param>
/// <param name="EnableTranslation">是否在群里中英互译</param>
/// <param name="BroadcastChatIds">广播群（逗号分隔）</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Order">排序</param>
/// <param name="Remark">备注</param>
/// <param name="Language">缺省语言（不填按 <c>zh-CN</c>）</param>
public sealed record CreateTelegramBotRequest(
    [Required, StringLength(64, MinimumLength = 1)] string Name,
    [Required, StringLength(256, MinimumLength = 1)] string Token,
    [StringLength(500)] string? AdminUsers = null,
    [StringLength(500)] string? AllowedGroupChatIds = null,
    [StringLength(500)] string? AllowedCommands = null,
    bool EnableFallbackReply = false,
    bool EnableTranslation = false,
    [StringLength(500)] string? BroadcastChatIds = null,
    bool IsEnabled = true,
    [Range(0, 100_000)] int Order = 0,
    [StringLength(500)] string? Remark = null,
    [RegularExpression(MessageLanguages.Pattern)] string? Language = null)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    /// <returns>内容</returns>
    public TelegramBotDraft ToDraft() => new(Name, Token, AdminUsers, AllowedGroupChatIds, AllowedCommands, EnableFallbackReply, EnableTranslation, BroadcastChatIds, IsEnabled, Order, Remark, Language);
}

/// <summary>
/// <c>telegram-bots.update</c> 的请求
/// </summary>
/// <remarks>
/// 令牌不填即保留。标识由路由值 <c>{id}</c> 绑定
/// </remarks>
/// <param name="Id">机器人 ID</param>
/// <param name="Name">名称（唯一）</param>
/// <param name="Token">令牌</param>
/// <param name="AdminUsers">管理员用户 ID（逗号分隔）</param>
/// <param name="AllowedGroupChatIds">群组白名单（逗号分隔）</param>
/// <param name="AllowedCommands">命令白名单（逗号分隔）</param>
/// <param name="EnableFallbackReply">是否兜底回复</param>
/// <param name="EnableTranslation">是否在群里中英互译</param>
/// <param name="BroadcastChatIds">广播群（逗号分隔）</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Order">排序</param>
/// <param name="Remark">备注</param>
/// <param name="Language">缺省语言（不填按 <c>zh-CN</c>）</param>
public sealed record UpdateTelegramBotRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string Name,
    [StringLength(256)] string? Token = null,
    [StringLength(500)] string? AdminUsers = null,
    [StringLength(500)] string? AllowedGroupChatIds = null,
    [StringLength(500)] string? AllowedCommands = null,
    bool EnableFallbackReply = false,
    bool EnableTranslation = false,
    [StringLength(500)] string? BroadcastChatIds = null,
    bool IsEnabled = true,
    [Range(0, 100_000)] int Order = 0,
    [StringLength(500)] string? Remark = null,
    [RegularExpression(MessageLanguages.Pattern)] string? Language = null)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    /// <returns>内容</returns>
    public TelegramBotDraft ToDraft() => new(Name, Token, AdminUsers, AllowedGroupChatIds, AllowedCommands, EnableFallbackReply, EnableTranslation, BroadcastChatIds, IsEnabled, Order, Remark, Language);
}

/// <summary>
/// <c>telegram-bots.options</c> 的请求
/// </summary>
public sealed record TelegramBotOptionsRequest;

/// <summary>
/// 编辑机器人时的选项
/// </summary>
/// <param name="Commands">登记的命令（按登记顺序）</param>
public sealed record TelegramBotOptionsResponse(IReadOnlyList<TelegramBotCommandResponse> Commands);

/// <summary>
/// 一条能放进白名单的命令
/// </summary>
/// <param name="Name">主命令（不带斜杠，与白名单里存的写法一致）</param>
/// <param name="Aliases">别名（不带斜杠），写进白名单与主命令等效</param>
/// <param name="Description">说明；没有即为空</param>
/// <param name="AdminOnly">是否只给管理员</param>
public sealed record TelegramBotCommandResponse(string Name, IReadOnlyList<string> Aliases, string? Description, bool AdminOnly)
{
    /// <summary>
    /// 由登记的命令转出
    /// </summary>
    /// <param name="route">命令路由</param>
    /// <param name="context">调用上下文，说明按它的语言翻译</param>
    /// <returns>响应</returns>
    public static TelegramBotCommandResponse From(TelegramCommandRoute route, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(context);
        // 说明可能是消息键也可能是原文，不是消息键的原样返回
        var description = string.IsNullOrWhiteSpace(route.Command.Description) ? null : context.Localize(route.Command.Description);
        return new(route.Command.Name.TrimStart('/'), [.. route.Aliases.Select(static a => a.TrimStart('/'))], description, route.Command.AdminOnly);
    }
}
