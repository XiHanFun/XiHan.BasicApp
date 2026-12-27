// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 联系方式的渠道
/// </summary>
public enum ContactChannel
{
    /// <summary>
    /// 邮箱
    /// </summary>
    Email = 0,

    /// <summary>
    /// 手机号（短信）
    /// </summary>
    Phone = 1,
}

/// <summary>
/// 发验证码到邮箱或手机号
/// </summary>
/// <remarks>
/// 码由 <see cref="VerificationCodes"/> 签发并限频，经 Notification 的 <see cref="IMessageSender"/> 在本次调用的工作单元里入发件箱（调用失败即不发）；
/// 邮件 / 短信配置与模板按调用所在的一侧取，租户没有自己启用的缺省配置时由平台代发
/// 没有可用的配置或模板（或没装 Notification）即 <c>IDENTITY_UNAVAILABLE_006</c>，不签发码；每日上限按调用所在一侧的业务日计（没装 Settings 按 UTC 日）
/// </remarks>
/// <param name="codes">验证码</param>
/// <param name="senders">消息发送（装了 Notification 才有）</param>
/// <param name="businessClocks">业务时钟（装了 Settings 才有）</param>
/// <param name="locales">用户收消息用的语言</param>
/// <param name="localizer">消息本地化</param>
/// <param name="clock">时间源</param>
public sealed class ContactCodes(VerificationCodes codes, IEnumerable<IMessageSender> senders, IEnumerable<IBusinessClock> businessClocks, IUserLocales locales, IMessageLocalizer localizer, TimeProvider clock)
{
    /// <summary>
    /// 发件箱记录的业务类型
    /// </summary>
    public const string BusinessType = MessageBusinessTypes.Verification;

    /// <summary>
    /// 签发一个验证码并发出去
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="channel">渠道</param>
    /// <param name="to">收码的邮箱或手机号</param>
    /// <param name="code">要发的码的用途、主体与随码保存的内容</param>
    /// <param name="template">模板编码与用途标题的消息键（登录码的模板没有标题）</param>
    /// <param name="receiverId">收码的用户；还不知道是谁时为空</param>
    /// <param name="deliver">是否真的发出去；为假时照样签发并计入限频，只是不发（验证码登录找不到账号时，不让人从回答或限频上看出账号在不在）</param>
    /// <returns>码的有效秒数</returns>
    public async Task<Result<int>> SendAsync(InvocationContext context, ContactChannel channel, string to, CodeRequest code, (string Code, string? TitleKey) template, Guid? receiverId, bool deliver = true)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        ArgumentNullException.ThrowIfNull(code);
        var kind = channel == ContactChannel.Email ? MessageKind.Email : MessageKind.Sms;
        // 先确认这条渠道发得出去：发不出去就不签发，免得白占限频
        var sender = senders.FirstOrDefault();
        if (sender is null || !await sender.CanSendAsync(context, kind, template.Code).ConfigureAwait(false))
        {
            return Error.Unavailable(IdentityErrors.CodeChannelUnavailable, IdentityMessages.CodeChannelUnavailable, MessageArguments.Of(("channel", channel)));
        }

        // 每日上限按业务日计，没装 Settings 用 UTC 日
        var now = clock.GetUtcNow();
        Result<BusinessDay> day = businessClocks.FirstOrDefault() is { } businessClock
            ? await businessClock.DayOfAsync(now, context).ConfigureAwait(false)
            : BusinessDay.Of(now, TimeZoneInfo.Utc);
        if (!day.TryGetValue(out var today))
        {
            return day.Error!;
        }

        // 被锁定、间隔太短或到了每日上限都在这里拒绝，签发成功即计数
        var issued = await codes.IssueAsync(code.Purpose, code.Subject, to, code.Payload, SessionClient.AddressOf(context), today, context.CancellationToken).ConfigureAwait(false);
        if (!issued.TryGetValue(out var sent))
        {
            return issued.Error!;
        }

        // 账号不在时也走到这里，回答与真发了的一样
        if (!deliver)
        {
            return sent.ExpiresInSeconds;
        }

        // 收件人有自己的语言就用它，没有的（含还不知道是谁）按这次请求的语言
        var preferred = receiverId is { } receiver ? await locales.PreferredAsync([receiver], context.CancellationToken).ConfigureAwait(false) : null;
        var language = preferred?.Values.FirstOrDefault();
        var parameters = new List<KeyValuePair<string, string?>>
        {
            new("code", sent.Code),
            new("minutes", (sent.ExpiresInSeconds / 60).ToString(CultureInfo.InvariantCulture)),
        };
        // 标题与模板同一种语言
        if (template.TitleKey is { } titleKey)
        {
            var title = language is null ? context.Localize(titleKey) : localizer.Localize(titleKey, localizer.Options.Negotiate([language]), null);
            parameters.Add(new("title", title));
        }

        // 进发件箱，随调用的工作单元一起提交，调用失败即不发
        var queued = await sender.EnqueueAsync(context, new OutgoingMessage(kind, to, template.Code, parameters, receiverId, BusinessType, null, language)).ConfigureAwait(false);
        return queued.IsFailure ? queued.Error! : sent.ExpiresInSeconds;
    }
}

/// <summary>
/// 要发的验证码：用途、主体与随码保存的内容
/// </summary>
/// <param name="Purpose">用途</param>
/// <param name="Subject">码归属的主体</param>
/// <param name="Payload">校验成功时取回的内容</param>
public sealed record CodeRequest(string Purpose, string Subject, string Payload);
