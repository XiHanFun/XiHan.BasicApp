// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using XiHan.Framework.Caching.Abstractions.RateLimiting;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Hosting.AspNetCore;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;
using XiHan.Framework.Kernel;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Host;

/// <summary>
/// 入站 Webhook 的来源限流 <c>BasicApp:InboundWebhooks:RateLimit</c>
/// </summary>
/// <remarks>
/// 宿主在入站端点读请求体之前按来源地址取许可（<see cref="InboundWebhookRateLimitMiddleware"/>）：超出即 429 带 <c>Retry-After</c>，不读请求体、不写报文存储，大请求与洪泛请求在这里就挡下
/// 每个来源每 <see cref="PeriodSeconds"/> 秒补 <see cref="PermitLimit"/> 个许可、最多攒 <see cref="Burst"/> 个；额度在框架的限流存储里，配了 Redis 即多实例共用一份
/// 缺省不限流，部署方把 <see cref="Enabled"/> 写成 <see langword="true"/> 才打开。配置写错启动即报错
/// </remarks>
public sealed record InboundWebhookRateLimitSettings
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string ConfigurationSection = "BasicApp:InboundWebhooks:RateLimit";

    /// <summary>
    /// 缺省每个周期补充的许可数
    /// </summary>
    public const int DefaultPermitLimit = 300;

    /// <summary>
    /// 缺省周期（秒）
    /// </summary>
    public const int DefaultPeriodSeconds = 60;

    /// <summary>
    /// 是否限流
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// 每个周期补充的许可数
    /// </summary>
    public int PermitLimit { get; init; } = DefaultPermitLimit;

    /// <summary>
    /// 周期（秒）
    /// </summary>
    public int PeriodSeconds { get; init; } = DefaultPeriodSeconds;

    /// <summary>
    /// 最多攒下的许可数
    /// </summary>
    /// <remarks>
    /// 一次突发的上限，1 到 <see cref="PermitLimit"/>；没写即等于 <see cref="PermitLimit"/>
    /// </remarks>
    public int Burst { get; init; } = DefaultPermitLimit;

    /// <summary>
    /// 每个来源的额度
    /// </summary>
    public RateLimit Limit => new(PermitLimit, TimeSpan.FromSeconds(PeriodSeconds), Burst);

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <remarks>
    /// 开关没写即不限流；开关不是 true / false、数字不是正整数、周期超过一天或突发大于补充数抛出 <see cref="ArgumentException"/>
    /// </remarks>
    /// <param name="configuration">宿主配置</param>
    /// <returns>限流设置</returns>
    public static InboundWebhookRateLimitSettings FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(ConfigurationSection);
        var enabled = false;
        var rawEnabled = section[nameof(Enabled)];
        if (!string.IsNullOrWhiteSpace(rawEnabled) && !bool.TryParse(rawEnabled, out enabled))
        {
            throw new ArgumentException($"'{ConfigurationSection}:{nameof(Enabled)}' must be true or false, but was '{rawEnabled}'.");
        }

        var permitLimit = Positive(section, nameof(PermitLimit), DefaultPermitLimit);
        var periodSeconds = Positive(section, nameof(PeriodSeconds), DefaultPeriodSeconds);
        var burst = Positive(section, nameof(Burst), permitLimit);
        var settings = new InboundWebhookRateLimitSettings { Enabled = enabled, PermitLimit = permitLimit, PeriodSeconds = periodSeconds, Burst = burst };
        // 周期与突发的范围由框架的额度类型核对，这里试建一次，写错在启动时就报
        try
        {
            _ = settings.Limit;
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new ArgumentException($"'{ConfigurationSection}' is not a valid rate limit (PermitLimit {permitLimit}, PeriodSeconds {periodSeconds}, Burst {burst}): the period must not exceed one day and the burst must not exceed the permit limit.", exception);
        }

        return settings;
    }

    /// <summary>
    /// 读一个正整数
    /// </summary>
    /// <param name="section">限流的配置节</param>
    /// <param name="key">键</param>
    /// <param name="fallback">没写时的取值</param>
    /// <returns>读到的数，写错时抛出、让启动失败</returns>
    private static int Positive(IConfigurationSection section, string key, int fallback)
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= 1
            ? value
            : throw new ArgumentException($"'{ConfigurationSection}:{key}' must be a positive integer, but was '{raw}'.");
    }
}

/// <summary>
/// 标记要按来源限流的入站 Webhook 端点
/// </summary>
public sealed class InboundWebhookRateLimitMetadata
{
    /// <summary>
    /// 唯一实例
    /// </summary>
    public static InboundWebhookRateLimitMetadata Instance { get; } = new();

