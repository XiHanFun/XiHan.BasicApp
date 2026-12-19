// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 机器人渠道的广播
/// </summary>
/// <remarks>
/// 正文按机器人渠道的模板渲染（当前一侧启用的同编码模板优先，没有取平台的），
/// 给本侧每个服务商的缺省机器人各写一条排队中的消息，平台一侧另给每个启用的 Telegram 机器人的每个广播群各写一条
/// （在调用的工作单元里，随业务一起提交），再唤醒发送循环。只用本侧的机器人（租户的通知不进平台的群，Telegram 只在平台）
/// </remarks>
/// <param name="templates">模板服务</param>
/// <param name="bots">机器人配置服务</param>
/// <param name="telegram">Telegram 机器人服务</param>
/// <param name="messages">机器人消息仓储</param>
/// <param name="ids">标识生成器</param>
/// <param name="options">选项</param>
/// <param name="brand">模板变量 brand 的补值</param>
/// <param name="signal">唤醒信号</param>
public sealed class BotBroadcaster(MessageTemplateService templates, BotConfigService bots, TelegramBotService telegram, IRepository<SysBotMessage, Guid> messages, IIdGenerator<Guid> ids, NotificationOptions options, MessageBrand brand, MessageDispatchSignal signal)
{
    /// <summary>
    /// 当前一侧有没有可用的机器人与模板
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="templateCode">机器人渠道的模板编码</param>
    /// <returns>是否有</returns>
    public async ValueTask<bool> CanBroadcastAsync(InvocationContext context, string templateCode)
    {
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var reachable = (await bots.DefaultsAsync(owner, context.CancellationToken).ConfigureAwait(false)).Count > 0
            || (IsPlatform(owner) && (await telegram.BroadcastTargetsAsync(context.CancellationToken).ConfigureAwait(false)).Count > 0);
        return reachable && await templates.ResolveAsync(owner, TemplateChannel.Bot, templateCode, context.CancellationToken).ConfigureAwait(false) is not null;
    }

    /// <summary>
    /// 按模板渲染一条纯文本消息，排队到本侧每个服务商的缺省机器人
    /// </summary>
    /// <remarks>
    /// 没给品牌名即补上这一侧站点设置的系统名（与邮件、短信同）
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="templateCode">机器人渠道的模板编码</param>
    /// <param name="parameters">模板参数</param>
    /// <param name="businessType">关联的业务类型</param>
    /// <param name="businessId">关联的业务 ID</param>
    /// <returns>排队的条数；没有模板即 <c>NOTIFICATION_UNAVAILABLE_002</c>，渲染失败即 <c>NOTIFICATION_VALIDATION_007</c></returns>
    public async ValueTask<Result<int>> EnqueueAsync(InvocationContext context, string templateCode, IReadOnlyList<KeyValuePair<string, string?>> parameters, string? businessType, string? businessId)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(parameters);
        var owner = SideRows.SideOf(context);
        // 先渲染正文：取模板、补上品牌名，渲染成纯文本（参数不做 HTML 编码）
        var template = await templates.ResolveAsync(owner, TemplateChannel.Bot, templateCode, context.CancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return Error.Unavailable(NotificationErrors.TemplateMissing, NotificationMessages.TemplateMissing, MessageArguments.Of(("code", templateCode)));
        }

        var completed = await brand.CompleteAsync(parameters, owner, context.CancellationToken).ConfigureAwait(false);
        if (!completed.TryGetValue(out var values))
        {
            return completed.Error!;
        }

        if (!TemplateRenderer.TryRender(template.Content, values, html: false, out var rendered, out var error))
        {
            return Error.Validation(NotificationErrors.TemplateInvalid, NotificationMessages.TemplateInvalid, MessageArguments.Of(("detail", error ?? string.Empty)));
        }

        var text = rendered.Trim();
        var sender = Guid.TryParse(context.GetSecurity().Principal.Id, out var caller) ? caller : (Guid?)null;
        // 再定发给谁：本侧每个服务商的缺省机器人，平台一侧另加 Telegram 的每个广播群
        var targets = (await bots.DefaultsAsync(owner, context.CancellationToken).ConfigureAwait(false))
            .Select(static b => ((BotChannel)(int)b.Provider, b.Id, (string?)null))
            .ToList();
        if (IsPlatform(owner))
        {
            targets.AddRange((await telegram.BroadcastTargetsAsync(context.CancellationToken).ConfigureAwait(false)).Select(static t => (BotChannel.Telegram, t.Bot.Id, (string?)t.ChatId)));
        }

        // 每个目标各排队一条，互不影响地发送与重试
        foreach (var (channel, configId, chatId) in targets)
        {
            var added = await messages.AddAsync(new SysBotMessage
            {
                Id = ids.NewId(),
                OwnerTenantId = owner,
                SenderId = sender,
                Channel = channel,
                ChatId = chatId,
                ConfigId = configId,
                Content = text,
                MaxAttempts = options.MaxAttempts,
                BusinessType = businessType,
                BusinessId = businessId,
            }, context.CancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
            {
                return added.Error!;
            }
        }

        // 提前唤醒发送循环；这时可能还没提交，取不到的留到下一轮
        if (targets.Count > 0)
        {
            signal.Pulse();
        }

        return targets.Count;
    }

    /// <summary>
    /// 是否平台一侧
    /// </summary>
    /// <param name="owner">侧</param>
    /// <returns>是平台为真</returns>
    private static bool IsPlatform(string owner) => string.Equals(owner, TenantIds.Platform, StringComparison.Ordinal);
}
