// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace XiHan.BasicApp.Host;

/// <summary>
/// 反向代理转发头 <c>BasicApp:ForwardedHeaders</c>
/// </summary>
/// <remarks>
/// 宿主在管道最前面还原 <c>X-Forwarded-For</c> / <c>-Proto</c> / <c>-Host</c>：访问日志、会话与登录地点、登录节流与自动封禁、访问策略的地址与地区条件拿到的是客户端地址，而不是代理的地址
/// 只信本机回环与这里列出的代理（<c>KnownProxies</c>，单个地址）和网段（<c>KnownNetworks</c>，CIDR 且主机位为 0）；<c>ForwardLimit</c> 是从右往左认几层转发，缺省 1。配置写错启动即报错
/// 经 CDN 回源时写 <c>ClientIpHeader</c>：改读 CDN 写入客户端地址的头、不再读 <c>X-Forwarded-For</c>，同样只认来自受信代理的请求；头名随服务商，换服务商只改这个值；访问策略、登录防护与审计拿到的都是这一个结果
/// </remarks>
public sealed record ForwardedHeadersSettings
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string ConfigurationSection = "BasicApp:ForwardedHeaders";

    /// <summary>
    /// 受信的代理地址
    /// </summary>
    public IReadOnlyList<IPAddress> KnownProxies { get; init; } = [];

    /// <summary>
    /// 受信的代理网段
    /// </summary>
    public IReadOnlyList<System.Net.IPNetwork> KnownNetworks { get; init; } = [];

    /// <summary>
    /// 认几层转发
    /// </summary>
    public int ForwardLimit { get; init; } = 1;

    /// <summary>
    /// 代替 <c>X-Forwarded-For</c> 读客户端地址的头
    /// </summary>
    /// <remarks>
    /// 为空即读 <c>X-Forwarded-For</c>；头名只许字母、数字与 <c>-</c>
    /// </remarks>
    public string? ClientIpHeader { get; init; }

    /// <summary>
    /// 从配置读取转发头设置
    /// </summary>
    /// <remarks>
    /// 没写即只信本机回环、认一层；地址、网段或层数写错抛出 <see cref="ArgumentException"/>
    /// </remarks>
    /// <param name="configuration">宿主配置</param>
    /// <returns>转发头设置</returns>
    public static ForwardedHeadersSettings FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(ConfigurationSection);
        // 受信的代理与网段有一条写错就启动失败：漏信一个代理，经它来的请求拿到的都是代理的地址
        var proxies = new List<IPAddress>();
        foreach (var value in Values(section, nameof(KnownProxies)))
        {
            proxies.Add(IPAddress.TryParse(value, out var address)
                ? address
                : throw new ArgumentException($"'{ConfigurationSection}:{nameof(KnownProxies)}' contains '{value}', which is not an IP address."));
        }

        var networks = new List<System.Net.IPNetwork>();
        foreach (var value in Values(section, nameof(KnownNetworks)))
        {
            networks.Add(TryParseNetwork(value, out var network)
                ? network
                : throw new ArgumentException($"'{ConfigurationSection}:{nameof(KnownNetworks)}' contains '{value}', which is not a CIDR network with a zero host part; put single addresses in {nameof(KnownProxies)}."));
        }

        // 层数没写只认最近的一层
        var limit = 1;
        var rawLimit = section[nameof(ForwardLimit)];
        if (!string.IsNullOrEmpty(rawLimit) && (!int.TryParse(rawLimit, out limit) || limit < 1))
        {
            throw new ArgumentException($"'{ConfigurationSection}:{nameof(ForwardLimit)}' must be a positive integer, but was '{rawLimit}'.");
        }

        // 没写即照常读 X-Forwarded-For；写了要是合法的头名
        var header = section[nameof(ClientIpHeader)]?.Trim();
        if (!string.IsNullOrEmpty(header) && (header.Length > MaxHeaderLength || !header.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-')))
        {
            throw new ArgumentException($"'{ConfigurationSection}:{nameof(ClientIpHeader)}' must be a header name of letters, digits and '-' (at most {MaxHeaderLength}), but was '{header}'.");
        }

        return new ForwardedHeadersSettings { KnownProxies = proxies, KnownNetworks = networks, ForwardLimit = limit, ClientIpHeader = string.IsNullOrEmpty(header) ? null : header };
    }

    /// <summary>
    /// 写进 ASP.NET Core 的转发头选项
    /// </summary>
    /// <remarks>
    /// 受信列表追加在框架缺省的本机回环之后
    /// </remarks>
    /// <param name="options">ASP.NET Core 的转发头选项</param>
    public void Apply(ForwardedHeadersOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        options.ForwardLimit = ForwardLimit;
        // 经 CDN 回源：客户端地址改从 CDN 写的头里读
        if (ClientIpHeader is { } header)
        {
            options.ForwardedForHeaderName = header;
        }

        foreach (var proxy in KnownProxies)
        {
            options.KnownProxies.Add(proxy);
        }

        foreach (var network in KnownNetworks)
        {
            options.KnownIPNetworks.Add(network);
        }
    }

    /// <summary>
    /// 客户端地址头名的长度上限
    /// </summary>
    private const int MaxHeaderLength = 64;

    /// <summary>
    /// 读一组文本
    /// </summary>
    /// <param name="section">转发头的配置节</param>
    /// <param name="key">键</param>
    /// <returns>去掉首尾空白与空项后的值，没写为空</returns>
    private static IEnumerable<string> Values(IConfigurationSection section, string key)
        => section.GetSection(key).GetChildren().Select(static child => child.Value?.Trim()).Where(static value => !string.IsNullOrEmpty(value))!;

    /// <summary>
    /// 解析一个 CIDR 网段
    /// </summary>
    /// <param name="value">文本</param>
    /// <param name="network">解析出的网段</param>
    /// <returns>写了前缀长度且主机位为 0 才为真</returns>
    private static bool TryParseNetwork(string value, out System.Net.IPNetwork network)
    {
        var slash = value.IndexOf('/', StringComparison.Ordinal);
        return System.Net.IPNetwork.TryParse(value, out network)
            // 单个地址该写进受信代理；主机位不为 0 说明网段写错了
            && slash > 0
            && IPAddress.TryParse(value[..slash], out var address)
            && address.Equals(network.BaseAddress);
    }
}
