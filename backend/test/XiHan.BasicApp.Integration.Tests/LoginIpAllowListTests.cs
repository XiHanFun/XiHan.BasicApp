// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证账号的登录 IP 白名单
/// </summary>
/// <remarks>
/// 名单在登录、续签、每次请求与实时连接都按来源地址核对，不在名单里只拒绝这一次、不吊销会话，任何地方都能退出；
/// 改名单立即生效，登录地址不在新名单里的其他会话当场下线；给自己设的要含当前地址；模仿会话看发起人的名单；配置关掉后只存不核对
/// </remarks>
public sealed class LoginIpAllowListTests : IDisposable
{
    private const string ClientIpHeader = "X-Test-Client-Ip";
    private const string Office = "198.51.100.10";
    private const string Home = "203.0.113.7";
    private const string Password = "Dana@123456";
    private static readonly string[] _elsewhere = ["192.0.2.0/24"];
    private static readonly string[] _malformed = ["office"];
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    // 用例按请求头给出来源地址（测试服务器没有远端地址）
    private async Task<BasicAppTestServer> StartAsync(ManualClock? clock = null, bool enabled = true)
    {
        var server = await BasicAppTestServer.StartAsync(
            _database.ConnectionString,
            settings: enabled ? null : [new("BasicApp:Auth:LoginIpAllowListEnabled", "false")],
            configure: clock is null ? null : builder => builder.Services.AddSingleton<TimeProvider>(clock),
            configureApp: app => app.Use(async (http, next) =>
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

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, string ip, HttpMethod method, string path, object? body = null, string? token = null)
    {
        var request = BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token);
        request.Headers.Add(ClientIpHeader, ip);
        var (response, json) = await server.SendAsync(request);
        return (response.StatusCode, json);
    }

    private static async Task<(string Access, string Refresh)> LoginAsync(BasicAppTestServer server, string ip, string userName, string password)
    {
        var (status, body) = await SendAsync(server, ip, HttpMethod.Post, "/api/auth:login", new { userName, password });
        Assert.Equal(HttpStatusCode.OK, status);
        var token = body.GetProperty("token");
        return (token.GetProperty("accessToken").GetString()!, token.GetProperty("refreshToken").GetString()!);
    }

    private static async Task<string> CreateUserAsync(BasicAppTestServer server, string admin, string userName)
    {
        var (status, body) = await SendAsync(server, Office, HttpMethod.Post, "/api/users", new { userName, displayName = userName, password = Password }, admin);
        Assert.Equal(HttpStatusCode.Created, status);
        return body.GetProperty("id").GetString()!;
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> SetMineAsync(BasicAppTestServer server, string ip, string token, params string[] list)
        => SendAsync(server, ip, HttpMethod.Post, "/api/profile:update-login-ip-allow-list", new { ipAllowList = list }, token);

    private static async Task<string?> CodeAsync(BasicAppTestServer server, string ip, string token)
    {
        var (status, body) = await SendAsync(server, ip, HttpMethod.Get, "/api/auth:me", token: token);
        return status == HttpStatusCode.OK ? null : body.GetProperty("code").GetString();
    }

    private static string[] ListOf(JsonElement body, string name = "ipAllowList") => [.. body.GetProperty(name).EnumerateArray().Select(static e => e.GetString()!)];

    [Fact]
    public async Task MyList_GuardsSignInRefreshRequestsAndTheHub_WithoutEndingTheSession()
    {
        var server = await StartAsync();
        await using var running = server;
        var admin = await LoginAsync(server, Office, "superadmin", "SuperAdmin@123");
        await CreateUserAsync(server, admin.Access, "dana");
        var here = await LoginAsync(server, Office, "dana", Password);
        var elsewhere = await LoginAsync(server, Home, "dana", Password);
        var sameOffice = await LoginAsync(server, Office, "dana", Password);

        // 缺省不限，带出当前地址供页面一键加入
        var (_, empty) = await SendAsync(server, Office, HttpMethod.Get, "/api/profile:login-ip-allow-list", token: here.Access);
        Assert.Empty(ListOf(empty));
        Assert.Equal((Office, true), (empty.GetProperty("currentIp").GetString(), empty.GetProperty("enabled").GetBoolean()));

        // 写法不对、不含当前地址都不保存
        Assert.Equal("IDENTITY_VALIDATION_013", (await SetMineAsync(server, Office, here.Access, Office, "10.0.0.0/33")).Body.GetProperty("code").GetString());
        var (excluded, excludedBody) = await SetMineAsync(server, Office, here.Access, "192.0.2.0/24");
        Assert.Equal((HttpStatusCode.BadRequest, "IDENTITY_VALIDATION_034"), (excluded, excludedBody.GetProperty("code").GetString()));
        Assert.Contains(Office, excludedBody.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Null(await CodeAsync(server, Home, elsewhere.Access));

        // 保存即生效：在别处登录的那一台当场下线，同一地址的另一台照常
        var (saved, savedBody) = await SetMineAsync(server, Office, here.Access, "198.51.100.0/24", " ", Office, Office);
        Assert.Equal(HttpStatusCode.OK, saved);
        Assert.Equal(["198.51.100.0/24", Office], ListOf(savedBody));
        Assert.Equal("IDENTITY_DENIED_001", await CodeAsync(server, Office, elsewhere.Access));
        Assert.Null(await CodeAsync(server, Office, sameOffice.Access));

        // 请求、续签、实时连接与登录都按来源地址拒绝，会话还在：回到名单里的地址照常用
        Assert.Equal("IDENTITY_DENIED_030", await CodeAsync(server, Home, here.Access));
        var (refreshDenied, refreshDeniedBody) = await SendAsync(server, Home, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = here.Refresh });
        Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_030"), (refreshDenied, refreshDeniedBody.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(server, Home, HttpMethod.Post, "/hubs/notification/negotiate?negotiateVersion=1", token: here.Access)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, Office, HttpMethod.Post, "/hubs/notification/negotiate?negotiateVersion=1", token: here.Access)).Status);
        var (loginDenied, loginDeniedBody) = await SendAsync(server, Home, HttpMethod.Post, "/api/auth:login", new { userName = "dana", password = Password });
        Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_030"), (loginDenied, loginDeniedBody.GetProperty("code").GetString()));
        Assert.Contains(Home, loginDeniedBody.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Null(await CodeAsync(server, Office, here.Access));
        var (refreshed, refreshedBody) = await SendAsync(server, Office, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = here.Refresh });
        Assert.Equal(HttpStatusCode.OK, refreshed);
        var renewed = refreshedBody.GetProperty("accessToken").GetString()!;

        // 密码不对时照常只说凭据错误，不透露这个账号设了名单
        Assert.Equal("IDENTITY_DENIED_003", (await SendAsync(server, Home, HttpMethod.Post, "/api/auth:login", new { userName = "dana", password = "wrong" })).Body.GetProperty("code").GetString());

        // 清空即不限
        Assert.Empty(ListOf((await SetMineAsync(server, Office, renewed)).Body));
        Assert.Null(await CodeAsync(server, Home, renewed));
    }

    [Fact]
    public async Task ASessionOutsideTheList_CanStillSignOut()
    {
        var server = await StartAsync();
        await using var running = server;
        var admin = await LoginAsync(server, Office, "superadmin", "SuperAdmin@123");
        await CreateUserAsync(server, admin.Access, "dana");
        var dana = await LoginAsync(server, Office, "dana", Password);
        Assert.Equal(HttpStatusCode.OK, (await SetMineAsync(server, Office, dana.Access, Office)).Status);

        // 锁屏中的会话在名单外同样先拒绝地址，解锁也不行，只有退出放行
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, Office, HttpMethod.Post, "/api/auth:lock", new { password = "open-sesame" }, dana.Access)).Status);
        Assert.Equal("IDENTITY_DENIED_002", await CodeAsync(server, Office, dana.Access));
        Assert.Equal("IDENTITY_DENIED_030", await CodeAsync(server, Home, dana.Access));
        Assert.Equal("IDENTITY_DENIED_030", (await SendAsync(server, Home, HttpMethod.Post, "/api/auth:unlock", new { password = "open-sesame" }, dana.Access)).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, Home, HttpMethod.Post, "/api/auth:logout", new { }, dana.Access)).Status);
        Assert.Equal("IDENTITY_DENIED_001", await CodeAsync(server, Office, dana.Access));
    }

    [Fact]
    public async Task Administrators_SetTheListWithTheLoginPolicy()
    {
        var server = await StartAsync();
        await using var running = server;
        var admin = await LoginAsync(server, Office, "superadmin", "SuperAdmin@123");
        var danaId = await CreateUserAsync(server, admin.Access, "dana");
        var dana = await LoginAsync(server, Home, "dana", Password);
        var path = $"/api/users/{danaId}:set-login-policy";

        // 给别人设不要求含操作者的地址；登录地址不在名单里的会话当场下线
        var (set, setBody) = await SendAsync(server, Office, HttpMethod.Post, path, new { allowMultiLogin = true, maxLoginDevices = 0, loginIpAllowList = _elsewhere }, admin.Access);
        Assert.Equal(HttpStatusCode.OK, set);
        Assert.Equal(["192.0.2.0/24"], ListOf(setBody, "loginIpAllowList"));
        Assert.Equal("IDENTITY_DENIED_001", await CodeAsync(server, Home, dana.Access));
        Assert.Equal("IDENTITY_DENIED_030", (await SendAsync(server, Home, HttpMethod.Post, "/api/auth:login", new { userName = "dana", password = Password })).Body.GetProperty("code").GetString());

        // 不带名单即不改它，空数组清掉
        await SendAsync(server, Office, HttpMethod.Post, path, new { allowMultiLogin = false, maxLoginDevices = 0 }, admin.Access);
        var (_, kept) = await SendAsync(server, Office, HttpMethod.Get, $"/api/users/{danaId}:login-policy", token: admin.Access);
        Assert.Equal(["192.0.2.0/24"], ListOf(kept, "loginIpAllowList"));
        Assert.False(kept.GetProperty("allowMultiLogin").GetBoolean());
        await SendAsync(server, Office, HttpMethod.Post, path, new { allowMultiLogin = true, maxLoginDevices = 0, loginIpAllowList = Array.Empty<string>() }, admin.Access);
        await LoginAsync(server, Home, "dana", Password);

        // 写法不对整个不保存，超过 50 条在校验时拒绝
        Assert.Equal("IDENTITY_VALIDATION_013", (await SendAsync(server, Office, HttpMethod.Post, path, new { allowMultiLogin = false, maxLoginDevices = 0, loginIpAllowList = _malformed }, admin.Access)).Body.GetProperty("code").GetString());
        Assert.True((await SendAsync(server, Office, HttpMethod.Get, $"/api/users/{danaId}:login-policy", token: admin.Access)).Body.GetProperty("allowMultiLogin").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, Office, HttpMethod.Post, path, new { allowMultiLogin = true, maxLoginDevices = 0, loginIpAllowList = Enumerable.Range(1, 51).Select(static i => $"192.0.2.{i}") }, admin.Access)).Status);

        // 改到自己头上时同样要含当前地址
        var (_, me) = await SendAsync(server, Office, HttpMethod.Get, "/api/auth:me", token: admin.Access);
        var own = $"/api/users/{me.GetProperty("user").GetProperty("id").GetString()}:set-login-policy";
        Assert.Equal("IDENTITY_VALIDATION_034", (await SendAsync(server, Office, HttpMethod.Post, own, new { allowMultiLogin = true, maxLoginDevices = 0, loginIpAllowList = new[] { Home } }, admin.Access)).Body.GetProperty("code").GetString());
        Assert.Null(await CodeAsync(server, Office, admin.Access));
    }

    [Fact]
    public async Task Impersonation_FollowsTheOperatorsList()
    {
        var server = await StartAsync();
        await using var running = server;
        var admin = await LoginAsync(server, Office, "superadmin", "SuperAdmin@123");
        var danaId = await CreateUserAsync(server, admin.Access, "dana");

        // 被模仿的人只许从别处登录，发起人在自己的地址上照样能模仿
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, Office, HttpMethod.Post, $"/api/users/{danaId}:set-login-policy", new { allowMultiLogin = true, maxLoginDevices = 0, loginIpAllowList = _elsewhere }, admin.Access)).Status);
        var (started, startedBody) = await SendAsync(server, Office, HttpMethod.Post, "/api/impersonation:start", new { targetUserId = danaId }, admin.Access);
        Assert.Equal(HttpStatusCode.OK, started);
        var acting = startedBody.GetProperty("accessToken").GetString()!;
        Assert.Null(await CodeAsync(server, Office, acting));
        Assert.Equal(["192.0.2.0/24"], ListOf((await SendAsync(server, Office, HttpMethod.Get, "/api/profile:login-ip-allow-list", token: acting)).Body));
        Assert.Equal(HttpStatusCode.Forbidden, (await SetMineAsync(server, Office, acting, Office)).Status);

        // 发起人给自己设了名单：他开的模仿会话立即跟着按这份名单核对，续签也一样
        Assert.Equal(HttpStatusCode.OK, (await SetMineAsync(server, Office, admin.Access, Office)).Status);
        Assert.Null(await CodeAsync(server, Office, acting));
        Assert.Equal("IDENTITY_DENIED_030", await CodeAsync(server, Home, acting));
        var refresh = startedBody.GetProperty("refreshToken").GetString()!;
        Assert.Equal("IDENTITY_DENIED_030", (await SendAsync(server, Home, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = refresh })).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, Office, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = refresh })).Status);
    }

    [Fact]
    public async Task ChangingMyList_RequiresARecentLogin()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow.AddSeconds(-400));
        var server = await StartAsync(clock);
        await using var running = server;
        var admin = await LoginAsync(server, Office, "superadmin", "SuperAdmin@123");

        // 登录过了五分钟：看照常，改要先二次验证
        clock.Set(DateTimeOffset.UtcNow);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, Office, HttpMethod.Get, "/api/profile:login-ip-allow-list", token: admin.Access)).Status);
        var (challenged, challengedBody) = await SetMineAsync(server, Office, admin.Access, Office);
        Assert.Equal((HttpStatusCode.Unauthorized, "SECURITY_DENIED_007"), (challenged, challengedBody.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task TurnedOffInConfiguration_TheListIsKeptButNotChecked()
    {
        var server = await StartAsync(enabled: false);
        await using var running = server;
        var admin = await LoginAsync(server, Office, "superadmin", "SuperAdmin@123");
        var elsewhere = await LoginAsync(server, Home, "superadmin", "SuperAdmin@123");

        // 照常能改，只是不拦，也不下线别处的会话；给自己设的仍要含当前地址，免得重新打开时锁在外面
        var (saved, savedBody) = await SetMineAsync(server, Office, admin.Access, Office);
        Assert.Equal(HttpStatusCode.OK, saved);
        Assert.False(savedBody.GetProperty("enabled").GetBoolean());
        Assert.Equal([Office], ListOf(savedBody));
        Assert.Null(await CodeAsync(server, Home, elsewhere.Access));
        await LoginAsync(server, Home, "superadmin", "SuperAdmin@123");
        Assert.Equal("IDENTITY_VALIDATION_034", (await SetMineAsync(server, Office, admin.Access, Home)).Body.GetProperty("code").GetString());
    }
}
