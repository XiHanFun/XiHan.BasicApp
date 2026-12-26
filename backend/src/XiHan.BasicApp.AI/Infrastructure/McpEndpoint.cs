// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.AI.Domain.Entities;

namespace XiHan.BasicApp.AI.Infrastructure;

/// <summary>
/// 连一个外部 MCP 服务要用到的配置
/// </summary>
/// <remarks>
/// 密钥已经解开，只在内存里用；不写成 record，免得打印出来时带上密钥
/// </remarks>
/// <param name="server">外部 MCP 服务</param>
/// <param name="secret">解开的密钥，不需要密钥时为空</param>
public sealed class McpEndpoint(SysAiMcpServer server, string? secret)
{
    /// <summary>
    /// 服务的编码
    /// </summary>
    public string Code { get; } = server.Code;

    /// <summary>
    /// 地址
    /// </summary>
    public Uri Address { get; } = new(server.Endpoint, UriKind.Absolute);

    /// <summary>
    /// 一次调用的时限，连接也算在内
    /// </summary>
    public TimeSpan Timeout { get; } = TimeSpan.FromSeconds(server.TimeoutSeconds);

    /// <summary>
    /// 密钥放在哪
    /// </summary>
    public McpAuthentication Authentication { get; } = server.Authentication;

    /// <summary>
    /// 请求头或地址参数的名字
    /// </summary>
    public string? ParameterName { get; } = server.ParameterName;

    /// <summary>
    /// 解开的密钥
    /// </summary>
    public string? Secret { get; } = secret;

    /// <summary>
    /// 抹掉文字里的密钥
    /// </summary>
    /// <remarks>
    /// 对方的报错或返回内容可能带着收到的密钥，交给模型、写进日志或显示出来之前都过一遍
    /// </remarks>
    /// <param name="text">文字</param>
    /// <returns>密钥换成 <c>***</c> 的文字</returns>
    public string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (string.IsNullOrEmpty(Secret))
        {
            return text;
        }

        // 放在地址参数里的会转义过，两种写法都抹掉
        return text.Replace(Secret, "***", StringComparison.Ordinal).Replace(Uri.EscapeDataString(Secret), "***", StringComparison.Ordinal);
    }
}
