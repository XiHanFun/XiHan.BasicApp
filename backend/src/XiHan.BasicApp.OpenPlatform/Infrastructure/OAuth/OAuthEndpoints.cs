// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.OAuth;

/// <summary>
/// OAuth 2.0 / OIDC 服务端的普通端点
/// </summary>
/// <remarks>
/// 宿主映射，前缀 <c>/api/oauth2</c>，开发时经前端代理、生产与前端同源：
/// <c>GET authorize</c> 把查询串原样带去前端的同意页；<c>POST token</c>（表单，authorization_code + PKCE、refresh_token）、<c>POST revoke</c>（RFC 7009）、<c>GET|POST userinfo</c>、
/// <c>GET .well-known/openid-configuration</c> 与 <c>GET jwks</c> 回原始 OAuth JSON（不是 Problem Details），绕过内核管道（客户端的 Basic 认证与不透明令牌不是本系统的凭据），
/// 读写在一次平台调用里做（工作单元，失败回滚、出错的回应照样提交吊销）。签发者取配置 <c>BasicApp:OpenPlatform:Issuer</c>，不配即请求的来源加前缀
/// </remarks>
public static class OAuthEndpoints
{
    /// <summary>
    /// 路由前缀
    /// </summary>
    public const string Prefix = "/api/oauth2";

    /// <summary>
    /// 发现文档与 JWKS 允许缓存的秒数
    /// </summary>
    public const int MetadataMaxAgeSeconds = 300;

    /// <summary>
    /// 映射端点
    /// </summary>
    /// <param name="endpoints">端点</param>
    /// <returns>端点</returns>
    public static IEndpointRouteBuilder MapOAuthServer(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        Bypass(endpoints.MapGet(Prefix + "/authorize", Authorize));
        Bypass(endpoints.MapPost(Prefix + "/token", TokenAsync));
        Bypass(endpoints.MapPost(Prefix + "/revoke", RevokeAsync));
        Bypass(endpoints.MapMethods(Prefix + "/userinfo", ["GET", "POST"], UserInfoAsync));
        Bypass(endpoints.MapGet(Prefix + "/.well-known/openid-configuration", Discovery));
        Bypass(endpoints.MapGet(Prefix + "/jwks", JwksAsync));
        return endpoints;
    }

    /// <summary>
    /// 绕过内核管道，也不进接口文档
    /// </summary>
    /// <remarks>
    /// 客户端的 Basic 认证与不透明令牌不是本系统的凭据，不能交给管道去认证
    /// </remarks>
    /// <param name="builder">端点</param>
    private static void Bypass(IEndpointConventionBuilder builder) => PipelineBypassMetadata.BypassXiHanPipeline(builder.ExcludeFromDescription());

