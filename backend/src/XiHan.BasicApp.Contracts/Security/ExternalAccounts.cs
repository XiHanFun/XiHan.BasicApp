// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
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
public static partial class ExternalAccounts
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
    /// 类别编码的上限
    /// </summary>
    public const int MaxCategoryLength = 64;

    /// <summary>
    /// 是否外部账号
    /// </summary>
    public static bool IsExternal(SecurityContext security)
    {
        ArgumentNullException.ThrowIfNull(security);
        return security.Principal.ClaimValues(KindClaim).Contains(Kind, StringComparer.Ordinal);
    }

    /// <summary>
    /// 外部账号所属的主体
    /// </summary>
    public static Maybe<Guid> PartyOf(SecurityContext security)
    {
        ArgumentNullException.ThrowIfNull(security);
        return IsExternal(security) && security.Principal.ClaimValues(PartyClaim).FirstOrDefault() is { } value && Guid.TryParse(value, out var party)
            ? Maybe.Some(party)
            : Maybe.None<Guid>();
    }

    /// <summary>
    /// 登记一个外部主体的类别
    /// </summary>
    /// <remarks>
    /// 业务包在 Feature 里登记（如 customer、partner、supplier）；外部主体只能选登记了的类别
    /// </remarks>
    /// <param name="services">服务集合</param>
    /// <param name="category">类别</param>
    public static IServiceCollection AddExternalCategory(this IServiceCollection services, ExternalCategory category)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(category);
        if (!IsValidCategory(category.Code))
        {
            throw new ArgumentException($"External category '{category.Code}' is not a valid code.", nameof(category));
        }

        services.AddSingleton(category);
        return services;
    }

    /// <summary>
    /// 类别编码是否合法
    /// </summary>
    public static bool IsValidCategory(string? code) => code is { Length: > 0 and <= MaxCategoryLength } && CategoryPattern().IsMatch(code);

    [GeneratedRegex(@"^[a-z][a-z0-9]*([.-][a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex CategoryPattern();
}

/// <summary>
/// 外部主体的一个类别
/// </summary>
/// <param name="Code">类别编码：小写字母开头，由小写字母、数字、点与连字符组成，最长 64</param>
/// <param name="LabelKey">类别名称的消息键</param>
/// <param name="HomePath">这类外部账号登录后的首页路由；为空即用缺省首页</param>
public sealed record ExternalCategory(string Code, string LabelKey, string? HomePath = null);
