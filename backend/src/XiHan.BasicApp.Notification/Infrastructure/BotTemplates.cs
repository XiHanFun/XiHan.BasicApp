// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 已经写成 Markdown 的变量值
/// </summary>
/// <remarks>
/// 变量的值缺省按字面显示，里面的记号不当格式；值自己就是排好版的 Markdown 时用它包起来
/// </remarks>
/// <param name="Text">Markdown</param>
public sealed record BotMarkup(string Text)
{
    /// <inheritdoc />
    public override string ToString() => Text;
}

/// <summary>
/// 按编码渲染机器人的回复与通知
/// </summary>
/// <remarks>
/// 变量的值按字面显示：别人写的字里带 <c>*</c>、<c>_</c> 这类记号也不会变成格式；要点一下就能复制的，在模板里用反引号包住变量
/// </remarks>
/// <param name="registry">随程序发布的模板</param>
/// <param name="templates">模板服务</param>
/// <param name="entries">模板缓存</param>
/// <param name="logger">日志</param>
public sealed partial class BotTemplates(BotTemplateRegistry registry, MessageTemplateService templates, MessageTemplateEntries entries, ILogger<BotTemplates> logger)
{
    /// <summary>
    /// 渲染一份模板
    /// </summary>
    /// <remarks>
    /// 登记过的编码（<see cref="BotTemplateServiceCollectionExtensions.AddBotTemplates"/>）依次看这一侧的、平台的、随程序发布的，都只看要的语言；停用、写错或渲染出来是空的跳过，所以总有得发
    /// 没登记的编码只看消息模板：最近一级启用的，按语言挑一份
    /// </remarks>
    /// <param name="owner">侧</param>
    /// <param name="language">语言</param>
    /// <param name="code">模板编码</param>
    /// <param name="values">变量；文字、数字、是否、<see cref="BotMarkup"/>，以及由名字与值组成的列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>Markdown；没登记又没有启用的即 <c>NOTIFICATION_UNAVAILABLE_002</c>，渲染失败即 <c>NOTIFICATION_VALIDATION_007</c></returns>
    public async Task<Result<string>> RenderAsync(string owner, string language, string code, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(values);
        var wanted = MessageLanguages.Parse(language) ?? MessageLanguages.Default;
        if (registry.ContentOf(code, wanted) is not { } shipped)
        {
            var template = await templates.ResolveAsync(owner, TemplateChannel.Bot, code, wanted, cancellationToken).ConfigureAwait(false);
            return template is null
                ? Error.Unavailable(NotificationErrors.TemplateMissing, NotificationMessages.TemplateMissing, MessageArguments.Of(("code", code)))
                : BotMarkdown.RenderLiteral(template.Content, template.ContentFormat, values);
        }

        // 租户自己写的优先，再看平台的；写坏的那份记一笔，接着看下一级
        foreach (var side in TenantIds.IsPlatform(owner) ? [TenantIds.Platform] : new[] { owner, TenantIds.Platform })
        {
            var versions = await entries.OfAsync(side, TemplateChannel.Bot, code, cancellationToken).ConfigureAwait(false);
            if (versions.FirstOrDefault(v => string.Equals(v.Language, wanted, StringComparison.OrdinalIgnoreCase)) is not { } version)
            {
                continue;
            }

            var rendered = BotMarkdown.RenderLiteral(version.Content, version.ContentFormat, values);
            if (rendered.TryGetValue(out var text) && text.Length > 0)
            {
                return text;
            }

            LogUnusable(logger, code, wanted, side, rendered.IsFailure ? rendered.Error!.Code : "empty");
        }

        return BotMarkdown.RenderLiteral(shipped, NotificationContentFormat.Markdown, values);
    }

    /// <summary>
    /// 记下后台里的一份模板用不了
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="code">模板编码</param>
    /// <param name="language">语言</param>
    /// <param name="owner">侧</param>
    /// <param name="reason">错误码，渲染出来是空的写 <c>empty</c></param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Bot template {Code} ({Language}) of {Owner} cannot be used, falling back: {Reason}.")]
    private static partial void LogUnusable(ILogger logger, string code, string language, string owner, string reason);
}
