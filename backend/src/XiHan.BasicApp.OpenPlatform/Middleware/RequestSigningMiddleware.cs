// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.OpenPlatform.Infrastructure;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Http.Routing;

namespace XiHan.BasicApp.OpenPlatform.Middleware;

/// <summary>
/// 签名开放接口的验签与响应签名
/// </summary>
/// <remarks>
/// Authenticate 阶段，只对 <c>open.*</c> 操作：依次校验请求头、时间窗、凭证（停用、归属人账号不正常都算无效）、IP 白名单、
/// 算法、请求体（超限、解密）、内容签名与请求签名，最后才占用随机串防重放（先占用的话，伪造的请求也能把正常请求的随机串占掉）
/// 成功的响应带上签名（<see cref="OpenApiSignature.SignResponse"/>），加密的签明文；失败的响应由宿主在管道之后写出，没有签名
/// 加密的请求体解密后重新绑定载荷；要求加密响应或请求本身加密了，就把成功的 JSON 响应换成信封 <c>{alg, data, iv, contentSign}</c>
/// 每次调用无论成败都登记一条开放接口日志（<see cref="OpenApiLogEntry"/>，由 Auditing 在 Observe 阶段落库），验签通过即记下凭证的最近使用时间
/// 明文请求不必带 <c>X-Encrypt-Algorithm: NONE</c>；算法以凭证的设置为准（请求头只能与之一致）；签名恒定时间比较；
/// 失败按错误类别给 400 / 403 / 409
/// </remarks>
/// <param name="credentials">凭证目录</param>
/// <param name="nonces">随机串的占用存储</param>
/// <param name="options">开放平台配置</param>
/// <param name="clock">时间源</param>
public sealed class RequestSigningMiddleware(IApiCredentialDirectory credentials, ICacheStore nonces, OpenPlatformOptions options, TimeProvider clock) : IPipelineMiddleware
{
    /// <summary>
    /// 日志里正文摘要的上限（字符）
    /// </summary>
    private const int BodySummaryLength = 4096;

    /// <summary>
    /// 必带的请求头
    /// </summary>
    private const string RequiredHeaders = OpenApiSignature.AccessKeyHeader + ", " + OpenApiSignature.TimestampHeader + ", " + OpenApiSignature.NonceHeader + ", " + OpenApiSignature.SignatureHeader;

    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        if (!context.FindOperation().TryGetValue(out var operation) || !OpenApiOperations.IsOpen(operation.Id))
        {
            await nextStep(context).ConfigureAwait(false);
            return;
        }

        var log = new OpenApiLogEntry();
        context.AddAuditLog(log);
        var state = context.Services.GetService<OpenApiRequest>();
        var verified = await VerifyAsync(context, operation, state, log).ConfigureAwait(false);
        if (!verified.TryGetValue(out var call))
        {
            context.SetOutcome(verified.Error!);
            return;
        }

        await nextStep(context).ConfigureAwait(false);

        // 操作端点的成功响应由宿主在管道结束之后才写出（框架 ADR-0375），这里截不到响应流：日志与信封都按上下文里的响应对象编码
        var succeeded = !context.FindOutcome().TryGetValue(out var outcome) || outcome.IsSuccess;
        if (!succeeded || !context.FindOperationResponse().TryGetValue(out var response))
        {
            return;
        }

        var plain = operation.EncodeResponse(response).ToArray();
        log.ResponseBody = Summary(plain);
        log.ResponseSize = plain.Length;
        var httpContext = state!.HttpContext!;
        if (httpContext.Response.HasStarted)
        {
            return;
        }

        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        httpContext.Response.Headers[OpenApiSignature.TimestampHeader] = timestamp;
        httpContext.Response.Headers[OpenApiSignature.SignatureHeader] = OpenApiSignature.SignResponse(call.Credential.Secret, timestamp, call.Nonce, plain, call.Credential.SignatureAlgorithm);
        if (!call.EncryptResponse)
        {
            return;
        }

        var envelope = Envelope(call.Credential.Secret, plain);

