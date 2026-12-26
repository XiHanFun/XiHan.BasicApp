// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.AI.Infrastructure;

/// <summary>
/// 一次回复里用到的外部工具
/// </summary>
/// <remarks>
/// 模型真的调用了工具才去连对方，同一个服务在这次回复里只连一次，回复结束就断开：不同的人不共用对方的会话，改了配置下一次回复就生效
/// </remarks>
/// <param name="tools">可以交给模型的外部工具</param>
/// <param name="servers">这些工具所属的服务</param>
public sealed class McpToolSession(IReadOnlyList<AITool> tools, IReadOnlyList<McpServerSession> servers) : IAsyncDisposable
{
    /// <summary>
    /// 没有外部工具
    /// </summary>
    public static McpToolSession Empty { get; } = new([], []);

    /// <summary>
    /// 可以交给模型的外部工具
    /// </summary>
    public IReadOnlyList<AITool> Tools { get; } = tools;

    /// <summary>
    /// 断开这次回复里连上的服务
    /// </summary>
    /// <returns>全部断开</returns>
    public async ValueTask DisposeAsync()
        => await Task.WhenAll(servers.Select(static server => server.DisposeAsync().AsTask())).ConfigureAwait(false);
}

/// <summary>
/// 一次回复里对一个外部服务的调用
/// </summary>
/// <remarks>
/// 对方连不上、超时或报错都作为 <c>{"error","message"}</c> 交给模型，由它说明情况，回复本身不失败；连不上的这次回复里不再重试
/// 每次调用不超过服务的时限，首次调用连带连接一起算
/// </remarks>
/// <param name="endpoint">连接配置</param>
/// <param name="connector">连接器</param>
/// <param name="context">提问人的调用上下文</param>
/// <param name="logger">日志</param>
public sealed partial class McpServerSession(McpEndpoint endpoint, McpConnector connector, InvocationContext context, ILogger<McpServerSession> logger) : IAsyncDisposable
{
    /// <summary>
    /// 交给模型的内容最多多少个字符
    /// </summary>
    public const int MaxResultLength = 32 * 1024;

    /// <summary>
    /// 同一时刻只由一个调用去连
    /// </summary>
    private readonly SemaphoreSlim _connecting = new(1, 1);

    /// <summary>
    /// 连上之后的连接
    /// </summary>
    private McpConnection? _connection;

    /// <summary>
    /// 这次回复里已经连失败过
    /// </summary>
    private bool _unreachable;

    /// <summary>
    /// 调用一个工具
    /// </summary>
    /// <param name="tool">放行的工具</param>
    /// <param name="arguments">模型给的参数</param>
    /// <param name="cancellationToken">取消令牌：提问人停止回复，或提供商超时</param>
    /// <returns>交给模型的内容：成功是文字，失败是带原因的 JSON 对象</returns>
    public async ValueTask<object> CallAsync(SysAiMcpTool tool, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(arguments);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(endpoint.Timeout);
        try
        {
            // 前面的调用已经连失败过，不再让提问人多等一遍
            if (await ConnectAsync(deadline.Token).ConfigureAwait(false) is not { } connection)
            {
                return Failure(tool, AIMessages.McpToolCallFailed);
            }

            var result = await connection.Client.CallToolAsync(tool.RemoteName, new Dictionary<string, object?>(arguments, StringComparer.Ordinal), cancellationToken: deadline.Token).ConfigureAwait(false);
            var text = TextOf(result);
            // 对方说工具没执行成，原因照样交给模型，它可能改了参数再试
            return result.IsError == true ? Failure(text) : text;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // 自己的时限到了；提问人停止回复与提供商超时不在这里接，照常往外抛
            LogFailed(logger, tool.Name, "timeout");
            return Failure(tool, AIMessages.McpToolCallTimeout);
        }
        catch (McpProtocolException exception)
        {
            // 对方按协议拒绝了这次调用（如参数不对），原因对模型有用
            var reason = McpConnector.ReasonOf(endpoint, exception);
            LogFailed(logger, tool.Name, reason);
            return Failure(reason);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // 连不上、对方返回了错误页等：细节只进日志，模型只需要知道没调成
            LogFailed(logger, tool.Name, McpConnector.ReasonOf(endpoint, exception));
            return Failure(tool, AIMessages.McpToolCallFailed);
        }
    }

