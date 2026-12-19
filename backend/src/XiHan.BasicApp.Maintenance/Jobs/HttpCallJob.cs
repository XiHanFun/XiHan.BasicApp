// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;

namespace XiHan.BasicApp.Maintenance.Jobs;

/// <summary>
/// HTTP 调用作业：按参数向一个地址发一次请求，2xx 即成功
/// </summary>
/// <remarks>
/// 运行时登记（<c>jobs.create</c> 选类型 <see cref="TypeKey"/>），参数见 <see cref="HttpCallSpec"/>；
/// 请求走具名客户端 <see cref="ClientName"/>：过出站地址策略（缺省只连公网）、记出站调用日志，不跟随客户端的总时限，只认参数里的秒数
/// 作业的取消（暂停、执行时限）照常抛出，交给调度记取消或超时；连不上、超时与非 2xx 是失败的结果
/// </remarks>
/// <param name="clients">HTTP 客户端工厂</param>
/// <param name="protector">密钥保护器（解开密钥请求头）</param>
public sealed class HttpCallJob(IHttpClientFactory clients, ISecretProtector protector) : IJob
{
    /// <summary>
    /// 作业类型的登记键
    /// </summary>
    public const string TypeKey = "http-call";

    /// <summary>
    /// 具名 HTTP 客户端
    /// </summary>
    public const string ClientName = "XiHan.BasicApp.Maintenance.HttpCall";

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        var parsed = HttpCallSpec.Parse(run.Data);
        if (!parsed.TryGetValue(out var spec))
        {
            return parsed.Error!;
        }

        using var request = new HttpRequestMessage(spec.Method, spec.Url);
        if (spec.Body is not null)
        {
            request.Content = new StringContent(spec.Body, Encoding.UTF8);
            request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(spec.ContentType!);
        }

        // 明文请求头直接放，密钥请求头解开再放
        foreach (var (name, value) in spec.Headers)
        {
            Add(request, name, value);
        }

        foreach (var (name, ciphertext) in spec.SecretHeaders)
        {
            // 解不开（如密钥环里没有当时的密钥）就不发请求，免得对方收到一个缺了凭据的调用
            if (!protector.TryUnprotect(HttpCallSpec.SecretPurpose, ciphertext, out var plaintext))
            {
                return Error.Unavailable(MaintenanceErrors.HttpCallSecretUnreadable, MaintenanceMessages.HttpCallSecretUnreadable, MessageArguments.Of(("header", name)));
            }

            Add(request, name, plaintext);
        }

        // 两处都能中断请求：作业自己的取消，和参数里的时限
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(spec.TimeoutSeconds));
        try
        {
            using var response = await clients.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? Result.Success()
                : Error.Unavailable(MaintenanceErrors.HttpCallFailed, MaintenanceMessages.HttpCallFailed, MessageArguments.Of(("status", (int)response.StatusCode)));
        }
        // 作业没被取消却中断，是等过了时限，算失败；作业自己的取消不在这里接，照常抛出
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            return Error.Unavailable(MaintenanceErrors.HttpCallTimedOut, MaintenanceMessages.HttpCallTimedOut, MessageArguments.Of(("seconds", spec.TimeoutSeconds)));
        }
        catch (HttpRequestException exception)
        {
            return Error.Unavailable(MaintenanceErrors.HttpCallUnreachable, MaintenanceMessages.HttpCallUnreachable, MessageArguments.Of(("host", spec.Url.Authority), ("reason", exception.Message)));
        }
    }

    /// <summary>
    /// 请求头先放请求上，放不下的（内容类头）放正文上
    /// </summary>
    /// <param name="request">请求</param>
    /// <param name="name">请求头名</param>
    /// <param name="value">请求头的值</param>
    private static void Add(HttpRequestMessage request, string name, string value)
    {
        if (!request.Headers.TryAddWithoutValidation(name, value))
        {
            _ = request.Content!.Headers.TryAddWithoutValidation(name, value);
        }
    }
}

