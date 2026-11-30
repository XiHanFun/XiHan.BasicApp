// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Runtime.Middleware;

namespace XiHan.BasicApp.Runtime.Http;

/// <summary>
/// 出站调用日志处理器
/// </summary>
/// <remarks>
/// 具名 <c>HttpClient</c> 经 <see cref="OutboundCallHttpClientBuilderExtensions.AddOutboundCallLog"/> 自愿挂上：记方法、地址、状态码、耗时与有上限的正文摘要，交给 <see cref="IOutboundCallLog"/>（Auditing 实现）
/// 查询串与正文（JSON、表单）里名字像密码、密钥、令牌、签名的值按 <see cref="SensitiveData"/> 打码；只读文本类正文，流式响应与长度未知或超过 <see cref="MaxBufferedBytes"/> 的响应不读，免得拖住调用方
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

        return string.IsNullOrEmpty(uri.Query) ? uri.AbsoluteUri : new UriBuilder(uri) { Query = SensitiveData.MaskForm(uri.Query.TrimStart('?')) }.Uri.AbsoluteUri;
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
            var masked = SensitiveData.MaskBody(text, mediaType);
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
