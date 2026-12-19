// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Operations.Users;

namespace XiHan.BasicApp.Identity.Operations.Profile;

/// <summary>
/// 个人中心没有输入的请求
/// </summary>
/// <remarks>
/// <c>profile.get</c> 与 <c>profile.setup-totp</c> 的请求：没有输入
/// </remarks>
public sealed record ProfileRequest;

/// <summary>
/// 本人的资料与账号安全概况（个人中心）
/// </summary>
/// <param name="User">用户资料</param>
/// <param name="TwoFactorEnabled">是否开启了双因素</param>
/// <param name="TwoFactorMethods">开启的双因素方式</param>
/// <param name="PasswordChangedAt">最近一次改密时间</param>
/// <param name="FailedAccessCount">自上次成功登录以来的连续失败次数（含双因素码错误）</param>
/// <param name="LockoutEndAt">登录失败锁定的截止时间；没在锁定期为 <see langword="null"/></param>
/// <param name="UserNameChangedAt">最近一次本人改用户名的时间；没改过为空</param>
/// <param name="UserNameChangeableAt">下次能改用户名的时间（上次改后 90 天）；没改过为空，即现在就能改</param>
/// <param name="EmailVerified">邮箱是否已验证</param>
/// <param name="PhoneVerified">手机号是否已验证</param>
/// <param name="LastFailedLoginAt">最近一次登录失败的时间；没失败过为空</param>
/// <param name="RecoveryCodesRemaining">还没用过的恢复码个数；没生成过或已用完为 0</param>
/// <param name="RecoveryCodesGeneratedAt">恢复码的生成时间；没生成过为空</param>
public sealed record ProfileResponse(
    UserResponse User,
    bool TwoFactorEnabled,
    IReadOnlyList<TwoFactorMethod> TwoFactorMethods,
    DateTimeOffset? PasswordChangedAt,
    int FailedAccessCount,
    DateTimeOffset? LockoutEndAt,
    DateTimeOffset? UserNameChangedAt,
    DateTimeOffset? UserNameChangeableAt,
    bool EmailVerified,
    bool PhoneVerified,
    DateTimeOffset? LastFailedLoginAt,
    int RecoveryCodesRemaining,
    DateTimeOffset? RecoveryCodesGeneratedAt)
{
    /// <summary>
    /// 由账号与账号安全构造
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="security">账号安全</param>
    /// <returns>本人的资料与账号安全概况；没改过用户名的，下次可改名的时间为空</returns>
    public static ProfileResponse From(SysUser user, SysUserSecurity security)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(security);
        return new ProfileResponse(
            UserResponse.From(user),
            security.TwoFactorEnabled,
            TwoFactorSettings.MethodsOf(security.TwoFactorMethods),
            security.PasswordChangedAt,
            security.FailedAccessCount,
            security.LockoutEndAt,
            security.UserNameChangedAt,
            security.UserNameChangedAt?.Add(UserNameChange.Cooldown),
            user.EmailVerified,
            user.PhoneVerified,
            security.LastFailedLoginAt,
            RecoveryCodes.RemainingOf(security),
            security.RecoveryCodesGeneratedAt);
    }
}

/// <summary>
/// 绑定认证器用的新密钥
/// </summary>
/// <remarks>
/// 用认证器扫链接（或手输密钥），再用它算出的码调 <c>profile.enable-two-factor</c> 确认
/// </remarks>
/// <param name="SharedKey">密钥（Base32，每 4 个字符一组便于手输）</param>
/// <param name="AuthenticatorUri"><c>otpauth://</c> 链接（二维码内容）</param>
/// <param name="ExpiresAt">这个密钥待确认的截止时间（UTC）；过期须重新生成</param>
public sealed record TotpSetupResponse(string SharedKey, string AuthenticatorUri, DateTimeOffset ExpiresAt);

/// <summary>
/// 开关双因素的请求：用该方式的验证码确认
/// </summary>
/// <remarks>
/// <c>profile.enable-two-factor</c> 与 <c>profile.disable-two-factor</c> 的请求
/// </remarks>
/// <param name="Method">方式</param>
/// <param name="Code">验证码：开启认证器时是新绑定的认证器算出的码，关闭时是当前认证器的码；邮箱与短信是 <c>profile.send-two-factor-code</c> 发出的码</param>
public sealed record TwoFactorChangeRequest(
    TwoFactorMethod Method,
    [Required, StringLength(16, MinimumLength = 1)] string Code);

/// <summary>
/// 只带双因素方式的请求
/// </summary>
/// <remarks>
/// <c>profile.send-two-factor-code</c> 的请求
/// </remarks>
/// <param name="Method">方式（邮箱或短信）</param>
public sealed record TwoFactorMethodRequest(TwoFactorMethod Method);

/// <summary>
/// 新生成的一组恢复码
/// </summary>
/// <remarks>
/// <c>profile.generate-recovery-codes</c> 的响应。明文只在这里给一次，库里只存散列；旧的一组随之作废
/// </remarks>
/// <param name="Codes">恢复码（<c>XXXXX-XXXXX</c>，各用一次）</param>
/// <param name="GeneratedAt">生成时间（UTC）</param>
public sealed record RecoveryCodesResponse(IReadOnlyList<string> Codes, DateTimeOffset GeneratedAt);
