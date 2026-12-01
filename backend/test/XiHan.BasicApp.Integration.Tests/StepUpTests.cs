// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证敏感操作的二次验证
/// </summary>
/// <remarks>
/// 令牌带会话最近一次认证的 <c>auth_time</c>：登录时写入，续签沿用、不重置；操作声明的有效期过了即 401 与 RFC 9470 的质询，<c>auth.step-up</c> 通过后换发的令牌满足它；
/// 会话没有认证时间时令牌不带它、模仿会话一律 403；没开双因素的账号可用登录密码；码错与密码错按会话计数，用完即吊销；运营的规则只能比代码更严、写入即生效
/// 令牌校验用真实时间：拨钟的用例把时钟起在过去，签过的令牌在真实时间里都还有效，再把时钟拨回此刻
/// </remarks>
public sealed class StepUpTests : IDisposable
{
    private const string Code = "246801";

    private readonly TestDatabase _database = new();
    private readonly FakeEmailTransport _email = new();

    public void Dispose() => _database.Dispose();

    private sealed class FixedCodes(string code) : ICaptchaCodeSource
    {
        public string Generate(int length) => code[..length];
    }

    private sealed class FakeEmailTransport : IEmailTransport
    {
        public ConcurrentQueue<EmailEnvelope> Sent { get; } = new();

        public Task<TransportResult> SendAsync(EmailServer server, EmailEnvelope envelope, CancellationToken cancellationToken)
        {
            Sent.Enqueue(envelope);
            return Task.FromResult(TransportResult.Sent(null));
        }
    }

