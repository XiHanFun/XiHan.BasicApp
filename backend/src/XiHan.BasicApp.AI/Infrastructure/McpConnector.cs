// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.AI.Infrastructure;

/// <summary>
/// 连接外部 MCP 服务
/// </summary>
/// <remarks>
/// 用官方 SDK 走 Streamable HTTP，协议版本由它与对方协商；不声明任何客户端能力，对方不能反过来调用模型或向用户提问
/// 请求经具名客户端 <see cref="HttpClientName"/>：过出站地址策略、不跟随重定向、记出站日志，密钥只在最里层写进请求
/// </remarks>
/// <param name="handlers">HTTP 处理器工厂</param>
/// <param name="secrets">密钥保护</param>
/// <param name="clock">时钟</param>
public sealed class McpConnector(IHttpMessageHandlerFactory handlers, ISecretProtector secrets, TimeProvider clock)
{
    /// <summary>
    /// HTTP 客户端名，也是出站日志里的客户端
    /// </summary>
    public const string HttpClientName = "ai.mcp";

    /// <summary>
    /// 密钥的加密用途
    /// </summary>
    public const string SecretPurpose = "XiHan.BasicApp.AI.McpServerSecret";

    /// <summary>
    /// 显示与记录的失败原因最多多少个字符
    /// </summary>
    private const int MaxReasonLength = 500;

    /// <summary>
    /// 解开密钥，得出连接要用的配置
    /// </summary>
    /// <param name="server">外部 MCP 服务</param>
    /// <returns>连接配置；密钥解不开即 <c>AI_UNAVAILABLE_105</c></returns>
    public Result<McpEndpoint> EndpointOf(SysAiMcpServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        string? secret = null;
        // 解不开不当成没有密钥：那样会不带密钥就去连
        if (server.Secret is not null && !secrets.TryUnprotect(SecretPurpose, server.Secret, out secret))
        {
            return Error.Unavailable(AIErrors.McpSecretUnreadable, AIMessages.McpSecretUnreadable, MessageArguments.Of(("code", server.Code)));
        }

        return new McpEndpoint(server, secret);
    }

    /// <summary>
    /// 连上一个服务
    /// </summary>
    /// <remarks>
    /// 连不上、对方拒绝或超时都抛出异常
    /// </remarks>
    /// <param name="endpoint">连接配置</param>
    /// <param name="cancellationToken">取消令牌，时限由调用方放在里面</param>
    /// <returns>连接，用完要断开</returns>
    public async Task<McpConnection> ConnectAsync(McpEndpoint endpoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        // 处理器链是工厂共用的，断开时只关自己这一层
        var http = new HttpClient(new McpEndpointHandler(endpoint) { InnerHandler = handlers.CreateHandler(HttpClientName) }, disposeHandler: false) { Timeout = endpoint.Timeout };
        try
        {
            var transport = new HttpClientTransport(
                new HttpClientTransportOptions
                {
                    Endpoint = endpoint.Address,
                    Name = endpoint.Code,
                    TransportMode = HttpTransportMode.StreamableHttp,
                    // 只发请求等结果，不另开一条长连接听对方的通知
                    EnableStandaloneGetStream = false,
                    ConnectionTimeout = endpoint.Timeout,
                },
                http);
            var options = new McpClientOptions
            {
                ClientInfo = new Implementation { Name = AppInfo.Name, Version = AppInfo.Version },
                InitializationTimeout = endpoint.Timeout,
            };
            // SDK 失败时会先向对方结束会话再报错，不等它：到时限就返回
            var client = await McpClient.CreateAsync(transport, options, cancellationToken: cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
            return new McpConnection(client, http);
        }
        catch
        {
            http.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 连上服务并读出它的全部工具
    /// </summary>
    /// <remarks>
    /// 连不上不是失败的调用：原因写在结果里；整个过程共用服务的时限
    /// </remarks>
    /// <param name="server">外部 MCP 服务</param>
    /// <param name="context">调用上下文</param>
    /// <returns>探测结果；密钥解不开即 <c>AI_UNAVAILABLE_105</c></returns>
    public async Task<Result<McpProbe>> ProbeAsync(SysAiMcpServer server, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var resolved = EndpointOf(server);
        if (!resolved.TryGetValue(out var endpoint))
        {
            return resolved.Error!;
        }

        var started = clock.GetTimestamp();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        deadline.CancelAfter(endpoint.Timeout);
        try
        {
            var connection = await ConnectAsync(endpoint, deadline.Token).ConfigureAwait(false);
            await using (connection.ConfigureAwait(false))
            {
                var tools = await connection.Client.ListToolsAsync(cancellationToken: deadline.Token).ConfigureAwait(false);
                // 对方可以不说自己是谁
                var info = connection.Client.ServerInfo;
                return new McpProbe(tools.Select(static tool => tool.ProtocolTool).ToList(), null, Elapsed(started), Texts.Trimmed(info?.Name, 200), Texts.Trimmed(info?.Version, 100));
            }
        }
        catch (Exception exception) when (!context.CancellationToken.IsCancellationRequested)
        {
            // 超时与对方报的错都算不通；只有调用方自己取消才往外抛
            var reason = exception is OperationCanceledException
                ? context.Localize(Error.Unavailable(AIErrors.McpToolFailed, AIMessages.McpServerTimeout, MessageArguments.Of(("seconds", server.TimeoutSeconds))))
                : ReasonOf(endpoint, exception);
            return new McpProbe(null, reason, Elapsed(started), null, null);
        }
    }

    /// <summary>
    /// 能显示、能写进日志的失败原因
    /// </summary>
    /// <param name="endpoint">连接配置</param>
    /// <param name="exception">异常</param>
    /// <returns>去掉密钥、截到固定长度的原因</returns>
    public static string ReasonOf(McpEndpoint endpoint, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(exception);
        // 先抹掉再截断，密钥被截成半截就认不出来了
        return Texts.Clip(endpoint.Redact(exception.Message), MaxReasonLength);
    }

    /// <summary>
    /// 从计时起点到现在的毫秒数
    /// </summary>
    /// <param name="started">计时起点，时钟的时间戳</param>
    /// <returns>毫秒数</returns>
    private long Elapsed(long started) => (long)clock.GetElapsedTime(started).TotalMilliseconds;
}

/// <summary>
/// 探测一个外部 MCP 服务的结果
/// </summary>
/// <param name="Tools">对方提供的工具；不通为空</param>
/// <param name="Reason">不通的原因；通了为空</param>
/// <param name="ElapsedMilliseconds">耗时（毫秒）</param>
/// <param name="ServerName">对方报的名称</param>
/// <param name="ServerVersion">对方报的版本</param>
public sealed record McpProbe(IReadOnlyList<Tool>? Tools, string? Reason, long ElapsedMilliseconds, string? ServerName, string? ServerVersion);
