// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts;
using XiHan.Framework.Kernel.Security;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 按网络设置给出 HTTP 客户端（代理与超时）
/// </summary>
/// <remarks>
/// 测试换成假的
/// </remarks>
public interface ITelegramHttp
{
    /// <summary>
    /// 这套网络设置用的客户端（同一设置复用一个）
    /// </summary>
    /// <param name="network">网络设置</param>
    /// <returns>客户端</returns>
    HttpClient ClientFor(TelegramNetwork network);
}

/// <summary>
/// <see cref="ITelegramHttp"/> 的缺省实现
/// </summary>
/// <remarks>
/// 每套「代理 + 超时」一个长命客户端（不随请求释放）
/// 没配代理时连接过出站地址策略（接口地址可以改）。配了代理就连代理，策略管不到代理之后的地址，也不查代理本身：Telegram 机器人只有平台管理员能配
/// </remarks>
/// <param name="outbound">出站地址策略</param>
public sealed class TelegramHttp(OutboundAddressPolicy outbound) : ITelegramHttp, IDisposable
{
    private readonly ConcurrentDictionary<(string? Proxy, TimeSpan Timeout), HttpClient> _clients = new();

    /// <inheritdoc />
    public HttpClient ClientFor(TelegramNetwork network)
    {
        ArgumentNullException.ThrowIfNull(network);
        var proxy = Texts.Trimmed(network.ProxyUrl);
        // 代理与超时都相同的共用一个客户端，设置变了才新建
        return _clients.GetOrAdd((proxy, network.EffectiveTimeout), key =>
        {
            // 客户端一直留着，连接每 5 分钟换新，域名换了地址才跟得上
            var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
            // 配了代理：地址里的账号密码拆出来单独给，代理地址只留主机与端口；没配即直连，连接过出站地址策略
            if (key.Proxy is not null && Uri.TryCreate(key.Proxy, UriKind.Absolute, out var proxyUri))
            {
                var web = new WebProxy(new Uri(proxyUri.GetLeftPart(UriPartial.Authority)));
                if (!string.IsNullOrEmpty(proxyUri.UserInfo))
                {
                    var parts = proxyUri.UserInfo.Split(':', 2);
                    web.Credentials = new NetworkCredential(Uri.UnescapeDataString(parts[0]), parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty);
                }

                handler.Proxy = web;
                handler.UseProxy = true;
            }
            else
            {
                outbound.Apply(handler);
            }

            return new HttpClient(handler) { Timeout = key.Timeout };
        });
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var client in _clients.Values)
        {
            client.Dispose();
        }

        _clients.Clear();
    }
}

/// <summary>
/// 一次 Bot API 调用的结果
/// </summary>
/// <param name="Ok">是否成功</param>
/// <param name="Result">成功时的 <c>result</c>（已复制，可在调用之后读）</param>
/// <param name="ErrorCode">失败时 Bot API 的 <c>error_code</c>（网络错误为空）</param>
/// <param name="Description">失败说明</param>
/// <param name="RetryAfter">429 时的 <c>retry_after</c> 秒数</param>
public sealed record TelegramApiResult(bool Ok, JsonElement Result, int? ErrorCode, string? Description, int? RetryAfter)
{
    /// <summary>
    /// 是否值得重试
    /// </summary>
    /// <remarks>
    /// 429、5xx 与网络错误
    /// </remarks>
    public bool Transient => !Ok && (ErrorCode is null or 429 or >= 500);

    /// <summary>
    /// 成功结果里的 <c>message_id</c>
    /// </summary>
    public long? MessageId => Ok && Result.ValueKind == JsonValueKind.Object && Result.TryGetProperty("message_id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var value) ? value : null;
}

/// <summary>
/// 要上传的图片或文件
/// </summary>
/// <param name="Name">文件名（带扩展名）</param>
/// <param name="ContentType">内容类型，如 <c>image/png</c></param>
/// <param name="Content">内容</param>
public sealed record TelegramFile(string Name, string ContentType, ReadOnlyMemory<byte> Content);

/// <summary>
/// Bot API 的底层调用
/// </summary>
/// <remarks>
/// <c>POST {根地址}/bot{令牌}/{方法}</c>，载荷是 JSON，带文件时是 multipart 表单；读 <c>ok</c> / <c>result</c> / <c>error_code</c> / <c>description</c> / <c>parameters.retry_after</c>
/// 不重试、不审计（由 <see cref="TelegramNotifier"/> 负责）；异常说明里抹掉令牌
/// </remarks>
/// <param name="http">HTTP 客户端</param>
public sealed class TelegramApi(ITelegramHttp http)
{
    /// <summary>
    /// 调一个方法
    /// </summary>
    /// <param name="network">网络设置</param>
    /// <param name="token">机器人令牌</param>
    /// <param name="method">方法名</param>
    /// <param name="payload">载荷</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> CallAsync(TelegramNetwork network, string token, string method, JsonObject payload, CancellationToken cancellationToken)
        => CallAsync(network, token, method, payload, null, cancellationToken);

