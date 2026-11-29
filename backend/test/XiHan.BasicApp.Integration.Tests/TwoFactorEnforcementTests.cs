// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证强制双因素与恢复码
/// </summary>
/// <remarks>
/// 系统参数 <c>identity.two-factor</c> 的全员要求或角色上的「要求开启双因素」：没开的账号登录后会话锁定（<c>TwoFactorEnrollmentRequired</c>），
/// 只放行读个人资料与开启双因素那几步，开好即解锁；要求时不能关掉最后一种方式。恢复码一次 10 个、各用一次，重新生成即作废旧的，关闭双因素一并作废
/// </remarks>
public sealed class TwoFactorEnforcementTests : IDisposable
{
    private const string Reason = "TwoFactorEnrollmentRequired";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private async Task<(BasicAppTestServer Server, ManualClock Clock, string Superadmin)> StartAsync()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        return (server, clock, (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!);
    }

    private static async Task<string> CreateUserAsync(BasicAppTestServer server, string superadmin, string userName, string password)
    {
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName, displayName = userName, password }), superadmin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return createdBody.GetProperty("id").GetString()!;
    }

    private static async Task AssertLockedAsync(BasicAppTestServer server, string token, string reason = Reason)
    {
        var (me, meBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: token, acceptLanguage: "en-US"));
        Assert.Equal(HttpStatusCode.Forbidden, me.StatusCode);
        Assert.Equal(("IDENTITY_DENIED_002", reason), (meBody.GetProperty("code").GetString(), meBody.GetProperty("details").GetProperty("reason").GetString()));
    }

    private static async Task<string> EnableTotpAsync(BasicAppTestServer server, ManualClock clock, string token)
    {
        var (setup, setupBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:setup-totp", "{}", token));
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var secret = setupBody.GetProperty("sharedKey").GetString()!.Replace(" ", string.Empty, StringComparison.Ordinal);
        var (enabled, enabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:enable-two-factor", $$"""{"method":"Totp","code":"{{Totp.CodeAt(secret, Totp.StepOf(clock.GetUtcNow()))}}"}""", token));
        Assert.True(enabled.StatusCode == HttpStatusCode.OK, enabledBody.ToString());
        return secret;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> VerifyAsync(BasicAppTestServer server, string userName, string password, string method, string code)
    {
        var (challenged, challenge) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:login", $$"""{"userName":"{{userName}}","password":"{{password}}"}"""));
        Assert.Equal(HttpStatusCode.OK, challenged.StatusCode);
        var ticket = challenge.GetProperty("twoFactor").GetProperty("ticket").GetString();
        var (verified, verifiedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:verify-two-factor", JsonSerializer.Serialize(new { ticket, method, code })));
        return (verified.StatusCode, verifiedBody);
    }

    [Fact]
    public async Task ARoleRequiringTwoFactor_LocksItsMembersUntilTheyEnrol()
    {
        var (server, clock, superadmin) = await StartAsync();
        await using (server)
        {
            var bob = await CreateUserAsync(server, superadmin, "bob", "Bob@123456");
            var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"secure","name":"Secure","requireTwoFactor":true}""", superadmin));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.True(createdBody.GetProperty("requireTwoFactor").GetBoolean());
            var roleId = createdBody.GetProperty("id").GetString();
            var (assigned, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:assign", $$"""{"userIds":["{{bob}}"]}""", superadmin));
            Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);

            // 登录拿到令牌，会话锁着：别的操作拒绝，个人资料可读
            var login = await AuthFlowTests.LoginAsync(server, "bob", "Bob@123456");
            Assert.True(login.GetProperty("twoFactorEnrollmentRequired").GetBoolean());
            Assert.False(login.GetProperty("mustChangePassword").GetBoolean());
            var token = login.GetProperty("accessToken").GetString()!;
            await AssertLockedAsync(server, token);
            var (_, lockedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: token, acceptLanguage: "en-US"));
            Assert.Equal("The platform or your role requires two-factor authentication. Turn it on first.", lockedBody.GetProperty("detail").GetString());
            var (profile, profileBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/profile", token: token));
            Assert.True(profile.StatusCode == HttpStatusCode.OK, profileBody.ToString());

            // 开好认证器：同一枚令牌立刻能用
            var secret = await EnableTotpAsync(server, clock, token);
            var (me, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: token));
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);

            // 要求着就不能关掉最后一种方式
            clock.Set(clock.GetUtcNow().AddSeconds(Totp.PeriodSeconds));
            var (disabled, disabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:disable-two-factor", $$"""{"method":"Totp","code":"{{Totp.CodeAt(secret, Totp.StepOf(clock.GetUtcNow()))}}"}""", token));
            Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_023"), (disabled.StatusCode, disabledBody.GetProperty("code").GetString()));

            // 之后的登录走第二步，过了不锁
            clock.Set(clock.GetUtcNow().AddSeconds(Totp.PeriodSeconds));
            var (verified, verifiedBody) = await VerifyAsync(server, "bob", "Bob@123456", "Totp", Totp.CodeAt(secret, Totp.StepOf(clock.GetUtcNow())));
            Assert.Equal(HttpStatusCode.OK, verified);
            Assert.False(verifiedBody.GetProperty("twoFactorEnrollmentRequired").GetBoolean());

            // 角色取消要求、管理员重置双因素之后不再锁
            var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/roles/{roleId}", """{"name":"Secure","requireTwoFactor":false}""", superadmin));
            Assert.True(updated.StatusCode == HttpStatusCode.OK, updatedBody.ToString());
            Assert.False(updatedBody.GetProperty("requireTwoFactor").GetBoolean());
            var (reset, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:reset-two-factor", $$"""{"ids":["{{bob}}"]}""", superadmin));
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            Assert.False((await AuthFlowTests.LoginAsync(server, "bob", "Bob@123456")).GetProperty("twoFactorEnrollmentRequired").GetBoolean());
        }
    }

    [Fact]
    public async Task RequiredForAll_ChainsAfterAForcedPasswordChange_AndRejectsAWrongValue()
    {
        var (server, clock, superadmin) = await StartAsync();
        await using (server)
        {
            var (wrong, wrongBody) = await SettingsTestHost.SetBuiltInConfigAsync(server, superadmin, TwoFactorPolicy.ConfigKey, """{"requiredForAll":"yes"}""");
            Assert.Equal((HttpStatusCode.BadRequest, "SETTINGS_VALIDATION_011"), (wrong, wrongBody.GetProperty("code").GetString()));

            await CreateUserAsync(server, superadmin, "carol", "Carol@123456");
            var (forced, _) = await SettingsTestHost.SetBuiltInConfigAsync(server, superadmin, PasswordSettings.ConfigKey, """{"forceChange":true}""");
            Assert.Equal(HttpStatusCode.OK, forced);
            var (required, _) = await SettingsTestHost.SetBuiltInConfigAsync(server, superadmin, TwoFactorPolicy.ConfigKey, """{"requiredForAll":true}""");
            Assert.Equal(HttpStatusCode.OK, required);

            // 先锁改密，改完再锁双因素
            var login = await AuthFlowTests.LoginAsync(server, "carol", "Carol@123456");
            Assert.True(login.GetProperty("mustChangePassword").GetBoolean());
            Assert.False(login.GetProperty("twoFactorEnrollmentRequired").GetBoolean());
            var token = login.GetProperty("accessToken").GetString()!;
            await AssertLockedAsync(server, token, "PasswordChangeRequired");
            var (changed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:change-password", """{"currentPassword":"Carol@123456","newPassword":"Carol@654321"}""", token));
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
            await AssertLockedAsync(server, token);
            await EnableTotpAsync(server, clock, token);
            var (me, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: token));
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }
    }

    [Fact]
    public async Task RecoveryCodes_AreSingleUse_AndANewSetRevokesTheOldOne()
    {
        var (server, clock, superadmin) = await StartAsync();
        await using (server)
        {
            await CreateUserAsync(server, superadmin, "dave", "Dave@123456");
            var token = (await AuthFlowTests.LoginAsync(server, "dave", "Dave@123456")).GetProperty("accessToken").GetString()!;

            // 没开双因素生成不了
            var (early, earlyBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:generate-recovery-codes", "{}", token));
            Assert.Equal((HttpStatusCode.Conflict, "IDENTITY_CONFLICT_019"), (early.StatusCode, earlyBody.GetProperty("code").GetString()));

            var secret = await EnableTotpAsync(server, clock, token);
            var (generated, generatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:generate-recovery-codes", "{}", token));
            Assert.Equal(HttpStatusCode.OK, generated.StatusCode);
            var codes = generatedBody.GetProperty("codes").EnumerateArray().Select(static c => c.GetString()!).ToList();
            Assert.Equal(10, codes.Distinct(StringComparer.Ordinal).Count());
            Assert.All(codes, static c => Assert.Matches("^[A-Z2-7]{5}-[A-Z2-7]{5}$", c));
            var (profile, profileBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/profile", token: token));
            Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
            Assert.Equal(10, profileBody.GetProperty("recoveryCodesRemaining").GetInt32());

            // 第二步可选恢复码，认证器仍是预选；不分大小写、不要连字符
            var (challenged, challenge) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:login", """{"userName":"dave","password":"Dave@123456"}"""));
            Assert.Equal(HttpStatusCode.OK, challenged.StatusCode);
            Assert.Equal(["Totp", "RecoveryCode"], challenge.GetProperty("twoFactor").GetProperty("methods").EnumerateArray().Select(static m => m.GetString()).ToList());
            Assert.Equal("Totp", challenge.GetProperty("twoFactor").GetProperty("method").GetString());
            var (used, usedBody) = await VerifyAsync(server, "dave", "Dave@123456", "RecoveryCode", codes[0].Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant());
            Assert.True(used == HttpStatusCode.OK, usedBody.ToString());
            var fresh = usedBody.GetProperty("accessToken").GetString()!;
            var (_, afterBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/profile", token: fresh));
            Assert.Equal(9, afterBody.GetProperty("recoveryCodesRemaining").GetInt32());

            // 用过的不能再用
            var (reused, reusedBody) = await VerifyAsync(server, "dave", "Dave@123456", "RecoveryCode", codes[0]);
            Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_009"), (reused, reusedBody.GetProperty("code").GetString()));

            // 重新生成：旧的一组作废，新的能用
            var (regenerated, regeneratedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:generate-recovery-codes", "{}", fresh));
            Assert.Equal(HttpStatusCode.OK, regenerated.StatusCode);
            var (stale, _) = await VerifyAsync(server, "dave", "Dave@123456", "RecoveryCode", codes[1]);
            Assert.Equal(HttpStatusCode.Forbidden, stale);
            var (renewed, _) = await VerifyAsync(server, "dave", "Dave@123456", "RecoveryCode", regeneratedBody.GetProperty("codes")[0].GetString()!);
            Assert.Equal(HttpStatusCode.OK, renewed);

            // 恢复码不是能开关的方式；关掉最后一种方式即一并作废
            var (enableRecovery, enableRecoveryBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:enable-two-factor", """{"method":"RecoveryCode","code":"123456"}""", fresh));
            Assert.Equal((HttpStatusCode.BadRequest, "IDENTITY_VALIDATION_008"), (enableRecovery.StatusCode, enableRecoveryBody.GetProperty("code").GetString()));
            clock.Set(clock.GetUtcNow().AddSeconds(Totp.PeriodSeconds));
            var (disabled, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:disable-two-factor", $$"""{"method":"Totp","code":"{{Totp.CodeAt(secret, Totp.StepOf(clock.GetUtcNow()))}}"}""", fresh));
            Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
            var (_, offBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/profile", token: fresh));
            Assert.Equal(0, offBody.GetProperty("recoveryCodesRemaining").GetInt32());
        }
    }
}
