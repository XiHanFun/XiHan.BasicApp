// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 有新的发送记录时提前唤醒发送循环（单例）
/// </summary>
/// <remarks>
/// 记录可能还没提交，循环取不到就等下一轮
/// </remarks>
public sealed class MessageDispatchSignal : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>
    /// 唤醒
    /// </summary>
    public void Pulse()
    {
        if (_signal.CurrentCount == 0)
        {
            try
            {
                _signal.Release();
            }
            catch (SemaphoreFullException)
            {
                // 已经有一次唤醒在等着
            }
        }
    }

    /// <summary>
    /// 等到被唤醒或超时
    /// </summary>
    /// <param name="timeout">最长等多久</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>等待</returns>
    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _signal.WaitAsync(timeout, cancellationToken);

    /// <inheritdoc />
    public void Dispose() => _signal.Dispose();
}

/// <summary>
/// 渲染模板并排队发送记录的 <see cref="IMessageSender"/> 实现
/// </summary>
/// <remarks>
/// 按模板编码取当前一侧（没有取平台）的模板渲染主题与正文，确认有可用的配置，写一条排队中的发送记录
/// （在调用的工作单元里，随业务一起提交），再唤醒发送循环。语言用收件人的，没给用发起调用的界面语言，都没有用缺省语言。短信另存调用方给的参数（品牌名只用于本地渲染，不交给服务商，免得参数个数对不上）
/// </remarks>
/// <param name="templates">模板服务</param>
/// <param name="configs">配置服务</param>
/// <param name="emails">邮件记录仓储</param>
/// <param name="sms">短信记录仓储</param>
/// <param name="ids">标识生成器</param>
/// <param name="options">选项</param>
/// <param name="brand">模板变量 brand 的补值</param>
/// <param name="signal">唤醒信号</param>
public sealed class MessageSender(
    MessageTemplateService templates,
    ChannelConfigService configs,
    IRepository<SysEmail, Guid> emails,
    IRepository<SysSms, Guid> sms,
    IIdGenerator<Guid> ids,
    NotificationOptions options,
    MessageBrand brand,
    MessageDispatchSignal signal) : IMessageSender
{
    /// <inheritdoc />
    public async ValueTask<bool> CanSendAsync(InvocationContext context, MessageKind kind, string templateCode)
    {
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var channel = kind == MessageKind.Email ? TemplateChannel.Email : TemplateChannel.Sms;
        // 渠道配置与模板两样都要有，各自都是本侧优先、没有看平台
        var configured = kind == MessageKind.Email
            ? await configs.ResolveEmailAsync(owner, context.CancellationToken).ConfigureAwait(false) is not null
            : await configs.ResolveSmsAsync(owner, context.CancellationToken).ConfigureAwait(false) is not null;
        return configured && (await templates.VersionsAsync(owner, channel, templateCode, context.CancellationToken).ConfigureAwait(false)).Count > 0;
    }

    /// <inheritdoc />
    public async ValueTask<Result<Guid>> EnqueueAsync(InvocationContext context, OutgoingMessage message)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(message);
        var owner = SideRows.SideOf(context);
        var channel = message.Kind == MessageKind.Email ? TemplateChannel.Email : TemplateChannel.Sms;
        // 先核对发得出去：模板与渠道配置缺一样就直接失败，不留一条发不出去的记录
        var template = await templates.ResolveAsync(owner, channel, message.TemplateCode, LanguageOf(context, message), context.CancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return Error.Unavailable(NotificationErrors.TemplateMissing, NotificationMessages.TemplateMissing, MessageArguments.Of(("code", message.TemplateCode)));
        }

        var configured = message.Kind == MessageKind.Email
            ? await configs.ResolveEmailAsync(owner, context.CancellationToken).ConfigureAwait(false) is not null
            : await configs.ResolveSmsAsync(owner, context.CancellationToken).ConfigureAwait(false) is not null;
        if (!configured)
        {
            return Error.Unavailable(NotificationErrors.ChannelUnavailable, NotificationMessages.ChannelUnavailable, MessageArguments.Of(("kind", message.Kind.ToString())));
        }

        // 调用方没给品牌名就补上这一侧的系统名，再用补全的参数渲染正文
        var completed = await brand.CompleteAsync(message.Parameters, owner, context.CancellationToken).ConfigureAwait(false);
        if (!completed.TryGetValue(out var parameters))
        {
            return completed.Error!;
        }

        var html = template.ContentFormat == NotificationContentFormat.Html;
        if (!TemplateRenderer.TryRender(template.Content, parameters, html, out var content, out var contentError))
        {
            return Invalid(contentError);
        }

        // 发起人取调用方的用户 ID，不是本应用用户时留空
        var sender = Guid.TryParse(context.GetSecurity().Principal.Id, out var caller) ? caller : (Guid?)null;
        var id = ids.NewId();
        // 写一条排队中的记录，跟业务数据在同一个工作单元里提交或回滚
        Result added;
        if (message.Kind == MessageKind.Email)
        {
            if (!TemplateRenderer.TryRender(template.Subject, parameters, html: false, out var subject, out var subjectError))
            {
                return Invalid(subjectError);
            }

            added = await emails.AddAsync(new SysEmail
            {
                Id = id,
                OwnerTenantId = owner,
                SenderId = sender,
                ReceiverId = message.ReceiverId,
                ToEmail = message.To.Trim(),
                Subject = Texts.Clip(subject.Trim(), 512),
                Content = content,
                IsHtml = html,
                TemplateCode = template.Code,
                MaxAttempts = options.MaxAttempts,
                BusinessType = message.BusinessType,
                BusinessId = message.BusinessId,
            }, context.CancellationToken).ConfigureAwait(false);
        }
        else
        {
            // 短信由服务商按自己的模板填参数，只存调用方给的那些，补上的品牌名不算
            var providerParameters = new JsonObject();
            foreach (var (name, value) in message.Parameters)
            {
                providerParameters[name] = value;
            }

            added = await sms.AddAsync(new SysSms
            {
                Id = id,
                OwnerTenantId = owner,
                SenderId = sender,
                ReceiverId = message.ReceiverId,
                ToPhone = message.To.Trim(),
                Content = Texts.Clip(content.Trim(), 1000),
                TemplateCode = template.Code,
                TemplateParams = providerParameters.ToJsonString(),
                MaxAttempts = options.MaxAttempts,
                BusinessType = message.BusinessType,
                BusinessId = message.BusinessId,
            }, context.CancellationToken).ConfigureAwait(false);
        }

        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 唤醒发送循环；这时记录可能还没提交，取不到就等它下一轮
        signal.Pulse();
        return id;
    }

    /// <summary>
    /// 这条消息用哪种语言的模板
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="message">要发的消息</param>
    /// <returns>收件人的语言；没给用发起调用的界面语言，都没有或认不出为缺省语言</returns>
    private static string LanguageOf(InvocationContext context, OutgoingMessage message)
        => MessageLanguages.Parse(message.Language)
            ?? (context.TryGetBaggage(BaggageKeys.Locale, out var locale) ? MessageLanguages.Parse(locale) : null)
            ?? MessageLanguages.Default;

    /// <summary>
    /// 模板渲染不出来的错误
    /// </summary>
    /// <param name="detail">渲染器给的细节，没有为空</param>
    /// <returns>校验失败</returns>
    private static Error Invalid(string? detail) => Error.Validation(NotificationErrors.TemplateInvalid, NotificationMessages.TemplateInvalid, MessageArguments.Of(("detail", detail ?? string.Empty)));
}
