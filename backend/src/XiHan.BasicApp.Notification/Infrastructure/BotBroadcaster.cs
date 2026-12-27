// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 群机器人消息的排队（<see cref="IBotMessenger"/> 的实现）
/// </summary>
/// <remarks>
/// 正文按机器人渠道的模板渲染（当前一侧启用的同编码模板优先，没有取平台的），语言取目标自己的：
/// Telegram 看会话设过的语言，没有与别家一样用机器人的缺省语言
/// 模板启用着、只是没有这种语言的，用随程序发布的那份（<see cref="BotTemplateRegistry"/>）；都停用了就不发
/// 给本侧每个服务商的缺省机器人各写一条排队中的消息，平台一侧另给每个启用的 Telegram 机器人的每个广播群各写一条
/// （在调用的工作单元里，随业务一起提交），再唤醒发送循环。只用本侧的机器人（租户的通知不进平台的群，Telegram 只在平台）
/// </remarks>
/// <param name="templates">模板服务</param>
/// <param name="registry">随程序发布的机器人模板</param>
/// <param name="bots">机器人配置服务</param>
/// <param name="telegram">Telegram 机器人服务</param>
/// <param name="languages">Telegram 会话的语言</param>
/// <param name="messages">机器人消息仓储</param>
/// <param name="ids">标识生成器</param>
/// <param name="options">选项</param>
/// <param name="brand">模板变量 brand 的补值</param>
/// <param name="localizer">按钮文字的翻译</param>
/// <param name="signal">唤醒信号</param>
public sealed class BotBroadcaster(
    MessageTemplateService templates,
    BotTemplateRegistry registry,
    BotConfigService bots,
    TelegramBotService telegram,
    TelegramChatLanguages languages,
    IRepository<SysBotMessage, Guid> messages,
    IIdGenerator<Guid> ids,
    NotificationOptions options,
    MessageBrand brand,
    IMessageLocalizer localizer,
    MessageDispatchSignal signal) : IBotMessenger
{
    /// <inheritdoc />
    public async ValueTask<bool> CanSendAsync(InvocationContext context, string templateCode)
    {
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var reachable = (await bots.DefaultsAsync(owner, context.CancellationToken).ConfigureAwait(false)).Count > 0
            || (TenantIds.IsPlatform(owner) && (await telegram.BroadcastTargetsAsync(context.CancellationToken).ConfigureAwait(false)).Count > 0);
        return reachable && (await templates.VersionsAsync(owner, TemplateChannel.Bot, templateCode, context.CancellationToken).ConfigureAwait(false)).Count > 0;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 没给品牌名即补上这一侧站点设置的系统名（与邮件、短信同）
    /// 没有模板即 <c>NOTIFICATION_UNAVAILABLE_002</c>，渲染失败即 <c>NOTIFICATION_VALIDATION_007</c>
    /// </remarks>
    public async ValueTask<Result<int>> EnqueueAsync(InvocationContext context, BotMessage message)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(message);
        var owner = SideRows.SideOf(context);
        var versions = await templates.VersionsAsync(owner, TemplateChannel.Bot, message.TemplateCode, context.CancellationToken).ConfigureAwait(false);
        if (versions.Count == 0)
        {
            return Error.Unavailable(NotificationErrors.TemplateMissing, NotificationMessages.TemplateMissing, MessageArguments.Of(("code", message.TemplateCode)));
        }

        var completed = await brand.CompleteAsync(message.Parameters, owner, context.CancellationToken).ConfigureAwait(false);
        if (!completed.TryGetValue(out var values))
        {
            return completed.Error!;
        }

        var sender = Guid.TryParse(context.GetSecurity().Principal.Id, out var caller) ? caller : (Guid?)null;
        var targets = await TargetsAsync(owner, context.CancellationToken).ConfigureAwait(false);
        // 每个目标各排队一条，互不影响地发送与重试；同一种语言只渲染一次
        var contents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in targets)
        {
            var template = TemplateFor(versions, message.TemplateCode, target.Language);
            if (!contents.TryGetValue(template.Language, out var text))
            {
                var rendered = BotMarkdown.Render(template.Content, template.ContentFormat, values);
                if (!rendered.TryGetValue(out text))
                {
                    return rendered.Error!;
                }

                contents[template.Language] = text;
            }

            var row = new SysBotMessage
            {
                Id = ids.NewId(),
                OwnerTenantId = owner,
                SenderId = sender,
                Channel = target.Channel,
                ChatId = target.ChatId,
                ConfigId = target.ConfigId,
                MaxAttempts = options.MaxAttempts,
                BusinessType = message.BusinessType,
                BusinessId = message.BusinessId,
            };
            // 按钮文字也按群的语言。Telegram 把按钮存下来，点的时候按 ID 找回；别家没有按钮，把链接接在正文后面
            var buttons = (message.Buttons ?? []).Select(b => b with { Label = localizer.TextOf(b.Label, target.Language) }).ToList();
            if (target.Channel == BotChannel.Telegram)
            {
                row.Content = text;
                row.Buttons = buttons.Count > 0 ? JsonSerializer.Serialize(buttons, NotificationJsonContext.Default.ListBotButton) : null;
            }
            else
            {
                row.Content = WithLinks(text, buttons);
            }

            var added = await messages.AddAsync(row, context.CancellationToken).ConfigureAwait(false);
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
    /// 一种语言用哪份模板
    /// </summary>
    /// <param name="versions">后台启用的各语言版本，至少一份</param>
    /// <param name="code">模板编码</param>
    /// <param name="language">目标的语言</param>
    /// <returns>后台这种语言的；没有取随程序发布的这种语言的，编码没登记过再按缺省语言挑</returns>
    private ResolvedTemplate TemplateFor(IReadOnlyList<ResolvedTemplate> versions, string code, string language)
    {
        var picked = MessageTemplateService.Pick(versions, language)!;
        return string.Equals(picked.Language, language, StringComparison.OrdinalIgnoreCase) || registry.ContentOf(code, language) is not { } shipped
            ? picked
            : new ResolvedTemplate(code, null, shipped, NotificationContentFormat.Markdown, language);
    }

    /// <summary>
    /// 发给谁、各用什么语言
    /// </summary>
    /// <param name="owner">侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本侧每个服务商的缺省机器人，平台一侧另加 Telegram 的每个广播群</returns>
    private async Task<IReadOnlyList<Target>> TargetsAsync(string owner, CancellationToken cancellationToken)
    {
        var targets = (await bots.DefaultsAsync(owner, cancellationToken).ConfigureAwait(false))
            .Select(static b => new Target((BotChannel)(int)b.Provider, b.Id, null, b.Language ?? BotLanguages.Default))
            .ToList();
        if (!TenantIds.IsPlatform(owner))
        {
            return targets;
        }

        foreach (var (bot, chatId) in await telegram.BroadcastTargetsAsync(cancellationToken).ConfigureAwait(false))
        {
            var chosen = long.TryParse(chatId, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var chat) ? await languages.OfAsync(bot.Id, chat, cancellationToken).ConfigureAwait(false) : null;
            targets.Add(new Target(BotChannel.Telegram, bot.Id, chatId, chosen ?? bot.Language ?? BotLanguages.Default));
        }

        return targets;
    }

    /// <summary>
    /// 把链接按钮接在正文后面
    /// </summary>
    /// <param name="text">正文</param>
    /// <param name="buttons">按钮，文字已翻译好</param>
    /// <returns>带链接的正文；动作按钮与正文里已有的网址不接</returns>
    private static string WithLinks(string text, List<BotButton> buttons)
    {
        var links = buttons
            .Where(b => b.Url is { } url && !text.Contains(url, StringComparison.OrdinalIgnoreCase))
            .Select(b => $"[{b.Label}]({b.Url})")
            .ToList();
        return links.Count == 0 ? text : $"{text}\n\n{string.Join("  ", links)}";
    }

    /// <summary>
    /// 一个目标
    /// </summary>
    /// <param name="Channel">通道</param>
    /// <param name="ConfigId">机器人配置或 Telegram 机器人的 ID</param>
    /// <param name="ChatId">Telegram 的 chat ID，别家为空</param>
    /// <param name="Language">要用的语言</param>
    private sealed record Target(BotChannel Channel, Guid ConfigId, string? ChatId, string Language);
}
