// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// IP 白名单的写法与匹配
/// </summary>
/// <remarks>
/// 每条是一个 IP（v4 / v6）或 CIDR 网段。开放接口的白名单由 Identity 保存时校验、OpenPlatform 验签时匹配，账号的登录 IP 白名单都在 Identity，几处同一套规则
/// </remarks>
public static class ApiIpAllowList
{
    /// <summary>
    /// 最多条数
    /// </summary>
    public const int MaxEntries = 50;

    /// <summary>
    /// 解析一条白名单
    /// </summary>
    /// <remarks>
    /// 单个地址按全长前缀的网段处理；IPv4 映射的 IPv6 还原为 IPv4
    /// </remarks>
    /// <param name="entry">一条</param>
    /// <param name="network">网段</param>
    /// <returns>是否合法</returns>
    public static bool TryParse(string? entry, out IPNetwork network)
    {
        network = default;
        var text = entry?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        // 带斜杠的是网段，其余当单个地址解析
        if (text.Contains('/', StringComparison.Ordinal))
        {
            return IPNetwork.TryParse(text, out network);
        }

        if (!IPAddress.TryParse(text, out var address))
        {
            return false;
        }

        // 单个地址也写成全长前缀的网段，匹配时只有网段一种情况
        address = Normalize(address);
        network = new IPNetwork(address, address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128);
        return true;
    }

    /// <summary>
    /// 规整一份白名单（按行或逗号分隔，去空去重）
    /// </summary>
    /// <remarks>
    /// 有一条不合法即失败并给出那一条
    /// </remarks>
    /// <param name="value">原文</param>
    /// <param name="entries">规整后的各条</param>
    /// <param name="invalid">不合法的那一条</param>
    /// <returns>是否合法</returns>
    public static bool TryNormalize(string? value, out IReadOnlyList<string> entries, [NotNullWhen(false)] out string? invalid)
    {
        var result = new List<string>();
        // 有一条写错整份都不收，把那一条交给调用方提示用户
        foreach (var raw in Split(value))
        {
            if (!TryParse(raw, out var network))
            {
                entries = [];
                invalid = raw;
                return false;
            }

            // 单个地址写回不带前缀的样子，网段照网段写；写法不同但相同的只留一条
            var text = network.PrefixLength == (network.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128)
                ? network.BaseAddress.ToString()
                : network.ToString();
            if (!result.Contains(text, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(text);
            }
        }

        entries = result;
        invalid = null;
        return true;
    }

    /// <summary>
    /// 判断地址是否在白名单内
    /// </summary>
    /// <remarks>
    /// 白名单为空即不限。解析不出的条目不放行任何地址
    /// </remarks>
    /// <param name="entries">白名单</param>
    /// <param name="remoteAddress">客户端地址</param>
    /// <returns>是否放行</returns>
    public static bool Allows(IReadOnlyList<string> entries, string? remoteAddress)
    {
        ArgumentNullException.ThrowIfNull(entries);
        // 没设白名单即不限来源
        if (entries.Count == 0)
        {
            return true;
        }

        // 设了白名单却认不出客户端地址，只能拒绝
        if (!IPAddress.TryParse(remoteAddress, out var address))
        {
            return false;
        }

        // 双栈监听拿到的可能是 IPv4 映射的 IPv6，还原后才比得上 IPv4 的条目
        address = Normalize(address);
        return entries.Any(entry => TryParse(entry, out var network) && network.Contains(address));
    }

    /// <summary>
    /// 按换行或逗号拆开，去掉空白
    /// </summary>
    /// <param name="value">原文</param>
    /// <returns>各条</returns>
    public static IReadOnlyList<string> Split(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// 把 IPv4 映射的 IPv6 还原为 IPv4
    /// </summary>
    /// <param name="address">地址</param>
    /// <returns>还原后的地址；不是映射地址原样返回</returns>
    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
