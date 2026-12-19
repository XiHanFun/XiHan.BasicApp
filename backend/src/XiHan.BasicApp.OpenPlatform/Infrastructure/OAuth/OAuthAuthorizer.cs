// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.OAuth;

/// <summary>
/// 一次授权请求
/// </summary>
/// <remarks>
/// <c>/api/oauth2/authorize</c> 的查询参数，同意页原样上送
/// </remarks>
/// <param name="ResponseType">response_type</param>
/// <param name="ClientId">client_id</param>
/// <param name="RedirectUri">redirect_uri</param>
/// <param name="Scope">scope（空格分隔）</param>
/// <param name="State">state</param>
/// <param name="CodeChallenge">code_challenge</param>
/// <param name="CodeChallengeMethod">code_challenge_method</param>
/// <param name="Nonce">nonce（OIDC）</param>
public sealed record OAuthAuthorizeInput(string? ResponseType, string? ClientId, string? RedirectUri, string? Scope, string? State, string? CodeChallenge, string? CodeChallengeMethod, string? Nonce);

/// <summary>
/// 授权请求的校验结果
/// </summary>
/// <param name="App">应用（客户端与回调地址都对上了才有）</param>
/// <param name="Scopes">本次授予的范围</param>
/// <param name="Error">OAuth 错误码；通过为空</param>
/// <param name="ErrorDescription">错误说明</param>
public sealed record OAuthAuthorizeCheck(SysOAuthApp? App, IReadOnlyList<string> Scopes, string? Error, string? ErrorDescription)
{
    /// <summary>
    /// 是否通过
    /// </summary>
    public bool IsValid => Error is null;

    /// <summary>
    /// 出错时能否带着错误跳回应用
    /// </summary>
    /// <remarks>
    /// 客户端与回调地址都对上了才能跳，否则只在同意页上显示，RFC 6749 §4.1.2.1
    /// </remarks>
    public bool CanRedirect => App is not null;
}