/// <summary>
/// HTTP 调用作业的参数
/// </summary>
/// <remarks>
/// 作业参数（JSON 对象）的各项：<c>url</c>（必填，http / https 的绝对地址，不带用户信息）、<c>method</c>（GET、POST、PUT、PATCH、DELETE、HEAD，缺省 GET）、
/// <c>headers</c>（明文请求头）、<c>secretHeaders</c>（密钥请求头，登记时逐个加密存储，运行时才解开）、<c>body</c>（请求体文本，GET 与 HEAD 不能带）、
/// <c>timeoutSeconds</c>（1 到 300，缺省 30）
/// 有请求体时内容类型取 <c>headers</c> 里的 <c>Content-Type</c>，没写即 <c>application/json; charset=utf-8</c>；
/// 认不出的项、同名请求头（不分大小写，跨两组）与 <c>Host</c>、<c>Content-Length</c>、<c>Transfer-Encoding</c> 都算不合规
/// </remarks>
/// <param name="Url">地址</param>
/// <param name="Method">方法</param>
/// <param name="Headers">明文请求头</param>
/// <param name="SecretHeaders">密钥请求头（值是密文）</param>
/// <param name="Body">请求体</param>
/// <param name="ContentType">请求体的内容类型；没有请求体为 <see langword="null"/></param>
/// <param name="TimeoutSeconds">等响应的秒数</param>
public sealed partial record HttpCallSpec(
    Uri Url,
    HttpMethod Method,
    IReadOnlyList<KeyValuePair<string, string>> Headers,
    IReadOnlyList<KeyValuePair<string, string>> SecretHeaders,
    string? Body,
    string? ContentType,
    int TimeoutSeconds)
{
    /// <summary>
    /// 密钥请求头的加密用途
    /// </summary>
    public const string SecretPurpose = "XiHan.BasicApp.Maintenance.HttpCall.SecretHeader";

    /// <summary>
    /// 缺省的等响应秒数
    /// </summary>
    public const int DefaultTimeoutSeconds = 30;

    /// <summary>
    /// 等响应秒数的上限
    /// </summary>
    public const int MaxTimeoutSeconds = 300;

    /// <summary>
    /// 地址的字符上限
    /// </summary>
    public const int MaxUrlLength = 2048;

    /// <summary>
    /// 请求头的个数上限（两组合计）
    /// </summary>
    public const int MaxHeaders = 32;

    /// <summary>
    /// 单个请求头值的字符上限
    /// </summary>
    public const int MaxHeaderValueLength = 4096;

    private const string DefaultContentType = "application/json; charset=utf-8";

    private static readonly string[] _known = ["url", "method", "headers", "secretHeaders", "body", "timeoutSeconds"];

    private static readonly string[] _methods = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD"];

    private static readonly string[] _reserved = ["Host", "Content-Length", "Transfer-Encoding"];

    /// <summary>
    /// 从作业参数读出
    /// </summary>
    /// <param name="data">作业参数</param>
    /// <returns>参数；不合规即 <see cref="MaintenanceErrors.HttpCallInvalid"/>，带出第一处不合规的项</returns>
    public static Result<HttpCallSpec> Parse(JsonObject data)
    {
        ArgumentNullException.ThrowIfNull(data);
        // 写错的项名当场报出来，不悄悄忽略
        if (data.Select(static p => p.Key).FirstOrDefault(static k => !_known.Contains(k, StringComparer.Ordinal)) is { } unknown)
        {
            return Invalid(unknown);
        }

        // 只收 http / https 的绝对地址；地址里不许带账号密码，凭据放密钥请求头
        if (!TryText(data, "url", out var urlText)
            || urlText is null
            || urlText.Length > MaxUrlLength
            || !Uri.TryCreate(urlText, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
            || url.UserInfo.Length > 0)
        {
            return Invalid("url");
        }

        // 不填按 GET，填了要在支持的名单里
        if (!TryText(data, "method", out var methodText) || _methods.FirstOrDefault(m => string.Equals(m, methodText ?? "GET", StringComparison.OrdinalIgnoreCase)) is not { } method)
        {
            return Invalid("method");
        }

        // 两组请求头共用一份名字，明文与密钥之间也不能重名
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!TryHeaders(data, "headers", names, out var headers))
        {
            return Invalid("headers");
        }

        if (!TryHeaders(data, "secretHeaders", names, out var secretHeaders) || secretHeaders.Any(static h => IsContentType(h.Key)))
        {
            return Invalid("secretHeaders");
        }

        if (headers.Count + secretHeaders.Count > MaxHeaders)
        {
            return Invalid("headers");
        }

        // GET 与 HEAD 不能带请求体
        if (!TryText(data, "body", out var body) || (body is not null && method is "GET" or "HEAD"))
        {
            return Invalid("body");
        }

        // 写了内容类型就要有请求体，且写法要认得
        var contentType = headers.FirstOrDefault(static h => IsContentType(h.Key)).Value;
        if (contentType is not null && (body is null || !MediaTypeHeaderValue.TryParse(contentType, out _)))
        {
            return Invalid("headers");
        }

        // 内容类头只能放在正文上：没有请求体时放不下
        using var probe = new HttpRequestMessage { Content = new StringContent(string.Empty) };
        // 逐个试放到请求或正文上，有一个放不下就算不合规，免得运行时才丢掉
        bool Fits(List<KeyValuePair<string, string>> group)
            => group.TrueForAll(h => IsContentType(h.Key) || probe.Headers.TryAddWithoutValidation(h.Key, "x") || (body is not null && probe.Content.Headers.TryAddWithoutValidation(h.Key, "x")));

        if (!Fits(headers))
        {
            return Invalid("headers");
        }

        if (!Fits(secretHeaders))
        {
            return Invalid("secretHeaders");
        }

        // 不填用缺省时限，填了要是范围内的整数
        var timeoutSeconds = DefaultTimeoutSeconds;
        if (data["timeoutSeconds"] is { } timeoutNode && (timeoutNode is not JsonValue timeoutValue || !timeoutValue.TryGetValue(out timeoutSeconds) || timeoutSeconds is < 1 or > MaxTimeoutSeconds))
        {
            return Invalid("timeoutSeconds");
        }

        return new HttpCallSpec(
            url,
            new HttpMethod(method),
            headers.Where(static h => !IsContentType(h.Key)).ToList(),
            secretHeaders,
            body,
            body is null ? null : contentType ?? DefaultContentType,
            timeoutSeconds);
    }

    /// <summary>
    /// 把参数里的密钥请求头就地加密
    /// </summary>
    /// <remarks>
    /// 先 <see cref="Parse"/> 通过再调；已是密文的原样保留（<see cref="ISecretProtector.Protect"/> 不套两层）
    /// </remarks>
    /// <param name="data">作业参数</param>
    /// <param name="protector">密钥保护器</param>
    public static void Protect(JsonObject data, ISecretProtector protector)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(protector);
        if (data["secretHeaders"] is not JsonObject secrets)
        {
            return;
        }

        // 边遍历边改写，所以先把名字取成一份列表
        foreach (var name in secrets.Select(static p => p.Key).ToList())
        {
            secrets[name] = protector.Protect(SecretPurpose, secrets[name]!.GetValue<string>());
        }
    }

    /// <summary>
    /// 参数不合规的失败
    /// </summary>
    /// <param name="field">不合规的项</param>
    /// <returns>带着这一项名字的校验失败</returns>
    private static Error Invalid(string field)
        => Error.Validation(MaintenanceErrors.HttpCallInvalid, MaintenanceMessages.HttpCallInvalid, MessageArguments.Of(("field", field)));

    /// <summary>
    /// 是不是内容类型请求头
    /// </summary>
    /// <param name="name">请求头名，不分大小写</param>
    /// <returns>是为真</returns>
    private static bool IsContentType(string name) => string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 读一个可选的字符串项
    /// </summary>
    /// <param name="data">作业参数</param>
    /// <param name="name">项名</param>
    /// <param name="value">读出的文本</param>
    /// <returns>没有这一项或为 null 时真且值为 <see langword="null"/>；不是字符串时假</returns>
    private static bool TryText(JsonObject data, string name, out string? value)
    {
        value = null;
        return data[name] switch
        {
            null => true,
            JsonValue node when node.TryGetValue<string>(out var text) => (value = text) is not null,
            _ => false,
        };
    }

    /// <summary>
    /// 读一组请求头
    /// </summary>
    /// <remarks>
    /// JSON 对象，值是字符串；名字合 RFC 9110 的 token 且不重名，值不含换行
    /// </remarks>
    /// <param name="data">作业参数</param>
    /// <param name="name">项名</param>
    /// <param name="names">已出现过的请求头名，读到的补进来</param>
    /// <param name="headers">读出的请求头</param>
    /// <returns>没有这一项或全部合规为真</returns>
    private static bool TryHeaders(JsonObject data, string name, HashSet<string> names, out List<KeyValuePair<string, string>> headers)
    {
        headers = [];
        switch (data[name])
        {
            case null:
                return true;
            case JsonObject group:
                foreach (var (key, node) in group)
                {
                    // 有一个不合规就整组不收
                    if (!HeaderName().IsMatch(key)
                        || _reserved.Contains(key, StringComparer.OrdinalIgnoreCase)
                        || !names.Add(key)
                        || node is not JsonValue value
                        || !value.TryGetValue<string>(out var text)
                        || text.Length > MaxHeaderValueLength
                        || text.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
                    {
                        return false;
                    }

                    headers.Add(new KeyValuePair<string, string>(key, text));
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// 请求头名的写法
    /// </summary>
    /// <returns>匹配合规请求头名的正则</returns>
    [GeneratedRegex("^[!#$%&'*+.^_`|~0-9A-Za-z-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex HeaderName();
}
