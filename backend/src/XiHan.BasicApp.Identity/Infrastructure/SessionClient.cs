// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Clients;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Network;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 开会话时记下的客户端
/// </summary>
/// <remarks>
/// 取调用来源（框架协议适配器填入的远端地址与 User-Agent，ADR-0043）；没有网络对端的调用（命令行、消息派发）为 <see langword="null"/>
/// </remarks>
public static class SessionClient
{
    /// <summary>
    /// 会话的 IP 列与客户端信息列的长度上限（实体没写长度，建表缺省 512）
    /// </summary>
    private const int MaxLength = 512;

    /// <summary>
    /// 远端地址
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>地址；没有网络对端为 <see langword="null"/></returns>
    public static string? AddressOf(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.FindOrigin().TryGetValue(out var origin) ? Clip(origin.RemoteAddress) : null;
    }

    /// <summary>
    /// 客户端的 User-Agent
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>User-Agent；没有网络对端为 <see langword="null"/></returns>
    public static string? AgentOf(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.FindOrigin().TryGetValue(out var origin) ? Clip(origin.UserAgent) : null;
    }

    /// <summary>
    /// 填会话的浏览器、操作系统、设备类型与登录地点
    /// </summary>
    /// <remarks>
    /// 按会话已记下的 User-Agent 与 IP 解析（在线用户页的列）
    /// </remarks>
    /// <param name="session">会话，解析出的几列就地写上</param>
    /// <param name="context">调用上下文（取地址归属的解析服务）</param>
    public static void Describe(SysUserSession session, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);
        var agent = UserAgentInfo.Parse(session.ClientInfo);
        session.Browser = agent.Browser;
        session.Os = agent.Os;
        session.Device = agent.Device;
        session.Location = LocationOf(session.IpAddress, context.Services.GetService<IIpRegionResolver>());
    }

    /// <summary>
    /// 按 IP 查登录地点
    /// </summary>
    /// <param name="address">IP 地址</param>
    /// <param name="regions">地址归属的解析服务；没装为 <see langword="null"/></param>
    /// <returns>地点；不知道为 <see langword="null"/></returns>
    private static string? LocationOf(string? address, IIpRegionResolver? regions)
    {
        // 没装解析服务、地址写法不对或库里查不到，都当作不知道
        if (regions is null || !IPAddress.TryParse(address, out var ip) || !regions.Resolve(ip).TryGetValue(out var region))
        {
            return null;
        }

        var location = region.Location;
        // 空文本也当作不知道；太长的截到列长 128
        return location.Length == 0 ? null : location.Length <= 128 ? location : location[..128];
    }

    /// <summary>
    /// 截到列长以内
    /// </summary>
    /// <param name="value">文本</param>
    /// <returns>最多前 512 个字符</returns>
    private static string? Clip(string? value) => value is null || value.Length <= MaxLength ? value : value[..MaxLength];
}
