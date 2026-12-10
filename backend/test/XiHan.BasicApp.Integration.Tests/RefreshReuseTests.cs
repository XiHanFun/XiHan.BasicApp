// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Identity.Operations.Auth;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.Framework.Auditing.Database.Trail;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证刷新令牌的重用检测
/// </summary>
/// <remarks>
/// 作废的旧令牌再来即令牌被复制过：吊销那个会话（手里的新令牌与访问令牌一起失效）、记登录日志并提醒本人；
/// 刚作废的上一枚在宽限期内再来只拒绝，会话照常可用，更早的令牌在宽限期内照样算复制；认不出家族的令牌只拒绝，不碰任何会话
/// </remarks>
public sealed class RefreshReuseTests : IDisposable
{
    private const string Password = "Pass@123456";
    private const string AlertTitle = "Sign-in credential may have been copied";

    private readonly TestDatabase _database = new();
    private readonly FakeEmailTransport _email = new();

    public void Dispose() => _database.Dispose();

    private sealed class FakeEmailTransport : IEmailTransport
    {
        public ConcurrentQueue<EmailEnvelope> Sent { get; } = new();

        public Task<TransportResult> SendAsync(EmailServer server, EmailEnvelope envelope, CancellationToken cancellationToken)
        {
            Sent.Enqueue(envelope);
            return Task.FromResult(TransportResult.Sent(null));
        }
    }

