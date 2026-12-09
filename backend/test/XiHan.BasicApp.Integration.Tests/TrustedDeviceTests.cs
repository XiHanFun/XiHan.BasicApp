// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证可信设备、会话最长存活与失败类安全提醒
/// </summary>
/// <remarks>
/// 设备靠 HttpOnly 的设备 Cookie 认：第二步勾了记住，信任期内这台设备登录跳过第二步，但会话没有认证时间、敏感操作照样要二次验证；
/// 本人取消、管理员取消、「不是我」、改密（安全戳变了）、锁定都立即让信任失效；平台把信任天数改小立即生效、改成 0 即关掉；
/// 会话从登录起最长存活 SessionMaxDays，续签不越过它；锁定与第二步连错的提醒随失败的调用之外提交，冷却期内只发一次
/// 令牌校验用真实时间：时钟起在过去、访问令牌放长，拨钟之后签过的令牌在真实时间里仍有效
/// </remarks>
public sealed class TrustedDeviceTests : IDisposable
{
    private const string Password = "Pass@123456";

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
    /// 一次登录的结果
    /// </summary>
    /// <param name="Token">令牌</param>
    /// <param name="Device">这台设备的 Cookie 值</param>
    /// <param name="Challenged">是否走了第二步</param>
    private sealed record SignIn(JsonElement Token, string Device, bool Challenged)
    {
        public string AccessToken => Token.GetProperty("accessToken").GetString()!;
    }