    private static async Task<(HttpResponseMessage Response, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string? token)
        => await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));

    private static async Task<string?> CodeOfAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string? token)
    {
        var (response, json) = await SendAsync(server, method, path, body, token);
        return response.IsSuccessStatusCode ? null : json.GetProperty("code").GetString();
    }

    /// <summary>
    /// 访问令牌里的 <c>auth_time</c>
    /// </summary>
    private static long? AuthTimeOf(string token)
    {
        var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
        using var document = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        return document.RootElement.TryGetProperty("auth_time", out var value) ? value.GetInt64() : null;
    }

    /// <summary>
    /// 断言要求二次验证：401、错误码、详情与质询的有效期
    /// </summary>
    private static void AssertStepUpRequired(HttpResponseMessage response, JsonElement body, int maxAge)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("SECURITY_DENIED_007", body.GetProperty("code").GetString());
        Assert.Equal(maxAge, body.GetProperty("details").GetProperty("maxAge").GetInt32());
        var challenge = response.Headers.WwwAuthenticate.ToString();
        Assert.Contains("error=\"insufficient_user_authentication\"", challenge, StringComparison.Ordinal);
        Assert.Contains($"max_age=\"{maxAge}\"", challenge, StringComparison.Ordinal);
    }

    /// <summary>
    /// 平台一侧某个账号的二次验证日志
    /// </summary>
    /// <returns>说明、成败与错误码，排好序</returns>
    private static async Task<List<(string? Detail, bool Succeeded, string? ErrorCode)>> StepUpLogsAsync(BasicAppTestServer server, string token, string userName)
    {
        await server.Services.GetRequiredService<AuditLogWriter>().FlushAsync(CancellationToken.None);
        var (response, json) = await SendAsync(server, HttpMethod.Post, "/api/login-logs:list", new { page = new { index = 1, size = 200 }, filters = new[] { new { field = "event", @operator = "eq", value = "StepUp" } } }, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. json.GetProperty("items").EnumerateArray()
            .Where(l => l.GetProperty("userName").GetString() == userName)
            .Select(static l => (l.GetProperty("detail").GetString(), l.GetProperty("succeeded").GetBoolean(), l.GetProperty("errorCode").GetString()))
            .Order()];
    }

    private static async Task<string> CreateUserAsync(BasicAppTestServer server, string token, string userName)
    {
        var (created, body) = await SendAsync(server, HttpMethod.Post, "/api/users", new { userName, displayName = userName, password = "Pass@123456" }, token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return body.GetProperty("id").GetString()!;
    }

    [Fact]
    public async Task DeclaredMaxAge_ChallengesAStaleLogin_RefreshKeepsIt_AndStepUpRestoresIt()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow.AddSeconds(-400));
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var login = await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123");
        var token = login.GetProperty("accessToken").GetString()!;
        Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds(), AuthTimeOf(token));
        var bob = await CreateUserAsync(server, token, "bob");
        var (_, setup) = await SendAsync(server, HttpMethod.Post, "/api/profile:setup-totp", new { }, token);
        var secret = setup.GetProperty("sharedKey").GetString()!.Replace(" ", string.Empty, StringComparison.Ordinal);
        var (enabled, _) = await SendAsync(server, HttpMethod.Post, "/api/profile:enable-two-factor", new { method = "Totp", code = Totp.CodeAt(secret, Totp.StepOf(clock.GetUtcNow())) }, token);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);

        // 登录 400 秒之后：重置他人密码要求 300 秒内验证过
        clock.Set(DateTimeOffset.UtcNow);
        var reset = new { newPassword = "Bob@654321" };
        var (stale, staleBody) = await SendAsync(server, HttpMethod.Post, $"/api/users/{bob}:reset-password", reset, token);
        AssertStepUpRequired(stale, staleBody, 300);

        // 续签不是认证：新令牌沿用登录时的认证时间，照样被拦
        var (_, refreshed) = await SendAsync(server, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = login.GetProperty("refreshToken").GetString() }, null);
        var refreshedToken = refreshed.GetProperty("accessToken").GetString()!;
        Assert.Equal(AuthTimeOf(token), AuthTimeOf(refreshedToken));
        var (stillStale, stillStaleBody) = await SendAsync(server, HttpMethod.Post, $"/api/users/{bob}:reset-password", reset, refreshedToken);
        AssertStepUpRequired(stillStale, stillStaleBody, 300);

        // 开了双因素即只认它开着的方式；码错带剩余次数
        var (_, methods) = await SendAsync(server, HttpMethod.Get, "/api/auth:step-up-methods", null, refreshedToken);
        Assert.Equal(["Totp"], methods.GetProperty("methods").EnumerateArray().Select(static m => m.GetString()));
        Assert.Equal("Totp", methods.GetProperty("method").GetString());
        Assert.Equal("IDENTITY_VALIDATION_008", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:send-step-up-code", new { method = "Email" }, refreshedToken));
        Assert.Equal("IDENTITY_VALIDATION_008", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Password", password = "SuperAdmin@123" }, refreshedToken));
        var code = Totp.CodeAt(secret, Totp.StepOf(clock.GetUtcNow()));
        var wrongCode = $"{(int.Parse(code, System.Globalization.CultureInfo.InvariantCulture) + 1) % 1_000_000:D6}";
        var (wrong, wrongBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Totp", code = wrongCode }, refreshedToken);
        Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_024", 4), (wrong.StatusCode, wrongBody.GetProperty("code").GetString(), wrongBody.GetProperty("details").GetProperty("remaining").GetInt32()));

        // 码对：会话的认证时间记为此刻，换发的令牌对满足要求，刷新令牌随之轮换
        var (stepped, steppedBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Totp", code }, refreshedToken);
        Assert.Equal(HttpStatusCode.OK, stepped.StatusCode);
        var fresh = steppedBody.GetProperty("accessToken").GetString()!;
        Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds(), AuthTimeOf(fresh));
        Assert.Equal(login.GetProperty("sessionId").GetString(), steppedBody.GetProperty("sessionId").GetString());
        var (passed, _) = await SendAsync(server, HttpMethod.Post, $"/api/users/{bob}:reset-password", reset, fresh);
        Assert.Equal(HttpStatusCode.OK, passed.StatusCode);
        Assert.Equal("IDENTITY_DENIED_001", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = refreshed.GetProperty("refreshToken").GetString() }, null));
        var (_, again) = await SendAsync(server, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = steppedBody.GetProperty("refreshToken").GetString() }, null);
        Assert.Equal(AuthTimeOf(fresh), AuthTimeOf(again.GetProperty("accessToken").GetString()!));

        // 认证器的码不能重放；通过之后失败次数从头算
        var (replayed, replayedBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Totp", code }, fresh);
        Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_024", 4), (replayed.StatusCode, replayedBody.GetProperty("code").GetString(), replayedBody.GetProperty("details").GetProperty("remaining").GetInt32()));
    }

    [Fact]
    public async Task WithoutAnAuthenticationTime_OrWhileImpersonating_SensitiveOperationsAreRefused()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var login = await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123");
        var token = login.GetProperty("accessToken").GetString()!;
        var credential = new { name = "ci" };

        // 会话没记认证时间：续签的令牌不带 auth_time，声明了有效期的操作即要求二次验证
        var sessionId = Guid.Parse(login.GetProperty("sessionId").GetString()!);
        var cleared = await server.InvokeAsync(async ctx =>
        {
            var sessions = ctx.Services.GetRequiredService<IRepository<SysUserSession, Guid>>();
            Assert.True((await sessions.FindAsync(sessionId, ctx.CancellationToken)).TryGetValue(out var session));
            session.AuthenticatedAt = null;
            return await sessions.UpdateAsync(session, ctx.CancellationToken);
        }, token);
        cleared.ThrowIfFailure();
        var (_, refreshed) = await SendAsync(server, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = login.GetProperty("refreshToken").GetString() }, null);
        var withoutAuthTime = refreshed.GetProperty("accessToken").GetString()!;
        Assert.Null(AuthTimeOf(withoutAuthTime));
        var (missing, missingBody) = await SendAsync(server, HttpMethod.Post, "/api/my-api-credentials", credential, withoutAuthTime);
        AssertStepUpRequired(missing, missingBody, 300);

        // 模仿会话：令牌带 act、不带 auth_time；敏感操作 403，不质询；二次验证本身被拒
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (_, tenants) = await SendAsync(server, HttpMethod.Post, "/api/tenants:list", new { keyword = "demo" }, superadmin);
        var demoAdmin = tenants.GetProperty("items")[0].GetProperty("adminUserId").GetString();
        var (started, startedBody) = await SendAsync(server, HttpMethod.Post, "/api/impersonation:start", new { targetUserId = demoAdmin, tenantId = "demo" }, superadmin);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var impersonating = startedBody.GetProperty("accessToken").GetString()!;
        Assert.Null(AuthTimeOf(impersonating));
        var (delegated, delegatedBody) = await SendAsync(server, HttpMethod.Post, "/api/my-api-credentials", credential, impersonating);
        Assert.Equal((HttpStatusCode.Forbidden, "SECURITY_DENIED_008"), (delegated.StatusCode, delegatedBody.GetProperty("code").GetString()));
        Assert.Empty(delegated.Headers.WwwAuthenticate);
        Assert.Equal("IDENTITY_CONFLICT_003", await CodeOfAsync(server, HttpMethod.Get, "/api/auth:step-up-methods", null, impersonating));
        Assert.Equal("IDENTITY_CONFLICT_003", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:send-step-up-code", new { method = "Email" }, impersonating));
        Assert.Equal("IDENTITY_CONFLICT_003", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Totp", code = "123456" }, impersonating));

        // 刚登录的本人照常能做
        var (own, _) = await SendAsync(server, HttpMethod.Post, "/api/my-api-credentials", credential, superadmin);
        Assert.Equal(HttpStatusCode.Created, own.StatusCode);
    }

    [Fact]
    public async Task VerifiedEmail_StepsUpWithoutTwoFactor_AndWrongCodesEndTheSession()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Notification:DispatchInterval", "00:00:00.100"), new("BasicApp:Auth:VerificationCodeIntervalSeconds", "1")]);
            builder.Services.AddSingleton<ICaptchaCodeSource>(new FixedCodes(Code + Code));
            builder.Services.AddSingleton<IEmailTransport>(_email);
        });
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var platform = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (mail, _) = await SendAsync(server, HttpMethod.Post, "/api/email-configs", new { code = "primary", name = "Primary", smtpHost = "smtp.example.com", smtpPort = 465, fromEmail = "noreply@example.com", userName = "noreply", password = "s3cret-pass" }, platform);
        Assert.Equal(HttpStatusCode.Created, mail.StatusCode);
        var (created, _) = await SendAsync(server, HttpMethod.Post, "/api/users", new { userName = "ann", displayName = "Ann", password = "Pass@123456", email = "ann@example.com" }, platform);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var ann = await AuthFlowTests.LoginAsync(server, "ann", "Pass@123456");
        var token = ann.GetProperty("accessToken").GetString()!;

        // 没开双因素、邮箱没验证：只有登录密码；验证之后另加邮箱，仍预选密码
        var (_, unverified) = await SendAsync(server, HttpMethod.Get, "/api/auth:step-up-methods", null, token);
        Assert.Equal(["Password"], unverified.GetProperty("methods").EnumerateArray().Select(static m => m.GetString()));
        Assert.Equal("IDENTITY_VALIDATION_008", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Email", code = Code }, token));
        await SendAsync(server, HttpMethod.Post, "/api/profile:send-verification-code", new { channel = "Email" }, token);
        Assert.Null(await CodeOfAsync(server, HttpMethod.Post, "/api/profile:verify-contact", new { channel = "Email", code = Code }, token));
        var (_, methods) = await SendAsync(server, HttpMethod.Get, "/api/auth:step-up-methods", null, token);
        Assert.Equal(["Password", "Email"], methods.GetProperty("methods").EnumerateArray().Select(static m => m.GetString()));
        Assert.Equal("Password", methods.GetProperty("method").GetString());

        // 发码只发能用的方式；码对即换发令牌
        Assert.Equal("IDENTITY_VALIDATION_008", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:send-step-up-code", new { method = "Totp" }, token));
        await Task.Delay(TimeSpan.FromSeconds(1.2));
        var (sent, sentBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:send-step-up-code", new { method = "Email" }, token);
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        Assert.True(sentBody.GetProperty("expiresInSeconds").GetInt32() > 0);
        var (stepped, steppedBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Email", code = Code }, token);
        Assert.Equal(HttpStatusCode.OK, stepped.StatusCode);
        var fresh = steppedBody.GetProperty("accessToken").GetString()!;
        Assert.True(AuthTimeOf(fresh) >= AuthTimeOf(token));

        // 码只能用一次；连错 5 次即吊销会话，之后只能重新登录
        for (var attempt = 1; attempt < SessionLockReasons.MaxStepUpAttempts; attempt++)
        {
            var (wrong, wrongBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Email", code = Code }, fresh);
            Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_024", SessionLockReasons.MaxStepUpAttempts - attempt), (wrong.StatusCode, wrongBody.GetProperty("code").GetString(), wrongBody.GetProperty("details").GetProperty("remaining").GetInt32()));
        }

        Assert.Equal("IDENTITY_DENIED_025", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Email", code = "000000" }, fresh));
        Assert.Equal("IDENTITY_DENIED_001", await CodeOfAsync(server, HttpMethod.Get, "/api/auth:me", null, fresh));
        Assert.Equal("IDENTITY_DENIED_001", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:refresh", new { refreshToken = steppedBody.GetProperty("refreshToken").GetString() }, null));

        // 每次核对都进登录日志（失败的调用回滚了也照样记）：方式不可用、通过、码错与连错用完吊销，成败与错误码取调用结果
        (string?, bool, string?)[] expected = [("Email", false, "IDENTITY_VALIDATION_008"), ("Email", true, null), .. Enumerable.Repeat<(string?, bool, string?)>(("Email", false, "IDENTITY_DENIED_024"), SessionLockReasons.MaxStepUpAttempts - 1), ("Email", false, "IDENTITY_DENIED_025")];
        Assert.Equal(expected.Order(), await StepUpLogsAsync(server, platform, "ann"));
    }

    [Fact]
    public async Task Password_StepsUpAFreshSuperAdmin_WrongPasswordsCount_AndAccountsWithoutOneHaveNoMethod()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow.AddSeconds(-400));
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var token = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var bob = await CreateUserAsync(server, token, "bob");
        clock.Set(DateTimeOffset.UtcNow);
        var reset = new { newPassword = "Bob@654321" };
        var (stale, staleBody) = await SendAsync(server, HttpMethod.Post, $"/api/users/{bob}:reset-password", reset, token);
        AssertStepUpRequired(stale, staleBody, 300);

        // 刚装好的超管没开双因素、没验证联系方式：只有登录密码，预选它；密码不发码
        var (_, methods) = await SendAsync(server, HttpMethod.Get, "/api/auth:step-up-methods", null, token);
        Assert.Equal(["Password"], methods.GetProperty("methods").EnumerateArray().Select(static m => m.GetString()));
        Assert.Equal("Password", methods.GetProperty("method").GetString());
        Assert.Equal("IDENTITY_VALIDATION_008", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:send-step-up-code", new { method = "Password" }, token));

        // 选了密码没给密码、选了码没给码：请求不合法，不计次数
        Assert.Equal("KERNEL_VALIDATION_004", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Password", code = "123456" }, token));
        Assert.Equal("KERNEL_VALIDATION_004", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Totp" }, token));

        // 密码错带剩余次数；密码对即换发令牌，敏感操作放行，失败次数从头算
        var (wrong, wrongBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Password", password = "Wrong@123456" }, token);
        Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_029", 4), (wrong.StatusCode, wrongBody.GetProperty("code").GetString(), wrongBody.GetProperty("details").GetProperty("remaining").GetInt32()));
        var (stepped, steppedBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Password", password = "SuperAdmin@123" }, token);
        Assert.Equal(HttpStatusCode.OK, stepped.StatusCode);
        var fresh = steppedBody.GetProperty("accessToken").GetString()!;
        Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds(), AuthTimeOf(fresh));
        var (passed, _) = await SendAsync(server, HttpMethod.Post, $"/api/users/{bob}:reset-password", reset, fresh);
        Assert.Equal(HttpStatusCode.OK, passed.StatusCode);
        var (again, againBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Password", password = "Wrong@123456" }, fresh);
        Assert.Equal((HttpStatusCode.Forbidden, 4), (again.StatusCode, againBody.GetProperty("details").GetProperty("remaining").GetInt32()));

        // 账号没有密码、也没验证联系方式：没有方式可用
        var userId = Guid.Parse((await SendAsync(server, HttpMethod.Get, "/api/auth:me", null, fresh)).Body.GetProperty("user").GetProperty("id").GetString()!);
        (await server.InvokeAsync(async ctx =>
        {
            var securities = ctx.Services.GetRequiredService<IRepository<SysUserSecurity, Guid>>();
            var security = (await securities.ListAsync(EntityQuery.All<SysUserSecurity>().Where(new Specification<SysUserSecurity>(s => s.UserId == userId)), ctx.CancellationToken)).Single();
            security.PasswordHash = string.Empty;
            return await securities.UpdateAsync(security, ctx.CancellationToken);
        }, fresh)).ThrowIfFailure();
        var (_, none) = await SendAsync(server, HttpMethod.Get, "/api/auth:step-up-methods", null, fresh);
        Assert.Equal((0, JsonValueKind.Null), (none.GetProperty("methods").GetArrayLength(), none.GetProperty("method").ValueKind));
        Assert.Equal("IDENTITY_VALIDATION_008", await CodeOfAsync(server, HttpMethod.Post, "/api/auth:step-up", new { method = "Password", password = "SuperAdmin@123" }, fresh));

        // 请求不合法的两次没到核对，不进登录日志；密码错与通过各有记录
        (string?, bool, string?)[] expected = [("Password", false, "IDENTITY_DENIED_029"), ("Password", true, null), ("Password", false, "IDENTITY_DENIED_029"), ("Password", false, "IDENTITY_VALIDATION_008")];
        Assert.Equal(expected.Order(), await StepUpLogsAsync(server, fresh, "superadmin"));
    }

    [Fact]
    public async Task Rules_OnlyTighten_TakeEffectOnTheNextCall_AndRejectWhatTheyCannotApplyTo()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow.AddSeconds(-100));
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var token = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        clock.Set(DateTimeOffset.UtcNow);

        // 候选：要求登录的操作带代码声明的有效期，auth 下的不在其中
        var (_, operations) = await SendAsync(server, HttpMethod.Get, "/api/step-up-rules:operations", null, token);
        var items = operations.GetProperty("items").EnumerateArray().ToList();
        var resetPassword = Assert.Single(items, static o => o.GetProperty("id").GetString() == "users.reset-password");
        Assert.Equal((300, "identity.users.reset-password"), (resetPassword.GetProperty("declaredMaxAge").GetInt32(), resetPassword.GetProperty("permission").GetString()));
        Assert.False(string.IsNullOrEmpty(resetPassword.GetProperty("title").GetString()));
        Assert.Equal(JsonValueKind.Null, Assert.Single(items, static o => o.GetProperty("id").GetString() == "users.create").GetProperty("declaredMaxAge").ValueKind);
        Assert.DoesNotContain(items, static o => o.GetProperty("id").GetString()!.StartsWith("auth.", StringComparison.Ordinal));
        Assert.Equal(300, Assert.Single(items, static o => o.GetProperty("id").GetString() == "impersonation.start").GetProperty("declaredMaxAge").GetInt32());

        // 不能放宽、不能配给 auth 下的操作、操作要存在、有效期有下限
        Assert.Equal("ACCESS_VALIDATION_060", await CodeOfAsync(server, HttpMethod.Post, "/api/step-up-rules", new { operationId = "users.reset-password", maxAge = 300 }, token));
        Assert.Equal("ACCESS_VALIDATION_059", await CodeOfAsync(server, HttpMethod.Post, "/api/step-up-rules", new { operationId = "auth.me", maxAge = 60 }, token));
        Assert.Equal("ACCESS_VALIDATION_058", await CodeOfAsync(server, HttpMethod.Post, "/api/step-up-rules", new { operationId = "nope.nothing", maxAge = 60 }, token));
        var (tooShort, _) = await SendAsync(server, HttpMethod.Post, "/api/step-up-rules", new { operationId = "users.create", maxAge = 10 }, token);
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);

        // 先让规则缓存装上空表，再建规则：下一个调用即按它判定（登录 100 秒，规则 60 秒）
        await CreateUserAsync(server, token, "bob");
        var (created, rule) = await SendAsync(server, HttpMethod.Post, "/api/step-up-rules", new { operationId = "users.create", maxAge = 60, remark = "new accounts" }, token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal((60, JsonValueKind.Null), (rule.GetProperty("maxAge").GetInt32(), rule.GetProperty("declaredMaxAge").ValueKind));
        Assert.Equal("ACCESS_CONFLICT_020", await CodeOfAsync(server, HttpMethod.Post, "/api/step-up-rules", new { operationId = "users.create", maxAge = 30 }, token));
        var (blocked, blockedBody) = await SendAsync(server, HttpMethod.Post, "/api/users", new { userName = "carol", displayName = "carol", password = "Pass@123456" }, token);
        AssertStepUpRequired(blocked, blockedBody, 60);

        // 放长到 600 秒即放行（慢库上跑到这里也已过去几十秒，留足余量）；代码声明了 300 秒的操作，规则 60 秒时按 60 秒判定
        var ruleId = rule.GetProperty("id").GetString()!;
        var (updated, _) = await SendAsync(server, HttpMethod.Put, $"/api/step-up-rules/{ruleId}", new { maxAge = 600 }, token);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var carol = await CreateUserAsync(server, token, "carol");
        var (stricter, stricterBody) = await SendAsync(server, HttpMethod.Post, "/api/step-up-rules", new { operationId = "users.reset-password", maxAge = 60 }, token);
        Assert.Equal((HttpStatusCode.Created, 300), (stricter.StatusCode, stricterBody.GetProperty("declaredMaxAge").GetInt32()));
        var reset = new { newPassword = "Carol@654321" };
        var (tightened, tightenedBody) = await SendAsync(server, HttpMethod.Post, $"/api/users/{carol}:reset-password", reset, token);
        AssertStepUpRequired(tightened, tightenedBody, 60);
        Assert.Equal("ACCESS_VALIDATION_060", await CodeOfAsync(server, HttpMethod.Put, $"/api/step-up-rules/{stricterBody.GetProperty("id").GetString()}", new { maxAge = 600 }, token));

        // 列表带代码声明的有效期；删掉规则后只剩代码的 300 秒
        var (_, listed) = await SendAsync(server, HttpMethod.Post, "/api/step-up-rules:list", new { }, token);
        Assert.Equal(2, listed.GetProperty("total").GetInt32());
        var (deleted, deletedBody) = await SendAsync(server, HttpMethod.Delete, $"/api/step-up-rules?ids={ruleId}&ids={stricterBody.GetProperty("id").GetString()}&ids={Guid.NewGuid()}", null, token);
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal((2, "ACCESS_NOTFOUND_013"), (deletedBody.GetProperty("succeeded").GetArrayLength(), deletedBody.GetProperty("failed")[0].GetProperty("code").GetString()));
        var (passed, _) = await SendAsync(server, HttpMethod.Post, $"/api/users/{carol}:reset-password", reset, token);
        Assert.Equal(HttpStatusCode.OK, passed.StatusCode);
    }
}