/// <summary>
/// OAuth 授权端点：校验授权请求，同意后发授权码
/// </summary>
/// <remarks>
/// 授权端点的规则（按顺序校验）：client_id 缺失、客户端不存在或停用、回调地址没登记（逐字匹配）都不跳回应用；
/// response_type 只认 <c>code</c>、应用须开着授权码模式、公开客户端须带 PKCE、PKCE 方法只认 <c>S256</c> / <c>plain</c>（不写即 plain）、范围取请求与登记的交集（请求为空即全部登记的）且须含 <c>openid</c>，这些错带着错误跳回应用
/// 同意即发授权码（256 位随机数、只存散列）并累积同意记录；同意过的范围覆盖本次请求的就不再弹同意页
/// </remarks>
/// <param name="apps">应用仓储</param>
/// <param name="codes">授权码仓储</param>
/// <param name="consents">同意记录仓储</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源</param>
public sealed partial class OAuthAuthorizer(IRepository<SysOAuthApp, Guid> apps, IRepository<SysOAuthCode, Guid> codes, IRepository<SysOAuthConsent, Guid> consents, IIdGenerator<Guid> ids, TimeProvider clock)
{
    /// <summary>
    /// 校验授权请求
    /// </summary>
    /// <param name="input">授权请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>校验结果</returns>
    public async Task<OAuthAuthorizeCheck> CheckAsync(OAuthAuthorizeInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        // 客户端与回调地址没对上之前都不能跳回应用：应用传空，错误只在同意页上显示
        if (string.IsNullOrWhiteSpace(input.ClientId))
        {
            return Fail(null, OAuthErrors.InvalidRequest, "client_id is required.");
        }

        var app = await FindAppAsync(input.ClientId.Trim(), cancellationToken).ConfigureAwait(false);
        if (app is null)
        {
            return Fail(null, OAuthErrors.UnauthorizedClient, "The client does not exist or is disabled.");
        }

        if (string.IsNullOrEmpty(input.RedirectUri) || !OAuthAppService.Split(app.RedirectUris).Contains(input.RedirectUri, StringComparer.Ordinal))
        {
            return Fail(null, OAuthErrors.InvalidRequest, "redirect_uri is not registered for this client.");
        }

        // 从这里起回调地址已可信，出错带着错误跳回应用
        if (!string.Equals(input.ResponseType, "code", StringComparison.Ordinal))
        {
            return Fail(app, OAuthErrors.UnsupportedResponseType, "Only response_type=code is supported.");
        }

        if (!OAuthAppService.Split(app.GrantTypes).Contains(OAuthAppService.AuthorizationCode, StringComparer.Ordinal))
        {
            return Fail(app, OAuthErrors.UnauthorizedClient, "The client is not allowed to use the authorization code flow.");
        }

        // PKCE：公开客户端没有密钥，必须带；机密客户端可以不带，带了就要合规
        if (string.IsNullOrEmpty(input.CodeChallenge))
        {
            if (app.ClientType == OAuthClientType.Public)
            {
                return Fail(app, OAuthErrors.InvalidRequest, "Public clients must use PKCE (code_challenge).");
            }
        }
        else if (!ChallengePattern().IsMatch(input.CodeChallenge) || MethodOf(input.CodeChallengeMethod) is null)
        {
            return Fail(app, OAuthErrors.InvalidRequest, "Invalid code_challenge or code_challenge_method (S256 or plain).");
        }

        // 授予的范围是请求与登记的交集，没写即登记的全部；openid 必须在内
        var registered = OAuthAppService.Split(app.Scopes);
        var requested = OAuthAppService.Split(input.Scope).Select(static s => s.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();
        var granted = requested.Count == 0 ? registered.ToList() : requested.Where(s => registered.Contains(s, StringComparer.Ordinal)).ToList();
        if (!granted.Contains("openid", StringComparer.Ordinal))
        {
            return Fail(app, OAuthErrors.InvalidScope, "The openid scope is required.");
        }

        return new OAuthAuthorizeCheck(app, granted, null, null);
    }

    /// <summary>
    /// 用户此前同意过的范围是否已覆盖本次的（覆盖或应用跳过同意页即不再弹同意页）
    /// </summary>
    /// <param name="userId">用户</param>
    /// <param name="check">校验通过的结果</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是否不必再确认</returns>
    public async Task<bool> ConsentedAsync(Guid userId, OAuthAuthorizeCheck check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (check.App is not { } app)
        {
            return false;
        }

        // 应用设了跳过同意页，不用问
        if (app.SkipConsent)
        {
            return true;
        }

        // 同意过的范围盖得住这次要的就不再弹；多要了一项也要重新同意
        var consent = await FindConsentAsync(userId, app.ClientId, cancellationToken).ConfigureAwait(false);
        var agreed = OAuthAppService.Split(consent?.Scopes);
        return consent is not null && check.Scopes.All(s => agreed.Contains(s, StringComparer.Ordinal));
    }

    /// <summary>
    /// 同意：发授权码并累积同意记录，返回带 <c>code</c> 与 <c>state</c> 的回调地址
    /// </summary>
    /// <param name="userId">用户</param>
    /// <param name="input">授权请求</param>
    /// <param name="check">校验通过的结果</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>回调地址</returns>
    public async Task<Result<string>> ApproveAsync(Guid userId, OAuthAuthorizeInput input, OAuthAuthorizeCheck check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(check);
        var app = check.App!;
        var now = clock.GetUtcNow();
        // 授权码只存散列，明文只出现在回调地址里；回调地址、范围与 PKCE 一并记下，兑换时核对
        var code = OAuthProtocol.NewToken();
        var row = new SysOAuthCode
        {
            Id = ids.NewId(),
            CodeHash = OAuthProtocol.Hash(code),
            ClientId = app.ClientId,
            UserId = userId,
            RedirectUri = input.RedirectUri!,
            Scopes = string.Join(' ', check.Scopes),
            CodeChallenge = string.IsNullOrEmpty(input.CodeChallenge) ? null : input.CodeChallenge,
            CodeChallengeMethod = string.IsNullOrEmpty(input.CodeChallenge) ? null : MethodOf(input.CodeChallengeMethod),
            Nonce = string.IsNullOrEmpty(input.Nonce) ? null : input.Nonce[..Math.Min(input.Nonce.Length, 200)],
            ExpiresAt = now.AddSeconds(app.AuthorizationCodeLifetime),
        };
        var added = await codes.AddAsync(row, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 同意记录一人一应用一行：没有就建，有就把这次的范围并进去
        var consent = await FindConsentAsync(userId, app.ClientId, cancellationToken).ConfigureAwait(false);
        if (consent is null)
        {
            var created = await consents.AddAsync(new SysOAuthConsent { Id = ids.NewId(), UserId = userId, ClientId = app.ClientId, Scopes = row.Scopes, GrantedAt = now }, cancellationToken).ConfigureAwait(false);
            if (created.IsFailure)
            {
                return created.Error!;
            }
        }
        else
        {
            consent.Scopes = string.Join(' ', OAuthAppService.Split(consent.Scopes).Concat(check.Scopes).Distinct(StringComparer.Ordinal));
            consent.GrantedAt = now;
            var updated = await consents.UpdateAsync(consent, cancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                return updated.Error!;
            }
        }

        return Redirect(input.RedirectUri!, ("code", code), ("state", input.State));
    }

    /// <summary>
    /// 拼出带着错误跳回应用的地址
    /// </summary>
    /// <remarks>
    /// 地址带 <c>error</c>、<c>error_description</c>、<c>state</c>
    /// </remarks>
    /// <param name="redirectUri">登记过的回调地址</param>
    /// <param name="error">错误码</param>
    /// <param name="description">说明</param>
    /// <param name="state">state</param>
    /// <returns>地址</returns>
    public static string ErrorRedirect(string redirectUri, string error, string? description, string? state)
        => Redirect(redirectUri, ("error", error), ("error_description", description), ("state", state));

    /// <summary>
    /// 按 ClientId 找启用中的应用
    /// </summary>
    /// <param name="clientId">ClientId</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>应用；不存在或停用为空</returns>
    private async Task<SysOAuthApp?> FindAppAsync(string clientId, CancellationToken cancellationToken)
    {
        var rows = await apps.ListAsync(EntityQuery.All<SysOAuthApp>().Where(new Specification<SysOAuthApp>(a => a.ClientId == clientId && a.IsEnabled)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>
    /// 用户对一个应用的同意记录
    /// </summary>
    /// <param name="userId">用户</param>
    /// <param name="clientId">ClientId</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>同意记录；没同意过或已撤销为空</returns>
    private async Task<SysOAuthConsent?> FindConsentAsync(Guid userId, string clientId, CancellationToken cancellationToken)
    {
        var rows = await consents.ListAsync(EntityQuery.All<SysOAuthConsent>().Where(new Specification<SysOAuthConsent>(c => c.UserId == userId && c.ClientId == clientId)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>
    /// 认出 PKCE 方法
    /// </summary>
    /// <param name="method">请求里写的方法</param>
    /// <returns>没写即 plain，不认识为空</returns>
    private static string? MethodOf(string? method)
        => string.IsNullOrEmpty(method) ? OAuthProtocol.Plain : method switch
        {
            OAuthProtocol.S256 => OAuthProtocol.S256,
            OAuthProtocol.Plain => OAuthProtocol.Plain,
            _ => null,
        };

    /// <summary>
    /// 在回调地址上拼查询参数
    /// </summary>
    /// <param name="redirectUri">登记过的回调地址</param>
    /// <param name="parameters">参数，值为空的不拼</param>
    /// <returns>完整地址</returns>
    private static string Redirect(string redirectUri, params (string Key, string? Value)[] parameters)
    {
        var values = parameters.Where(static p => !string.IsNullOrEmpty(p.Value)).ToDictionary(static p => p.Key, static p => (string?)p.Value);
        return QueryHelpers.AddQueryString(redirectUri, values);
    }

    /// <summary>
    /// 没通过校验的结果
    /// </summary>
    /// <param name="app">应用；为空即不能跳回应用</param>
    /// <param name="error">OAuth 错误码</param>
    /// <param name="description">错误说明</param>
    /// <returns>校验结果</returns>
    private static OAuthAuthorizeCheck Fail(SysOAuthApp? app, string error, string description) => new(app, [], error, description);

    /// <summary>
    /// code_challenge 的写法
    /// </summary>
    /// <remarks>
    /// 43 到 128 个不用转义的 URL 字符，RFC 7636 §4.2
    /// </remarks>
    /// <returns>正则</returns>
    [GeneratedRegex("^[A-Za-z0-9._~-]{43,128}$")]
    private static partial Regex ChallengePattern();
}

/// <summary>
/// OAuth 协议的小工具：随机令牌、散列、PKCE 与客户端密钥核对
/// </summary>
public static class OAuthProtocol
{
    /// <summary>
    /// PKCE S256
    /// </summary>
    public const string S256 = "S256";

    /// <summary>
    /// PKCE plain
    /// </summary>
    public const string Plain = "plain";

    /// <summary>
    /// 新的不透明令牌（256 位随机数，Base64Url）
    /// </summary>
    /// <returns>令牌明文</returns>
    public static string NewToken() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// 令牌与授权码的 SHA-256（小写十六进制）
    /// </summary>
    /// <param name="value">明文</param>
    /// <returns>散列</returns>
    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>
    /// PKCE 核对（恒定时间）
    /// </summary>
    /// <param name="challenge">授权时记下的 code_challenge</param>
    /// <param name="method">授权时记下的方法</param>
    /// <param name="verifier">兑换时带来的 code_verifier</param>
    /// <returns>对得上为真</returns>
    public static bool VerifyPkce(string challenge, string? method, string? verifier)
    {
        // 长度不合 RFC 7636 的直接不认
        if (string.IsNullOrEmpty(verifier) || verifier.Length is < 43 or > 128)
        {
            return false;
        }

        // S256 先算散列再比，plain 直接比原文
        var expected = method == S256 ? Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))) : verifier;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(challenge));
    }

    /// <summary>
    /// 客户端密钥核对（散列恒定时间比较）
    /// </summary>
    /// <param name="hash">库里的散列，公开客户端为空</param>
    /// <param name="secret">请求带来的密钥</param>
    /// <returns>对得上为真；缺任意一边都不通过</returns>
    public static bool VerifySecret(string? hash, string? secret)
        => hash is not null && secret is not null
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(OAuthAppService.HashSecret(secret)), Encoding.ASCII.GetBytes(hash));

    /// <summary>
    /// Base64Url（不补等号）
    /// </summary>
    /// <param name="bytes">字节</param>
    /// <returns>编码后的文本</returns>
    public static string Base64UrlEncode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// OAuth 2.0 / OIDC 的标准错误码
/// </summary>
public static class OAuthErrors
{
    /// <summary>
    /// 请求参数不对
    /// </summary>
    public const string InvalidRequest = "invalid_request";

    /// <summary>
    /// 客户端认证失败
    /// </summary>
    public const string InvalidClient = "invalid_client";

    /// <summary>
    /// 授权码或刷新令牌无效
    /// </summary>
    public const string InvalidGrant = "invalid_grant";

    /// <summary>
    /// 客户端不允许这种用法
    /// </summary>
    public const string UnauthorizedClient = "unauthorized_client";

    /// <summary>
    /// 不支持的授权类型
    /// </summary>
    public const string UnsupportedGrantType = "unsupported_grant_type";

    /// <summary>
    /// 不支持的 response_type
    /// </summary>
    public const string UnsupportedResponseType = "unsupported_response_type";

    /// <summary>
    /// 范围不对
    /// </summary>
    public const string InvalidScope = "invalid_scope";

    /// <summary>
    /// 用户拒绝
    /// </summary>
    public const string AccessDenied = "access_denied";

    /// <summary>
    /// 访问令牌无效（userinfo）
    /// </summary>
    public const string InvalidToken = "invalid_token";
}