        // 照端点的写出约定（状态码、内容类型）先写出信封，宿主见响应已开始就不再写明文
        httpContext.Response.Headers[OpenApiSignature.SecureResponseHeader] = "1";
        httpContext.Response.ContentLength = envelope.Length;
        log.ResponseSize = envelope.Length;
        var writer = httpContext.GetEndpoint()!.Metadata.GetRequiredMetadata<OperationResponseWriter>();
        await writer(httpContext, operation, envelope, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 验签，并写好调用方、解密后的载荷与日志细节
    /// </summary>
    /// <param name="context">调用上下文，验签通过后写入凭证与解密后的载荷</param>
    /// <param name="operation">当前操作，重新绑定载荷时用</param>
    /// <param name="state">缓冲下来的请求；没经过缓冲为空</param>
    /// <param name="log">开放接口日志，边验边填，哪一步失败都留得下已知的内容</param>
    /// <returns>成功时为签响应、加密响应要用的材料</returns>
    private async Task<Result<VerifiedCall>> VerifyAsync(InvocationContext context, OperationDescriptor operation, OpenApiRequest? state, OpenApiLogEntry log)
    {
        var httpContext = state?.HttpContext;
        if (httpContext is null)
        {
            // 只能经 HTTP 签名调用：没有经过缓冲（进程内调用、别的协议）一律当作没带签名
            return Error.Denied(OpenPlatformErrors.SignatureHeadersMissing, OpenPlatformMessages.SignatureHeadersMissing, MessageArguments.Of(("headers", RequiredHeaders)));
        }

        var headers = httpContext.Request.Headers;
        var appKey = headers[OpenApiSignature.AccessKeyHeader].ToString().Trim();
        var timestamp = headers[OpenApiSignature.TimestampHeader].ToString().Trim();
        var nonce = headers[OpenApiSignature.NonceHeader].ToString().Trim();
        var signature = headers[OpenApiSignature.SignatureHeader].ToString().Trim();
        log.ClientId = appKey.Length == 0 ? null : appKey;
        log.RequestSize = state!.RawBody.Length;
        // 必带的请求头缺了哪些一次列全，接入方不用一个个试
        var missing = new List<string>();
        AddIfEmpty(missing, OpenApiSignature.AccessKeyHeader, appKey);
        AddIfEmpty(missing, OpenApiSignature.TimestampHeader, timestamp);
        AddIfEmpty(missing, OpenApiSignature.NonceHeader, nonce);
        AddIfEmpty(missing, OpenApiSignature.SignatureHeader, signature);
        if (missing.Count > 0)
        {
            return Error.Denied(OpenPlatformErrors.SignatureHeadersMissing, OpenPlatformMessages.SignatureHeadersMissing, MessageArguments.Of(("headers", string.Join(", ", missing))));
        }

        if (nonce.Length > 128)
        {
            return Error.Validation(OpenPlatformErrors.NonceInvalid, OpenPlatformMessages.NonceInvalid);
        }

        // 时间戳只认 Unix 秒，与服务端时间差得超出时间窗就拒绝，截获的旧请求过后用不了
        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return Error.Validation(OpenPlatformErrors.TimestampInvalid, OpenPlatformMessages.TimestampInvalid);
        }

        var now = clock.GetUtcNow();
        if ((now - DateTimeOffset.FromUnixTimeSeconds(seconds)).Duration() > options.TimestampTolerance)
        {
            return Error.Denied(OpenPlatformErrors.TimestampExpired, OpenPlatformMessages.TimestampExpired, MessageArguments.Of(("seconds", options.TimestampToleranceSeconds)));
        }

        var credential = await credentials.FindAsync(appKey, context.CancellationToken).ConfigureAwait(false);
        // 先把归属写进日志再判能不能用：停用的凭证还有人在用，也查得出是谁的
        if (credential is not null)
        {
            log.AppName = credential.Name;
            log.UserId = credential.UserId;
            log.UserName = credential.UserName;
            log.TenantId = credential.HomeTenantId;
            log.SignatureAlgorithm = credential.SignatureAlgorithm;
        }

        // 不存在、停用、归属人账号不正常，对外都是同一个错误
        if (credential is not { IsEnabled: true, UserActive: true })
        {
            return Error.Denied(OpenPlatformErrors.AccessKeyInvalid, OpenPlatformMessages.AccessKeyInvalid);
        }

        // 归属人设了 IP 白名单的，来源不在里面就拒绝
        var remote = context.FindOrigin().TryGetValue(out var origin) ? origin.RemoteAddress : null;
        if (!ApiIpAllowList.Allows(credential.IpAllowList, remote))
        {
            return Error.Denied(OpenPlatformErrors.IpNotAllowed, OpenPlatformMessages.IpNotAllowed, MessageArguments.Of(("ip", remote ?? string.Empty)));
        }

        // 签名算法以凭证的设置为准：请求头可以不带，带了就得一致
        var requestedAlgorithm = headers[OpenApiSignature.SignAlgorithmHeader].ToString();
        if (requestedAlgorithm.Length > 0 && !string.Equals(ApiSignatureAlgorithms.Normalize(requestedAlgorithm), credential.SignatureAlgorithm, StringComparison.Ordinal))
        {
            return Error.Validation(OpenPlatformErrors.SignAlgorithmMismatch, OpenPlatformMessages.SignAlgorithmMismatch, MessageArguments.Of(("value", requestedAlgorithm), ("expected", credential.SignatureAlgorithm)));
        }

        // 内容签名与加密的算法只认支持的那几种，不认识的直接报错，不按缺省的猜
        var contentAlgorithmHeader = headers[OpenApiSignature.ContentSignAlgorithmHeader].ToString();
        if (OpenApiSignature.NormalizeContentAlgorithm(contentAlgorithmHeader) is not { } contentAlgorithm)
        {
            return Error.Validation(OpenPlatformErrors.ContentAlgorithmUnsupported, OpenPlatformMessages.ContentAlgorithmUnsupported, MessageArguments.Of(("value", contentAlgorithmHeader)));
        }

        var encryptionHeader = headers[OpenApiSignature.EncryptAlgorithmHeader].ToString();
        if (OpenApiSignature.NormalizeEncryption(encryptionHeader) is not { } encryption)
        {
            return Error.Validation(OpenPlatformErrors.EncryptAlgorithmUnsupported, OpenPlatformMessages.EncryptAlgorithmUnsupported, MessageArguments.Of(("value", encryptionHeader)));
        }

        // 超限的请求体没有留下原文，验不了
        if (state.BodyTooLarge)
        {
            return Error.Validation(OpenPlatformErrors.BodyTooLarge, OpenPlatformMessages.BodyTooLarge, MessageArguments.Of(("max", options.MaxRequestBodyBytes)));
        }

        // 加密的请求体先解开：内容签名按明文算，日志摘要也记明文
        var encrypted = encryption == OpenApiSignature.AesCbc && state.RawBody.Length > 0;
        var plain = state.RawBody;
        if (encrypted)
        {
            var decrypted = Decrypt(credential.Secret, state.RawBody, headers[OpenApiSignature.EncryptIvHeader].ToString(), nonce);
            if (decrypted is null)
            {
                return Error.Validation(OpenPlatformErrors.BodyDecryptFailed, OpenPlatformMessages.BodyDecryptFailed);
            }

            plain = decrypted;
        }

        log.RequestBody = Summary(plain);
        // 先核对内容签名，确认正文没被改过
        var contentSign = headers[OpenApiSignature.ContentSignHeader].ToString();
        if (contentSign.Length == 0)
        {
            return Error.Denied(OpenPlatformErrors.ContentSignMissing, OpenPlatformMessages.ContentSignMissing);
        }

        var expectedContent = OpenApiSignature.ContentHash(plain, contentAlgorithm);
        if (!OpenApiSignature.ContentMatches(contentSign, expectedContent))
        {
            return Error.Denied(OpenPlatformErrors.ContentSignMismatch, OpenPlatformMessages.ContentSignMismatch);
        }

        // 再核对请求签名：方法、路径、查询串、内容签名、时间戳与随机串都在规范串里，改了哪个都对不上
        var request = httpContext.Request;
        var canonical = OpenApiSignature.CanonicalString(request.Method, request.Path.Value ?? "/", OpenApiSignature.CanonicalQuery(request.Query), expectedContent, timestamp, nonce);
        if (!OpenApiSignature.Matches(signature, OpenApiSignature.Sign(credential.Secret, canonical, credential.SignatureAlgorithm)))
        {
            return Error.Denied(OpenPlatformErrors.SignatureMismatch, OpenPlatformMessages.SignatureMismatch);
        }

        log.SignatureValid = true;

        // 验签通过才占用随机串：保留两倍时间窗，窗口内的重放一定能识别
        var reserved = await nonces.TryAddAsync(new CacheKey($"openplatform:nonce:{credential.AppKey}:{nonce}"), "1"u8.ToArray(), CacheEntryOptions.Expires(options.TimestampTolerance * 2), context.CancellationToken).ConfigureAwait(false);
        if (!reserved)
        {
            return Error.Conflict(OpenPlatformErrors.NonceReplayed, OpenPlatformMessages.NonceReplayed);
        }

        if (encrypted)
        {
            // 解密后的明文按框架同一套规则重新绑定（路由值、请求体、查询串）
            request.Body = new MemoryStream(plain, writable: false);
            request.ContentLength = plain.Length;
            var bound = await OperationRequestBinder.BindAsync(httpContext, operation, context.CancellationToken).ConfigureAwait(false);
            if (!bound.TryGetValue(out var payload))
            {
                return bound.Error!;
            }

            context.SetOperationPayload(payload);
        }

        // 操作从这里得知是谁在调用；它不成为主体，不带权限与租户
        state.Caller = new OpenApiCaller(credential.Id, credential.AppKey, credential.Name, credential.UserId, credential.UserName);
        // 验签全部通过才登记：伪造的请求不占这个凭证的额度，额度在租户解析之后由 ApiCredentialRateLimitMiddleware 判定
        context.SetApiCredential(new ApiCredentialCall(credential.Id, credential.HomeTenantId, credential.RateLimit));
        // 最近使用时间在独立事务里记，后面的业务失败也保留
        await credentials.TouchAsync(credential.Id, now, context.CancellationToken).ConfigureAwait(false);
        return new VerifiedCall(credential, nonce, encrypted || OpenApiSignature.IsTruthy(headers[OpenApiSignature.EncryptResponseHeader].ToString()));
    }

