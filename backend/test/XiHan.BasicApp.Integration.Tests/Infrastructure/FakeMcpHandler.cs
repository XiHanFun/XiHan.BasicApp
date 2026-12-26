// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using XiHan.BasicApp.AI.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 仿真外部 MCP 服务
/// </summary>
/// <remarks>
/// 只会 <c>initialize</c> 握手的服务：握手、列工具与调用工具都回 JSON，记录收到的请求；换掉具名客户端的主处理器接入宿主，不触网
/// </remarks>
public sealed class FakeMcpHandler : HttpMessageHandler
{
    /// <summary>
    /// 仿真服务的地址
    /// </summary>
    public const string Endpoint = "https://fake-mcp.test/mcp";

    private readonly Lock _gate = new();
    private readonly List<Received> _requests = [];

    /// <summary>
    /// 收到的一个请求
    /// </summary>
    /// <param name="Method">HTTP 方法</param>
    /// <param name="Address">地址</param>
    /// <param name="Headers">请求头</param>
    /// <param name="Rpc">JSON-RPC 的方法名；没有正文为空</param>
    /// <param name="Params">JSON-RPC 的参数</param>
    public sealed record Received(string Method, Uri Address, IReadOnlyDictionary<string, string> Headers, string? Rpc, JsonNode? Params);

    /// <summary>
    /// 提供的工具
    /// </summary>
    public List<JsonObject> Tools { get; } = [];

    /// <summary>
    /// 怎样应答工具调用：参数是工具名与参数，返回 JSON-RPC 的 <c>result</c>
    /// </summary>
    public Func<string, JsonNode?, CancellationToken, Task<JsonObject>> Call { get; set; } = static (name, _, _) => Task.FromResult(Text($"called {name}"));

    /// <summary>
    /// 为真时一律以 500 应答，正文带上收到的密钥
    /// </summary>
    public bool Failing { get; set; }

    /// <summary>
    /// 收到的请求
    /// </summary>
    public IReadOnlyList<Received> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>
    /// 一个工具的声明
    /// </summary>
    /// <param name="name">工具名</param>
    /// <param name="description">说明</param>
    /// <param name="readOnly">是否声明只读；空即不声明</param>
    /// <returns>声明</returns>
    public static JsonObject Tool(string name, string description, bool? readOnly = null)
    {
        var tool = new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject { ["city"] = new JsonObject { ["type"] = "string" } } },
        };
        if (readOnly is { } hint)
        {
            tool["annotations"] = new JsonObject { ["readOnlyHint"] = hint };
        }

        return tool;
    }

    /// <summary>
    /// 只有一段文字的返回
    /// </summary>
    /// <param name="text">文字</param>
    /// <param name="isError">对方是否说工具没执行成</param>
    /// <returns>JSON-RPC 的 <c>result</c></returns>
    public static JsonObject Text(string text, bool isError = false)
        => new() { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = isError };

    /// <summary>
    /// 把这个仿真服务接进宿主
    /// </summary>
    /// <param name="builder">宿主构建器</param>
    public void Attach(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        // 排在产品代码的登记之后才生效，只换主处理器：出站日志与写入密钥的处理器照旧
        builder.Services.PostConfigure<HttpClientFactoryOptions>(McpConnector.HttpClientName, options => options.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = this));
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        var rpc = body?["method"]?.GetValue<string>();
        var headers = request.Headers.ToDictionary(static h => h.Key, static h => string.Join(',', h.Value), StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            _requests.Add(new Received(request.Method.Method, request.RequestUri!, headers, rpc, body?["params"]?.DeepClone()));
        }

        if (Failing)
        {
            return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent($"boom {headers.GetValueOrDefault("Authorization")} {request.RequestUri!.Query}") };
        }

        // 结束会话与通知都不带结果
        if (rpc is null || body!["id"] is not { } id)
        {
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        }

        switch (rpc)
        {
            case "initialize":
                var opened = Json(id, "result", new JsonObject
                {
                    ["protocolVersion"] = "2025-06-18",
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "Fake weather", ["version"] = "3.2.1" },
                });
                opened.Headers.Add("Mcp-Session-Id", "session-1");
                return opened;
            case "tools/list":
                return Json(id, "result", new JsonObject { ["tools"] = new JsonArray([.. Tools.Select(static t => t.DeepClone())]) });
            case "tools/call":
                var result = await Call(body["params"]!["name"]!.GetValue<string>(), body["params"]!["arguments"], cancellationToken).ConfigureAwait(false);
                // 带 code 的当成协议级的拒绝
                return Json(id, result.ContainsKey("code") ? "error" : "result", result);
            default:
                return Json(id, "error", new JsonObject { ["code"] = -32601, ["message"] = "Method not found" });
        }
    }

    /// <summary>
    /// JSON-RPC 应答
    /// </summary>
    private static HttpResponseMessage Json(JsonNode id, string kind, JsonObject payload)
        => new(HttpStatusCode.OK) { Content = new StringContent(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), [kind] = payload }.ToJsonString(), Encoding.UTF8, "application/json") };
}
