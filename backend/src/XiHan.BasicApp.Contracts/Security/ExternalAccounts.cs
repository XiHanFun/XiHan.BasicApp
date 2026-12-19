// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// 外部账号
/// </summary>
/// <remarks>
/// 挂在外部主体（客户、合作方、供应商等外部组织）下的账号：主账号与子账号
/// 外部账号只能持有对外开放的权限码（<see cref="PermissionDescriptor.External"/>），子账号再以主账号此刻持有的为上限（主账号经 <see cref="IExternalPartyDirectory"/> 查）；
/// 数据范围经维度 <see cref="PartyDimension"/> 收口到自己的主体
/// </remarks>
public static class ExternalAccounts
{
    /// <summary>
    /// 令牌里账号种类的声明名
    /// </summary>
    public const string KindClaim = "account_kind";

    /// <summary>
    /// 外部账号的种类值
    /// </summary>
    public const string Kind = "external";

    /// <summary>
    /// 令牌里所属外部主体的声明名（主体主键，<c>D</c> 格式）
    /// </summary>
    public const string PartyClaim = "external_party";

    /// <summary>
    /// 外部主体的数据范围维度编码
    /// </summary>
    /// <remarks>
    /// 业务包把实体上「所属外部主体」那一列登记到这个维度，外部账号就只看得到自己主体的行
    /// </remarks>
    public const string PartyDimension = "identity.external-party";

    /// <summary>
    /// 外部主体类别的字典编码
    /// </summary>
    /// <remarks>
    /// Identity 登记的平台内建字典，运营在字典管理里维护：项编码即类别编码（存进主体），名称是显示名，附加值是这类外部账号登录后的首页
    /// 要按类别做事的包经 <see cref="Settings.IDictItemReader"/> 读它
    /// </remarks>
    public const string CategoryDict = "identity.external-party-categories";

    /// <summary>
    /// 是否外部账号
    /// </summary>
    /// <param name="security">当前调用的安全上下文</param>
    /// <returns>令牌里的账号种类是外部账号为 <see langword="true"/></returns>
    public static bool IsExternal(SecurityContext security)
    {
        ArgumentNullException.ThrowIfNull(security);
        return security.Principal.ClaimValues(KindClaim).Contains(Kind, StringComparer.Ordinal);
    }

    /// <summary>
    /// 外部账号所属的主体
    /// </summary>
    /// <param name="security">当前调用的安全上下文</param>
    /// <returns>主体主键；不是外部账号、或令牌里没有合法的主体主键为空值</returns>
    public static Maybe<Guid> PartyOf(SecurityContext security)
    {
        ArgumentNullException.ThrowIfNull(security);
        return IsExternal(security) && security.Principal.ClaimValues(PartyClaim).FirstOrDefault() is { } value && Guid.TryParse(value, out var party)
            ? Maybe.Some(party)
            : Maybe.None<Guid>();
    }
}