    private async Task<(BasicAppTestServer Server, string Platform, string Tenant, ManualClock Clock)> StartAsync(TimeSpan past, params KeyValuePair<string, string?>[] settings)
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow - past);
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Auth:AccessTokenMinutes", "10080"), new("BasicApp:Notification:DispatchInterval", "00:00:00.100"), .. settings]);
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Services.AddSingleton<IEmailTransport>(_email);
        });
        return (server, platform, tenant, clock);
    }

    private static async Task<(HttpResponseMessage Response, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string? token, string? device = null)
    {
        var request = BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token, "en-US");
        if (device is not null)
        {
            request.Headers.Add("Cookie", $"{DeviceCookie.Name}={device}");
        }

        return await server.SendAsync(request);
    }

    /// <summary>
    /// 响应下发的设备 Cookie（整条与值）
    /// </summary>
    private static (string Header, string Value)? DeviceCookieOf(HttpResponseMessage response)
        => response.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.FirstOrDefault(static c => c.StartsWith(DeviceCookie.Name + "=", StringComparison.Ordinal)) is { } header
                ? (header, header.Split(';')[0][(DeviceCookie.Name.Length + 1)..])
                : null;

    /// <summary>
    /// 往前拨一个周期，取认证器此刻的码（同一周期的码不能用第二次）
    /// </summary>
    private static string NextCode(ManualClock clock, string secret)
    {
        clock.Set(clock.GetUtcNow().AddSeconds(Totp.PeriodSeconds));
        return Totp.CodeAt(secret, Totp.StepOf(clock.GetUtcNow()));
    }

    private static async Task<string> CreateUserAsync(BasicAppTestServer server, string token, string userName, string? email = null)
    {
        var (created, body) = await SendAsync(server, HttpMethod.Post, "/api/users", new { userName, displayName = userName, password = Password, email }, token);
        Assert.True(created.StatusCode == HttpStatusCode.Created, body.ToString());
        return body.GetProperty("id").GetString()!;
    }

    private static async Task<string> EnrollTotpAsync(BasicAppTestServer server, ManualClock clock, string token)
    {
        var (_, setup) = await SendAsync(server, HttpMethod.Post, "/api/profile:setup-totp", new { }, token);
        var secret = setup.GetProperty("sharedKey").GetString()!.Replace(" ", string.Empty, StringComparison.Ordinal);
        var (enabled, body) = await SendAsync(server, HttpMethod.Post, "/api/profile:enable-two-factor", new { method = "Totp", code = NextCode(clock, secret) }, token);
        Assert.True(enabled.StatusCode == HttpStatusCode.OK, body.ToString());
        return secret;
    }

    /// <summary>
    /// 登录，要第二步就用认证器过
    /// </summary>
    private static async Task<SignIn> SignInAsync(BasicAppTestServer server, ManualClock clock, string userName, string? secret, string? device, bool remember = false, string password = Password)
    {
        var (response, body) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", new { userName, password }, null, device);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
        if (body.GetProperty("token").ValueKind != JsonValueKind.Null)
        {
            return new SignIn(body.GetProperty("token"), DeviceCookieOf(response)!.Value.Value, Challenged: false);
        }

        // 要第二步时还没有会话，不发 Cookie；第二步通过才发
        Assert.Null(DeviceCookieOf(response));
        Assert.NotNull(secret);
        var ticket = body.GetProperty("twoFactor").GetProperty("ticket").GetString();
        var (verified, verifiedBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:verify-two-factor", new { ticket, method = "Totp", code = NextCode(clock, secret), rememberDevice = remember }, null, device);
        Assert.True(verified.StatusCode == HttpStatusCode.OK, verifiedBody.ToString());
        return new SignIn(verifiedBody, DeviceCookieOf(verified)!.Value.Value, Challenged: true);
    }

    private static async Task<JsonElement> TrustedDevicesAsync(BasicAppTestServer server, string token, string? device)
    {
        var (response, body) = await SendAsync(server, HttpMethod.Get, "/api/my-trusted-devices", null, token, device);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
        return body;
    }

    private static async Task<List<string>> SecurityTitlesAsync(BasicAppTestServer server, string token)
    {
        var (response, body) = await SendAsync(server, HttpMethod.Post, "/api/inbox:list", new { page = new { index = 1, size = 100 } }, token);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
        return [.. body.GetProperty("items").EnumerateArray()
            .Where(static n => n.GetProperty("notificationType").GetString() == "Security")
            .Select(static n => n.GetProperty("title").GetString()!)];
    }

    [Fact]
    public async Task RememberedDevice_SkipsTheSecondStep_ButSensitiveActionsStillStepUp_AndTheTrustPeriodBinds()
    {
        var (server, platform, _, clock) = await StartAsync(TimeSpan.FromDays(3));
        await using var running = server;
        await CreateUserAsync(server, platform, "dora");

        // 第一次登录即登记设备：HttpOnly、SameSite=Strict、只发给 /api/，HTTP 下不带 Secure；值是 32 字节的随机数
        var (login, _) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", new { userName = "dora", password = Password }, null);
        var cookie = DeviceCookieOf(login)!.Value;
        Assert.Equal(43, cookie.Value.Length);
        var attributes = cookie.Header.ToLowerInvariant();
        Assert.Contains("httponly", attributes, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", attributes, StringComparison.Ordinal);
        Assert.Contains("path=/api/", attributes, StringComparison.Ordinal);
        Assert.DoesNotContain("secure", attributes.Replace("samesite", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        var phone = cookie.Value;
        var first = await SignInAsync(server, clock, "dora", null, phone);
        Assert.Equal(phone, first.Device);
        var secret = await EnrollTotpAsync(server, clock, first.AccessToken);

        // 开了双因素：挑战告诉前端能记住多少天；不勾记住，下次照样要第二步
        var (_, challenge) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", new { userName = "dora", password = Password }, null, phone);
        Assert.Equal(30, challenge.GetProperty("twoFactor").GetProperty("rememberDeviceDays").GetInt32());
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone)).Challenged);
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone, remember: true)).Challenged);

        // 记住之后这台设备跳过第二步，别的设备（没有或认不出的 Cookie）照样要
        var trusted = await SignInAsync(server, clock, "dora", secret, phone);
        Assert.False(trusted.Challenged);
        Assert.True((await SignInAsync(server, clock, "dora", secret, null)).Challenged);
        Assert.True((await SignInAsync(server, clock, "dora", secret, "not-a-device-cookie")).Challenged);

        // 跳过第二步的会话没有认证时间：敏感操作要二次验证，验证过才放行
        var (stale, staleBody) = await SendAsync(server, HttpMethod.Post, "/api/my-api-credentials", new { name = "ci" }, trusted.AccessToken);
        Assert.Equal((HttpStatusCode.Unauthorized, "SECURITY_DENIED_007"), (stale.StatusCode, staleBody.GetProperty("code").GetString()));
        var (stepped, steppedBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Totp", code = NextCode(clock, secret) }, trusted.AccessToken);
        Assert.True(stepped.StatusCode == HttpStatusCode.OK, steppedBody.ToString());
        var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/my-api-credentials", new { name = "ci" }, steppedBody.GetProperty("accessToken").GetString());
        Assert.True(created.StatusCode == HttpStatusCode.Created, createdBody.ToString());

        // 可信设备列表只有这一台，带着它的 Cookie 看是「当前设备」
        var devices = await TrustedDevicesAsync(server, trusted.AccessToken, phone);
        Assert.Equal(30, devices.GetProperty("rememberDeviceDays").GetInt32());
        var item = Assert.Single(devices.GetProperty("items").EnumerateArray());
        Assert.True(item.GetProperty("isCurrent").GetBoolean());
        Assert.False(Assert.Single((await TrustedDevicesAsync(server, trusted.AccessToken, null)).GetProperty("items").EnumerateArray()).GetProperty("isCurrent").GetBoolean());

        // 平台把信任天数改小立即生效：信任满 1 天的这台又要第二步
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TwoFactorPolicy.ConfigKey, """{"requiredForAll":false,"rememberDeviceDays":1}""")).Status);
        Assert.False((await SignInAsync(server, clock, "dora", secret, phone)).Challenged);
        clock.Set(clock.GetUtcNow().AddDays(1).AddMinutes(1));
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone, remember: true)).Challenged);
        Assert.False((await SignInAsync(server, clock, "dora", secret, phone)).Challenged);

        // 改成 0 即关掉：挑战说 0 天，记住也不算，已信任的也不认
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TwoFactorPolicy.ConfigKey, """{"requiredForAll":false,"rememberDeviceDays":0}""")).Status);
        var (_, off) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", new { userName = "dora", password = Password }, null, phone);
        Assert.Equal(0, off.GetProperty("twoFactor").GetProperty("rememberDeviceDays").GetInt32());
        var again = await SignInAsync(server, clock, "dora", secret, phone, remember: true);
        Assert.True(again.Challenged);
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone)).Challenged);
        Assert.Empty((await TrustedDevicesAsync(server, again.AccessToken, phone)).GetProperty("items").EnumerateArray());
        Assert.Equal("SETTINGS_VALIDATION_011", (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TwoFactorPolicy.ConfigKey, """{"rememberDeviceDays":366}""")).Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Trust_EndsAtOnce_WhenTheUserTheAdminOrNotMeRevokesIt_OrTheSecurityStampChanges()
    {
        var (server, platform, tenant, clock) = await StartAsync(TimeSpan.FromHours(2));
        await using var running = server;
        var doraId = await CreateUserAsync(server, platform, "dora");
        await CreateUserAsync(server, platform, "eve");
        var first = await SignInAsync(server, clock, "dora", null, null);
        var phone = first.Device;
        var secret = await EnrollTotpAsync(server, clock, first.AccessToken);

        async Task<SignIn> TrustAsync()
        {
            Assert.True((await SignInAsync(server, clock, "dora", secret, phone, remember: true)).Challenged);
            var signIn = await SignInAsync(server, clock, "dora", secret, phone);
            Assert.False(signIn.Challenged);
            return signIn;
        }

        // 本人取消：立即生效，再取消同一个即不存在；别人取消不了（看不到）
        var current = await TrustAsync();
        var id = Assert.Single((await TrustedDevicesAsync(server, current.AccessToken, phone)).GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        var eve = await SignInAsync(server, clock, "eve", null, null);
        var (_, foreign) = await SendAsync(server, HttpMethod.Delete, $"/api/my-trusted-devices?ids={id}", null, eve.AccessToken);
        Assert.Equal("IDENTITY_NOTFOUND_008", Assert.Single(foreign.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        var (deleted, deletedBody) = await SendAsync(server, HttpMethod.Delete, $"/api/my-trusted-devices?ids={id}", null, current.AccessToken);
        Assert.True(deleted.StatusCode == HttpStatusCode.OK, deletedBody.ToString());
        Assert.Empty(deletedBody.GetProperty("failed").EnumerateArray());
        var (_, twice) = await SendAsync(server, HttpMethod.Delete, $"/api/my-trusted-devices?ids={id}", null, current.AccessToken);
        Assert.Equal("IDENTITY_NOTFOUND_008", Assert.Single(twice.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone)).Challenged);

        // 管理员取消：本侧的管理员看不到平台的账号，取消不了；平台管理员取消即生效，本人收到提醒
        current = await TrustAsync();
        var (_, elsewhere) = await SendAsync(server, HttpMethod.Post, "/api/users:revoke-trusted-devices", new { ids = new[] { doraId } }, tenant);
        Assert.Single(elsewhere.GetProperty("failed").EnumerateArray());
        Assert.False((await SignInAsync(server, clock, "dora", secret, phone)).Challenged);
        var (revoked, revokedBody) = await SendAsync(server, HttpMethod.Post, "/api/users:revoke-trusted-devices", new { ids = new[] { doraId } }, platform);
        Assert.True(revoked.StatusCode == HttpStatusCode.OK, revokedBody.ToString());
        Assert.Empty(revokedBody.GetProperty("failed").EnumerateArray());
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone)).Challenged);
        Assert.Contains("Your trusted devices were removed", await SecurityTitlesAsync(server, current.AccessToken));

        // 用户详情带着可信设备数
        current = await TrustAsync();
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/users/{doraId}:detail", null, platform);
        Assert.Equal(1, detail.GetProperty("security").GetProperty("trustedDeviceCount").GetInt32());

        // 「不是我」：别的会话全部下线、可信设备（含这一台）全部取消，当前会话留着
        var other = await SignInAsync(server, clock, "dora", secret, null);
        var (secured, securedBody) = await SendAsync(server, HttpMethod.Post, "/api/profile:secure-account", new { }, current.AccessToken);
        Assert.True(secured.StatusCode == HttpStatusCode.OK, securedBody.ToString());
        Assert.True(securedBody.GetProperty("sessionsRevoked").GetInt32() >= 1);
        Assert.Equal(1, securedBody.GetProperty("devicesUntrusted").GetInt32());
        var (_, gone) = await SendAsync(server, HttpMethod.Get, "/api/auth:me", null, other.AccessToken);
        Assert.Equal("IDENTITY_DENIED_001", gone.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Get, "/api/auth:me", null, current.AccessToken)).Response.StatusCode);
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone)).Challenged);

        // 改密换了安全戳：之前的信任都不认
        current = await TrustAsync();
        var (changed, changedBody) = await SendAsync(server, HttpMethod.Post, "/api/profile:change-password", new { currentPassword = Password, newPassword = "Dora@654321" }, current.AccessToken);
        Assert.True(changed.StatusCode == HttpStatusCode.OK, changedBody.ToString());
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone, password: "Dora@654321")).Challenged);

        // 管理员锁定：一并取消可信设备，解锁后照样要第二步
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone, remember: true, password: "Dora@654321")).Challenged);
        Assert.False((await SignInAsync(server, clock, "dora", secret, phone, password: "Dora@654321")).Challenged);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/users:lock", new { ids = new[] { doraId } }, platform)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/users:unlock", new { ids = new[] { doraId } }, platform)).Response.StatusCode);
        Assert.True((await SignInAsync(server, clock, "dora", secret, phone, password: "Dora@654321")).Challenged);
    }

    [Fact]
    public async Task SessionMaxLifetime_CapsEveryRenewal()
    {
        var (server, platform, _, clock) = await StartAsync(TimeSpan.FromDays(3), new KeyValuePair<string, string?>("BasicApp:Auth:SessionMaxDays", "1"));
        await using var running = server;
        await CreateUserAsync(server, platform, "dora");
        var issuedAt = clock.GetUtcNow();
        var signIn = await SignInAsync(server, clock, "dora", null, null);
        static DateTimeOffset ExpiresOf(JsonElement token) => token.GetProperty("refreshExpiresAt").GetDateTimeOffset();
        Assert.Equal(issuedAt.AddDays(1), ExpiresOf(signIn.Token), TimeSpan.FromSeconds(1));

        // 续签顺延 7 天，但不越过登录起 1 天
        clock.Set(issuedAt.AddHours(20));
        var (refreshed, refreshedBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = signIn.Token.GetProperty("refreshToken").GetString() }, null);
        Assert.True(refreshed.StatusCode == HttpStatusCode.OK, refreshedBody.ToString());
        Assert.Equal(issuedAt.AddDays(1), ExpiresOf(refreshedBody), TimeSpan.FromSeconds(1));

        // 到点即不能再续，必须重新登录
        clock.Set(issuedAt.AddDays(1).AddMinutes(1));
        var (expired, expiredBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = refreshedBody.GetProperty("refreshToken").GetString() }, null);
        Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_001"), (expired.StatusCode, expiredBody.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task FailureAlerts_CommitDespiteTheFailedCall_AndRespectTheCooldown()
    {
        var (server, platform, _, clock) = await StartAsync(TimeSpan.FromHours(2), new KeyValuePair<string, string?>("BasicApp:Auth:LoginThrottleAccountLimit", "1000"), new KeyValuePair<string, string?>("BasicApp:Auth:LockoutMinutes", "1"));
        await using var running = server;
        await SendAsync(server, HttpMethod.Post, "/api/email-configs", new { code = "primary", name = "Primary", smtpHost = "smtp.example.com", smtpPort = 465, fromEmail = "noreply@example.com", userName = "noreply", password = "s3cret-pass" }, platform);
        await CreateUserAsync(server, platform, "dora", "dora@example.com");
        var signIn = await SignInAsync(server, clock, "dora", null, null);
        var secret = await EnrollTotpAsync(server, clock, signIn.AccessToken);

        // 连错到锁定：提醒随失败的登录之外提交，并发邮件；冷却期内再锁一次不再提醒（锁定 1 分钟，拨过去即解开）
        async Task LockOutAsync()
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                await SendAsync(server, HttpMethod.Post, "/api/auth:login", new { userName = "dora", password = "wrong-password" }, null);
            }

            var (_, locked) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", new { userName = "dora", password = Password }, null);
            Assert.Equal("IDENTITY_DENIED_004", locked.GetProperty("code").GetString());
            clock.Set(clock.GetUtcNow().AddMinutes(2));
        }

        await LockOutAsync();
        await LockOutAsync();
        var current = await SignInAsync(server, clock, "dora", secret, null);
        Assert.Single(await SecurityTitlesAsync(server, current.AccessToken), static t => t == "Account temporarily locked");
        for (var attempt = 0; attempt < 100 && !_email.Sent.Any(static m => m.Subject.EndsWith("Account temporarily locked", StringComparison.Ordinal)); attempt++)
        {
            await Task.Delay(50);
        }

        Assert.Single(_email.Sent, static m => m.Subject.EndsWith("Account temporarily locked", StringComparison.Ordinal));

        // 第二步连错 3 次提醒一次（第 4 次不再提醒），票据作废前就提交
        var (_, challenge) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", new { userName = "dora", password = Password }, null);
        var ticket = challenge.GetProperty("twoFactor").GetProperty("ticket").GetString();
        var wrong = Totp.CodeAt(secret, Totp.StepOf(clock.GetUtcNow()) + 1000);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var (_, failed) = await SendAsync(server, HttpMethod.Post, "/api/auth:verify-two-factor", new { ticket, method = "Totp", code = wrong }, null);
            Assert.Equal("IDENTITY_DENIED_009", failed.GetProperty("code").GetString());
        }

        Assert.Single(await SecurityTitlesAsync(server, current.AccessToken), static t => t == "Repeated two-step verification failures");

        // 冷却期设成 0 即每次都提醒
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, SecurityAlertSettings.ConfigKey, """{"email":true,"cooldownMinutes":0,"twoFactorFailureThreshold":3}""")).Status);
        await LockOutAsync();
        current = await SignInAsync(server, clock, "dora", secret, null);
        Assert.Equal(2, (await SecurityTitlesAsync(server, current.AccessToken)).Count(static t => t == "Account temporarily locked"));
        Assert.Equal("SETTINGS_VALIDATION_011", (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, SecurityAlertSettings.ConfigKey, """{"cooldownMinutes":-1}""")).Body.GetProperty("code").GetString());
    }
}
