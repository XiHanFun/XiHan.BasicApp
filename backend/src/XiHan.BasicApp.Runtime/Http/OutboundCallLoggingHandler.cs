// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Runtime.Middleware;

namespace XiHan.BasicApp.Runtime.Http;

/// <summary>
/// 出站调用日志处理器
/// </summary>
/// <remarks>
/// 具名 <c>HttpClient</c> 经 <see cref="OutboundCallHttpClientBuilderExtensions.AddOutboundCallLog"/> 自愿挂上：记方法、地址、状态码、耗时与有上限的正文摘要，交给 <see cref="IOutboundCallLog"/>（Auditing 实现）
/// 查询串与正文（JSON、表单）里名字像密码、密钥、令牌、签名的值打码；只读文本类正文，流式响应与长度未知或超过 <see cref="MaxBufferedBytes"/> 的响应不读，免得拖住调用方
/// 没装 Auditing 时原样放行；记录本身失败不影响调用
/// </remarks>
/// <param name="client">具名 <c>HttpClient</c></param>
/// <param name="services">根服务</param>
public sealed class OutboundCallLoggingHandler(string client, IServiceProvider services) : DelegatingHandler
{
    /// <summary>
    /// 正文摘要的字符上限
    /// </summary>
    public const int MaxBodyLength = 4096;

    /// <summary>
    /// 为取摘要缓冲响应正文的字节上限
    /// </summary>
    public const long MaxBufferedBytes = 1024 * 1024;

    private const string Masked = "***";

    /// <summary>
    /// 名字里含这些片段的参数与字段打码（不分大小写）
    /// </summary>
    private static readonly string[] _sensitiveFragments = ["password", "passwd", "secret", "token", "apikey", "api_key", "api-key", "accesskey", "access_key", "signature", "authorization", "credential", "private"];

    /// <summary>
    /// 整个名字等于这些的参数与字段打码（不分大小写），如 OAuth 换令牌时的授权码
    /// </summary>
    private static readonly HashSet<string> _sensitiveNames = new(StringComparer.OrdinalIgnoreCase) { "code", "key", "sign", "sig", "pwd" };

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (services.GetService<IOutboundCallLog>() is not { } log)
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        var invocation = AmbientInvocation.Current;
        var started = (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        var watch = Stopwatch.StartNew();
        var requestBody = await ReadAsync(request.Content, buffer: true, cancellationToken).ConfigureAwait(false);
        HttpResponseMessage? response = null;
        Exception? failure = null;
        try
        {
            response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response;
        }
        catch (Exception exception)
        {
            failure = exception;
            throw;
        }
        finally
        {
            watch.Stop();
            var responseBody = response is null ? null : await ReadAsync(response.Content, buffer: false, CancellationToken.None).ConfigureAwait(false);
            var uri = request.RequestUri;
            log.Record(new OutboundCall
            {
                Client = client,
                Method = request.Method.Method,
                Host = uri is null ? string.Empty : uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}",
                Url = uri is null ? string.Empty : MaskUrl(uri),
                StatusCode = response is null ? null : (int)response.StatusCode,
                DurationMs = watch.ElapsedMilliseconds,
                RequestBody = requestBody,
                ResponseBody = responseBody,
                Error = failure is null ? null : $"{failure.GetType().Name}: {failure.Message}",
                BusinessKey = Activity.Current?.GetBaggageItem(OutboundCalls.BusinessKeyBaggage),
                StartedAt = started,
            }, invocation);
        }
    }

    /// <summary>
    /// 地址的查询串打码
    /// </summary>
    internal static string MaskUrl(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri)
        {
            return uri.OriginalString;
        }

        return string.IsNullOrEmpty(uri.Query) ? uri.AbsoluteUri : new UriBuilder(uri) { Query = MaskForm(uri.Query.TrimStart('?')) }.Uri.AbsoluteUri;
    }

    /// <summary>
    /// 正文打码：JSON 逐个字段、表单逐个参数，别的文本原样
    /// </summary>
    internal static string MaskBody(string body, string? mediaType)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (mediaType is not null && mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (JsonNode.Parse(body) is { } node)
                {
                    MaskJson(node);
                    return node.ToJsonString();
                }
            }
            catch (JsonException)
            {
                return body;
            }
        }

        return string.Equals(mediaType, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) ? MaskForm(body) : body;
    }

    private static bool IsSensitive(string name)
        => _sensitiveNames.Contains(name) || _sensitiveFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private static string MaskForm(string form)
        => string.Join('&', form.Split('&').Select(static pair =>
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            return equals > 0 && IsSensitive(Uri.UnescapeDataString(pair[..equals])) ? $"{pair[..equals]}={Masked}" : pair;
        }));

    private static void MaskJson(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var name in obj.Select(static p => p.Key).ToList())
                {
                    if (IsSensitive(name) && obj[name] is not (JsonObject or JsonArray))
                    {
                        obj[name] = Masked;
                    }
                    else if (obj[name] is { } child)
                    {
                        MaskJson(child);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    if (item is not null)
                    {
                        MaskJson(item);
                    }
                }

                break;
        }
    }

    /// <summary>
    /// 读文本类正文的摘要
    /// </summary>
    /// <param name="content">正文</param>
    /// <param name="buffer">请求正文先缓冲（之后照样能发出去）；响应正文只在长度已知且不大时才读</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task<string?> ReadAsync(HttpContent? content, bool buffer, CancellationToken cancellationToken)
    {
        var mediaType = content?.Headers.ContentType?.MediaType;
        if (content is null || !IsText(mediaType))
        {
            return null;
        }

        if (!buffer && (content.Headers.ContentLength is not { } length || length > MaxBufferedBytes))
        {
            return null;
        }

        try
        {
            await content.LoadIntoBufferAsync(MaxBufferedBytes, cancellationToken).ConfigureAwait(false);
            var text = await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var masked = MaskBody(text, mediaType);
            return masked.Length <= MaxBodyLength ? masked : masked[..MaxBodyLength];
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or DecoderFallbackException)
        {
            // 正文读不出（超过缓冲上限、已被读走、编码不对）只是摘要缺失，不影响调用
            return null;
        }
    }

    private static bool IsText(string? mediaType)
        => mediaType is not null
           && !mediaType.Equals("text/event-stream", StringComparison.OrdinalIgnoreCase)
           && (mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
               || mediaType.Contains("json", StringComparison.OrdinalIgnoreCase)
               || mediaType.Contains("xml", StringComparison.OrdinalIgnoreCase)
               || mediaType.Equals("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// 给具名 <c>HttpClient</c> 挂上出站调用日志
/// </summary>
public static class OutboundCallHttpClientBuilderExtensions
{
    /// <summary>
    /// 挂上出站调用日志处理器
    /// </summary>
    /// <remarks>
    /// 记在 Auditing 的出站调用日志里（审计 → 出站调用日志），日志的「客户端」列即这个 <c>HttpClient</c> 的名字；轮询类的调用（如 Telegram 的长轮询）别挂，免得日志被刷满
    /// </remarks>
    public static IHttpClientBuilder AddOutboundCallLog(this IHttpClientBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var name = builder.Name;
        return builder.AddHttpMessageHandler(services => new OutboundCallLoggingHandler(name, services));
    }
}
