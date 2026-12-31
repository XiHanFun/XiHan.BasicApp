// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Infrastructure;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证单设备登录的总开关
/// </summary>
/// <remarks>
/// 系统参数 <c>identity.single-device</c>：打开后所有账号登录只留最新的一个会话，从下一次登录起生效，模仿会话不算；
/// 账号自己的登录策略照样能看能改、关掉后照旧生效；写错的值保存时即拒绝，库里的值改坏了登录失败
/// </remarks>
public sealed class SingleDeviceLoginTests : IDisposable
{
    private const string Password = "Passw0rd!x";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? body, string? token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body, token));
        return (response.StatusCode, json);
    }

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
    {
        var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", JsonSerializer.Serialize(new { userName, password, tenant }), null);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body.GetProperty("token").GetProperty("accessToken").GetString()!;
    }

    private static async Task SwitchAsync(BasicAppTestServer server, string token, string value)
    {
        var (status, body) = await SettingsTestHost.SetBuiltInConfigAsync(server, token, SingleDeviceLogin.ConfigKey, value);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
    }

    // 访问令牌还在有效期内，会话被吊销之后调用被会话门禁拒绝（403）
    private static async Task<HttpStatusCode> ProbeAsync(BasicAppTestServer server, string token)
        => (await SendAsync(server, HttpMethod.Get, "/api/profile", null, token)).Status;

    private static (bool Enforced, bool AllowMultiLogin, int MaxLoginDevices) PolicyOf(JsonElement body)
        => (body.GetProperty("singleDeviceEnforced").GetBoolean(), body.GetProperty("allowMultiLogin").GetBoolean(), body.GetProperty("maxLoginDevices").GetInt32());

    [Fact]
    public async Task SwitchedOn_EveryAccountKeepsOnlyItsNewestSession_FromTheNextLoginOn()
    {
        var (server, platform, tenantAdmin) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName = "kit", displayName = "kit", password = Password }), platform);
        Assert.True(created == HttpStatusCode.Created, createdBody.ToString());
        var id = createdBody.GetProperty("id").GetString()!;

        // 缺省关着：允许多端的账号能同时登录两处
        Assert.Equal((false, true, 0), PolicyOf((await SendAsync(server, HttpMethod.Get, $"/api/users/{id}:login-policy", null, platform)).Body));
        var first = await LoginAsync(server, "kit", Password);
        var second = await LoginAsync(server, "kit", Password);
        var (started, startedBody) = await SendAsync(server, HttpMethod.Post, "/api/impersonation:start", $$"""{"targetUserId":"{{id}}"}""", platform);
        Assert.True(started == HttpStatusCode.OK, startedBody.ToString());
        var impersonated = startedBody.GetProperty("accessToken").GetString()!;

        // 打开时不动已经登录着的会话
        await SwitchAsync(server, platform, "true");
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await ProbeAsync(server, first), await ProbeAsync(server, second)));

        // 再登录一次，之前的两处都下线；模仿会话不算设备，不受影响
        var third = await LoginAsync(server, "kit", Password);
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (await ProbeAsync(server, first), await ProbeAsync(server, second)));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await ProbeAsync(server, third), await ProbeAsync(server, impersonated)));

        // 账号自己的策略还在、照样能改，只是打开期间不起作用
        Assert.Equal((true, true, 0), PolicyOf((await SendAsync(server, HttpMethod.Get, $"/api/users/{id}:login-policy", null, platform)).Body));
        var (saved, savedBody) = await SendAsync(server, HttpMethod.Post, $"/api/users/{id}:set-login-policy", """{"allowMultiLogin":true,"maxLoginDevices":2}""", platform);
        Assert.Equal(HttpStatusCode.OK, saved);
        Assert.Equal((true, true, 2), PolicyOf(savedBody));
        var fourth = await LoginAsync(server, "kit", Password);
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.OK), (await ProbeAsync(server, third), await ProbeAsync(server, fourth)));

        // 租户里的账号与平台超管同样受限；租户主体也看得到打没打开
        var (_, mine) = await SendAsync(server, HttpMethod.Get, "/api/profile", null, tenantAdmin);
        Assert.True(PolicyOf((await SendAsync(server, HttpMethod.Get, $"/api/users/{mine.GetProperty("user").GetProperty("id").GetString()}:login-policy", null, tenantAdmin)).Body).Enforced);
        var tenantAgain = await LoginAsync(server, "admin", "Admin@123456", "contoso");
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.OK), (await ProbeAsync(server, tenantAdmin), await ProbeAsync(server, tenantAgain)));
        var platformAgain = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.OK), (await ProbeAsync(server, platform), await ProbeAsync(server, platformAgain)));

        // 关掉之后按账号自己的策略：限两台，第二处登录不再挤掉第一处
        await SwitchAsync(server, platformAgain, "false");
        Assert.Equal((false, true, 2), PolicyOf((await SendAsync(server, HttpMethod.Get, $"/api/users/{id}:login-policy", null, platformAgain)).Body));
        var fifth = await LoginAsync(server, "kit", Password);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await ProbeAsync(server, fourth), await ProbeAsync(server, fifth)));
    }

    [Fact]
    public async Task WrongValues_AreRejectedWhenSaved_AndAValueBrokenInTheStoreStopsLogin()
    {
        var (server, platform, tenantAdmin) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;

        // 只收 true 与 false；租户不能建同键参数来覆盖
        foreach (var wrong in new[] { "True", "1", "yes" })
        {
            var (status, body) = await SettingsTestHost.SetBuiltInConfigAsync(server, platform, SingleDeviceLogin.ConfigKey, wrong);
            Assert.Equal((HttpStatusCode.BadRequest, "SETTINGS_VALIDATION_002"), (status, body.GetProperty("code").GetString()));
        }

        var (overridden, _) = await SendAsync(server, HttpMethod.Post, "/api/configs", JsonSerializer.Serialize(new { key = SingleDeviceLogin.ConfigKey, name = "x", dataType = "Boolean", value = "true" }), tenantAdmin);
        Assert.NotEqual(HttpStatusCode.Created, overridden);
        Assert.False(await SettingsTestHost.InvokeAsync(server, "contoso", async ctx => (await SingleDeviceLogin.ReadAsync(ctx)).ValueOrThrow()));

        // 绕过参数配置改坏了库里的值：登录报参数写错，不当成没开；已登录的会话照常
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var configs = ctx.Services.GetRequiredService<IRepository<SysConfig, Guid>>();
            Assert.True((await configs.FirstAsync(static c => c.Key == SingleDeviceLogin.ConfigKey, ctx.CancellationToken)).TryGetValue(out var row));
            row.Value = "yes";
            Assert.True((await configs.UpdateAsync(row, ctx.CancellationToken)).IsSuccess);
            await ctx.Services.GetRequiredService<ConfigEntries>().InvalidateAsync(TenantIds.Platform, SingleDeviceLogin.ConfigKey, ctx.CancellationToken);
            return 0;
        });
        var (login, loginBody) = await SendAsync(server, HttpMethod.Post, "/api/auth:login", """{"userName":"superadmin","password":"SuperAdmin@123"}""", null);
        Assert.Equal((HttpStatusCode.BadRequest, "IDENTITY_VALIDATION_035"), (login, loginBody.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.OK, await ProbeAsync(server, platform));
    }
}