    /// <summary>
    /// 断开
    /// </summary>
    /// <returns>断开完成</returns>
    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }

        _connecting.Dispose();
    }

    /// <summary>
    /// 取这次回复里的连接，还没连就去连
    /// </summary>
    /// <param name="cancellationToken">取消令牌，带着这次调用的时限</param>
    /// <returns>连接；前面已经连失败过为 <see langword="null"/>，这次连不上即抛出</returns>
    private async Task<McpConnection?> ConnectAsync(CancellationToken cancellationToken)
    {
        await _connecting.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_connection is null && !_unreachable)
            {
                // 先当作连不上，连上了再改回来：抛出的路径不用逐个处理
                _unreachable = true;
                _connection = await connector.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
                _unreachable = false;
            }

            return _connection;
        }
        finally
        {
            _connecting.Release();
        }
    }

    /// <summary>
    /// 从返回里取文字
    /// </summary>
    /// <remarks>
    /// 图片、音频等不取；没有文字而有结构化内容时取它的 JSON
    /// </remarks>
    /// <param name="result">对方的返回</param>
    /// <returns>抹掉密钥、过长截断后的文字</returns>
    private string TextOf(CallToolResult result)
    {
        var text = new StringBuilder();
        foreach (var block in result.Content)
        {
            var part = block switch
            {
                TextContentBlock content => content.Text,
                EmbeddedResourceBlock { Resource: TextResourceContents resource } => resource.Text,
                ResourceLinkBlock link => $"{link.Name}: {link.Uri}",
                _ => null,
            };
            if (!string.IsNullOrEmpty(part))
            {
                // 多段之间换行
                text.Append(text.Length > 0 ? "\n" : string.Empty).Append(part);
            }
        }

        if (text.Length == 0 && result.StructuredContent is { } structured)
        {
            text.Append(structured.GetRawText());
        }

        if (text.Length == 0)
        {
            return context.Localize(AIMessages.McpResultEmpty);
        }

        // 先抹掉密钥再截断，截断的地方告诉模型后面还有
        var redacted = endpoint.Redact(text.ToString());
        return redacted.Length <= MaxResultLength ? redacted : redacted[..MaxResultLength] + context.Localize(AIMessages.McpResultTruncated);
    }

    /// <summary>
    /// 带固定文案的失败
    /// </summary>
    /// <param name="tool">工具</param>
    /// <param name="message">文案键，参数有工具名与时限</param>
    /// <returns>交给模型的 JSON 对象</returns>
    private JsonElement Failure(SysAiMcpTool tool, string message)
        => Failure(context.Localize(Error.Unavailable(AIErrors.McpToolFailed, message, MessageArguments.Of(("name", tool.RemoteName), ("seconds", (int)endpoint.Timeout.TotalSeconds)))));

    /// <summary>
    /// 交给模型的失败
    /// </summary>
    /// <remarks>
    /// 形状与自带工具失败时相同
    /// </remarks>
    /// <param name="message">原因</param>
    /// <returns><c>{"error","message"}</c></returns>
    private static JsonElement Failure(string message)
        => JsonElement.Parse(new JsonObject { ["error"] = AIErrors.McpToolFailed, ["message"] = message }.ToJsonString());

    /// <summary>
    /// 记一条调用失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="tool">工具名，前缀即服务编码</param>
    /// <param name="reason">去掉密钥的原因</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Calling the external tool {Tool} failed: {Reason}")]
    private static partial void LogFailed(ILogger logger, string tool, string reason);
}

/// <summary>
/// 交给模型的一个外部工具
/// </summary>
/// <param name="tool">放行的工具：名字、说明与参数都取放行时存下的这一份</param>
/// <param name="server">所属服务在这次回复里的调用</param>
internal sealed class McpToolFunction(SysAiMcpTool tool, McpServerSession server) : AIFunction
{
    /// <inheritdoc />
    public override string Name { get; } = tool.Name;

    /// <inheritdoc />
    public override string Description { get; } = tool.Description ?? string.Empty;

    /// <inheritdoc />
    public override JsonElement JsonSchema { get; } = JsonElement.Parse(tool.InputSchema);

    /// <inheritdoc />
    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        => await server.CallAsync(tool, arguments, cancellationToken).ConfigureAwait(false);
}
