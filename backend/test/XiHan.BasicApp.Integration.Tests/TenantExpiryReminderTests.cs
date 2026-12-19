// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Tenancy.Jobs;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证租户到期提醒
/// </summary>
/// <remarks>
/// 生效、有到期时间的租户在剩余时间落进提醒点时，进该租户发给它的管理员，平台运营同时收到一条；同一个到期时间的同一个点只发一次，续期后按新的到期时间重新算
/// 投不进的租户（独立库未就绪、没有管理员）记下原因、平台照常收到，不让整批失败；停用、没有到期时间、还远的租户不发；参数可关、可不抄送平台，写错被拒
/// 每个租户的管理员只看到自己租户的提醒
/// </remarks>
public sealed class TenantExpiryReminderTests : IDisposable
{
    // 独立库要另一个库文件，固定在 SQLite 上跑
    private readonly SqliteDatabase _database = new();
    private readonly SqliteDatabase _isolatedDatabase = new();

    public void Dispose()
    {
        _database.Dispose();
        _isolatedDatabase.Dispose();
    }

    [Fact]
    public async Task Reminder_IsSentOncePerPoint_RecomputedOnRenewal_AndRecordsUndeliveredTenants()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var platform = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var enterprise = await EditionsTests.EditionIdAsync(server, platform, "enterprise");

