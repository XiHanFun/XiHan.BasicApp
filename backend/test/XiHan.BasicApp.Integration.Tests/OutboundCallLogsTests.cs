// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime.Http;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证出站调用日志
/// </summary>
/// <remarks>
/// 具名 HttpClient 挂上出站调用日志处理器即记：地址的查询串与 JSON、表单正文里的敏感字段打码，正文只留摘要；
/// 调用里发起的归到这次调用的一侧、用户与 trace-id，后台发起的落平台一侧；连不上也记，状态码为空、带异常；业务键取自 Activity 的 baggage
/// </remarks>
public sealed class OutboundCallLogsTests : IDisposable
{
    private const string Client = "outbound-test";
    private const string Host = "partner.example.test";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// 假的第三方：回 JSON（带令牌），对 /down 抛连接失败
    /// </summary>
    private sealed class FakePartner : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/down")
            {
                throw new HttpRequestException("No connection could be made.");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"tok-123","expires_in":3600}""", Encoding.UTF8, "application/json"),
            });
        }
    }

    [Fact]
    public async Task OutboundCalls_AreLoggedWithMaskedSecrets_AndTheCallerOfTheInvocation()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: static builder =>
            builder.Services.AddHttpClient(Client).ConfigurePrimaryHttpMessageHandler(static () => new FakePartner()).AddOutboundCallLog());
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var token = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        // 调用里发起：带业务键；查询串的 key 与正文的 password、client_secret 打码
        string? traceId = null;
        (await server.InvokeAsync(async ctx =>
        {
            traceId = ctx.TraceId;
            using var activity = new Activity("outbound-test").Start();
            activity.SetBaggage(OutboundCalls.BusinessKeyBaggage, "order-42");
            using var body = new StringContent("""{"user":"ann","password":"p@ss","nested":{"client_secret":"s3cret"}}""", Encoding.UTF8, "application/json");
            using var response = await ctx.Services.GetRequiredService<IHttpClientFactory>().CreateClient(Client).PostAsync($"https://{Host}/oauth/token?key=abc&page=2", body, ctx.CancellationToken);
            return Result.Success();
        }, token)).ThrowIfFailure();

        // 调用之外（后台）发起，连不上
        await Assert.ThrowsAsync<HttpRequestException>(() => server.Services.GetRequiredService<IHttpClientFactory>().CreateClient(Client).GetAsync($"https://{Host}/down", CancellationToken.None));

        await server.Services.GetRequiredService<AuditLogWriter>().FlushAsync(CancellationToken.None);
        var (listed, page) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/outbound-call-logs:list", """{"page":{"index":1,"size":100},"sorts":[{"field":"occurredAt"}]}""", token));
        Assert.True(listed.StatusCode == HttpStatusCode.OK, page.ToString());
        var rows = page.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);

        var posted = Assert.Single(rows, static r => r.GetProperty("method").GetString() == "POST");
        Assert.Equal((Client, Host, 200, true), (posted.GetProperty("client").GetString(), posted.GetProperty("host").GetString(), posted.GetProperty("statusCode").GetInt32(), posted.GetProperty("succeeded").GetBoolean()));
        Assert.Equal($"https://{Host}/oauth/token?key=***&page=2", posted.GetProperty("url").GetString());
        Assert.Equal(("order-42", traceId, "superadmin"), (posted.GetProperty("businessKey").GetString(), posted.GetProperty("traceId").GetString(), posted.GetProperty("userName").GetString()));
        var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/outbound-call-logs/{posted.GetProperty("id").GetString()}", token: token));
        var request = detail.GetProperty("requestBody").GetString()!;
        Assert.Contains("\"user\":\"ann\"", request, StringComparison.Ordinal);
        Assert.DoesNotContain("p@ss", request, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", request, StringComparison.Ordinal);
        var response = detail.GetProperty("responseBody").GetString()!;
        Assert.DoesNotContain("tok-123", response, StringComparison.Ordinal);
        Assert.Contains("\"expires_in\":3600", response, StringComparison.Ordinal);

        // 连不上：没有状态码，记下异常；不在调用里，没有用户
        var failed = Assert.Single(rows, static r => r.GetProperty("method").GetString() == "GET");
        Assert.Equal(JsonValueKind.Null, failed.GetProperty("statusCode").ValueKind);
        Assert.False(failed.GetProperty("succeeded").GetBoolean());
        Assert.Contains("HttpRequestException", failed.GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, failed.GetProperty("userName").ValueKind);

        // 按业务键筛
        var (_, byKey) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/outbound-call-logs:list", """{"page":{"index":1,"size":100},"filters":[{"field":"businessKey","operator":"eq","value":"order-42"}]}""", token));
        Assert.Equal(1, byKey.GetProperty("total").GetInt32());
    }
}
