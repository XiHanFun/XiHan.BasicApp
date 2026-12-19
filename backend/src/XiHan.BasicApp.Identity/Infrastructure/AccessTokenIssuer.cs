// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Security.Jwt;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 签发 HS256 访问令牌
/// </summary>
/// <remarks>
/// 与框架 <c>Security.Jwt</c> 共用 <c>XiHan:Security:Jwt</c> 的密钥、签发者与受众，由它校验
/// 声明：<c>sub</c> 用户 ID、<c>name</c>、<c>preferred_username</c>、<c>tenant</c>（平台账号没有）、<c>sid</c> 会话、<c>role</c>（可多条）、<c>act</c>（模仿会话才有：发起人用户 ID）、<c>auth_time</c>（会话最近一次认证的时刻，模仿会话没有）
/// 租户、模仿者、到期上限与认证时刻都取自会话行，签发处只给角色：续签、切换租户与激活角色签发的令牌沿用会话记下的认证时刻
/// </remarks>
public sealed class AccessTokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };
    private readonly SigningCredentials _credentials;
    private readonly JwtOptions _jwt;
    private readonly IdentityOptions _options;
    private readonly TimeProvider _clock;

    /// <summary>
    /// 构造签发器
    /// </summary>
    /// <param name="jwt">框架的 JWT 配置（密钥、签发者与受众）</param>
    /// <param name="options">身份配置（令牌有效期）</param>
    /// <param name="clock">时间源</param>
    public AccessTokenIssuer(JwtOptions jwt, IdentityOptions options, TimeProvider clock)
    {
        _jwt = jwt ?? throw new ArgumentNullException(nameof(jwt));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret)), SecurityAlgorithms.HmacSha256);
    }

    /// <summary>
    /// 为用户的某个会话签发访问令牌
    /// </summary>
    /// <remarks>
    /// 模仿会话的令牌不能活过会话的到期时间（发起时定死）
    /// </remarks>
    /// <param name="user">用户（模仿会话是被模仿的人）</param>
    /// <param name="session">会话：取当前租户、模仿者、到期时间与最近一次认证时间</param>
    /// <param name="roles">角色（进 <c>role</c> 声明）</param>
    /// <returns>令牌与它的到期时间</returns>
    public IssuedToken Issue(SysUser user, SysUserSession session, IReadOnlyList<string> roles)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(roles);
        var now = _clock.GetUtcNow();
        var expires = now + _options.AccessTokenLifetime;
        if (session.ImpersonatorUserId is not null && session.RefreshExpiresAt < expires)
        {
            expires = session.RefreshExpiresAt;
        }

        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [IdentityClaims.Subject] = user.Id.ToString("D"),
            [IdentityClaims.Name] = user.DisplayName,
            [IdentityClaims.UserName] = user.UserName,
            [IdentityClaims.Session] = session.Id.ToString("D"),
        };
        if (user.ExternalPartyId is { } party)
        {
            claims[ExternalAccounts.KindClaim] = ExternalAccounts.Kind;
            claims[ExternalAccounts.PartyClaim] = party.ToString("D");
        }

        if (session.ActiveTenantId is { } tenantId)
        {
            claims[IdentityClaims.Tenant] = tenantId;
        }

        if (session.ImpersonatorUserId is { } actor)
        {
            claims[IdentityClaims.Actor] = actor.ToString("D");
        }
        else if (session.AuthenticatedAt is { } authenticatedAt)
        {
            // OpenID Connect 的写法：整数秒的 JSON 数字；截掉的不到一秒只会让有效期早到，不会延长
            claims[IdentityClaims.AuthTime] = authenticatedAt.ToUnixTimeSeconds();
        }

        if (roles.Count == 1)
        {
            claims[IdentityClaims.Role] = roles[0];
        }
        else if (roles.Count > 1)
        {
            claims[IdentityClaims.Role] = roles.ToArray();
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Claims = claims,
            SigningCredentials = _credentials,
        };
        return new IssuedToken(_handler.CreateToken(descriptor), expires);
    }
}