    /// <summary>
    /// 不对外构造，只用唯一实例
    /// </summary>
    private InboundWebhookRateLimitMetadata()
    {
    }
}

/// <summary>
/// 入站 Webhook 的来源限流中间件
/// </summary>
/// <remarks>
/// ASP.NET Core 中间件，排在端点之前：只管带 <see cref="InboundWebhookRateLimitMetadata"/> 的端点。按连接的对端地址分区（宿主的转发头处理在它之前，取到的是还原后的客户端地址；IPv6 按前 64 位），
/// 没有对端地址（进程内调用）的不限。超出写 Problem Details：错误码与内核的限流相同（<see cref="KernelErrors.RateLimited"/>，429），按 <c>Accept-Language</c> 本地化。限流存储故障照常抛出，不放行
/// </remarks>
/// <param name="next">下一个中间件</param>
/// <param name="settings">限流设置</param>
/// <param name="store">框架的限流存储</param>
public sealed class InboundWebhookRateLimitMiddleware(RequestDelegate next, InboundWebhookRateLimitSettings settings, IRateLimitStore store)
{
    /// <summary>
    /// 分区键的前缀，不与框架按规则限流的分区相撞
    /// </summary>
    private const string PartitionPrefix = "basicapp:webhooks:address:";

    private readonly RateLimit _limit = settings.Limit;

    /// <summary>
    /// 处理请求
    /// </summary>
    /// <param name="context">请求上下文</param>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没开限流、不是入站 Webhook 的端点、没有对端地址的进程内调用：直接放行
        if (!settings.Enabled || context.GetEndpoint()?.Metadata.GetMetadata<InboundWebhookRateLimitMetadata>() is null || AddressOf(context) is not { } address)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // 按来源取一个许可：取到放行，取不到回 429，请求体不读
        var decision = await store.AcquireAsync(new CacheKey(PartitionPrefix + address), _limit, 1, context.RequestAborted).ConfigureAwait(false);
        if (decision.IsAllowed)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        await RejectAsync(context, decision).ConfigureAwait(false);
    }

    /// <summary>
    /// 分区用的来源地址
    /// </summary>
    /// <remarks>
    /// IPv4 与映射到 IPv6 的 IPv4 取整个地址；IPv6 取前 64 位加 <c>/64</c>（一个客户端通常拿到整个 /64），与框架按地址分区的口径一致
    /// </remarks>
    /// <param name="context">请求上下文</param>
    /// <returns>来源地址，没有对端地址时为空</returns>
    private static string? AddressOf(HttpContext context)
    {
        if (context.Connection.RemoteIpAddress is not { } address)
        {
            return null;
        }

        // 映射地址还原成 IPv4，免得同一个来源算成两份额度
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        // IPv6 的后 64 位客户端自己能换，清零后再作分区
        Span<byte> bytes = stackalloc byte[16];
        _ = address.TryWriteBytes(bytes, out _);
        bytes[8..].Clear();
        return new IPAddress(bytes) + "/64";
    }

    /// <summary>
    /// 写 429 Problem Details 与 <c>Retry-After</c>
    /// </summary>
    /// <param name="context">请求上下文</param>
    /// <param name="decision">限流的判定，带多久之后可以重试</param>
    private static async Task RejectAsync(HttpContext context, RateLimitDecision decision)
    {
        // 至少 1 秒，免得发送方立刻重试
        var seconds = (int)Math.Max(1, Math.Ceiling(decision.RetryAfter.TotalSeconds));
        var error = Error.Unavailable(KernelErrors.RateLimited, KernelMessages.RateLimited, MessageArguments.Of(("id", context.Request.Path.ToString()), ("retryAfter", seconds)));
        string? detail = null;
        // 按请求接受的语言给出说明；取不到文案就只带错误码
        if (context.RequestServices.GetService<IMessageLocalizer>() is { } localizer)
        {
            var locale = localizer.Options.Negotiate(HttpInvocation.AcceptedLocales(context));
            if (localizer.Resolve(error, locale).TryGetValue(out var localized))
            {
                detail = localized.Text;
                context.Response.Headers.ContentLanguage = localized.Locale;
            }
        }

        var problem = ProblemResponse.FromError(error, context.Request.Path.ToString(), Activity.Current?.TraceId.ToHexString() ?? string.Empty, detail);
        context.Response.StatusCode = problem.Status;
        context.Response.ContentType = "application/problem+json";
        context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            problem.WriteTo(writer);
        }

        await context.Response.Body.WriteAsync(buffer.WrittenMemory, context.RequestAborted).ConfigureAwait(false);
    }
}
