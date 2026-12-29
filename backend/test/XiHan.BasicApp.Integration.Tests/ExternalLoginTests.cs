// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure.External;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Caching.InMemory;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证第三方登录与账号绑定（假的 GitHub）
/// </summary>
/// <remarks>
/// 登录页列出配置的提供商；发起即带 state 跳去授权页并种 Cookie；回调 state 与 Cookie 都对上才换身份、发一次性票据（用户拒绝、Cookie 不对都带错误回前端）；
/// 没绑定的不能登录（不自动建号）；绑定要本人先领意图才能发起、票据只能由本人确认，票据分登录与绑定、只能用一次；绑定按注册地分开；绑定后能登录、资料随登录刷新，别处登录着的设备收到提醒；解绑后又不能登录；
/// 意图、state 与票据各只算一次，两个请求同时带着来也只有一个通过
/// </remarks>
public sealed class ExternalLoginTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeGitHub _github = new();

    public void Dispose() => _database.Dispose();

    private Task<(BasicAppTestServer Server, string Platform, string Tenant)> StartAsync(Action<IServiceCollection>? services = null)
        => SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            services?.Invoke(builder.Services);
            builder.Configuration["BasicApp:Auth:OAuth:Providers:0:Name"] = "github";
            builder.Configuration["BasicApp:Auth:OAuth:Providers:0:DisplayName"] = "GitHub";
            builder.Configuration["BasicApp:Auth:OAuth:Providers:0:ClientId"] = "gh-client";
            builder.Configuration["BasicApp:Auth:OAuth:Providers:0:ClientSecret"] = "gh-secret";
            builder.Configuration["BasicApp:Auth:OAuth:Providers:1:Name"] = "placeholder";
            builder.Configuration["BasicApp:Auth:OAuth:Providers:1:Provider"] = "gitee";
            // 排在产品代码的登记之后才生效：Identity 也给这个客户端配了连接处理器
            builder.Services.PostConfigure<HttpClientFactoryOptions>(ExternalLoginFlow.HttpClientName, options => options.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = _github));
        });

    /// <summary>
    /// 走一遍发起与回调，返回前端回调页拿到的查询参数
    /// </summary>
    private static async Task<Dictionary<string, string>> RoundTripAsync(BasicAppTestServer server, string query, bool keepCookie = true, string code = "c-1")
    {
        var (challenge, _) = await server.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/oauth/github/challenge" + query));
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        var authorize = challenge.Headers.Location!;
        Assert.Equal("https://github.com/login/oauth/authorize", authorize.GetLeftPart(UriPartial.Path));
        var parameters = QueryHelpers.ParseQuery(authorize.Query);
        Assert.Equal(("gh-client", "http://localhost/api/oauth/github/callback"), (parameters["client_id"].ToString(), parameters["redirect_uri"].ToString()));
        var cookie = challenge.Headers.GetValues("Set-Cookie").Single(static c => c.StartsWith(ExternalLoginFlow.CookieName + "=", StringComparison.Ordinal)).Split(';')[0];
        Assert.Contains("httponly", challenge.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);

        var callback = new HttpRequestMessage(HttpMethod.Get, $"/api/oauth/github/callback?code={code}&state={Uri.EscapeDataString(parameters["state"].ToString())}");
        if (keepCookie)
        {
            callback.Headers.Add("Cookie", cookie);
        }

        var (back, _) = await server.SendAsync(callback);
        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        var target = back.Headers.Location!.OriginalString;
        Assert.StartsWith("/#/auth/oauth-callback?", target, StringComparison.Ordinal);
        return QueryHelpers.ParseQuery(target[target.IndexOf('?', StringComparison.Ordinal)..]).ToDictionary(static p => p.Key, static p => p.Value.ToString());
    }

    /// <summary>
    /// 领一个绑定意图，返回发起地址的查询串
    /// </summary>
    private static async Task<string> BindQueryAsync(BasicAppTestServer server, string token)
    {
        var (status, body) = await PostAsync(server, "/api/profile:begin-external-bind", new { provider = "github" }, token);
        Assert.Equal(HttpStatusCode.OK, status);
        var url = body.GetProperty("url").GetString()!;
        Assert.StartsWith("/api/oauth/github/challenge?mode=bind&intent=", url, StringComparison.Ordinal);
        return url[url.IndexOf('?', StringComparison.Ordinal)..];
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(BasicAppTestServer server, string path, object body, string? token = null)
    {
        var (response, payload) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, JsonSerializer.Serialize(body), token));
        return (response.StatusCode, payload);
    }

    [Fact]
    public async Task MicrosoftAndGitLab_AuthorizeWithPkce_AtTheConfiguredAudienceAndInstance()
    {
        var (server, _, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection(
        [
            new("BasicApp:Auth:OAuth:Providers:0:Name", "microsoftaccount"),
            new("BasicApp:Auth:OAuth:Providers:0:ClientId", "ms-client"),
            new("BasicApp:Auth:OAuth:Providers:0:Audience", "Organizations"),
            new("BasicApp:Auth:OAuth:Providers:1:Name", "corp-git"),
            new("BasicApp:Auth:OAuth:Providers:1:Provider", "gitlab"),
            new("BasicApp:Auth:OAuth:Providers:1:ClientId", "gl-client"),
            new("BasicApp:Auth:OAuth:Providers:1:BaseUrl", "https://git.example.com/"),
        ]));
        await using var running = server;
        foreach (var (name, endpoint, scope) in new[]
        {
            ("microsoftaccount", "https://login.microsoftonline.com/organizations/oauth2/v2.0/authorize", "openid profile email"),
            ("corp-git", "https://git.example.com/oauth/authorize", "read_user"),
        })
        {
            var (challenge, _) = await server.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/oauth/{name}/challenge"));
            Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
            var authorize = challenge.Headers.Location!;
            Assert.Equal(endpoint, authorize.GetLeftPart(UriPartial.Path));
            var parameters = QueryHelpers.ParseQuery(authorize.Query);
            Assert.Equal((scope, "S256"), (parameters["scope"].ToString(), parameters["code_challenge_method"].ToString()));
            Assert.False(string.IsNullOrEmpty(parameters["code_challenge"].ToString()));
        }

        // 微软只认三种范围（具体组织的目录属企业单点登录），GitLab 实例要绝对的 http(s) 地址：写错即装配失败
        static IConfiguration Provider(string type, string key, string value) => new ConfigurationBuilder().AddInMemoryCollection(
        [
            new("BasicApp:Auth:OAuth:Providers:0:Name", type),
            new("BasicApp:Auth:OAuth:Providers:0:ClientId", "client"),
            new($"BasicApp:Auth:OAuth:Providers:0:{key}", value),
        ]).Build();
        Assert.Throws<ArgumentException>(() => ExternalLoginOptions.FromConfiguration(Provider("microsoft", "Audience", "contoso.onmicrosoft.com")));
        Assert.Throws<ArgumentException>(() => ExternalLoginOptions.FromConfiguration(Provider("gitlab", "BaseUrl", "git.example.com")));
        Assert.Equal("common", Assert.Single(ExternalLoginOptions.FromConfiguration(Provider("microsoft", "DisplayName", "Microsoft")).Providers).Audience);
    }

    [Fact]
    public async Task ThirdPartyLogin_OnlyForBoundAccounts_AndBindingIsStartedAndConfirmedByTheSameUser()
    {
        var (server, platform, tenant) = await StartAsync();
        await using var running = server;

        // 登录页只列配置里启用且填了 ClientId 的（没填 ClientId 的 placeholder 不列）
        var (_, config) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:login-config"));
        Assert.Equal([("github", "github")], config.GetProperty("oAuthProviders").EnumerateArray().Select(static p => (p.GetProperty("name").GetString()!, p.GetProperty("type").GetString()!)));

        // 没绑定：拒绝（不自动建号）；票据只能用一次
        var login = await RoundTripAsync(server, "?mode=login&tenant=contoso");
        Assert.Equal(("login", "github"), (login["mode"], login["provider"]));
        var (unbound, unboundBody) = await PostAsync(server, "/api/auth:external-login", new { ticket = login["ticket"] });
        Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_015"), (unbound, unboundBody.GetProperty("code").GetString()));
        Assert.Equal("IDENTITY_VALIDATION_015", (await PostAsync(server, "/api/auth:external-login", new { ticket = login["ticket"] })).Body.GetProperty("code").GetString());

        // 回调要 state 与发起时的 Cookie 都对上；用户在第三方拒绝也带错误回前端
        Assert.Equal("invalid_state", (await RoundTripAsync(server, "?mode=login&tenant=contoso", keepCookie: false))["error"]);
        var (unknown, _) = await server.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/oauth/nobody/challenge"));
        Assert.Contains("error=invalid_provider", unknown.Headers.Location!.OriginalString, StringComparison.Ordinal);
        _github.FailToken = true;
        Assert.Equal("external_auth_failed", (await RoundTripAsync(server, "?mode=login&tenant=contoso"))["error"]);
        _github.FailToken = false;

        // 绑定：没有本人领的意图不能发起，意图只用一次；不认识的提供方即不存在
        var (unsigned, _) = await server.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/oauth/github/challenge?mode=bind"));
        Assert.Contains("error=invalid_state", unsigned.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal("IDENTITY_NOTFOUND_005", (await PostAsync(server, "/api/profile:begin-external-bind", new { provider = "nobody" }, tenant)).Body.GetProperty("code").GetString());
        var bindQuery = await BindQueryAsync(server, tenant);
        var bind = await RoundTripAsync(server, bindQuery);
        var (reused, _) = await server.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/oauth/github/challenge" + bindQuery));
        Assert.Contains("error=invalid_state", reused.Headers.Location!.OriginalString, StringComparison.Ordinal);

        // 确认要发起的本人：别人完成的回调票据（攻击者把自己的第三方账号塞给受害者）绑不上；登录用的票据也不能拿来绑定
        Assert.Equal("IDENTITY_VALIDATION_015", (await PostAsync(server, "/api/profile:link-external", new { ticket = (await RoundTripAsync(server, await BindQueryAsync(server, tenant)))["ticket"] }, platform)).Body.GetProperty("code").GetString());
        Assert.Equal("IDENTITY_VALIDATION_015", (await PostAsync(server, "/api/profile:link-external", new { ticket = (await RoundTripAsync(server, "?mode=login&tenant=contoso"))["ticket"] }, tenant)).Body.GetProperty("code").GetString());
        var (linked, linkedBody) = await PostAsync(server, "/api/profile:link-external", new { ticket = bind["ticket"] }, tenant);
        Assert.Equal((HttpStatusCode.OK, "github", "octo"), (linked, linkedBody.GetProperty("provider").GetString(), linkedBody.GetProperty("displayName").GetString()));
        var (_, inbox) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/inbox:list", "{}", tenant, "en-US"));
        Assert.Contains(inbox.GetProperty("items").EnumerateArray(), static n => n.GetProperty("title").GetString() == "A third-party account was linked");

        // 绑定后能登录（资料随登录刷新）；拿到的令牌是本系统的会话
        _github.Login = "octo-renamed";
        var (signedIn, tokens) = await PostAsync(server, "/api/auth:external-login", new { ticket = (await RoundTripAsync(server, "?mode=login&tenant=contoso"))["ticket"] });
        Assert.Equal(HttpStatusCode.OK, signedIn);
        var access = tokens.GetProperty("token").GetProperty("accessToken").GetString()!;
        var (me, meBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: access));
        Assert.Equal((HttpStatusCode.OK, "admin"), (me.StatusCode, meBody.GetProperty("user").GetProperty("userName").GetString()));
        var (_, listed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/profile:external-logins", token: tenant));
        var item = Assert.Single(listed.GetProperty("items").EnumerateArray());
        Assert.Equal(("octo-renamed", JsonValueKind.String), (item.GetProperty("displayName").GetString(), item.GetProperty("lastLoginAt").ValueKind));

        // 绑定按注册地分开：平台账号可以绑同一个第三方账号，平台登录（不选租户）进的是平台账号
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(server, "/api/profile:link-external", new { ticket = (await RoundTripAsync(server, await BindQueryAsync(server, platform)))["ticket"] }, platform)).Status);
        var (_, platformTokens) = await PostAsync(server, "/api/auth:external-login", new { ticket = (await RoundTripAsync(server, "?mode=login"))["ticket"] });
        var (_, platformMe) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: platformTokens.GetProperty("token").GetProperty("accessToken").GetString()));
        Assert.Equal("superadmin", platformMe.GetProperty("user").GetProperty("userName").GetString());

        // 解绑后又不能登录；没绑过的解绑即不存在
        Assert.Empty((await PostAsync(server, "/api/profile:unlink-external", new { provider = "github" }, tenant)).Body.GetProperty("items").EnumerateArray());
        Assert.Equal("IDENTITY_NOTFOUND_004", (await PostAsync(server, "/api/profile:unlink-external", new { provider = "github" }, tenant)).Body.GetProperty("code").GetString());
        Assert.Equal("IDENTITY_DENIED_015", (await PostAsync(server, "/api/auth:external-login", new { ticket = (await RoundTripAsync(server, "?mode=login&tenant=contoso"))["ticket"] })).Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task TenantLogin_TellsTheSignedInDevices_AndRefreshesTheBinding_WithOrWithoutTheSecondStep()
    {
        var (server, _, tenant) = await StartAsync();
        await using var running = server;
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(server, "/api/profile:link-external", new { ticket = (await RoundTripAsync(server, await BindQueryAsync(server, tenant)))["ticket"] }, tenant)).Status);

        async Task<JsonElement> LoginAsync(string displayName)
        {
            _github.Login = displayName;
            var (status, body) = await PostAsync(server, "/api/auth:external-login", new { ticket = (await RoundTripAsync(server, "?mode=login&tenant=contoso"))["ticket"] });
            Assert.True(status == HttpStatusCode.OK, body.ToString());
            return body;
        }

        async Task<string?> BoundNameAsync()
        {
            var (_, listed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/profile:external-logins", token: tenant));
            return Assert.Single(listed.GetProperty("items").EnumerateArray()).GetProperty("displayName").GetString();
        }

        // 登录是匿名调用，提醒另起一次租户一侧的调用投递；赶在本次调用写库之前发，才不会等自己的写锁而丢掉
        var notices = await SecurityNoticeTests.SignInNoticesAsync(server, tenant);
        Assert.Equal(JsonValueKind.Object, (await LoginAsync("octo-direct")).GetProperty("token").ValueKind);
        Assert.Equal(notices + 1, await SecurityNoticeTests.SignInNoticesAsync(server, tenant));
        Assert.Equal("octo-direct", await BoundNameAsync());

        // 开了双因素：只发票据、不提醒，第三方给的资料照样刷新
        var (_, setup) = await PostAsync(server, "/api/profile:setup-totp", new { }, tenant);
        var secret = setup.GetProperty("sharedKey").GetString()!.Replace(" ", string.Empty, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(server, "/api/profile:enable-two-factor", new { method = "Totp", code = Totp.CodeAt(secret, Totp.StepOf(DateTimeOffset.UtcNow)) }, tenant)).Status);
        var challenged = await LoginAsync("octo-challenged");
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Object), (challenged.GetProperty("token").ValueKind, challenged.GetProperty("twoFactor").ValueKind));
        Assert.Equal(notices + 1, await SecurityNoticeTests.SignInNoticesAsync(server, tenant));
        Assert.Equal("octo-challenged", await BoundNameAsync());
    }

    [Fact]
    public async Task IntentStateAndTicket_AreConsumedOnce_WhenTwoRequestsArriveTogether()
    {
        RacingCache? racing = null;
        var (server, _, tenant) = await StartAsync(services => services.AddSingleton<ISharedCache>(provider => racing = new RacingCache(provider.GetRequiredService<InMemoryObjectCache>())));
        await using var running = server;

        // 两个请求都读到了值，再一起往下走
        async Task<T[]> TogetherAsync<T>(string prefix, Func<Task<T>> send)
        {
            racing!.Race(prefix);
            return await Task.WhenAll(send(), send());
        }

        // 绑定意图：只有一个能去授权页
        var bindQuery = await BindQueryAsync(server, tenant);
        var challenges = await TogetherAsync("identity:external:intent:", async () => (await server.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/oauth/github/challenge" + bindQuery))).Response.Headers.Location!.OriginalString);
        Assert.Single(challenges, static target => target.StartsWith("https://github.com/login/oauth/authorize", StringComparison.Ordinal));
        Assert.Single(challenges, static target => target.Contains("error=invalid_state", StringComparison.Ordinal));

        // 回调的 state：只有一个换得到票据
        var (challenge, _) = await server.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/oauth/github/challenge?mode=login&tenant=contoso"));
        var state = QueryHelpers.ParseQuery(challenge.Headers.Location!.Query)["state"].ToString();
        var cookie = challenge.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        var callbacks = await TogetherAsync("identity:external:state:", async () =>
        {
            var callback = new HttpRequestMessage(HttpMethod.Get, $"/api/oauth/github/callback?code=c-1&state={Uri.EscapeDataString(state)}");
            callback.Headers.Add("Cookie", cookie);
            var target = (await server.SendAsync(callback)).Response.Headers.Location!.OriginalString;
            return QueryHelpers.ParseQuery(target[target.IndexOf('?', StringComparison.Ordinal)..]);
        });
        Assert.Single(callbacks, static query => query.TryGetValue("error", out var error) && error == "invalid_state");
        var ticket = Assert.Single(callbacks, static query => query.ContainsKey("ticket"))["ticket"].ToString();

        // 票据：只有一个走到「没有绑定」，另一个按用过处理
        var logins = await TogetherAsync("identity:external:ticket:", async () => (await PostAsync(server, "/api/auth:external-login", new { ticket })).Body.GetProperty("code").GetString()!);
        Assert.Equal(["IDENTITY_DENIED_015", "IDENTITY_VALIDATION_015"], logins.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// 让两个请求同时读到同一个键的缓存
    /// </summary>
    /// <remarks>
    /// 选中的键读出来之后先等着，两个都读到了才一起放行；其余照常
    /// </remarks>
    private sealed class RacingCache(InMemoryObjectCache inner) : ISharedCache
    {
        private string? _prefix;
        private int _readers;
        private TaskCompletionSource _met = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ICacheStore Store => inner.Store;

        public void Race(string prefix)
        {
            _readers = 0;
            _met = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _prefix = prefix;
        }

        public async ValueTask<Maybe<T>> GetAsync<T>(CacheKey key, CancellationToken cancellationToken)
        {
            var value = await inner.GetAsync<T>(key, cancellationToken);
            if (_prefix is { } prefix && key.Value.Contains(prefix, StringComparison.Ordinal))
            {
                if (Interlocked.Increment(ref _readers) == 2)
                {
                    _prefix = null;
                    _met.SetResult();
                }

                await _met.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }

            return value;
        }

        public ValueTask<IReadOnlyList<Maybe<T>>> GetManyAsync<T>(IReadOnlyList<CacheKey> keys, CancellationToken cancellationToken) => inner.GetManyAsync<T>(keys, cancellationToken);

        public ValueTask SetAsync<T>(CacheKey key, T value, CacheEntryOptions options, CancellationToken cancellationToken)
            where T : notnull
            => inner.SetAsync(key, value, options, cancellationToken);

        public ValueTask SetManyAsync<T>(IReadOnlyList<KeyValuePair<CacheKey, T>> entries, CacheEntryOptions options, CancellationToken cancellationToken)
            where T : notnull
            => inner.SetManyAsync(entries, options, cancellationToken);

        public ValueTask<bool> RemoveAsync(CacheKey key, CancellationToken cancellationToken) => inner.RemoveAsync(key, cancellationToken);

        public ValueTask<IReadOnlyList<bool>> RemoveManyAsync(IReadOnlyList<CacheKey> keys, CancellationToken cancellationToken) => inner.RemoveManyAsync(keys, cancellationToken);

        public ValueTask<T> GetOrCreateAsync<T>(CacheKey key, Func<CancellationToken, ValueTask<T>> factory, CacheEntryOptions options, CancellationToken cancellationToken)
            where T : notnull
            => inner.GetOrCreateAsync(key, factory, options, cancellationToken);
    }

    /// <summary>
    /// 假的 GitHub：换码与取用户
    /// </summary>
    private sealed class FakeGitHub : HttpMessageHandler
    {
        public bool FailToken { get; set; }

        public string Login { get; set; } = "octo";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.GetLeftPart(UriPartial.Path);
            if (url == "https://github.com/login/oauth/access_token")
            {
                var form = await request.Content!.ReadAsStringAsync(cancellationToken);
                Assert.Contains("client_secret=gh-secret", form, StringComparison.Ordinal);
                return Json(FailToken ? """{"error":"bad_verification_code"}""" : """{"access_token":"gh-token","token_type":"bearer"}""");
            }

            if (url == "https://api.github.com/user")
            {
                Assert.Equal("gh-token", request.Headers.Authorization?.Parameter);
                Assert.NotEmpty(request.Headers.UserAgent);
                return Json($$"""{"id":4242,"login":"{{Login}}","email":"octo@example.com","avatar_url":"https://avatars.example.com/4242"}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