    /// <summary>
    /// 签发者
    /// </summary>
    /// <param name="http">当前请求</param>
    /// <param name="options">开放平台配置</param>
    /// <returns>签发者，不带结尾斜杠</returns>
    public static string IssuerOf(HttpContext http, OpenPlatformOptions options)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(options);
        return options.Issuer ?? $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}{Prefix}";
    }

    /// <summary>
    /// 授权端点：带着查询串跳到前端的同意页
    /// </summary>
    /// <remarks>
    /// 这里不校验，参数由同意页原样送回时再核对
    /// </remarks>
    /// <param name="http">当前请求</param>
    /// <param name="options">开放平台配置</param>
    /// <returns>重定向</returns>
    private static IResult Authorize(HttpContext http, OpenPlatformOptions options)
    {
        var page = options.ConsentPageUrl;
        // 去掉开头的问号；同意页地址自己带了参数就接在后面
        var query = http.Request.QueryString.HasValue ? http.Request.QueryString.Value![1..] : string.Empty;
        return Results.Redirect(query.Length == 0 ? page : page + (page.Contains('?', StringComparison.Ordinal) ? "&" : "?") + query);
    }

    /// <summary>
    /// 令牌端点：授权码兑换与刷新令牌
    /// </summary>
    /// <param name="http">当前请求</param>
    /// <param name="options">开放平台配置</param>
    private static async Task TokenAsync(HttpContext http, OpenPlatformOptions options)
    {
        // 协议规定用表单提交，别的格式不解析
        if (!http.Request.HasFormContentType)
        {
            await WriteErrorAsync(http, StatusCodes.Status400BadRequest, OAuthErrors.InvalidRequest, "The request must be application/x-www-form-urlencoded.").ConfigureAwait(false);
            return;
        }

        var form = await http.Request.ReadFormAsync(http.RequestAborted).ConfigureAwait(false);
        var (clientId, clientSecret, basic) = ClientCredentials(http.Request, form);
        var issuer = IssuerOf(http, options);
        var grantType = form["grant_type"].ToString();
        if (grantType == OAuthAppService.AuthorizationCode)
        {
            // 签名密钥第一次用到时要在独立事务里生成：在调用的工作单元之外先备好（同一个库上嵌套写事务会互相等锁）
            await http.RequestServices.GetRequiredService<OAuthSigningKeys>().KeysAsync(http.RequestAborted).ConfigureAwait(false);
        }

        // 先认证客户端，再按 grant_type 兑换授权码或刷新令牌，都在同一次平台调用里
        var outcome = await RunAsync(http, async (services, ct) =>
        {
            var service = services.GetRequiredService<OAuthTokenService>();
            var app = await service.AuthenticateClientAsync(clientId, clientSecret, ct).ConfigureAwait(false);
            if (app is null)
            {
                return (StatusCodes.Status401Unauthorized, OAuthTokenResult.Fail(OAuthErrors.InvalidClient, "Client authentication failed."));
            }

            return grantType switch
            {
                OAuthAppService.AuthorizationCode => (StatusCodes.Status400BadRequest, await service.ExchangeCodeAsync(app, form["code"].ToString(), form["redirect_uri"].ToString(), form["code_verifier"].ToString(), issuer, ct).ConfigureAwait(false)),
                OAuthAppService.RefreshToken => (StatusCodes.Status400BadRequest, await service.RefreshAsync(app, form["refresh_token"].ToString(), ct).ConfigureAwait(false)),
                _ => (StatusCodes.Status400BadRequest, OAuthTokenResult.Fail(OAuthErrors.UnsupportedGrantType, "Only authorization_code and refresh_token are supported.")),
            };
        }).ConfigureAwait(false);

        // 调用本身失败（异常、提交失败）：回 500，不把内部原因告诉客户端
        if (!outcome.Ok)
        {
            await WriteErrorAsync(http, StatusCodes.Status500InternalServerError, "server_error", "Internal server error.").ConfigureAwait(false);
            return;
        }

        var (status, result) = outcome.Value;
        // 没换到令牌：回协议规定的错误，客户端认证失败还要带上质询头
        if (result.Tokens is not { } issued)
        {
            if (result.Error == OAuthErrors.InvalidClient)
            {
                http.Response.Headers.WWWAuthenticate = basic ? "Basic realm=\"oauth2\"" : "Basic";
            }

            await WriteErrorAsync(http, status, result.Error!, result.Description).ConfigureAwait(false);
            return;
        }

        // 换到了：刷新令牌与 id_token 有才写
        await WriteJsonAsync(http, StatusCodes.Status200OK, writer =>
        {
            writer.WriteString("access_token", issued.AccessToken);
            writer.WriteString("token_type", "Bearer");
            writer.WriteNumber("expires_in", issued.ExpiresIn);
            if (issued.RefreshToken is not null)
            {
                writer.WriteString("refresh_token", issued.RefreshToken);
            }

            writer.WriteString("scope", issued.Scope);
            if (issued.IdToken is not null)
            {
                writer.WriteString("id_token", issued.IdToken);
            }
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// 撤销端点（RFC 7009）
    /// </summary>
    /// <param name="http">当前请求</param>
    private static async Task RevokeAsync(HttpContext http)
    {
        if (!http.Request.HasFormContentType)
        {
            await WriteErrorAsync(http, StatusCodes.Status400BadRequest, OAuthErrors.InvalidRequest, "The request must be application/x-www-form-urlencoded.").ConfigureAwait(false);
            return;
        }

        var form = await http.Request.ReadFormAsync(http.RequestAborted).ConfigureAwait(false);
        var (clientId, clientSecret, basic) = ClientCredentials(http.Request, form);
        var outcome = await RunAsync(http, async (services, ct) =>
        {
            var service = services.GetRequiredService<OAuthTokenService>();
            var app = await service.AuthenticateClientAsync(clientId, clientSecret, ct).ConfigureAwait(false);
            // 返回 false 代表客户端认证失败，与撤销成功区分开
            if (app is null)
            {
                return false;
            }

            await service.RevokeAsync(app, form["token"].ToString(), ct).ConfigureAwait(false);
            return true;
        }).ConfigureAwait(false);

        // 只有客户端认证失败才报错；令牌不认识或不归它也回 200，不透露令牌是否存在
        if (outcome is { Ok: true, Value: false })
        {
            http.Response.Headers.WWWAuthenticate = basic ? "Basic realm=\"oauth2\"" : "Basic";
            await WriteErrorAsync(http, StatusCodes.Status401Unauthorized, OAuthErrors.InvalidClient, "Client authentication failed.").ConfigureAwait(false);
            return;
        }

        http.Response.StatusCode = outcome.Ok ? StatusCodes.Status200OK : StatusCodes.Status500InternalServerError;
        NoStore(http);
    }

    /// <summary>
    /// userinfo 端点：凭访问令牌取身份声明
    /// </summary>
    /// <param name="http">当前请求</param>
    private static async Task UserInfoAsync(HttpContext http)
    {
        // 令牌先从 Bearer 头取，没有再看表单
        string? token = null;
        if (AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization.ToString(), out var header) && string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase))
        {
            token = header.Parameter;
        }
        else if (http.Request.HasFormContentType)
        {
            token = (await http.Request.ReadFormAsync(http.RequestAborted).ConfigureAwait(false))["access_token"].ToString();
        }

        var outcome = await RunAsync(http, async (services, ct) => await services.GetRequiredService<OAuthTokenService>().UserInfoAsync(token, ct).ConfigureAwait(false)).ConfigureAwait(false);
        // 读取本身失败与令牌无关，回 500，客户端不会因此丢掉还有效的令牌
        if (!outcome.Ok)
        {
            await WriteErrorAsync(http, StatusCodes.Status500InternalServerError, "server_error", "Internal server error.").ConfigureAwait(false);
            return;
        }

        // 令牌无效、应用停用或用户不正常都没有声明，一律按令牌无效回 401
        if (outcome.Value is not { } claims)
        {
            http.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            await WriteErrorAsync(http, StatusCodes.Status401Unauthorized, OAuthErrors.InvalidToken, "The access token is invalid or has expired.").ConfigureAwait(false);
            return;
        }

        await WriteJsonAsync(http, StatusCodes.Status200OK, writer =>
        {
            foreach (var (key, value) in claims)
            {
                writer.WriteString(key, value);
            }
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// 发现文档：各端点地址与支持的能力
    /// </summary>
    /// <param name="http">当前请求</param>
    /// <param name="options">开放平台配置</param>
    private static Task Discovery(HttpContext http, OpenPlatformOptions options)
    {
        var issuer = IssuerOf(http, options);
        return WriteJsonAsync(http, StatusCodes.Status200OK, writer =>
        {
            writer.WriteString("issuer", issuer);
            writer.WriteString("authorization_endpoint", issuer + "/authorize");
            writer.WriteString("token_endpoint", issuer + "/token");
            writer.WriteString("userinfo_endpoint", issuer + "/userinfo");
            writer.WriteString("revocation_endpoint", issuer + "/revoke");
            writer.WriteString("jwks_uri", issuer + "/jwks");
            Array(writer, "response_types_supported", ["code"]);
            Array(writer, "grant_types_supported", OAuthAppService.SupportedGrantTypes);
            Array(writer, "subject_types_supported", ["public"]);
            Array(writer, "id_token_signing_alg_values_supported", [SecurityAlgorithms.RsaSha256]);
            Array(writer, "scopes_supported", OAuthAppService.SupportedScopes);
            Array(writer, "token_endpoint_auth_methods_supported", ["client_secret_basic", "client_secret_post", "none"]);
            Array(writer, "revocation_endpoint_auth_methods_supported", ["client_secret_basic", "client_secret_post", "none"]);
            Array(writer, "code_challenge_methods_supported", [OAuthProtocol.S256, OAuthProtocol.Plain]);
            Array(writer, "claims_supported", ["sub", "iss", "aud", "exp", "iat", "auth_time", "nonce", "name", "preferred_username", "email", "phone_number"]);
        }, cache: true);
    }

    /// <summary>
    /// 公布全部在用的签名公钥
    /// </summary>
    /// <remarks>
    /// 含已生成、还没接替签名的，依赖方提前拿到
    /// </remarks>
    /// <param name="http">当前请求</param>
    private static async Task JwksAsync(HttpContext http)
    {
        var keys = await http.RequestServices.GetRequiredService<OAuthSigningKeys>().KeysAsync(http.RequestAborted).ConfigureAwait(false);
        await WriteJsonAsync(http, StatusCodes.Status200OK, writer =>
        {
            writer.WriteStartArray("keys");
            foreach (var key in keys)
            {
                // 只导出公钥
                var parameters = key.Rsa.ExportParameters(includePrivateParameters: false);
                writer.WriteStartObject();
                writer.WriteString("kty", "RSA");
                writer.WriteString("use", "sig");
                writer.WriteString("alg", SecurityAlgorithms.RsaSha256);
                writer.WriteString("kid", key.KeyId);
                writer.WriteString("n", OAuthProtocol.Base64UrlEncode(parameters.Modulus!));
                writer.WriteString("e", OAuthProtocol.Base64UrlEncode(parameters.Exponent!));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }, cache: true).ConfigureAwait(false);
    }

    /// <summary>
    /// 在一次平台调用里做读写
    /// </summary>
    /// <remarks>
    /// 调用失败（异常、提交失败）时 <c>Ok</c> 为否
    /// </remarks>
    /// <param name="http">当前请求</param>
    /// <param name="work">读写，用的是这次调用的服务与取消令牌</param>
    /// <returns>调用是否成功，与读写的返回值</returns>
    private static async Task<(bool Ok, T? Value)> RunAsync<T>(HttpContext http, Func<IServiceProvider, CancellationToken, Task<T>> work)
    {
        var app = http.RequestServices.GetRequiredService<App>();
        var context = App.CreateContext(http.RequestServices, http.RequestAborted);
        T? result = default;
        var outcome = await app.InvokeAsync(context, async invocation =>
        {
            result = await work(invocation.Services, invocation.CancellationToken).ConfigureAwait(false);
            // OAuth 出错也按调用成功提交：重放时做的整族吊销要留下来，回滚了就白吊销
            invocation.SetOutcome(Result.Success());
        }).ConfigureAwait(false);
        return outcome.IsSuccess ? (true, result) : (false, default);
    }

    /// <summary>
    /// 取客户端凭据
    /// </summary>
    /// <remarks>
    /// <c>Authorization: Basic</c>（用户名与密码各自 form-url 解码，RFC 6749 §2.3.1）优先，其次表单
    /// </remarks>
    /// <param name="request">当前请求</param>
    /// <param name="form">表单</param>
    /// <returns>ClientId、密钥（没给为空），与是否用了 Basic 头</returns>
    private static (string? ClientId, string? ClientSecret, bool Basic) ClientCredentials(HttpRequest request, IFormCollection form)
    {
        if (AuthenticationHeaderValue.TryParse(request.Headers.Authorization.ToString(), out var header)
            && string.Equals(header.Scheme, "Basic", StringComparison.OrdinalIgnoreCase) && header.Parameter is { } encoded)
        {
            try
            {
                // 按第一个冒号分开两段再各自解码，密钥里可以有编码过的冒号
                var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
                var colon = decoded.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0)
                {
                    return (Uri.UnescapeDataString(decoded[..colon].Replace('+', ' ')), Uri.UnescapeDataString(decoded[(colon + 1)..].Replace('+', ' ')), true);
                }
            }
            catch (FormatException)
            {
                // 头不是合法的 Base64：按认证失败处理，不退回表单
                return (null, null, true);
            }
        }

        return (Blank(form["client_id"].ToString()), Blank(form["client_secret"].ToString()), false);
    }

    /// <summary>
    /// 空串即空
    /// </summary>
    /// <param name="value">原文</param>
    /// <returns>原文，空串为空</returns>
    private static string? Blank(string value) => value.Length == 0 ? null : value;

    /// <summary>
    /// 不许缓存这次响应
    /// </summary>
    /// <remarks>
    /// 响应里有令牌或用户信息，不能留在中间缓存里
    /// </remarks>
    /// <param name="http">当前请求</param>
    private static void NoStore(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.Pragma = "no-cache";
    }

    /// <summary>
    /// 写一份 OAuth 错误
    /// </summary>
    /// <param name="http">当前请求</param>
    /// <param name="status">HTTP 状态码</param>
    /// <param name="error">OAuth 错误码</param>
    /// <param name="description">说明，为空即不写</param>
    private static Task WriteErrorAsync(HttpContext http, int status, string error, string? description)
        => WriteJsonAsync(http, status, writer =>
        {
            writer.WriteString("error", error);
            if (description is not null)
            {
                writer.WriteString("error_description", description);
            }
        });

    /// <summary>
    /// 写一个字符串数组
    /// </summary>
    /// <param name="writer">写入器</param>
    /// <param name="name">字段名</param>
    /// <param name="values">各项</param>
    private static void Array(Utf8JsonWriter writer, string name, IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// 写一份 JSON 对象响应
    /// </summary>
    /// <param name="http">当前请求</param>
    /// <param name="status">HTTP 状态码</param>
    /// <param name="body">写对象里的字段</param>
    /// <param name="cache">是否允许公共缓存，只有发现文档与 JWKS 允许</param>
    private static async Task WriteJsonAsync(HttpContext http, int status, Action<Utf8JsonWriter> body, bool cache = false)
    {
        // 先在内存里写完整份再发：写到一半出错不会发出半截响应
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        http.Response.StatusCode = status;
        http.Response.ContentType = "application/json; charset=utf-8";
        if (cache)
        {
            http.Response.Headers.CacheControl = FormattableString.Invariant($"public, max-age={MetadataMaxAgeSeconds}");
        }
        else
        {
            NoStore(http);
        }

        await http.Response.Body.WriteAsync(buffer.WrittenMemory, http.RequestAborted).ConfigureAwait(false);
    }
}
