// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Operations.TelegramChatBindings;

namespace XiHan.BasicApp.Notification.Operations.TelegramRelayRules;

/// <summary>
/// 一条 Telegram 中转规则
/// </summary>
/// <param name="Id">规则 ID</param>
/// <param name="BotId">机器人 ID</param>
/// <param name="BotName">机器人名称（机器人已删除为空）</param>
/// <param name="SourceChatId">来源群的 chat ID</param>
/// <param name="SourceSenders">来源群里听谁的（逗号分隔）</param>
/// <param name="Pattern">只转哪些（关键词或正则），为空即全转</param>
/// <param name="TargetChatId">目标群的 chat ID</param>
/// <param name="TargetSenders">目标群里等谁回（逗号分隔）</param>
/// <param name="Template">发过去的写法（模板）</param>
/// <param name="WaitMinutes">等回复的分钟数</param>
/// <param name="NotifyOnTimeout">没等到时是否在来源群里回一句</param>
/// <param name="AcceptUnquoted">没引用的回复是否也算</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Remark">备注</param>
/// <param name="CreatedAt">创建时间</param>
/// <param name="ModifiedAt">修改时间</param>
public sealed record TelegramRelayRuleResponse(
    Guid Id,
    Guid BotId,
    string? BotName,
    long SourceChatId,
    string SourceSenders,
    string? Pattern,
    long TargetChatId,
    string TargetSenders,
    string Template,
    int WaitMinutes,
    bool NotifyOnTimeout,
    bool AcceptUnquoted,
    bool IsEnabled,
    string? Remark,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="r">规则</param>
    /// <param name="botName">机器人名称</param>
    /// <returns>响应</returns>
    public static TelegramRelayRuleResponse From(SysTelegramRelayRule r, string? botName)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new(r.Id, r.BotId, botName, r.SourceChatId, r.SourceSenders, r.Pattern, r.TargetChatId, r.TargetSenders, r.Template, r.WaitMinutes, r.NotifyOnTimeout, r.AcceptUnquoted, r.IsEnabled, r.Remark, r.CreatedAt, r.ModifiedAt);
    }
}

/// <summary>
/// <c>telegram-relay-rules.create</c> 的请求
/// </summary>
/// <param name="BotId">机器人 ID</param>
/// <param name="SourceChatId">来源群的 chat ID（负数）</param>
/// <param name="SourceSenders">来源群里听谁的（逗号分隔的用户名或用户 ID）</param>
/// <param name="TargetChatId">目标群的 chat ID（负数）</param>
/// <param name="TargetSenders">目标群里等谁回（逗号分隔的用户名或用户 ID）</param>
/// <param name="Pattern">只转哪些（关键词或正则），不填即全转</param>
/// <param name="Template">发过去的写法（模板，变量有 <c>text</c>、<c>name</c>、<c>username</c>，不填即原样转）</param>
/// <param name="WaitMinutes">等回复的分钟数（1 到 1440，缺省 5）</param>
/// <param name="NotifyOnTimeout">没等到时是否在来源群里回一句</param>
/// <param name="AcceptUnquoted">没引用的回复是否也算</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Remark">备注</param>
public sealed record CreateTelegramRelayRuleRequest(
    Guid BotId,
    long SourceChatId,
    [Required, StringLength(500, MinimumLength = 1)] string SourceSenders,
    long TargetChatId,
    [Required, StringLength(500, MinimumLength = 1)] string TargetSenders,
    [StringLength(500)] string? Pattern = null,
    [StringLength(1000, MinimumLength = 1)] string Template = "{{text}}",
    [Range(1, 1440)] int WaitMinutes = 5,
    bool NotifyOnTimeout = false,
    bool AcceptUnquoted = false,
    bool IsEnabled = true,
    [StringLength(500)] string? Remark = null)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    /// <returns>内容</returns>
    public TelegramRelayRuleDraft ToDraft() => new(BotId, SourceChatId, SourceSenders, Pattern, TargetChatId, TargetSenders, Template, WaitMinutes, NotifyOnTimeout, AcceptUnquoted, IsEnabled, Remark);
}

/// <summary>
/// <c>telegram-relay-rules.update</c> 的请求
/// </summary>
/// <remarks>
/// 标识由路由值 <c>{id}</c> 绑定
/// </remarks>
/// <param name="Id">规则 ID</param>
/// <param name="BotId">机器人 ID</param>
/// <param name="SourceChatId">来源群的 chat ID（负数）</param>
/// <param name="SourceSenders">来源群里听谁的（逗号分隔的用户名或用户 ID）</param>
/// <param name="TargetChatId">目标群的 chat ID（负数）</param>
/// <param name="TargetSenders">目标群里等谁回（逗号分隔的用户名或用户 ID）</param>
/// <param name="Pattern">只转哪些（关键词或正则），不填即全转</param>
/// <param name="Template">发过去的写法（模板，变量有 <c>text</c>、<c>name</c>、<c>username</c>，不填即原样转）</param>
/// <param name="WaitMinutes">等回复的分钟数（1 到 1440，缺省 5）</param>
/// <param name="NotifyOnTimeout">没等到时是否在来源群里回一句</param>
/// <param name="AcceptUnquoted">没引用的回复是否也算</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Remark">备注</param>
public sealed record UpdateTelegramRelayRuleRequest(
    Guid Id,
    Guid BotId,
    long SourceChatId,
    [Required, StringLength(500, MinimumLength = 1)] string SourceSenders,
    long TargetChatId,
    [Required, StringLength(500, MinimumLength = 1)] string TargetSenders,
    [StringLength(500)] string? Pattern = null,
    [StringLength(1000, MinimumLength = 1)] string Template = "{{text}}",
    [Range(1, 1440)] int WaitMinutes = 5,
    bool NotifyOnTimeout = false,
    bool AcceptUnquoted = false,
    bool IsEnabled = true,
    [StringLength(500)] string? Remark = null)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    /// <returns>内容</returns>
    public TelegramRelayRuleDraft ToDraft() => new(BotId, SourceChatId, SourceSenders, Pattern, TargetChatId, TargetSenders, Template, WaitMinutes, NotifyOnTimeout, AcceptUnquoted, IsEnabled, Remark);
}

/// <summary>
/// <c>telegram-relay-rules.options</c> 的请求
/// </summary>
public sealed record TelegramRelayRuleOptionsRequest;

/// <summary>
/// 编辑中转规则时的选项
/// </summary>
/// <param name="Bots">机器人（按排序与名称）</param>
public sealed record TelegramRelayRuleOptionsResponse(IReadOnlyList<TelegramBindingBotResponse> Bots);
