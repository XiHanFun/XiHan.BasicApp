// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.Framework.Auditing.Database.Trail;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 限流配置
/// </summary>
/// <remarks>
/// 管理员给开放接口凭证单独设额度，没设的取系统参数的缺省额度，超出即 429 带 Retry-After；凭证管理只看当前一侧的凭证；
/// 访问策略的限流动作带额度、按 IP 等分区计数，超出即 429，命中记为拦截
/// </remarks>
public sealed class RateLimitConfigurationTests : IDisposable
{
    private const string ClientIpHeader = "X-Test-Client-Ip";
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<BasicAppTestServer> StartAsync(TestDatabase database)
    {
        var server = await BasicAppTestServer.StartAsync(database.ConnectionString, configureApp: app => app.Use(async (http, next) =>
        {
            if (http.Request.Headers.TryGetValue(ClientIpHeader, out var ip))
            {
                http.Connection.RemoteIpAddress = IPAddress.Parse(ip.ToString());
            }

            await next();
        }));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        return server;
    }

    private static string? Code(JsonElement body) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty("code", out var code) ? code.GetString() : null;

    private static Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? json, string token)
        => OpenApiSigningTests.SendAsync(server, method, path, json, token);

    [Fact]
    public async Task CredentialQuota_SetByAdmin_Throttles_ThenDefaultsAndUnlimited()
    {
        var server = await StartAsync(_database);
        await using var running = server;
        var token = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var credential = await OpenApiSigningTests.CreateAsync(server, token);

        // 管理员看得到这个凭证：取缺省额度，没有密钥
        var (_, listed) = await SendAsync(server, HttpMethod.Post, "/api/api-credentials:list", """{"page":{"index":1,"size":20}}""", token);
        var row = Assert.Single(listed.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetString() == credential.Id);
        Assert.Equal(("Default", credential.AppKey), (row.GetProperty("rateLimitMode").GetString(), row.GetProperty("appKey").GetString()));
        Assert.False(row.TryGetProperty("secret", out _));

        // 单独设两次每分钟：第三次 429，带 Retry-After，与框架的限流同码
        var (set, setBody) = await SendAsync(server, HttpMethod.Post, "/api/api-credentials:set-rate-limit", $$"""{"ids":["{{credential.Id}}"],"mode":"Custom","permits":2,"periodSeconds":60}""", token);
        Assert.True(set == HttpStatusCode.OK, setBody.ToString());
        Assert.Equal(credential.Id, Assert.Single(setBody.GetProperty("succeeded").EnumerateArray()).GetString());
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", credential))).Response.StatusCode);
        }

        var (throttled, throttledBody) = await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", credential));
        Assert.Equal((HttpStatusCode.TooManyRequests, "KERNEL_UNAVAILABLE_002"), (throttled.StatusCode, Code(throttledBody)));
        Assert.NotNull(throttled.Headers.RetryAfter);

        // 次数与周期没给全、或不是单独设却给了，都是校验错误
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, "/api/api-credentials:set-rate-limit", $$"""{"ids":["{{credential.Id}}"],"mode":"Custom","permits":2}""", token)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, "/api/api-credentials:set-rate-limit", $$"""{"ids":["{{credential.Id}}"],"mode":"Unlimited","permits":2,"periodSeconds":60}""", token)).Status);

        // 不限：立即放行
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/api-credentials:set-rate-limit", $$"""{"ids":["{{credential.Id}}"],"mode":"Unlimited"}""", token)).Status);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", credential))).Response.StatusCode);

        // 缺省额度来自系统参数：写错的值保存即拒绝；设成每小时一次后，取缺省的凭证第一次放行、第二次 429
        var (wrong, _) = await SettingsTestHost.SetBuiltInConfigAsync(server, token, ApiCredentialRateLimitSettings.ConfigKey, """{"permits":-1,"periodSeconds":60}""");
        Assert.Equal(HttpStatusCode.BadRequest, wrong);
        var (configured, configuredBody) = await SettingsTestHost.SetBuiltInConfigAsync(server, token, ApiCredentialRateLimitSettings.ConfigKey, """{"permits":1,"periodSeconds":3600}""");
        Assert.True(configured == HttpStatusCode.OK, configuredBody.ToString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/api-credentials:set-rate-limit", $$"""{"ids":["{{credential.Id}}"],"mode":"Default"}""", token)).Status);
        var other = await OpenApiSigningTests.CreateAsync(server, token, "other");
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", other))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", other))).Response.StatusCode);

        // 管理员停用：签名调用即拒；不存在的凭证逐项不存在
        var missing = Guid.NewGuid();
        var (disabled, disabledBody) = await SendAsync(server, HttpMethod.Post, "/api/api-credentials:set-status", $$"""{"ids":["{{other.Id}}","{{missing}}"],"isEnabled":false}""", token);
        Assert.Equal(HttpStatusCode.OK, disabled);
        Assert.Equal(other.Id, Assert.Single(disabledBody.GetProperty("succeeded").EnumerateArray()).GetString());
        Assert.Equal("IDENTITY_NOTFOUND_003", Assert.Single(disabledBody.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        Assert.Equal("OPENPLATFORM_DENIED_003", Code((await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", other))).Body));
    }

    [Fact]
    public async Task AccessPolicyRateLimit_NeedsAQuota_CountsPerAddress_AndRecordsTheBlockedHit()
    {
        var server = await StartAsync(_database);
        await using var running = server;
        var admin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/policies", JsonSerializer.Serialize(new
        {
            code = "ping-limit",
            name = "ping-limit",
            conditions = new[] { new { attributeName = "resource.operation", @operator = "Equals", value = "open.ping" } },
        }), admin);
        Assert.True(created == HttpStatusCode.Created, createdBody.ToString());
        var id = createdBody.GetProperty("id").GetString()!;

        // 限流动作必须带额度，别的动作不能带
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, $"/api/policies/{id}:set-action", """{"action":"RateLimit"}""", admin)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, $"/api/policies/{id}:set-action", """{"action":"LogOnly","rateLimit":{"permits":1,"periodSeconds":60,"partitionBy":"Address"}}""", admin)).Status);
        var (switched, switchedBody) = await SendAsync(server, HttpMethod.Post, $"/api/policies/{id}:set-action", """{"action":"RateLimit","rateLimit":{"permits":1,"periodSeconds":3600,"partitionBy":"Address"}}""", admin);
        Assert.True(switched == HttpStatusCode.OK, switchedBody.ToString());
        Assert.Equal((1, "Address"), (switchedBody.GetProperty("rateLimit").GetProperty("permits").GetInt32(), switchedBody.GetProperty("rateLimit").GetProperty("partitionBy").GetString()));

        // 每个来源地址一小时一次：同一地址第二次 429，换个地址照常
        var credential = await OpenApiSigningTests.CreateAsync(server, admin);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", credential, ip: "10.1.1.1"))).Response.StatusCode);
        var (limited, limitedBody) = await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", credential, ip: "10.1.1.1"));
        Assert.Equal((HttpStatusCode.TooManyRequests, "KERNEL_UNAVAILABLE_002"), (limited.StatusCode, Code(limitedBody)));
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(OpenApiSigningTests.Signed(HttpMethod.Get, "/api/open:ping", credential, ip: "10.1.1.2"))).Response.StatusCode);

        // 命中都记下，被挡住的那一次记为拦截、动作是限流
        await server.Services.GetRequiredService<DatabaseAuditTrail>().FlushAsync(CancellationToken.None);
        await server.Services.GetRequiredService<AuditLogWriter>().FlushAsync(CancellationToken.None);
        var (_, hits) = await SendAsync(server, HttpMethod.Post, "/api/condition-hits:list", """{"page":{"index":1,"size":50},"filters":[{"field":"source","operator":"eq","value":"AccessPolicy"},{"field":"policyCode","operator":"eq","value":"ping-limit"}]}""", admin);
        var items = hits.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(3, items.Count);
        Assert.All(items, static h => Assert.Equal("RateLimit", h.GetProperty("action").GetString()));
        Assert.Single(items, static h => h.GetProperty("isBlocked").GetBoolean());
    }
}