    /// <summary>
    /// 起服务，宽限期 5 秒
    /// </summary>
    /// <remarks>
    /// 令牌校验用真实时间：时钟起在过去、访问令牌放长，拨钟之后签过的令牌仍有效
    /// </remarks>
    private async Task<(BasicAppTestServer Server, string Platform, ManualClock Clock)> StartAsync()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow - TimeSpan.FromHours(2));
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection([
                new("BasicApp:Auth:AccessTokenMinutes", "10080"),
                new("BasicApp:Auth:RefreshReuseGraceSeconds", "5"),
                new("BasicApp:Notification:DispatchInterval", "00:00:00.100"),
            ]);
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddSingleton<IEmailTransport>(_email);
        });
        return (server, platform, clock);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string? token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token, "en-US"));
        return (response.StatusCode, json);
    }

    private static async Task CreateUserAsync(BasicAppTestServer server, string token, string userName, string email)
    {
        var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/users", new { userName, displayName = userName, password = Password, email }, token);
        Assert.True(status == HttpStatusCode.Created, body.ToString());
    }

    private static async Task<JsonElement> SignInAsync(BasicAppTestServer server, string userName)
    {
        var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", new { userName, password = Password }, null);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body.GetProperty("token");
    }

    private static string RefreshTokenOf(JsonElement token) => token.GetProperty("refreshToken").GetString()!;

    private static string AccessTokenOf(JsonElement token) => token.GetProperty("accessToken").GetString()!;

    private static Task<(HttpStatusCode Status, JsonElement Body)> RefreshAsync(BasicAppTestServer server, string refreshToken)
        => SendAsync(server, HttpMethod.Post, "/api/auth:refresh", new { refreshToken }, null);

    /// <summary>
    /// 用手里的刷新令牌换新的一对
    /// </summary>
    private static async Task<JsonElement> RotateAsync(BasicAppTestServer server, JsonElement token)
    {
        var (status, body) = await RefreshAsync(server, RefreshTokenOf(token));
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body;
    }

    private static async Task AssertSessionInvalidAsync(Task<(HttpStatusCode Status, JsonElement Body)> call)
    {
        var (status, body) = await call;
        Assert.True(status != HttpStatusCode.OK, body.ToString());
        Assert.Equal("IDENTITY_DENIED_001", body.GetProperty("code").GetString());
    }

    private static async Task<HttpStatusCode> MeAsync(BasicAppTestServer server, JsonElement token)
        => (await SendAsync(server, HttpMethod.Get, "/api/auth:me", null, AccessTokenOf(token))).Status;

    private static async Task<List<string>> SecurityTitlesAsync(BasicAppTestServer server, JsonElement token)
    {
        var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/inbox:list", new { page = new { index = 1, size = 100 } }, AccessTokenOf(token));
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return [.. body.GetProperty("items").EnumerateArray()
            .Where(static n => n.GetProperty("notificationType").GetString() == "Security")
            .Select(static n => n.GetProperty("title").GetString()!)];
    }

    [Fact]
    public async Task RetiredToken_ReusedAfterTheGrace_RevokesTheSession_LogsIt_AndAlertsTheOwner()
    {
        var (server, platform, clock) = await StartAsync();
        await using var running = server;
        await SendAsync(server, HttpMethod.Post, "/api/email-configs", new { code = "primary", name = "Primary", smtpHost = "smtp.example.com", smtpPort = 465, fromEmail = "noreply@example.com", userName = "noreply", password = "s3cret-pass" }, platform);
        await CreateUserAsync(server, platform, "dora", "dora@example.com");
        var first = await SignInAsync(server, "dora");
        var second = await RotateAsync(server, first);

        // 刚作废的上一枚在宽限期内再来（两处同时刷新、响应丢了重发）：只拒绝，会话照常可用
        await AssertSessionInvalidAsync(RefreshAsync(server, RefreshTokenOf(first)));
        Assert.Equal(HttpStatusCode.OK, await MeAsync(server, second));

        // 过了宽限期再来：令牌被复制过，吊销会话，手里的新令牌与访问令牌一起失效
        clock.Set(clock.GetUtcNow().AddSeconds(6));
        await AssertSessionInvalidAsync(RefreshAsync(server, RefreshTokenOf(first)));
        await AssertSessionInvalidAsync(RefreshAsync(server, RefreshTokenOf(second)));
        await AssertSessionInvalidAsync(SendAsync(server, HttpMethod.Get, "/api/auth:me", null, AccessTokenOf(second)));

        // 本人收到一条高危提醒，另发邮件
        var current = await SignInAsync(server, "dora");
        Assert.Single(await SecurityTitlesAsync(server, current), static t => t == AlertTitle);
        for (var attempt = 0; attempt < 100 && !_email.Sent.Any(static m => m.Subject.EndsWith(AlertTitle, StringComparison.Ordinal)); attempt++)
        {
            await Task.Delay(50);
        }

        Assert.Single(_email.Sent, static m => m.Subject.EndsWith(AlertTitle, StringComparison.Ordinal));

        // 登录日志记下这次重用：刷新失败、说明是重用
        await server.Services.GetRequiredService<DatabaseAuditTrail>().FlushAsync(CancellationToken.None);
        await server.Services.GetRequiredService<AuditLogWriter>().FlushAsync(CancellationToken.None);
        var (listed, logs) = await SendAsync(server, HttpMethod.Post, "/api/login-logs:list", new { page = new { index = 1, size = 200 } }, platform);
        Assert.Equal(HttpStatusCode.OK, listed);
        var reuse = Assert.Single(logs.GetProperty("items").EnumerateArray(), static l => l.GetProperty("detail").GetString() == Refresh.ReusedDetail);
        Assert.Equal(("Refresh", false, "IDENTITY_DENIED_001", "dora"), (reuse.GetProperty("event").GetString(), reuse.GetProperty("succeeded").GetBoolean(), reuse.GetProperty("errorCode").GetString(), reuse.GetProperty("userName").GetString()));
    }

    [Fact]
    public async Task OlderTokens_AreCaughtInsideTheGrace_AndUnknownTokensTouchNoSession()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;
        await CreateUserAsync(server, platform, "dora", "dora@example.com");
        var elsewhere = await SignInAsync(server, "dora");
        var first = await SignInAsync(server, "dora");
        var second = await RotateAsync(server, first);
        var third = await RotateAsync(server, second);

        // 认不出家族的令牌（不是这个形状、家族不存在）只拒绝，哪个会话都不碰
        await AssertSessionInvalidAsync(RefreshAsync(server, "not-a-refresh-token"));
        await AssertSessionInvalidAsync(RefreshAsync(server, "AAAAAAAAAAAAAAAAAAAAAA.BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB"));
        Assert.Equal(HttpStatusCode.OK, await MeAsync(server, third));

        // 两代以前的令牌：不是刚作废的那一枚，宽限期内也算复制，吊销这个会话
        await AssertSessionInvalidAsync(RefreshAsync(server, RefreshTokenOf(first)));
        await AssertSessionInvalidAsync(RefreshAsync(server, RefreshTokenOf(third)));
        Assert.NotEqual(HttpStatusCode.OK, await MeAsync(server, third));

        // 同一账号别的会话不受影响
        Assert.Equal(HttpStatusCode.OK, await MeAsync(server, elsewhere));
        await RotateAsync(server, elsewhere);
    }
}
