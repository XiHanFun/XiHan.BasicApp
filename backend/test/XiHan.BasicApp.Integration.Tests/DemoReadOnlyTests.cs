// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Middleware;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;
using XiHan.Framework.Kernel.Operations;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证只读演示环境（<c>BasicApp:Demo:ReadOnly</c>）
/// </summary>
/// <remarks>
/// 外部进来的写入操作与上传端点一律 403，读取与会话操作照常，种子不受影响
/// </remarks>
public sealed class DemoReadOnlyTests : IDisposable
{
    private static readonly KeyValuePair<string, string?>[] _readOnlyDemo =
    [
        new("BasicApp:Seed:EnableDemoData", "true"),
        new("BasicApp:Demo:ReadOnly", "true"),
    ];

    /// <summary>
    /// 写入类普通端点（宿主的审计过滤器标为写入的那些）
    /// </summary>
    private static readonly string[] _writeEndpoints = ["chat-messages.upload", "files.upload", "import-tasks.upload", "profile.upload-avatar", "site.upload-asset", "workflow-forms.upload"];

    /// <summary>
    /// 不经这道拦截也写不了数据的非 GET 端点
    /// </summary>
    /// <remarks>
    /// MCP 里的每个工具调用都按操作再走一遍管道；CloudEvents 入站只授给平台服务账号；对象存储上传要写入操作签出的地址
    /// </remarks>
    private static readonly string[] _guardedElsewhere = ["xihan.protocols.mcp", "xihan.protocols.cloudevents", "xihan.objectstorage.blob.upload"];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Writes_AreRejected_WhileReadsAndSessionsKeepWorking()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: _readOnlyDemo);
        // 种子不经协议适配器，照常写入
        await server.RunSeedersAsync();

        var (site, siteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/site:resolve"));
        Assert.Equal(HttpStatusCode.OK, site.StatusCode);
        Assert.True(siteBody.GetProperty("demoReadOnly").GetBoolean());

        var login = await AuthFlowTests.LoginAsync(server, DemoRoster.AdminUserName, DemoRoster.Password, DemoRoster.TenantId);
        var admin = login.GetProperty("accessToken").GetString()!;

        // 读取照常
        var (list, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/positions:list", "{}", admin));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var positions = listBody.GetProperty("total").GetInt32();
        Assert.True(positions > 0);

        // 写入一律拒绝，数据没有变
        await AssertRejectedAsync(server, BasicAppTestServer.Request(HttpMethod.Post, "/api/positions", """{"code":"demo-probe","name":"probe"}""", admin));
        await AssertRejectedAsync(server, BasicAppTestServer.Request(HttpMethod.Put, "/api/user-settings", """{"scene":"Preference","key":"global","value":"{\"theme\":\"dark\"}","clientId":"tests"}""", admin));
        await AssertRejectedAsync(server, BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:register", """{"userName":"visitor","password":"Visitor@123456"}"""));
        var (_, afterBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/positions:list", "{}", admin));
        Assert.Equal(positions, afterBody.GetProperty("total").GetInt32());

        // 会话操作照常：锁屏与解锁、刷新、模仿登录（只被要求二次验证，不被演示拦截）、切换租户、退出
        var (locked, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:lock", """{"password":"open-sesame"}""", admin));
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        var (unlocked, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:unlock", """{"password":"open-sesame"}""", admin));
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        var (refreshed, refreshedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:refresh", $$"""{"refreshToken":"{{login.GetProperty("refreshToken").GetString()}}"}"""));
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        admin = refreshedBody.GetProperty("accessToken").GetString()!;
        var (_, managers) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", """{"keyword":"manager"}""", admin));
        var manager = managers.GetProperty("items").EnumerateArray().Single(static u => u.GetProperty("userName").GetString() == "manager").GetProperty("id").GetString();
        var (impersonated, impersonatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/impersonation:start", $$"""{"targetUserId":"{{manager}}"}""", admin));
        Assert.True(HttpStatusCode.OK == impersonated.StatusCode, impersonatedBody.ToString());

        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (switched, switchedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:switch-tenant", $$"""{"tenantId":"{{DemoRoster.TenantId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        Assert.Equal(DemoRoster.TenantId, switchedBody.GetProperty("tenantId").GetString());
        var (logout, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:logout", "{}", admin));
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
    }

    [Fact]
    public async Task EveryWriteEndpoint_IsRejected()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: _readOnlyDemo);
        await server.RunSeedersAsync();
        var admin = (await AuthFlowTests.LoginAsync(server, DemoRoster.AdminUserName, DemoRoster.Password, DemoRoster.TenantId)).GetProperty("accessToken").GetString()!;

        // 操作之外的非 GET 端点：要么是写入类端点（逐个拒绝），要么另有防线；新加的端点先在这里归类
        var plain = server.Services.GetServices<EndpointDataSource>()
            .SelectMany(static source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(static e => e.Metadata.GetMetadata<HttpMethodMetadata>() is { } methods && methods.HttpMethods.Any(static m => m is not ("GET" or "HEAD" or "OPTIONS")))
            .Where(static e => e.Metadata.GetMetadata<OperationDescriptor>() is null && e.Metadata.GetMetadata<PipelineBypassMetadata>() is null)
            .Where(static e => !e.Metadata.Any(static m => m.GetType().Namespace?.StartsWith("Grpc.", StringComparison.Ordinal) == true))
            .Select(static e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? e.RoutePattern.RawText!)
            .Where(static name => !_guardedElsewhere.Contains(name))
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(_writeEndpoints, plain);

        foreach (var path in (string[])["/api/chat-messages/attachments", "/api/files/upload", "/api/import-tasks/upload", "/api/profile/avatar", "/api/site/assets/logo", "/api/workflow-forms/attachments"])
        {
            var request = BasicAppTestServer.Request(HttpMethod.Post, path, token: admin);
            var form = new MultipartFormDataContent();
            var bytes = new ByteArrayContent("demo"u8.ToArray());
            bytes.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            form.Add(bytes, "file", "demo.txt");
            request.Content = form;
            await AssertRejectedAsync(server, request);
        }
    }

    [Fact]
    public async Task SessionOperations_AreRealWriteOperations()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: _readOnlyDemo);
        var registry = server.Services.GetRequiredService<OperationRegistry>();

        // 放行清单只列存在的写入操作：只读操作本来就放行，写错的 ID 会悄悄失效
        foreach (var id in DemoReadOnlyMiddleware.SessionOperations)
        {
            Assert.True(registry.Find(id).TryGetValue(out var operation), id);
            Assert.False(operation.Contract.IsReadOnly, id);
        }
    }

    [Fact]
    public async Task WithoutReadOnly_WritesGoThrough()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        var (_, siteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/site:resolve"));
        Assert.False(siteBody.GetProperty("demoReadOnly").GetBoolean());
        var admin = (await AuthFlowTests.LoginAsync(server, DemoRoster.AdminUserName, DemoRoster.Password, DemoRoster.TenantId)).GetProperty("accessToken").GetString()!;
        var (created, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/positions", """{"code":"demo-probe","name":"probe"}""", admin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    private static async Task AssertRejectedAsync(BasicAppTestServer server, HttpRequestMessage request)
    {
        var path = request.RequestUri?.ToString();
        var (response, body) = await server.SendAsync(request);
        Assert.True(HttpStatusCode.Forbidden == response.StatusCode, $"{path}: {(int)response.StatusCode} {body}");
        Assert.Equal(RuntimeErrors.DemoReadOnly, body.GetProperty("code").GetString());
    }
}
