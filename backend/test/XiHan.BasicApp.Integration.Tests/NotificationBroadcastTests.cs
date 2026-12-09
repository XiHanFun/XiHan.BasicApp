// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Jobs;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证平台向租户群发通知
/// </summary>
/// <remarks>
/// 平台把通知投给全部租户、按套餐或指定的租户，发布只记逐租户的投递，由投递作业进各租户建副本、展开收件箱；共享库与独立库的租户都收到，独立库未就绪的记为失败、其他照常送达，就绪后可重投
/// 租户里只有收件箱看得到，通知管理里看不到副本，别的租户看不到；可只发给各租户的管理员；已读与确认由统计作业汇总回平台；删除群发即撤回，作业进各租户删副本
/// 只有平台一侧能投给租户，另要群发权限；群发不能走机器人渠道，不能逐人提醒或列接收人
/// </remarks>
public sealed class NotificationBroadcastTests : IDisposable
{
    private const string Password = "Pass@123456";

    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(90);

    private static readonly string[] _botChannels = ["InApp", "Bot"];

    private static readonly string[] _opsPermissions = ["notification.notifications.read", "notification.notifications.create", "notification.notifications.publish"];

    private static readonly string[] _pendingTenant = ["pending"];

    // 独立库要另外的库文件，固定在 SQLite 上跑
    private readonly SqliteDatabase _database = new();
    private readonly SqliteDatabase _readyDatabase = new();
    private readonly SqliteDatabase _pendingDatabase = new();

    public void Dispose()
    {
        _database.Dispose();
        _readyDatabase.Dispose();
        _pendingDatabase.Dispose();
    }