    /// <summary>
    /// 请求头没带就记下它的名字
    /// </summary>
    /// <param name="missing">缺的请求头，会往里加</param>
    /// <param name="name">请求头名</param>
    /// <param name="value">请求头的值，已去掉首尾空白</param>
    private static void AddIfEmpty(List<string> missing, string name, string value)
    {
        if (value.Length == 0)
        {
            missing.Add(name);
        }
    }

    /// <summary>
    /// 解开加密的请求体
    /// </summary>
    /// <remarks>
    /// 信封 <c>{"data": Base64, "iv"?: Base64}</c> 或整段 Base64（也认 JSON 字符串）
    /// </remarks>
    /// <param name="secret">凭证密钥</param>
    /// <param name="raw">请求体原文</param>
    /// <param name="ivHeader"><c>X-Encrypt-Iv</c> 的值；没带为空串</param>
    /// <param name="nonce">请求的随机串，没给 IV 时由它导出</param>
    /// <returns>明文；解不开为 <see langword="null"/></returns>
    private static byte[]? Decrypt(string secret, byte[] raw, string ivHeader, string nonce)
    {
        string? data = null;
        string? iv = null;
        // 取出密文：信封取 data 与 iv，整段是 JSON 字符串的取字符串，连 JSON 都不是的整段当 Base64
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var value) && value.ValueKind == JsonValueKind.String)
            {
                data = value.GetString();
                iv = root.TryGetProperty("iv", out var ivValue) && ivValue.ValueKind == JsonValueKind.String ? ivValue.GetString() : null;
            }
            else if (root.ValueKind == JsonValueKind.String)
            {
                data = root.GetString();
            }
        }
        catch (JsonException)
        {
            data = Encoding.UTF8.GetString(raw).Trim();
        }

        try
        {
            // IV 先看请求头、再看信封，都没有就由随机串导出
            var ivBytes = ivHeader.Length > 0 ? Convert.FromBase64String(ivHeader) : iv is { Length: > 0 } ? Convert.FromBase64String(iv) : OpenApiSignature.DefaultIv(nonce);
            return string.IsNullOrEmpty(data) || ivBytes.Length != 16 ? null : OpenApiSignature.Decrypt(secret, Convert.FromBase64String(data), ivBytes);
        }
        catch (Exception exception) when (exception is FormatException or System.Security.Cryptography.CryptographicException)
        {
            // Base64 写错、密文或密钥不对，都只说解不开
            return null;
        }
    }

    /// <summary>
    /// 加密响应的信封：每次随机 IV，<c>contentSign</c> 是明文的 SHA256
    /// </summary>
    /// <param name="secret">凭证密钥</param>
    /// <param name="plain">响应体明文</param>
    /// <returns>信封（UTF-8 JSON）</returns>
    private static byte[] Envelope(string secret, byte[] plain)
    {
        var iv = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("alg", OpenApiSignature.AesCbc);
            writer.WriteString("data", Convert.ToBase64String(OpenApiSignature.Encrypt(secret, plain, iv)));
            writer.WriteString("iv", Convert.ToBase64String(iv));
            writer.WriteString("contentSign", OpenApiSignature.ContentHash(plain, OpenApiSignature.Sha256));
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// 取正文开头一段进日志
    /// </summary>
    /// <param name="body">正文明文</param>
    /// <returns>至多 <see cref="BodySummaryLength"/> 个字符；空正文为空</returns>
    private static string? Summary(byte[] body)
    {
        if (body.Length == 0)
        {
            return null;
        }

        // 一个字符最多占 4 字节，按这个上限先截再解码，大正文不用整段解
        var text = Encoding.UTF8.GetString(body, 0, Math.Min(body.Length, BodySummaryLength * 4));
        return text.Length <= BodySummaryLength ? text : text[..BodySummaryLength];
    }

    /// <summary>
    /// 验签通过的调用
    /// </summary>
    /// <param name="Credential">凭证</param>
    /// <param name="Nonce">请求的随机串</param>
    /// <param name="EncryptResponse">是否加密响应</param>
    private sealed record VerifiedCall(ApiCredentialRecord Credential, string Nonce, bool EncryptResponse);
}
