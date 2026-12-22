// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证实时 Hub 与在线用户
/// </summary>
/// <remarks>
/// Hub 只认本系统签发、会话仍有效的访问令牌；在线列表按会话列出并标出实时在线与当前会话；
/// 强制下线在提交后推 <c>ForceLogout</c> 给被下线的会话并断开它的连接，不能下线自己当前的会话；写用户设置推 <c>UserSettingChanged</c> 给同一用户的其他端
/// </remarks>
public sealed class RealtimeTests : IDisposable
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static HubConnection Connect(BasicAppTestServer server, string token, HttpMessageHandler? handler = null) => new HubConnectionBuilder()
        .WithUrl("http://localhost/hubs/notification", options =>
        {
            options.HttpMessageHandlerFactory = _ => handler ?? server.Server.CreateHandler();
            options.Transports = HttpTransportType.LongPolling;
            options.AccessTokenProvider = () => Task.FromResult<string?>(token);
        })
        .Build();

    private static TaskCompletionSource<JsonElement> Expect(HubConnection connection, string method)
    {
        var received = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>(method, payload => received.TrySetResult(payload));
        return received;
    }

    private static TaskCompletionSource Closed(HubConnection connection)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };
        return closed;
    }

    /// <summary>
    /// 等这些会话在在线列表里都显示在线再推送
    /// </summary>
    private static async Task WaitOnlineAsync(BasicAppTestServer server, string token, int count)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var (_, summary) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/sessions:list", """{"page":{"index":1,"size":20}}""", token));
            if (summary.GetProperty("items").EnumerateArray().Count(static row => row.GetProperty("isRealtimeOnline").GetBoolean()) >= count)
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Hub connections did not come online.");
    }

    [Fact]
    public async Task Hub_PushesAfterCommit_AndOnlineSessionsCanBeRevoked()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var second = await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123");
        var secondToken = second.GetProperty("accessToken").GetString()!;
        var secondSession = second.GetProperty("sessionId").GetString()!;

        // 没带令牌：协商即被 ASP.NET Core 拒绝
        using (var anonymous = new HttpClient(server.Server.CreateHandler()) { BaseAddress = new Uri("http://localhost") })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(new Uri("/hubs/notification/negotiate?negotiateVersion=1", UriKind.Relative), null)).StatusCode);
        }

        await using var first = Connect(server, platform);
        await using var other = Connect(server, secondToken);
        var settingChanged = Expect(other, "UserSettingChanged");
        var forced = Expect(other, "ForceLogout");
        var otherClosed = Closed(other);
        await first.StartAsync();
        await other.StartAsync();
        await WaitOnlineAsync(server, platform, 2);

        // 写用户设置：同一用户的其他端收到新值与发起端的客户端标识
        var (saved, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, "/api/user-settings", """{"scene":"Preference","key":"global","value":"{\"theme\":\"dark\"}","clientId":"tab-a","origin":"40,60"}""", platform));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var changed = await settingChanged.Task.WaitAsync(_wait);
        Assert.Equal(("Preference", "global", "{\"theme\":\"dark\"}", "tab-a", "40,60"), (changed.GetProperty("scene").GetString(), changed.GetProperty("settingKey").GetString(), changed.GetProperty("settingValue").GetString(), changed.GetProperty("sourceClientId").GetString(), changed.GetProperty("origin").GetString()));

        // 在线列表：两条平台会话都实时在线，调用方自己的会话标为当前；租户一侧看不到平台的会话
        var (listed, list) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/sessions:list", """{"page":{"index":1,"size":20}}""", platform));
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        var rows = list.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.True(row.GetProperty("isRealtimeOnline").GetBoolean()));
        Assert.All(rows, row => Assert.Equal("superadmin", row.GetProperty("userName").GetString()));
        var current = Assert.Single(rows, row => row.GetProperty("isCurrent").GetBoolean());
        Assert.NotEqual(secondSession, current.GetProperty("id").GetString());
        var (_, summary) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/sessions:summary", token: platform));
        Assert.Equal((2, 1, 1), (summary.GetProperty("activeSessions").GetInt32(), summary.GetProperty("activeUsers").GetInt32(), summary.GetProperty("realtimeOnlineUsers").GetInt32()));
        var tenantRows = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/sessions:list", """{"page":{"index":1,"size":20}}""", tenant))).Body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal("admin", Assert.Single(tenantRows).GetProperty("userName").GetString());

        // 不能下线自己当前的会话；下线另一条：它收到 ForceLogout（带原因与目标会话）后被断开，令牌随即失效
        var (_, self) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/sessions:revoke", JsonSerializer.Serialize(new { ids = new[] { current.GetProperty("id").GetString() } }), platform));
        Assert.Equal("IDENTITY_CONFLICT_005", self.GetProperty("failed")[0].GetProperty("code").GetString());
        var (_, revoked) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/sessions:revoke", JsonSerializer.Serialize(new { ids = new[] { secondSession, Guid.NewGuid().ToString() }, reason = "maintenance" }), platform));
        Assert.Equal(secondSession, Assert.Single(revoked.GetProperty("succeeded").EnumerateArray()).GetString());
        Assert.Equal("IDENTITY_NOTFOUND_002", Assert.Single(revoked.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        var logout = await forced.Task.WaitAsync(_wait);
        Assert.Equal("maintenance", logout.GetProperty("reason").GetString());
        Assert.Equal(secondSession, Assert.Single(logout.GetProperty("targetSessionIds").EnumerateArray()).GetString());
        await otherClosed.Task.WaitAsync(_wait);
        Assert.Equal("IDENTITY_DENIED_001", (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: secondToken))).Body.GetProperty("code").GetString());
        Assert.Equal(HubConnectionState.Connected, first.State);

        // 已吊销的会话再连 Hub：令牌本身还没过期，认证时的会话门禁也拒绝（协商即 401，连接建立不起来）
        await using var stale = Connect(server, secondToken);
        var refused = await Assert.ThrowsAsync<HttpRequestException>(() => stale.StartAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        var (_, after) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/sessions:summary", token: platform));
        Assert.Equal((1, 1), (after.GetProperty("activeSessions").GetInt32(), after.GetProperty("realtimeOnlineUsers").GetInt32()));
    }

    [Fact]
    public async Task RevokedSession_CollectsTheForcedLogoutOnItsNextPoll_AndIsThenClosed()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var login = await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123");
        var token = login.GetProperty("accessToken").GetString()!;
        var session = login.GetProperty("sessionId").GetString()!;
        using var polls = new PollGate(server.Server.CreateHandler());
        await using var hub = Connect(server, token, polls);
        var settingChanged = Expect(hub, "UserSettingChanged");
        var forced = Expect(hub, "ForceLogout");
        var closed = Closed(hub);
        await hub.StartAsync();
        await WaitOnlineAsync(server, platform, 1);

        // 推一条把在等的那次轮询用掉，下一次扣住：吊销正好落在两次轮询之间
        polls.Hold();
        var (saved, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, "/api/user-settings", """{"scene":"Preference","key":"global","value":"{}","clientId":"tab-a","origin":"1,1"}""", platform));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        await settingChanged.Task.WaitAsync(_wait);
        var (revoked, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/sessions:revoke", JsonSerializer.Serialize(new { ids = new[] { session }, reason = "maintenance" }), platform));
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);

        // 放行后的这次轮询带着已吊销的令牌，照样取得到通知
        polls.Release();
        Assert.Equal("maintenance", (await forced.Task.WaitAsync(_wait)).GetProperty("reason").GetString());

        // 放行的只有这条连接的轮询：往连接里发消息、拿别的标识来轮询、新建连接都拒绝
        var poll = polls.LastPoll!;
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(HttpMethod.Post, poll));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(HttpMethod.Get, new Uri("http://localhost/hubs/notification?id=" + Guid.NewGuid().ToString("N"))));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(HttpMethod.Post, new Uri("http://localhost/hubs/notification/negotiate?negotiateVersion=1")));

        // 宽限过后断开，原来的标识也不能再轮询
        await closed.Task.WaitAsync(_wait);
        for (var attempt = 0; await StatusAsync(HttpMethod.Get, poll) != HttpStatusCode.Unauthorized; attempt++)
        {
            Assert.True(attempt < 100, "The closed connection could still be polled.");
            await Task.Delay(50);
        }

        async Task<HttpStatusCode> StatusAsync(HttpMethod method, Uri uri)
        {
            using var client = new HttpClient(server.Server.CreateHandler());
            using var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request);
            return response.StatusCode;
        }
    }

    /// <summary>
    /// 能把长轮询的下一次轮询扣住的处理器
    /// </summary>
    /// <param name="inner">真正发请求的处理器</param>
    private sealed class PollGate(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private volatile TaskCompletionSource? _held;
        private volatile Uri? _lastPoll;

        /// <summary>
        /// 最近一次轮询的地址，带着连接标识
        /// </summary>
        public Uri? LastPoll => _lastPoll;

        /// <summary>
        /// 扣住之后发出的轮询，已经在等的那次不受影响
        /// </summary>
        public void Hold() => _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// 放行扣住的轮询
        /// </summary>
        public void Release() => _held?.TrySetResult();

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // 轮询是 GET，协商与发消息是 POST
            if (request.Method == HttpMethod.Get)
            {
                _lastPoll = request.RequestUri;
                if (_held is { } held)
                {
                    await held.Task.WaitAsync(cancellationToken);
                }
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }
}
