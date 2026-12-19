// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Domain.Entities;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 二次验证能用的方式
/// </summary>
/// <remarks>
/// 开了双因素就只认它开着的方式（认证器、邮箱、短信，不认恢复码与密码）：二次验证不能比登录的第二步弱
/// 没开双因素时认登录密码与本人已验证的邮箱、手机号；账号没有密码、也没有验证过联系方式时没有方式可用
/// </remarks>
public static class StepUpMethods
{
    /// <summary>
    /// 账号此刻能用的方式
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="security">账号安全</param>
    /// <returns>认证器、密码、邮箱、短信的顺序</returns>
    public static IReadOnlyList<StepUpMethod> UsableAt(SysUser user, SysUserSecurity security)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(security);
        // 开了双因素：只认它开着的方式，去掉恢复码；两个枚举取值相同，直接换过来
        if (security.TwoFactorEnabled)
        {
            return [.. TwoFactorSettings.UsableAt(user, security).Where(static m => m != TwoFactorMethod.RecoveryCode).Select(static m => (StepUpMethod)(int)m)];
        }

        // 没开双因素：有登录密码的认密码，邮箱与手机号要本人验证过才认
        var usable = new List<StepUpMethod>(3);
        if (!string.IsNullOrEmpty(security.PasswordHash))
        {
            usable.Add(StepUpMethod.Password);
        }

        if (user.EmailVerified && !string.IsNullOrWhiteSpace(user.Email))
        {
            usable.Add(StepUpMethod.Email);
        }

        if (user.PhoneVerified && !string.IsNullOrWhiteSpace(user.PhoneNumber))
        {
            usable.Add(StepUpMethod.Phone);
        }

        return usable;
    }

    /// <summary>
    /// 预先选定的方式
    /// </summary>
    /// <remarks>
    /// 不用发码的方式优先：有密码即密码，只有认证器一种即认证器；其余由用户选（邮箱与短信选中后发码）
    /// </remarks>
    /// <param name="methods">账号此刻能用的方式</param>
    /// <returns>预先选定的方式，要由用户自己选时为空</returns>
    public static StepUpMethod? PreselectedOf(IReadOnlyList<StepUpMethod> methods)
    {
        ArgumentNullException.ThrowIfNull(methods);
        return methods.Contains(StepUpMethod.Password) ? StepUpMethod.Password : methods is [StepUpMethod.Totp] ? StepUpMethod.Totp : null;
    }

    /// <summary>
    /// 发码的渠道
    /// </summary>
    /// <param name="method">二次验证方式</param>
    /// <returns>邮箱与短信的渠道；认证器与密码不发码，为 <see langword="null"/></returns>
    public static ContactChannel? ChannelOf(StepUpMethod method) => method switch
    {
        StepUpMethod.Email => ContactChannel.Email,
        StepUpMethod.Phone => ContactChannel.Phone,
        _ => null,
    };
}

/// <summary>
/// 一种二次验证方式
/// </summary>
/// <remarks>
/// JSON 上是字符串枚举。认证器、邮箱、短信与 <see cref="TwoFactorMethod"/> 同值；密码只给没开双因素的账号
/// </remarks>
public enum StepUpMethod
{
    /// <summary>
    /// 认证器（TOTP）
    /// </summary>
    Totp = 1,

    /// <summary>
    /// 邮箱验证码
    /// </summary>
    Email = 2,

    /// <summary>
    /// 手机短信验证码
    /// </summary>
    Phone = 4,

    /// <summary>
    /// 登录密码
    /// </summary>
    Password = 16,
}
