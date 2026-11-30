// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Domain.Entities;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 二次验证能用的方式
/// </summary>
/// <remarks>
/// 开了双因素就只认它开着的方式（认证器、邮箱、短信，不认恢复码）：二次验证不能比登录的第二步弱
/// 没开双因素时认本人已验证的邮箱与手机号；都没有即没有方式可用，须先在个人中心验证联系方式或开启双因素
/// </remarks>
public static class StepUpMethods
{
    /// <summary>
    /// 账号此刻能用的方式
    /// </summary>
    /// <param name="user">账号</param>
    /// <param name="security">账号安全</param>
    /// <returns>认证器、邮箱、短信的顺序</returns>
    public static IReadOnlyList<TwoFactorMethod> UsableAt(SysUser user, SysUserSecurity security)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(security);
        if (security.TwoFactorEnabled)
        {
            return TwoFactorSettings.UsableAt(user, security).Where(static m => m != TwoFactorMethod.RecoveryCode).ToList();
        }

        var usable = new List<TwoFactorMethod>(2);
        if (user.EmailVerified && !string.IsNullOrWhiteSpace(user.Email))
        {
            usable.Add(TwoFactorMethod.Email);
        }

        if (user.PhoneVerified && !string.IsNullOrWhiteSpace(user.PhoneNumber))
        {
            usable.Add(TwoFactorMethod.Phone);
        }

        return usable;
    }
}