    [Fact]
    public async Task Broadcast_ReachesSharedAndIsolatedTenants_RecordsUnreadyOnes_AndWithdrawsOnDelete()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite);
        await server.RunSeedersAsync();
        var platform = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var enterprise = await EditionsTests.EditionIdAsync(server, platform, "enterprise");
        var free = await EditionsTests.EditionIdAsync(server, platform, "free");

        async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string path, object? body, string token)
        {
            var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : body as string ?? JsonSerializer.Serialize(body), token));
            return (response.StatusCode, json);
        }

        async Task<string> TenantAsync(string tenantId, string editionId, SqliteDatabase? isolated = null, bool ready = true)
        {
            var (created, body) = await SendAsync(HttpMethod.Post, "/api/tenants", new { tenantId, name = tenantId.ToUpperInvariant(), editionId }, platform);
            Assert.True(created == HttpStatusCode.Created, body.ToString());
            var id = body.GetProperty("id").GetString()!;
            if (isolated is not null)
            {
                Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/tenants/{id}:configure-database", new { isolationMode = "Database", connectionString = isolated.ConnectionString, databaseProvider = "sqlite" }, platform)).Status);
                if (!ready)
                {
                    return id;
                }

                Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/tenants/{id}:initialize-database", "{}", platform)).Status);
            }

            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/tenants/{id}:initialize-admin", new { userName = "admin", password = Password }, platform)).Status);
            return id;
        }

        async Task<string> LoginAsync(string userName, string? tenant)
            => (await AuthFlowTests.LoginAsync(server, userName, Password, tenant)).GetProperty("accessToken").GetString()!;

        async Task<string> CreateAsync(object request, string? token = null)
        {
            var (created, body) = await SendAsync(HttpMethod.Post, "/api/notifications", request, token ?? platform);
            Assert.True(created == HttpStatusCode.Created, body.ToString());
            return body.GetProperty("id").GetString()!;
        }

        async Task<JsonElement> PublishAsync(string id)
        {
            var (published, body) = await SendAsync(HttpMethod.Post, $"/api/notifications/{id}:publish", "{}", platform);
            Assert.True(published == HttpStatusCode.OK, body.ToString());
            return body;
        }

        async Task<Dictionary<string, JsonElement>> DeliveriesAsync(string id)
        {
            var (listed, body) = await SendAsync(HttpMethod.Post, $"/api/notifications/{id}:tenant-deliveries", new { page = new { index = 1, size = 100 } }, platform);
            Assert.True(listed == HttpStatusCode.OK, body.ToString());
            return body.GetProperty("items").EnumerateArray().ToDictionary(static d => d.GetProperty("tenantId").GetString()!);
        }

        // 投递在作业里做：发布、重投提交后立即入队，等到没有排队中的
        async Task<Dictionary<string, JsonElement>> SettledAsync(string id)
        {
            using var timeout = new CancellationTokenSource(_wait);
            while (true)
            {
                var deliveries = await DeliveriesAsync(id);
                if (deliveries.Values.All(static d => d.GetProperty("status").GetString() != "Pending"))
                {
                    return deliveries;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(500), timeout.Token);
            }
        }

        async Task<List<JsonElement>> InboxAsync(string token, string title)
        {
            var (status, body) = await SendAsync(HttpMethod.Post, "/api/inbox:list", """{"page":{"index":1,"size":100}}""", token);
            Assert.True(status == HttpStatusCode.OK, body.ToString());
            return body.GetProperty("items").EnumerateArray().Where(n => n.GetProperty("title").GetString() == title).ToList();
        }

        string Code(JsonElement body) => body.GetProperty("code").GetString()!;

        await TenantAsync("contoso", enterprise);
        var fabrikam = await TenantAsync("fabrikam", free);
        await TenantAsync("iso", enterprise, _readyDatabase);
        var pending = await TenantAsync("pending", enterprise, _pendingDatabase, ready: false);
        var contosoAdmin = await LoginAsync("admin", "contoso");
        var (carolCreated, carolBody) = await SendAsync(HttpMethod.Post, "/api/users", new { userName = "carol", displayName = "Carol", password = Password }, contosoAdmin);
        Assert.True(carolCreated == HttpStatusCode.Created, carolBody.ToString());
        var carol = await LoginAsync("carol", "contoso");
        var fabrikamAdmin = await LoginAsync("admin", "fabrikam");
        var isoAdmin = await LoginAsync("admin", "iso");

        // 只有平台一侧能投给租户，另要群发权限；不能走机器人渠道
        var (tenantSide, tenantSideBody) = await SendAsync(HttpMethod.Post, "/api/notifications", new { title = "x", targetType = "AllTenants" }, contosoAdmin);
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_019"), (tenantSide, Code(tenantSideBody)));
        var (bot, botBody) = await SendAsync(HttpMethod.Post, "/api/notifications", new { title = "x", targetType = "AllTenants", deliveryChannels = _botChannels }, platform);
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_020"), (bot, Code(botBody)));
        var (opsCreated, opsBody) = await SendAsync(HttpMethod.Post, "/api/users", new { userName = "ops", displayName = "Ops", password = Password }, platform);
        Assert.True(opsCreated == HttpStatusCode.Created, opsBody.ToString());
        var opsId = opsBody.GetProperty("id").GetString()!;
        await server.SeedAsync([], [.. _opsPermissions.Select(code => new PermissionGrant { Subject = GrantSubject.ForUser(opsId), Permission = code })]);
        var ops = TestTokens.Issue(opsId, null);
        var (denied, deniedBody) = await SendAsync(HttpMethod.Post, "/api/notifications", new { title = "x", targetType = "AllTenants" }, ops);
        Assert.Equal((HttpStatusCode.Forbidden, "NOTIFICATION_DENIED_003"), (denied, Code(deniedBody)));
        var unknown = await CreateAsync(new { title = "Unknown", targetType = "Editions", targetIds = new[] { Guid.NewGuid() } });
        var (unknownPublished, unknownBody) = await SendAsync(HttpMethod.Post, $"/api/notifications/{unknown}:publish", "{}", platform);
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_021"), (unknownPublished, Code(unknownBody)));
        var (opsPublish, opsPublishBody) = await SendAsync(HttpMethod.Post, $"/api/notifications/{unknown}:publish", "{}", ops);
        Assert.Equal((HttpStatusCode.Forbidden, "NOTIFICATION_DENIED_003"), (opsPublish, Code(opsPublishBody)));

        // 全部租户：发布只排队，作业逐家送达；共享库与就绪的独立库都收到，未就绪的记下原因，不拖累其他
        var all = await CreateAsync(new { title = "Platform upgrade", content = "Tonight", targetType = "AllTenants", needConfirm = true });
        var published = await PublishAsync(all);
        Assert.Equal(0, published.GetProperty("recipientCount").GetInt32());
        Assert.Equal(4, published.GetProperty("tenantCount").GetInt32());
        var settled = await SettledAsync(all);
        Assert.Equal(("Delivered", 2), (settled["contoso"].GetProperty("status").GetString(), settled["contoso"].GetProperty("recipientCount").GetInt32()));
        Assert.Equal(("Delivered", 1), (settled["fabrikam"].GetProperty("status").GetString(), settled["fabrikam"].GetProperty("recipientCount").GetInt32()));
        Assert.Equal(("Delivered", 1), (settled["iso"].GetProperty("status").GetString(), settled["iso"].GetProperty("recipientCount").GetInt32()));
        Assert.Equal(("Failed", RuntimeErrors.TenantDatabaseNotReady), (settled["pending"].GetProperty("status").GetString(), settled["pending"].GetProperty("errorCode").GetString()));
        var (_, failedFirst) = await SendAsync(HttpMethod.Post, $"/api/notifications/{all}:tenant-deliveries", new { status = "Failed" }, platform);
        Assert.Contains("pending", failedFirst.GetProperty("items").EnumerateArray().Select(static d => d.GetProperty("tenantId").GetString()));
        Assert.DoesNotContain("contoso", failedFirst.GetProperty("items").EnumerateArray().Select(static d => d.GetProperty("tenantId").GetString()));

        // 失败原因按查看人的区域翻译：作业写入时只存消息键与参数
        using (var request = BasicAppTestServer.Request(HttpMethod.Post, $"/api/notifications/{all}:tenant-deliveries", """{"status":"Failed"}""", platform))
        {
            request.Headers.AcceptLanguage.ParseAdd("zh-CN");
            var (_, localized) = await server.SendAsync(request);
            var reason = Assert.Single(localized.GetProperty("items").EnumerateArray()).GetProperty("errorMessage").GetString();
            Assert.Equal("租户 'pending' 的独立数据库还没有初始化，暂时不能使用，请联系管理员。", reason);
        }

        // 租户里只有收件箱看得到：通知管理里没有副本，按副本 ID 也取不到；别的租户看不到这家的条目
        var carolItem = Assert.Single(await InboxAsync(carol, "Platform upgrade"));
        Assert.Single(await InboxAsync(contosoAdmin, "Platform upgrade"));
        Assert.Single(await InboxAsync(fabrikamAdmin, "Platform upgrade"));
        Assert.Single(await InboxAsync(isoAdmin, "Platform upgrade"));
        var copy = carolItem.GetProperty("notificationId").GetString()!;
        var (_, managed) = await SendAsync(HttpMethod.Post, "/api/notifications:list", """{"page":{"index":1,"size":100}}""", contosoAdmin);
        Assert.DoesNotContain(managed.GetProperty("items").EnumerateArray(), static n => n.GetProperty("title").GetString() == "Platform upgrade");
        Assert.Equal("NOTIFICATION_NOTFOUND_001", Code((await SendAsync(HttpMethod.Get, $"/api/notifications/{copy}", null, contosoAdmin)).Body));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"/api/inbox/{carolItem.GetProperty("id").GetString()}:confirm", "{}", fabrikamAdmin)).Status);

        // 群发不在平台这边逐人提醒、列接收人
        Assert.Equal("NOTIFICATION_CONFLICT_013", Code((await SendAsync(HttpMethod.Post, $"/api/notifications/{all}:remind", "{}", platform)).Body));
        Assert.Equal("NOTIFICATION_CONFLICT_013", Code((await SendAsync(HttpMethod.Post, $"/api/notifications/{all}:recipients", "{}", platform)).Body));

        // 已读与确认由统计作业进各租户数，汇总回平台
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/inbox/{carolItem.GetProperty("id").GetString()}:confirm", "{}", carol)).Status);
        var counted = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            await ctx.Services.GetRequiredService<BroadcastStatsJob>().RunAsync(JobRun.Create(new JobName(BroadcastStatsJob.Name), DateTimeOffset.UtcNow, JobTrigger.Manual), ctx));
        Assert.True(counted.IsSuccess, counted.Error?.Code);
        var (_, stats) = await SendAsync(HttpMethod.Get, $"/api/notifications/{all}:read-stats", null, platform);
        Assert.Equal((4, 1, 3, 1), (stats.GetProperty("recipientCount").GetInt32(), stats.GetProperty("readCount").GetInt32(), stats.GetProperty("unreadCount").GetInt32(), stats.GetProperty("confirmedCount").GetInt32()));
        var summary = stats.GetProperty("tenants");
        Assert.Equal((3, 1, 0), (summary.GetProperty("delivered").GetInt32(), summary.GetProperty("failed").GetInt32(), summary.GetProperty("pending").GetInt32()));
        Assert.Equal(JsonValueKind.String, summary.GetProperty("statsAt").ValueKind);
        var contosoRow = (await DeliveriesAsync(all))["contoso"];
        Assert.Equal((1, 1), (contosoRow.GetProperty("readCount").GetInt32(), contosoRow.GetProperty("confirmedCount").GetInt32()));
        Assert.Equal(4, (await SendAsync(HttpMethod.Get, $"/api/notifications/{all}", null, platform)).Body.GetProperty("recipientCount").GetInt32());

        // 独立库就绪后重投失败的那家
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/tenants/{pending}:initialize-database", "{}", platform)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/tenants/{pending}:initialize-admin", new { userName = "admin", password = Password }, platform)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, $"/api/notifications/{all}:redeliver", "{}", ops)).Status);
        var (redelivered, redeliveredBody) = await SendAsync(HttpMethod.Post, $"/api/notifications/{all}:redeliver", new { tenantIds = _pendingTenant }, platform);
        Assert.Equal((HttpStatusCode.OK, 1), (redelivered, redeliveredBody.GetProperty("tenantCount").GetInt32()));
        Assert.Equal(("Delivered", 1), ((await SettledAsync(all))["pending"].GetProperty("status").GetString(), (await DeliveriesAsync(all))["pending"].GetProperty("recipientCount").GetInt32()));
        Assert.Single(await InboxAsync(await LoginAsync("admin", "pending"), "Platform upgrade"));

        // 按套餐、只发给管理员：企业版的几家各自的管理员收到，普通成员与别的套餐收不到
        var admins = await CreateAsync(new { title = "Enterprise admins", targetType = "Editions", targetIds = new[] { enterprise }, tenantAudience = "Admins" });
        Assert.Equal(3, (await PublishAsync(admins)).GetProperty("tenantCount").GetInt32());
        var byEdition = await SettledAsync(admins);
        Assert.Equal(["contoso", "iso", "pending"], byEdition.Keys.Order(StringComparer.Ordinal).ToList());
        Assert.All(byEdition.Values, static d => Assert.Equal(("Delivered", 1), (d.GetProperty("status").GetString(), d.GetProperty("recipientCount").GetInt32())));
        Assert.Single(await InboxAsync(contosoAdmin, "Enterprise admins"));
        Assert.Empty(await InboxAsync(carol, "Enterprise admins"));
        Assert.Empty(await InboxAsync(fabrikamAdmin, "Enterprise admins"));

        // 指定租户
        var chosen = await CreateAsync(new { title = "Fabrikam only", targetType = "Tenants", targetIds = new[] { fabrikam } });
        Assert.Equal(["fabrikam"], (await SettledAsync((await PublishAsync(chosen)).GetProperty("id").GetString()!)).Keys.ToList());
        Assert.Single(await InboxAsync(fabrikamAdmin, "Fabrikam only"));
        Assert.Empty(await InboxAsync(contosoAdmin, "Fabrikam only"));

        // 不是群发的没有逐租户的投递
        var local = await CreateAsync(new { title = "Platform only" });
        await PublishAsync(local);
        Assert.Equal("NOTIFICATION_CONFLICT_012", Code((await SendAsync(HttpMethod.Post, $"/api/notifications/{local}:tenant-deliveries", "{}", platform)).Body));
        Assert.Equal("NOTIFICATION_CONFLICT_012", Code((await SendAsync(HttpMethod.Post, $"/api/notifications/{local}:redeliver", "{}", platform)).Body));

        // 删除即撤回：作业进各租户删副本与收件箱，投递记为已撤回
        Assert.Empty((await SendAsync(HttpMethod.Delete, $"/api/notifications?ids={all}", null, platform)).Body.GetProperty("failed").EnumerateArray());
        var allId = Guid.Parse(all);
        async Task<List<NotificationTenantDeliveryStatus>> StatusesAsync() => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            await ctx.Services.GetRequiredService<SideRows>().Query<SysNotificationTenantDelivery>(SideRows.SideOf(ctx)).Where(d => d.NotificationId == allId).Select(d => d.Status).ToListAsync());
        using (var timeout = new CancellationTokenSource(_wait))
        {
            while ((await StatusesAsync()).Any(static s => s != NotificationTenantDeliveryStatus.Withdrawn))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), timeout.Token);
            }
        }

        Assert.Equal(4, (await StatusesAsync()).Count);
        Assert.Empty(await InboxAsync(carol, "Platform upgrade"));
        Assert.Empty(await InboxAsync(isoAdmin, "Platform upgrade"));
        Assert.Empty(await InboxAsync(fabrikamAdmin, "Platform upgrade"));
        Assert.Single(await InboxAsync(fabrikamAdmin, "Fabrikam only"));
    }
}
