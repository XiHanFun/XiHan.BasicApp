// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using XiHan.Framework.Plugins.Protocol.V1;
using Status = XiHan.Framework.Plugins.Protocol.V1.Status;

namespace CrmPlugin;

/// <summary>
/// 回调宿主的客户端
/// </summary>
/// <remarks>
/// 宿主把回调端点写进 <c>XIHAN_PLUGIN_HOST_ADDRESS</c>（<c>network address</c>，以 <c>;</c> 分隔，回环 TCP 总在最后），会话令牌写进 <c>XIHAN_PLUGIN_SESSION</c>；
/// 示例只连回环 TCP，每次回调带令牌。回调以插件身份执行，元数据原样转发收到的（租户只能是这次调用的）
/// </remarks>
internal sealed class HostCallbacks : IDisposable
{
    /// <summary>
    /// 会话令牌的元数据键
    /// </summary>
    private const string SessionMetadataKey = "xihan-plugin-session";

    /// <summary>
    /// 到宿主的通道
    /// </summary>
    /// <remarks>
    /// 没有可连的端点为空
    /// </remarks>
    private readonly GrpcChannel? _channel;

    /// <summary>
    /// 宿主服务的客户端
    /// </summary>
    private readonly XiHan.Framework.Plugins.Protocol.V1.Host.HostClient? _client;

    /// <summary>
    /// 每次回调带的会话令牌
    /// </summary>
    private readonly Metadata _session = [new Metadata.Entry(SessionMetadataKey, Environment.GetEnvironmentVariable("XIHAN_PLUGIN_SESSION") ?? string.Empty)];

    /// <summary>
    /// 按环境变量连宿主
    /// </summary>
    public HostCallbacks()
    {
        // 宿主没给回环 TCP 端点（比如直接运行插件）就不建客户端，等真要回调时再报不可用
        if (TcpAddress(Environment.GetEnvironmentVariable("XIHAN_PLUGIN_HOST_ADDRESS")) is { } address)
        {
            _channel = GrpcChannel.ForAddress("http://" + address);
            _client = new XiHan.Framework.Plugins.Protocol.V1.Host.HostClient(_channel);
        }
    }

    /// <summary>
    /// 经宿主的完整管道调一个宿主操作
    /// </summary>
    /// <param name="operation">操作 ID</param>
    /// <param name="payload">请求</param>
    /// <param name="metadata">收到的调用元数据，原样转发</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task<InvokeResponse> InvokeAsync(string operation, JsonObject payload, InvocationMetadata? metadata, CancellationToken cancellationToken)
    {
        // 没连宿主：以业务失败返回，调用方据此撤销自己已经做的事
        if (_client is null)
        {
            return new InvokeResponse
            {
                Status = new Status
                {
                    Ok = false,
                    Error = new Error { Code = "PLUGINS_UNAVAILABLE_001", MessageKey = "plugins.host.unavailable", Details = new JsonObject { ["reason"] = "no supported callback endpoint" }.ToJsonString() },
                },
            };
        }

        // 元数据原样转发，另带会话令牌
        var request = new InvokeRequest { Operation = operation, Payload = ByteString.CopyFromUtf8(payload.ToJsonString()), Metadata = metadata };
        return await _client.InvokeAsync(request, _session, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => _channel?.Dispose();

    /// <summary>
    /// 端点列表里第一个回环 TCP 的地址
    /// </summary>
    /// <param name="value">环境变量里的端点列表，没设为空</param>
    /// <returns><c>主机:端口</c>；列表里没有 TCP 端点为空</returns>
    private static string? TcpAddress(string? value)
        => value?.Split(';').Select(static entry => entry.Split(' ', 2)).FirstOrDefault(static parts => parts is ["tcp", { Length: > 0 }])?[1];
}
