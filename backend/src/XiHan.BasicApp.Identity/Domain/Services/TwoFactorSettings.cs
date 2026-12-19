// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Domain.Entities;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 账号的双因素设置：开了哪些方式、登录时哪些方式真能用
/// </summary>
public static class TwoFactorSettings
{
    private static readonly TwoFactorMethod[] _order = [TwoFactorMethod.Totp, TwoFactorMethod.Email, TwoFactorMethod.Phone];

    /// <summary>
    /// 按位组合展开成方式列表（认证器、邮箱、短信的顺序）
    /// </summary>
    /// <param name="methods">按位组合</param>
    /// <returns>组合里有的方式，按固定顺序</returns>
    public static IReadOnlyList<TwoFactorMethod> MethodsOf(TwoFactorMethods methods)
        => _order.Where(m => methods.HasFlag(FlagOf(m))).ToList();

    /// <summary>
    /// 单个方式对应的位
    /// </summary>
    /// <param name="method">方式</param>
    /// <returns>这个方式的位</returns>
    public static TwoFactorMethods FlagOf(TwoFactorMethod method) => (TwoFactorMethods)(int)method;

    /// <summary>
    /// 方式列表合成按位组合
    /// </summary>
    /// <param name="methods">方式列表</param>
    /// <returns>按位组合；列表为空即 <c>None</c></returns>
    public static TwoFactorMethods FlagsOf(IEnumerable<TwoFactorMethod> methods)
        => methods.Aggregate(TwoFactorMethods.None, (flags, method) => flags | FlagOf(method));

    /// <summary>
    /// 邮箱与短信方式收码用的联系方式
    /// </summary>
    /// <remarks>
    /// 认证器不发码，为 <see langword="null"/>
    /// </remarks>
    /// <param name="method">方式</param>
    /// <returns>邮箱或手机；不发码的方式为 <see langword="null"/></returns>
    public static ContactChannel? ChannelOf(TwoFactorMethod method) => method switch
    {
        TwoFactorMethod.Email => ContactChannel.Email,
        TwoFactorMethod.Phone => ContactChannel.Phone,
        _ => null,
    };

    /// <summary>
    /// 联系方式对应的双因素方式
    /// </summary>
    /// <param name="channel">联系方式</param>
    /// <returns>邮箱或短信方式</returns>
    public static TwoFactorMethod MethodOf(ContactChannel channel)
        => channel == ContactChannel.Email ? TwoFactorMethod.Email : TwoFactorMethod.Phone;

    /// <summary>
    /// 登录第二步可用的方式
    /// </summary>
    /// <remarks>
    /// 认证器要有密钥；邮箱与短信要绑定且已验证（管理员改了联系方式即复位，须本人重新验证）
    /// 手里还有没用过的恢复码时另加 <see cref="TwoFactorMethod.RecoveryCode"/>，排在最后：认证器丢了、联系方式换了也能进来
    /// </remarks>
    /// <param name="user">账号（看联系方式绑定与验证没有）</param>
    /// <param name="security">账号安全（看开了哪些方式、密钥与恢复码）</param>
    /// <returns>可用的方式；没开双因素为空</returns>
    public static IReadOnlyList<TwoFactorMethod> UsableAt(SysUser user, SysUserSecurity security)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(security);
        // 没开双因素就没有第二步
        if (!security.TwoFactorEnabled)
        {
            return [];
        }

        // 开着的方式里，去掉缺密钥或联系方式没验证的
        var usable = MethodsOf(security.TwoFactorMethods).Where(m => m switch
        {
            TwoFactorMethod.Totp => !string.IsNullOrEmpty(security.TwoFactorSecret),
            TwoFactorMethod.Email => user.EmailVerified && !string.IsNullOrWhiteSpace(user.Email),
            TwoFactorMethod.Phone => user.PhoneVerified && !string.IsNullOrWhiteSpace(user.PhoneNumber),
            _ => false,
        }).ToList();
        if (RecoveryCodes.RemainingOf(security) > 0)
        {
            usable.Add(TwoFactorMethod.RecoveryCode);
        }

        return usable;
    }

    /// <summary>
    /// 挑战里预先选定的方式
    /// </summary>
    /// <remarks>
    /// 恢复码之外只有一种方式且是认证器时就是它；邮箱与短信要先调 <c>auth.send-two-factor-code</c> 发码，不预先选定
    /// </remarks>
    /// <param name="methods">第二步可用的方式（<see cref="UsableAt"/>）</param>
    /// <returns>认证器；要让用户自己选时为 <see langword="null"/></returns>
    public static TwoFactorMethod? PreselectedOf(IReadOnlyList<TwoFactorMethod> methods)
    {
        ArgumentNullException.ThrowIfNull(methods);
        return methods.Where(static m => m != TwoFactorMethod.RecoveryCode).ToList() is [TwoFactorMethod.Totp] ? TwoFactorMethod.Totp : null;
    }
}