        async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string path, string? body, string token)
        {
            var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body, token));
            return (response.StatusCode, json);
        }

        async Task<string> CreateAsync(string tenantId, string name, DateTimeOffset? expiresAt, bool withAdmin)
        {
            var expiry = expiresAt is { } at ? $",\"expiresAt\":\"{at:O}\"" : string.Empty;
            var (created, body) = await SendAsync(HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"{{tenantId}}","name":"{{name}}","editionId":"{{enterprise}}"{{expiry}}}""", platform);
            Assert.Equal(HttpStatusCode.Created, created);
            var id = body.GetProperty("id").GetString()!;
            if (withAdmin)
            {
                Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/tenants/{id}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", platform)).Status);
            }

            return id;
        }

        async Task SetExpiryAsync(string id, string name, DateTimeOffset expiresAt)
            => Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, $"/api/tenants/{id}", $$"""{"name":"{{name}}","expiresAt":"{{expiresAt:O}}"}""", platform)).Status);

        async Task<JsonElement> ReminderAsync(string id)
        {
            var (status, body) = await SendAsync(HttpMethod.Get, $"/api/tenants/{id}", null, platform);
            Assert.Equal(HttpStatusCode.OK, status);
            return body.GetProperty("expiryReminder");
        }

        async Task<List<JsonElement>> NoticesAsync(string token, string link)
        {
            var (status, body) = await SendAsync(HttpMethod.Post, "/api/inbox:list", """{"page":{"index":1,"size":100}}""", token);
            Assert.Equal(HttpStatusCode.OK, status);
            return body.GetProperty("items").EnumerateArray().Where(n => n.GetProperty("link").GetString() == link).ToList();
        }

        async Task<Result> RunAsync() => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var job = ctx.Services.GetRequiredService<TenantExpiryReminderJob>();
            return await job.RunAsync(JobRun.Create(new JobName(TenantExpiryReminderJob.Name), DateTimeOffset.UtcNow, JobTrigger.Manual), ctx);
        });

        var now = DateTimeOffset.UtcNow;
        var contoso = await CreateAsync("contoso", "Contoso", now.AddDays(5), withAdmin: true);
        var fabrikam = await CreateAsync("fabrikam", "Fabrikam", now.AddDays(5), withAdmin: true);
        var empty = await CreateAsync("empty", "Empty", now.AddDays(5), withAdmin: false);
        var paused = await CreateAsync("paused", "Paused", now.AddDays(5), withAdmin: true);
        var forever = await CreateAsync("forever", "Forever", null, withAdmin: true);
        var later = await CreateAsync("later", "Later", now.AddDays(40), withAdmin: true);
        var isolated = await CreateAsync("iso", "Isolated", now.AddDays(5), withAdmin: false);
        var connection = JsonSerializer.Serialize(_isolatedDatabase.ConnectionString);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/tenants/{isolated}:configure-database", $$"""{"isolationMode":"Database","connectionString":{{connection}},"databaseProvider":"sqlite"}""", platform)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/api/tenants:suspend", $$"""{"ids":["{{paused}}"]}""", platform)).Status);
        var contosoAdmin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "contoso")).GetProperty("accessToken").GetString()!;
        var fabrikamAdmin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "fabrikam")).GetProperty("accessToken").GetString()!;

        // 参数写错被拒：提醒点越界
        var (invalid, _) = await SettingsTestHost.SetBuiltInConfigAsync(server, platform, "tenancy.expiry-reminder", """{"isEnabled":true,"days":[0],"tenantRoleCodes":["admin"],"platformRoleCodes":["admin"],"email":true,"sms":false}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalid);

        // 第一轮：还剩 5 天落进 7 天这个点；投进的租户各自收到，投不进的记下原因，平台每家一条
        Assert.True((await RunAsync()).IsSuccess);
        var contosoNotice = Assert.Single(await NoticesAsync(contosoAdmin, TenantExpiryReminderJob.TenantLink));
        Assert.Equal("Your tenant expires in 5 day(s)", contosoNotice.GetProperty("title").GetString());
        Assert.Contains("'Contoso'", contosoNotice.GetProperty("content").GetString(), StringComparison.Ordinal);
        var fabrikamNotice = Assert.Single(await NoticesAsync(fabrikamAdmin, TenantExpiryReminderJob.TenantLink));
        Assert.Contains("'Fabrikam'", fabrikamNotice.GetProperty("content").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Contoso", fabrikamNotice.GetProperty("content").GetString(), StringComparison.Ordinal);
        var platformNotices = await NoticesAsync(platform, TenantExpiryReminderJob.PlatformLink);
        Assert.Equal(["Tenant 'Contoso' expires in 5 day(s)", "Tenant 'Empty' expires in 5 day(s)", "Tenant 'Fabrikam' expires in 5 day(s)", "Tenant 'Isolated' expires in 5 day(s)"], platformNotices.Select(static n => n.GetProperty("title").GetString()).Order(StringComparer.Ordinal).ToList());
        Assert.Contains("1 of its administrators", platformNotices.Single(static n => n.GetProperty("title").GetString()!.Contains("Contoso", StringComparison.Ordinal)).GetProperty("content").GetString(), StringComparison.Ordinal);
        Assert.Contains("did not receive", platformNotices.Single(static n => n.GetProperty("title").GetString()!.Contains("Isolated", StringComparison.Ordinal)).GetProperty("content").GetString(), StringComparison.Ordinal);

        var contosoReminder = await ReminderAsync(contoso);
        Assert.True(contosoReminder.GetProperty("isEnabled").GetBoolean());
        Assert.Equal([30, 7, 1], contosoReminder.GetProperty("days").EnumerateArray().Select(static d => d.GetInt32()).ToList());
        var sent = Assert.Single(contosoReminder.GetProperty("sent").EnumerateArray());
        Assert.Equal((7, 1, 1, JsonValueKind.Null), (sent.GetProperty("days").GetInt32(), sent.GetProperty("recipientCount").GetInt32(), sent.GetProperty("platformRecipientCount").GetInt32(), sent.GetProperty("errorCode").ValueKind));
        Assert.Equal(1, contosoReminder.GetProperty("nextDays").GetInt32());
        Assert.Equal(RuntimeErrors.TenantDatabaseNotReady, Assert.Single((await ReminderAsync(isolated)).GetProperty("sent").EnumerateArray()).GetProperty("errorCode").GetString());

        // 没送达的原因按查看人的区域翻译：作业写入时只存消息键与参数
        using (var request = BasicAppTestServer.Request(HttpMethod.Get, $"/api/tenants/{isolated}", null, platform))
        {
            request.Headers.AcceptLanguage.ParseAdd("zh-CN");
            var (_, localized) = await server.SendAsync(request);
            var reason = Assert.Single(localized.GetProperty("expiryReminder").GetProperty("sent").EnumerateArray()).GetProperty("errorMessage").GetString();
            Assert.Contains("独立数据库还没有初始化", reason);
        }

        var emptySent = Assert.Single((await ReminderAsync(empty)).GetProperty("sent").EnumerateArray());
        Assert.Equal(("TENANCY_VALIDATION_011", 0, 1), (emptySent.GetProperty("errorCode").GetString(), emptySent.GetProperty("recipientCount").GetInt32(), emptySent.GetProperty("platformRecipientCount").GetInt32()));
        var pausedReminder = await ReminderAsync(paused);
        Assert.Empty(pausedReminder.GetProperty("sent").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, pausedReminder.GetProperty("nextDays").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await ReminderAsync(forever)).ValueKind);
        var laterReminder = await ReminderAsync(later);
        Assert.Empty(laterReminder.GetProperty("sent").EnumerateArray());
        Assert.Equal(30, laterReminder.GetProperty("nextDays").GetInt32());

        // 再跑一轮：同一个到期时间的同一个点不再发
        Assert.True((await RunAsync()).IsSuccess);
        Assert.Single(await NoticesAsync(contosoAdmin, TenantExpiryReminderJob.TenantLink));
        Assert.Equal(4, (await NoticesAsync(platform, TenantExpiryReminderJob.PlatformLink)).Count);
        Assert.Single((await ReminderAsync(isolated)).GetProperty("sent").EnumerateArray());

        // 续期到 20 天后：按新的到期时间重新算，落进 30 天这个点再发一次；详情只列新到期时间下的
        var renewed = DateTimeOffset.UtcNow.AddDays(20);
        await SetExpiryAsync(contoso, "Contoso", renewed);
        Assert.True((await RunAsync()).IsSuccess);
        Assert.Contains(await NoticesAsync(contosoAdmin, TenantExpiryReminderJob.TenantLink), static n => n.GetProperty("title").GetString() == "Your tenant expires in 20 day(s)");
        Assert.Equal(2, (await NoticesAsync(contosoAdmin, TenantExpiryReminderJob.TenantLink)).Count);
        var renewedReminder = await ReminderAsync(contoso);
        Assert.Equal(30, Assert.Single(renewedReminder.GetProperty("sent").EnumerateArray()).GetProperty("days").GetInt32());
        Assert.Equal(7, renewedReminder.GetProperty("nextDays").GetInt32());
        Assert.True(Math.Abs((renewedReminder.GetProperty("nextAt").GetDateTimeOffset() - renewed.AddDays(-7)).TotalSeconds) < 1);
        Assert.Single(await NoticesAsync(fabrikamAdmin, TenantExpiryReminderJob.TenantLink));

        // 关掉之后再续期不发，详情不给下一个点
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, "tenancy.expiry-reminder", """{"isEnabled":false,"days":[30,7,1],"tenantRoleCodes":["admin"],"platformRoleCodes":["admin"],"email":true,"sms":false}""")).Status);
        await SetExpiryAsync(contoso, "Contoso", DateTimeOffset.UtcNow.AddDays(3));
        Assert.True((await RunAsync()).IsSuccess);
        Assert.Equal(2, (await NoticesAsync(contosoAdmin, TenantExpiryReminderJob.TenantLink)).Count);
        var disabled = await ReminderAsync(contoso);
        Assert.False(disabled.GetProperty("isEnabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, disabled.GetProperty("nextDays").ValueKind);

        // 打开但不抄送平台：租户照发，平台不再收到
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, "tenancy.expiry-reminder", """{"isEnabled":true,"days":[30,7,1],"tenantRoleCodes":["admin"],"platformRoleCodes":[],"email":false,"sms":false}""")).Status);
        Assert.True((await RunAsync()).IsSuccess);
        Assert.Contains(await NoticesAsync(contosoAdmin, TenantExpiryReminderJob.TenantLink), static n => n.GetProperty("title").GetString() == "Your tenant expires in 3 day(s)");
        Assert.Equal(5, (await NoticesAsync(platform, TenantExpiryReminderJob.PlatformLink)).Count);
        var quiet = Assert.Single((await ReminderAsync(contoso)).GetProperty("sent").EnumerateArray());
        Assert.Equal((7, 1, 0), (quiet.GetProperty("days").GetInt32(), quiet.GetProperty("recipientCount").GetInt32(), quiet.GetProperty("platformRecipientCount").GetInt32()));
    }

    /// <summary>
    /// 发给平台运营的一律投不进，租户那侧不受影响
    /// </summary>
    private sealed class PlatformRefusedInbox : IInboxDelivery
    {
        public Task<Result<int>> DeliverAsync(InvocationContext context, InboxMessage message)
            => Task.FromResult<Result<int>>(message.Link == TenantExpiryReminderJob.PlatformLink ? Error.Literal("TEST_UNAVAILABLE_001", "The platform inbox is down.") : 0);
    }

    [Fact]
    public async Task Reminder_IsNotSentToTheTenantAgain_WhenThePlatformNoticeFails()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite, configure: static builder => builder.Services.AddScoped<IInboxDelivery, PlatformRefusedInbox>());
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var platform = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (created, tenant) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", JsonSerializer.Serialize(new { tenantId = "contoso", name = "Contoso", expiresAt = DateTimeOffset.UtcNow.AddDays(5) }), platform));
        Assert.True(created.StatusCode == HttpStatusCode.Created, tenant.ToString());
        var id = tenant.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{id}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", platform))).Response.StatusCode);
        var admin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "contoso")).GetProperty("accessToken").GetString()!;

        async Task<Result> RunAsync() => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            await ctx.Services.GetRequiredService<TenantExpiryReminderJob>().RunAsync(JobRun.Create(new JobName(TenantExpiryReminderJob.Name), DateTimeOffset.UtcNow, JobTrigger.Manual), ctx));
        async Task<int> NoticesAsync()
        {
            var (_, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/inbox:list", """{"page":{"index":1,"size":100}}""", admin));
            return body.GetProperty("items").EnumerateArray().Count(static n => n.GetProperty("link").GetString() == TenantExpiryReminderJob.TenantLink);
        }

        // 平台那一条发不出：作业如实失败，租户已经收到的照记
        Assert.True((await RunAsync()).IsFailure);
        Assert.Equal(1, await NoticesAsync());
        var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/tenants/{id}", token: platform));
        var sent = Assert.Single(detail.GetProperty("expiryReminder").GetProperty("sent").EnumerateArray());
        Assert.Equal((1, 0, JsonValueKind.Null), (sent.GetProperty("recipientCount").GetInt32(), sent.GetProperty("platformRecipientCount").GetInt32(), sent.GetProperty("errorCode").ValueKind));

        // 下一轮不因为平台那一条没发出就再给租户发一遍
        Assert.True((await RunAsync()).IsSuccess);
        Assert.Equal(1, await NoticesAsync());
    }
}