    /// <summary>
    /// 调一个方法，连同要上传的文件
    /// </summary>
    /// <param name="network">网络设置</param>
    /// <param name="token">机器人令牌</param>
    /// <param name="method">方法名</param>
    /// <param name="payload">载荷，不含文件那一项</param>
    /// <param name="upload">文件与它在方法里的参数名（如 <c>photo</c>），不上传为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<TelegramApiResult> CallAsync(TelegramNetwork network, string token, string method, JsonObject payload, (string Field, TelegramFile File)? upload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentException.ThrowIfNullOrEmpty(token);
        ArgumentNullException.ThrowIfNull(payload);
        // 令牌就在请求地址里，往外给的失败说明都要先抹掉它
        var uri = new Uri($"{network.EffectiveBaseUrl}/bot{token}/{method}");
        try
        {
            // 请求正文发完就释放，重试时要重新组一份，所以在这里组
            using HttpContent content = upload is { } attached
                ? Form(payload, attached.Field, attached.File)
                : JsonContent.Create(payload, NotificationJsonContext.Default.JsonObject);
            using var response = await http.ClientFor(network).PostAsync(uri, content, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            JsonDocument json;
            try
            {
                json = JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                // 应答不是 JSON，多半是代理或网关的错误页，按 HTTP 状态码算失败
                return new TelegramApiResult(false, default, (int)response.StatusCode, Scrub(body, token), null);
            }

            using (json)
            {
                var root = json.RootElement;
                // 成功：result 复制一份，文档释放之后还能读
                if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
                {
                    return new TelegramApiResult(true, root.TryGetProperty("result", out var result) ? result.Clone() : default, null, null, null);
                }

                // 失败：没给 error_code 就用 HTTP 状态码；429 还带着要等多少秒
                var code = root.TryGetProperty("error_code", out var c) && c.TryGetInt32(out var value) ? value : (int)response.StatusCode;
                var description = root.TryGetProperty("description", out var d) ? d.GetString() : body;
                int? retryAfter = root.TryGetProperty("parameters", out var parameters) && parameters.TryGetProperty("retry_after", out var after) && after.TryGetInt32(out var seconds) ? seconds : null;
                return new TelegramApiResult(false, default, code, Scrub(description, token), retryAfter);
            }
        }
#pragma warning disable CA1031 // 网络错误作为可重试的失败交给调用方
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            return new TelegramApiResult(false, default, null, exception.GetType().Name + ": " + Scrub(exception.Message, token), null);
        }
    }

    /// <summary>
    /// 把载荷与文件组成 multipart 表单
    /// </summary>
    /// <remarks>
    /// 文字原样写，数字、真假与对象写成 JSON，都是 Bot API 对表单的要求
    /// </remarks>
    /// <param name="payload">载荷</param>
    /// <param name="field">文件的参数名</param>
    /// <param name="file">文件</param>
    /// <returns>请求正文</returns>
    private static MultipartContent Form(JsonObject payload, string field, TelegramFile file)
    {
        // 文件名可能是中文，头按 UTF-8 写，Bot API 不认编码过的文件名
        var form = new MultipartContent("form-data") { HeaderEncodingSelector = static (_, _) => Encoding.UTF8 };
        foreach (var (name, value) in payload)
        {
            if (value is not null)
            {
                form.Add(Part(new StringContent(value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString()), name, null));
            }
        }

        var content = new ReadOnlyMemoryContent(file.Content);
        content.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
        form.Add(Part(content, field, file.Name));
        return form;
    }

    /// <summary>
    /// 给表单的一项写上参数名与文件名
    /// </summary>
    /// <param name="content">这一项的内容</param>
    /// <param name="field">参数名</param>
    /// <param name="fileName">文件名，不是文件为空</param>
    /// <returns>写好头的同一份内容</returns>
    private static HttpContent Part(HttpContent content, string field, string? fileName)
    {
        // 引号、反斜杠与换行会截断这个头，换成下划线
        var suffix = fileName is null ? string.Empty : $"; filename=\"{string.Join('_', fileName.Split('"', '\\', '\r', '\n'))}\"";
        content.Headers.TryAddWithoutValidation("Content-Disposition", $"form-data; name=\"{field}\"{suffix}");
        return content;
    }

    /// <summary>
    /// 抹掉文字里的机器人令牌
    /// </summary>
    /// <param name="text">原文</param>
    /// <param name="token">机器人令牌</param>
    /// <returns>令牌换成 <c>***</c> 的文字；原文为空即为空</returns>
    private static string? Scrub(string? text, string token) => text?.Replace(token, "***", StringComparison.Ordinal);
}
