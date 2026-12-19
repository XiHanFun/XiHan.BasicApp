// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Profile;

/// <summary>
/// 发开关邮箱或短信双因素用的验证码
/// </summary>
/// <remarks>
/// <c>POST /api/profile:send-two-factor-code</c>。发到本人已验证的邮箱或手机号（没有绑定 <c>IDENTITY_VALIDATION_019</c>、
/// 没验证 <c>IDENTITY_VALIDATION_023</c>），收到后交给 <c>profile.enable-two-factor</c> 或 <c>profile.disable-two-factor</c>；认证器不发码
/// 模仿会话被拒。限频同其他验证码
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="contacts">发码</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class SendTwoFactorSetupCode(IRepository<SysUser, Guid> users, UserAccountService accounts, ContactCodes contacts) : IOperation<TwoFactorMethodRequest, CodeSentResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.send-two-factor-code";

    /// <inheritdoc />
    public async ValueTask<Result<CodeSentResponse>> HandleAsync(TwoFactorMethodRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认出本人；模仿者不能替别人开关双因素
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var resolved))
        {
            return subject.Error!;
        }

        // 只有邮箱与短信方式要发码，认证器自己出码
        var user = resolved.User;
        if (TwoFactorSettings.ChannelOf(request.Method) is not { } channel)
        {
            return Error.Validation(IdentityErrors.TwoFactorMethodUnavailable, IdentityMessages.TwoFactorMethodUnavailable, MessageArguments.Of(("method", request.Method.ToString())));
        }

        // 只发到已验证的联系方式，没绑定与没验证各有各的错误
        var contact = TwoFactorSetup.VerifiedContactOf(user, channel);
        if (!contact.TryGetValue(out var to))
        {
            return contact.Error!;
        }

        // 把收码的地址随码存下，确认时核对本人的联系方式没在中途换掉
        var title = context.Localize(channel == ContactChannel.Email ? IdentityMessages.CodeTitleTwoFactorEmail : IdentityMessages.CodeTitleTwoFactorPhone);
        var sent = await contacts.SendAsync(context, channel, to, new CodeRequest(TwoFactorSetup.Purpose(channel), user.Id.ToString("N"), to), (Contacts.VerificationTemplate(channel), title), user.Id).ConfigureAwait(false);
        return sent.TryGetValue(out var seconds) ? new CodeSentResponse(seconds) : sent.Error!;
    }
}

/// <summary>
/// 开关邮箱与短信双因素的验证码
/// </summary>
internal static class TwoFactorSetup
{
    /// <summary>
    /// 码的用途
    /// </summary>
    /// <param name="channel">渠道</param>
    /// <returns>用途，各渠道不同：发给邮箱的码不能拿去开短信方式</returns>
    public static string Purpose(ContactChannel channel) => "two-factor-setup:" + LoginMethods.Of(channel);

    /// <summary>
    /// 本人已验证的邮箱或手机号
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="channel">渠道</param>
    /// <returns>邮箱或手机号；没绑定、没验证各是一种错误</returns>
    public static Result<string> VerifiedContactOf(SysUser user, ContactChannel channel)
    {
        // 先看有没有绑定，再看绑定的验证过没有
        if (Contacts.Current(user, channel) is not { } current || string.IsNullOrWhiteSpace(current))
        {
            return Error.Validation(IdentityErrors.ContactMissing, IdentityMessages.ContactMissing, MessageArguments.Of(("channel", channel)));
        }

        var verified = channel == ContactChannel.Email ? user.EmailVerified : user.PhoneVerified;
        return verified ? current : Error.Validation(IdentityErrors.ContactUnverified, IdentityMessages.ContactUnverified, MessageArguments.Of(("channel", channel)));
    }

    /// <summary>
    /// 核对并作废收到的码
    /// </summary>
    /// <remarks>
    /// 联系方式须仍已验证，且与发码时的相同
    /// </remarks>
    /// <param name="codes">验证码</param>
    /// <param name="user">账号</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">输入的码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>码对且联系方式没变为成功；码不对、已过期或联系方式换过为失败</returns>
    public static async Task<Result> ConfirmAsync(VerificationCodes codes, SysUser user, ContactChannel channel, string code, CancellationToken cancellationToken)
    {
        // 发码之后联系方式可能被解绑或换掉，重新确认一遍
        var contact = VerifiedContactOf(user, channel);
        if (!contact.TryGetValue(out var current))
        {
            return contact.Error!;
        }

        // 码对了即作废，取回发码时存下的地址
        var consumed = await codes.ConsumeAsync(Purpose(channel), user.Id.ToString("N"), code, cancellationToken).ConfigureAwait(false);
        if (!consumed.TryGetValue(out var target))
        {
            return consumed.Error!;
        }

        // 现在的联系方式不是当初收码的那个，按码无效回答
        return Contacts.SameAs(channel, current, target) ? Result.Success() : Error.Validation(IdentityErrors.CodeInvalid, IdentityMessages.CodeInvalid);
    }
}
