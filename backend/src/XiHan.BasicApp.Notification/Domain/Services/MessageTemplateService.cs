// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Domain.Services;

/// <summary>
/// 模板内容（新建与修改共用）
/// </summary>
/// <remarks>
/// 编码、渠道与语言只在新建时给
/// </remarks>
/// <param name="Name">名称</param>
/// <param name="Subject">主题</param>
/// <param name="Content">正文</param>
/// <param name="ContentFormat">正文格式；不给即按渠道的缺省</param>
/// <param name="Description">说明</param>
/// <param name="IsEnabled">是否启用</param>
/// <param name="Order">排序</param>
/// <param name="Remark">备注</param>
public sealed record TemplateDraft(string Name, string? Subject, string Content, NotificationContentFormat? ContentFormat, string? Description, bool IsEnabled, int Order, string? Remark);

/// <summary>
/// 消息模板的规则
/// </summary>
/// <remarks>
/// 编码在同一侧、同一渠道内加上语言唯一，三样建好不改；邮件、短信与机器人分语言，站内通知不分；主题与正文保存前做语法检查，主题只留给邮件与站内通知；
/// 租户读得到平台的模板、只改自己的，建同编码、同语言的即覆盖；取模板时当前一侧启用的优先，没有取平台启用的
/// </remarks>
/// <param name="templates">模板仓储</param>
/// <param name="ids">标识生成器</param>
/// <param name="entries">模板缓存（发送时读）</param>
/// <param name="shipped">随程序发布的模板</param>
public sealed class MessageTemplateService(IRepository<SysMessageTemplate, Guid> templates, IIdGenerator<Guid> ids, MessageTemplateEntries entries, ShippedTemplates shipped)
{
    /// <summary>
    /// 取这一侧看得到的模板
    /// </summary>
    /// <remarks>
    /// 自己的与平台的
    /// </remarks>
    /// <param name="owner">侧</param>
    /// <param name="id">模板 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模板；不存在即 <c>NOTIFICATION_NOTFOUND_003</c></returns>
    public async Task<Result<SysMessageTemplate>> FindVisibleAsync(string owner, Guid id, CancellationToken cancellationToken)
    {
        var found = await templates.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var template) && (TenantIds.IsPlatform(template.OwnerTenantId) || string.Equals(template.OwnerTenantId, owner, StringComparison.Ordinal))
            ? template
            : Error.NotFound(NotificationErrors.TemplateNotFound, NotificationMessages.TemplateNotFound, MessageArguments.Of(("id", id)));
    }

    /// <summary>
    /// 取这一侧能改的模板
    /// </summary>
    /// <param name="owner">侧</param>
    /// <param name="id">模板 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模板；看不到即 <c>NOTIFICATION_NOTFOUND_003</c>，租户碰平台的即 <c>NOTIFICATION_DENIED_002</c></returns>
    public async Task<Result<SysMessageTemplate>> FindOwnedAsync(string owner, Guid id, CancellationToken cancellationToken)
    {
        var found = await FindVisibleAsync(owner, id, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var template))
        {
            return found;
        }

        // 租户看得到平台的模板但不能改，要改就在自己这侧建同编码的覆盖它
        return string.Equals(template.OwnerTenantId, owner, StringComparison.Ordinal)
            ? template
            : Error.Denied(NotificationErrors.TemplateOtherSide, NotificationMessages.TemplateOtherSide, MessageArguments.Of(("id", id), ("name", template.Name)));
    }

    /// <summary>
    /// 发送时取模板：当前一侧启用的同编码模板，没有取平台启用的
    /// </summary>
    /// <remarks>
    /// 按语言挑哪一份见 <see cref="Pick"/>
    /// </remarks>
    /// <param name="owner">侧</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">编码</param>
    /// <param name="language">要的语言</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模板；都没有为 <see langword="null"/></returns>
    public async Task<ResolvedTemplate?> ResolveAsync(string owner, TemplateChannel channel, string code, string language, CancellationToken cancellationToken)
        => Pick(await VersionsAsync(owner, channel, code, cancellationToken).ConfigureAwait(false), channel, code, language);

    /// <summary>
    /// 发送时能用的各语言版本
    /// </summary>
    /// <remarks>
    /// 每种语言各看各的：当前一侧写了的用这一侧的，没写的用平台的；两侧各从缓存读（<see cref="MessageTemplateEntries"/>）
    /// </remarks>
    /// <param name="owner">侧</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>各语言版本；都没有为空</returns>
    public async Task<IReadOnlyList<ResolvedTemplate>> VersionsAsync(string owner, TemplateChannel channel, string code, CancellationToken cancellationToken)
    {
        var platform = await entries.OfAsync(TenantIds.Platform, channel, code, cancellationToken).ConfigureAwait(false);
        if (TenantIds.IsPlatform(owner))
        {
            return platform;
        }

        // 租户只盖住自己写了的那几种语言
        var own = await entries.OfAsync(owner, channel, code, cancellationToken).ConfigureAwait(false);
        return [.. own, .. platform.Where(p => own.All(o => !IsIn(o, p.Language)))];
    }

    /// <summary>
    /// 按语言挑一份
    /// </summary>
    /// <remarks>
    /// 先看后台里要的语言，再看随程序发布的这种语言；都没有取缺省语言的，再没有取排最前的
    /// </remarks>
    /// <param name="versions">后台启用的各语言版本</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">编码</param>
    /// <param name="language">要的语言</param>
    /// <returns>挑中的那份；后台一份启用的都没有为 <see langword="null"/></returns>
    public ResolvedTemplate? Pick(IReadOnlyList<ResolvedTemplate> versions, TemplateChannel channel, string code, string language)
    {
        ArgumentNullException.ThrowIfNull(versions);
        // 各语言的都停用或删了，就是不要发，不拿随程序发布的顶上
        if (versions.Count == 0)
        {
            return null;
        }

        if (versions.FirstOrDefault(v => IsIn(v, language)) is { } exact)
        {
            return exact;
        }

        return shipped.Find(channel, code, language) is { } original
            ? new ResolvedTemplate(code, original.Text.Subject, original.Text.Content, DefaultFormat(channel), language)
            : versions.FirstOrDefault(static v => IsIn(v, MessageLanguages.Default)) ?? versions[0];
    }

    /// <summary>
    /// 这一侧、这个渠道是否已有这个编码与语言的模板（不论启用与否）
    /// </summary>
    /// <param name="owner">侧</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">编码</param>
    /// <param name="language">语言；不分语言的渠道不看它</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是否已有</returns>
    public async Task<bool> ExistsAsync(string owner, TemplateChannel channel, string code, string? language, CancellationToken cancellationToken)
    {
        var stored = LanguageOf(channel, language);
        var taken = await templates.ListAsync(EntityQuery.All<SysMessageTemplate>().Where(new Specification<SysMessageTemplate>(t => t.OwnerTenantId == owner && t.Channel == channel && t.Code == code && t.Language == stored)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return taken.Count > 0;
    }

    /// <summary>
    /// 新建
    /// </summary>
    /// <param name="owner">侧</param>
    /// <param name="code">编码</param>
    /// <param name="channel">渠道</param>
    /// <param name="language">语言；不给按缺省语言，不分语言的渠道不看它</param>
    /// <param name="draft">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新模板</returns>
    public async Task<Result<SysMessageTemplate>> CreateAsync(string owner, string code, TemplateChannel channel, string? language, TemplateDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var valid = Validate(draft);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        // 编码在同一侧、同一渠道内加上语言唯一，停用的也算占用
        var stored = LanguageOf(channel, language);
        if (await ExistsAsync(owner, channel, code, stored, cancellationToken).ConfigureAwait(false))
        {
            return stored.Length == 0
                ? Error.Conflict(NotificationErrors.TemplateCodeTaken, NotificationMessages.TemplateCodeTaken, MessageArguments.Of(("code", code)))
                : Error.Conflict(NotificationErrors.TemplateCodeTaken, NotificationMessages.TemplateLanguageTaken, MessageArguments.Of(("code", code), ("language", MessageLanguages.NameOf(stored))));
        }

        var template = new SysMessageTemplate { Id = ids.NewId(), OwnerTenantId = owner, Code = code, Channel = channel, Language = stored };
        Apply(template, draft);
        var added = await templates.AddAsync(template, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 缓存里可能记着「这一侧没有这个模板」，新建后也要失效
        await entries.InvalidateAsync(owner, channel, code, cancellationToken).ConfigureAwait(false);
        return template;
    }

    /// <summary>
    /// 修改（编码、渠道与语言不改）
    /// </summary>
    /// <param name="template">模板</param>
    /// <param name="draft">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<Result> UpdateAsync(SysMessageTemplate template, TemplateDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(draft);
        var valid = Validate(draft);
        if (valid.IsFailure)
        {
            return valid;
        }

        // 写库之后失效缓存，发送时才读得到新内容
        Apply(template, draft);
        var updated = await templates.UpdateAsync(template, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        await entries.InvalidateAsync(template.OwnerTenantId, template.Channel, template.Code, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    /// <summary>
    /// 批量删除当前一侧的模板
    /// </summary>
    /// <param name="owner">侧</param>
    /// <param name="templateIds">模板 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批量结果</returns>
    public async Task<BatchResult> DeleteAsync(string owner, IReadOnlyList<Guid> templateIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(templateIds);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in templateIds.Distinct())
        {
            // 逐项处理、各自记结果：看不到的与别侧的拒绝，删掉的随即失效缓存
            var found = await FindOwnedAsync(owner, id, cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var template))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
                continue;
            }

            var removed = await templates.RemoveAsync(template, cancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                failed.Add(BatchFailure.From(id, removed.Error!));
                continue;
            }

            await entries.InvalidateAsync(template.OwnerTenantId, template.Channel, template.Code, cancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 检查主题与正文的模板语法
    /// </summary>
    /// <remarks>
    /// 保存时就拦下语法错误，不留到发送时才渲染失败
    /// </remarks>
    /// <param name="draft">模板内容</param>
    /// <returns>没错为成功，否则是带错误位置的校验错误</returns>
    private static Result Validate(TemplateDraft draft)
    {
        foreach (var source in new[] { draft.Subject, draft.Content })
        {
            if (TemplateRenderer.SyntaxError(source) is { } error)
            {
                return Error.Validation(NotificationErrors.TemplateInvalid, NotificationMessages.TemplateInvalid, MessageArguments.Of(("detail", error)));
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 这个渠道的模板存什么语言
    /// </summary>
    /// <param name="channel">渠道</param>
    /// <param name="language">给的语言</param>
    /// <returns>给的语言，没给即缺省语言；站内通知不分语言，为空串</returns>
    private static string LanguageOf(TemplateChannel channel, string? language)
        => channel == TemplateChannel.InApp ? string.Empty : string.IsNullOrWhiteSpace(language) ? MessageLanguages.Default : language;

    /// <summary>
    /// 一份模板是不是这种语言的
    /// </summary>
    /// <param name="template">模板</param>
    /// <param name="language">语言</param>
    /// <returns>是否为这种语言</returns>
    private static bool IsIn(ResolvedTemplate template, string language) => string.Equals(template.Language, language, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 这个渠道缺省的正文格式
    /// </summary>
    /// <param name="channel">渠道</param>
    /// <returns>邮件是 HTML，机器人是 Markdown，其余是纯文本</returns>
    private static NotificationContentFormat DefaultFormat(TemplateChannel channel) => channel switch
    {
        TemplateChannel.Email => NotificationContentFormat.Html,
        TemplateChannel.Bot => NotificationContentFormat.Markdown,
        _ => NotificationContentFormat.Text,
    };

    /// <summary>
    /// 把草稿写到模板上
    /// </summary>
    /// <param name="template">模板，内容会被改写</param>
    /// <param name="draft">内容</param>
    private static void Apply(SysMessageTemplate template, TemplateDraft draft)
    {
        // 主题是邮件主题与站内通知的标题，短信与机器人不用
        var titled = template.Channel is TemplateChannel.Email or TemplateChannel.InApp;
        template.Name = draft.Name.Trim();
        template.Subject = !titled || string.IsNullOrWhiteSpace(draft.Subject) ? null : draft.Subject;
        template.Content = draft.Content;
        template.ContentFormat = draft.ContentFormat ?? DefaultFormat(template.Channel);
        template.Description = Texts.Trimmed(draft.Description);
        template.IsEnabled = draft.IsEnabled;
        template.Order = draft.Order;
        template.Remark = Texts.Trimmed(draft.Remark);
    }
}
