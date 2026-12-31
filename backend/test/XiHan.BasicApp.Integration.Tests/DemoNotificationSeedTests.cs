// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证消息中心的演示数据：通知公告、收件箱、平台群发、发送记录、模板与各渠道配置
/// </summary>
/// <remarks>
/// 种子都跑两遍：第二遍什么都不新增；访客会登录的账号不会被必读与登录弹窗拦住
/// </remarks>
public sealed class DemoNotificationSeedTests : IDisposable
{
    private const string AllRows = """{"page":{"index":1,"size":500}}""";

    private static readonly string[] _finalStates = ["Cancelled", "Failed", "Success"];

    // 访客会登录的账号
    private static readonly HashSet<string> _keyAccounts = ["superadmin", DemoRoster.AdminUserName, "manager", "lead", "hr", "platform.ops", "platform.support", "platform.audit"];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string? tenant = DemoRoster.TenantId, string password = DemoRoster.Password)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static Task<string> SuperAdminAsync(BasicAppTestServer server) => LoginAsync(server, "superadmin", null, "SuperAdmin@123");

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string path, string token, string body = AllRows)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, body, token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {json}");
        return [.. json.GetProperty("items").EnumerateArray()];
    }

    private static async Task<List<JsonElement>> ShowcaseAsync(BasicAppTestServer server, string which, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/inbox:{which}", token: token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{which}: {json}");
        return [.. json.GetProperty("items").EnumerateArray()];
    }

    private static string Text(JsonElement item, string field) => item.GetProperty(field).GetString()!;

    private static bool Has(JsonElement item, string field) => item.TryGetProperty(field, out var value) && value.ValueKind is not JsonValueKind.Null;

    private static JsonElement Titled(IEnumerable<JsonElement> items, string title) => Assert.Single(items, i => Text(i, "title") == title);

    private static HashSet<string> Distinct(IEnumerable<JsonElement> items, string field) => [.. items.Select(i => Text(i, field))];

    [Fact]
    public async Task Notifications_CoverEveryType_Priority_Target_AndState_OnBothSides()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, DemoRoster.AdminUserName);
        var superadmin = await SuperAdminAsync(server);
        var now = DateTimeOffset.UtcNow;

        // 演示租户：五种类型、四档优先级、四种定向；草稿、已发布、已过期与定时生效都有，撤回（删除）的不列出
        var demo = await ListAsync(server, "/api/notifications:list", admin);
        Assert.InRange(demo.Count, 10, 40);
        Assert.Equal(["Business", "Emergency", "Security", "System", "Todo"], Distinct(demo, "notificationType").Order(StringComparer.Ordinal));
        Assert.Equal(["High", "Low", "Normal", "Urgent"], Distinct(demo, "priority").Order(StringComparer.Ordinal));
        Assert.Equal(["All", "Department", "Role", "User"], Distinct(demo, "targetType").Order(StringComparer.Ordinal));
        var published = demo.Where(static n => n.GetProperty("isPublished").GetBoolean()).ToList();
        Assert.Contains(demo, static n => !n.GetProperty("isPublished").GetBoolean());
        Assert.Contains(published, n => Has(n, "expiresAt") && n.GetProperty("expiresAt").GetDateTimeOffset() < now);
        Assert.Contains(published, n => Has(n, "startsAt") && n.GetProperty("startsAt").GetDateTimeOffset() > now);
        Assert.All(published, static n => Assert.True(n.GetProperty("recipientCount").GetInt32() > 0, Text(n, "title")));
        Assert.All(published, n => Assert.InRange(n.GetProperty("publishedAt").GetDateTimeOffset(), now.AddDays(-180), now));
        foreach (var flag in new[] { "isBanner", "isPopup", "isMandatory", "needConfirm" })
        {
            Assert.Contains(published, n => n.GetProperty(flag).GetBoolean());
        }

        Assert.Contains(published, static n => n.GetProperty("deliveryChannels").EnumerateArray().Any(static c => c.GetString() == "Email"));
        Assert.Contains(published, static n => n.GetProperty("deliveryChannels").EnumerateArray().Any(static c => c.GetString() == "Sms"));
        Assert.DoesNotContain(demo, static n => Text(n, "title") == "研发部周会改期（误发）");

        // 按部门定向含下级部门：研发中心的通知到了前端组，没到人力资源部
        var review = Titled(published, "研发中心代码评审规范（第二版）");
        var recipients = await ListAsync(server, $"/api/notifications/{Text(review, "id")}:recipients", admin);
        var names = Distinct(recipients, "userName");
        Assert.Superset(new HashSet<string> { "manager", "lead", "zhangwei", "liuyang" }, names);
        Assert.DoesNotContain("hr", names);
        Assert.Equal(review.GetProperty("recipientCount").GetInt32(), recipients.Count);

        // 阅读情况有已读、未读、已确认与待确认
        var stats = await ReadStatsAsync(server, Text(Titled(published, "关于调整冬季考勤打卡时间的通知"), "id"), admin);
        Assert.True(stats.GetProperty("readCount").GetInt32() > 0);
        Assert.True(stats.GetProperty("unreadCount").GetInt32() > 0);
        Assert.True(stats.GetProperty("confirmedCount").GetInt32() > 0);
        Assert.True(stats.GetProperty("confirmedCount").GetInt32() < stats.GetProperty("readCount").GetInt32());

        // 平台一侧：自己发的与投给租户的都在，五种类型齐全，投给租户的三种目标都有
        var platform = await ListAsync(server, "/api/notifications:list", superadmin);
        Assert.InRange(platform.Count, 10, 40);
        Assert.Equal(["Business", "Emergency", "Security", "System", "Todo"], Distinct(platform, "notificationType").Order(StringComparer.Ordinal));
        Assert.Superset(new HashSet<string> { "All", "Role", "User", "AllTenants", "Editions", "Tenants" }, Distinct(platform, "targetType"));
        Assert.Contains(platform, static n => !n.GetProperty("isPublished").GetBoolean());
        Assert.DoesNotContain(platform, static n => Text(n, "title") == "平台维护时间调整（误发）");

        // 别的正常租户也有几条
        var sample = await ListAsync(server, "/api/notifications:list", await LoginAsync(server, DemoRoster.AdminUserName, "sample-tech"));
        Assert.Contains(sample, static n => Text(n, "title") == "客户资料保密规定");
    }

    [Fact]
    public async Task Inbox_HasEveryState_AndNeverBlocksTheAccountsVisitorsUse()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["demo/admin"] = await LoginAsync(server, DemoRoster.AdminUserName),
            ["demo/manager"] = await LoginAsync(server, "manager"),
            ["demo/lead"] = await LoginAsync(server, "lead"),
            ["demo/hr"] = await LoginAsync(server, "hr"),
            ["sample-tech/admin"] = await LoginAsync(server, DemoRoster.AdminUserName, "sample-tech"),
            ["trial/admin"] = await LoginAsync(server, DemoRoster.AdminUserName, "trial"),
            ["platform/superadmin"] = await SuperAdminAsync(server),
            ["platform/platform.ops"] = await LoginAsync(server, "platform.ops", null),
        };

        // 只读的演示环境里标不了已读：这些账号没有拦路的必读、没有要弹的登录弹窗
        var inboxes = new Dictionary<string, List<JsonElement>>(StringComparer.Ordinal);
        foreach (var (who, token) in tokens)
        {
            Assert.True((await ShowcaseAsync(server, "mandatory", token)).Count == 0, who);
            Assert.True((await ShowcaseAsync(server, "popups", token)).Count == 0, who);
            inboxes[who] = await ListAsync(server, "/api/inbox:list", token);
            Assert.True(inboxes[who].Count > 0, who);
        }

        // 主要账号的收件箱里未读、已读、待确认与已确认都有
        var demoItems = inboxes.Where(static p => p.Key.StartsWith("demo/", StringComparison.Ordinal)).SelectMany(static p => p.Value).ToList();
        Assert.Contains(demoItems, static i => Text(i, "status") == "Unread");
        Assert.Contains(demoItems, static i => Text(i, "status") == "Read" && i.GetProperty("needConfirm").GetBoolean() && !Has(i, "confirmedAt"));
        Assert.Contains(demoItems, static i => Has(i, "confirmedAt"));
        Assert.Contains(inboxes["demo/admin"], static i => Text(i, "status") == "Unread");
        Assert.Contains(inboxes["demo/admin"], static i => Text(i, "status") == "Read");
        Assert.Contains(inboxes["platform/superadmin"], static i => Text(i, "status") == "Unread");
        Assert.NotEmpty(await ListAsync(server, "/api/inbox:list", tokens["demo/lead"], """{"page":{"index":1,"size":200},"filters":[{"field":"pending","operator":"eq","value":"true"}]}"""));
        Assert.NotEmpty(await ShowcaseAsync(server, "banners", tokens["demo/admin"]));

        // 平台群发的副本落在各租户收件箱里，列表页不列出副本
        Assert.Contains(inboxes["trial/admin"], static i => Text(i, "title") == "试用即将到期：请及时续费");
        var policy = Titled(inboxes["sample-tech/admin"], "服务协议与隐私政策更新说明");
        Assert.True(Has(policy, "confirmedAt"));
        Assert.DoesNotContain(await ListAsync(server, "/api/notifications:list", tokens["demo/admin"]), static n => Text(n, "title") == "服务协议与隐私政策更新说明");

        // 其他成员照常：必读与登录弹窗有没读的
        var notices = await ListAsync(server, "/api/notifications:list", tokens["demo/admin"]);
        var pledge = Titled(notices, "信息安全承诺书签署（职能与业务部门）");
        var unread = await ListAsync(server, $"/api/notifications/{Text(pledge, "id")}:recipients", tokens["demo/admin"], """{"page":{"index":1,"size":200},"filter":"Unread"}""");
        Assert.NotEmpty(unread);
        Assert.DoesNotContain(unread, static r => _keyAccounts.Contains(Text(r, "userName")));
        var sunhao = await LoginAsync(server, "sunhao");
        Assert.Contains(await ShowcaseAsync(server, "popups", sunhao), static i => Text(i, "title") == "异地登录提醒：请确认是否本人操作");
    }

    [Fact]
    public async Task Broadcasts_ReachActiveTenants_RecordTheUnreachableOne_AndCountReaders()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var superadmin = await SuperAdminAsync(server);
        var platform = await ListAsync(server, "/api/notifications:list", superadmin);

        // 全部租户：正常的四家都送达，发布后到期的那家失败并留下原因
        var survey = Titled(platform, "年度服务满意度调查");
        var deliveries = await ListAsync(server, $"/api/notifications/{Text(survey, "id")}:tenant-deliveries", superadmin);
        Assert.Equal(["demo", "sample-tech", "startup", "trial"], deliveries.Where(static d => Text(d, "status") == "Delivered").Select(static d => Text(d, "tenantId")).Order(StringComparer.Ordinal));
        var failed = Assert.Single(deliveries, static d => Text(d, "status") == "Failed");
        Assert.Equal("edu", Text(failed, "tenantId"));
        Assert.True(Has(failed, "errorCode") && Has(failed, "errorMessage"));
        Assert.All(deliveries.Where(static d => Text(d, "status") == "Delivered"), static d => Assert.True(d.GetProperty("recipientCount").GetInt32() > 0));
        Assert.Equal(deliveries.Sum(static d => d.GetProperty("recipientCount").GetInt32()), survey.GetProperty("recipientCount").GetInt32());
        var stats = await ReadStatsAsync(server, Text(survey, "id"), superadmin);
        Assert.True(stats.GetProperty("readCount").GetInt32() > 0);
        Assert.Equal(1, stats.GetProperty("tenants").GetProperty("failed").GetInt32());

        // 按套餐只到专业版与企业版（停用的零售集团不在），指定租户只到试用客户
        var feature = Titled(platform, "新功能上线：数据大屏与报表中心");
        Assert.Equal(["demo", "sample-tech"], (await ListAsync(server, $"/api/notifications/{Text(feature, "id")}:tenant-deliveries", superadmin)).Select(static d => Text(d, "tenantId")).Order(StringComparer.Ordinal));
        var trial = Titled(platform, "试用即将到期：请及时续费");
        var trialDelivery = Assert.Single(await ListAsync(server, $"/api/notifications/{Text(trial, "id")}:tenant-deliveries", superadmin));
        Assert.Equal(("trial", 1), (Text(trialDelivery, "tenantId"), trialDelivery.GetProperty("recipientCount").GetInt32()));
        Assert.Contains(platform, static n => Text(n, "targetType") == "Editions" && !n.GetProperty("isPublished").GetBoolean());
    }

    [Fact]
    public async Task Messages_Templates_AndChannels_AreSeeded_InFinalStates_WithPlaceholderSecrets()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, DemoRoster.AdminUserName);
        var superadmin = await SuperAdminAsync(server);
        var notices = await ListAsync(server, "/api/notifications:list", admin);

        // 邮件：成功、失败（带原因）、已取消都有，没有排队中或发送中（发送循环不会去发）；收件人是演示邮箱
        foreach (var token in new[] { admin, superadmin })
        {
            var emails = await ListAsync(server, "/api/emails:list", token);
            Assert.Equal(_finalStates, Distinct(emails, "status").Order(StringComparer.Ordinal));
            Assert.All(emails.Where(static e => Text(e, "status") == "Failed"), static e => Assert.True(Has(e, "errorMessage")));
            Assert.All(emails, static e => Assert.EndsWith(".example.com", Text(e, "toEmail"), StringComparison.Ordinal));

            var sms = await ListAsync(server, "/api/sms:list", token);
            Assert.Equal(_finalStates, Distinct(sms, "status").Order(StringComparer.Ordinal));
            Assert.All(sms.Where(static s => Text(s, "status") == "Failed"), static s => Assert.True(Has(s, "errorMessage")));
        }

        // 通知扇出的邮件与短信对得上那条通知；验证码发完不留正文
        var demoEmails = await ListAsync(server, "/api/emails:list", admin);
        Assert.Contains(demoEmails, static e => Text(e, "status") == "Success" && e.GetProperty("attempts").GetInt32() > 1);
        var winter = Titled(notices, "关于调整冬季考勤打卡时间的通知");
        var fanout = demoEmails.Where(e => Has(e, "businessId") && Text(e, "businessId") == Text(winter, "id")).ToList();
        Assert.NotEmpty(fanout);
        Assert.All(fanout, static e => Assert.Equal(("notification", "email-notification"), (Text(e, "businessType"), Text(e, "templateCode"))));
        Assert.All(fanout, static e => Assert.Contains("【演示租户】", Text(e, "subject"), StringComparison.Ordinal));
        Assert.All(demoEmails.Where(static e => Has(e, "businessType") && Text(e, "businessType") == "identity.verification"), static e => Assert.False(Has(e, "content") && Text(e, "content").Length > 0));
        var demoSms = await ListAsync(server, "/api/sms:list", admin);
        var typhoon = Titled(notices, "台风预警：明日全员居家办公");
        Assert.Contains(demoSms, s => Has(s, "businessId") && Text(s, "businessId") == Text(typhoon, "id"));

        // 短信连同模板参数一起存：平台品牌名只在本地渲染用，存了会当成模板变量发给云厂商
        var stored = await SettingsTestHost.InvokeAsync(server, null, static async ctx => await ctx.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysSms)).Queryable<SysSms>().Where(static s => s.TemplateParams != null).ToListAsync(ctx.CancellationToken));
        Assert.NotEmpty(stored);
        Assert.All(stored, static s => Assert.False(JsonElement.Parse(s.TemplateParams!).TryGetProperty("brand", out _)));

        // 模板：租户覆盖平台同编码的、自己的与停用的都有
        var templates = await ListAsync(server, "/api/message-templates:list", admin);
        var own = templates.Where(static t => !t.GetProperty("isPlatform").GetBoolean()).ToList();
        Assert.Contains(own, static t => Text(t, "code") == "email-notification");
        Assert.All(own, static t => Assert.Equal("zh-CN", Text(t, "language")));
        Assert.Contains(own, static t => Text(t, "code") == "demo-weekly-report");
        Assert.Contains(own, static t => Text(t, "code") == "demo-release-bot");
        Assert.Contains(own, static t => !t.GetProperty("isEnabled").GetBoolean());
        Assert.Contains(await ListAsync(server, "/api/message-templates:list", superadmin), static t => !t.GetProperty("isEnabled").GetBoolean());

        // 配置：两侧都有启用、停用与缺省；每侧（机器人每个服务商）只有一个缺省，缺省都启用；密钥只是占位、不回显
        foreach (var token in new[] { admin, superadmin })
        {
            var mail = await ListAsync(server, "/api/email-configs:list", token);
            Assert.Single(mail, static c => c.GetProperty("isDefault").GetBoolean());
            Assert.Contains(mail, static c => !c.GetProperty("isEnabled").GetBoolean());
            Assert.All(mail, static c => Assert.EndsWith(".invalid", Text(c, "smtpHost"), StringComparison.Ordinal));
            Assert.All(mail.Where(static c => c.GetProperty("isDefault").GetBoolean()), static c => Assert.True(c.GetProperty("isEnabled").GetBoolean() && c.GetProperty("hasPassword").GetBoolean()));

            var sms = await ListAsync(server, "/api/sms-configs:list", token);
            var smsDefault = Assert.Single(sms, static c => c.GetProperty("isDefault").GetBoolean());
            Assert.False(Has(smsDefault, "templateMap"));
            Assert.Contains(sms, static c => !c.GetProperty("isEnabled").GetBoolean());

            var bots = await ListAsync(server, "/api/bot-configs:list", token);
            Assert.All(bots.Where(static c => c.GetProperty("isDefault").GetBoolean()).GroupBy(static c => Text(c, "provider")), static g => Assert.Single(g));
            Assert.Contains(bots, static c => !c.GetProperty("isEnabled").GetBoolean());
            Assert.All(bots, static c => Assert.Matches(@"^https://(oapi\.dingtalk\.com|open\.feishu\.cn|qyapi\.weixin\.qq\.com)/\*\*\*$", Text(c, "webhookUrl")));
        }

        // Telegram 机器人：启用的那个没有广播群，停用的才有
        var telegram = await ListAsync(server, "/api/telegram-bots:list", superadmin);
        Assert.Equal(3, telegram.Count);
        Assert.All(telegram, static b => Assert.True(b.GetProperty("hasToken").GetBoolean()));
        Assert.All(telegram.Where(static b => b.GetProperty("isEnabled").GetBoolean()), static b => Assert.False(Has(b, "broadcastChatIds")));
        Assert.Contains(telegram, static b => !b.GetProperty("isEnabled").GetBoolean() && Has(b, "broadcastChatIds"));

        // 中转规则：启用与停用的都有，都挂在演示机器人上
        var relays = await ListAsync(server, "/api/telegram-relay-rules:list", superadmin);
        Assert.Equal(3, relays.Count);
        Assert.Contains(relays, static r => !r.GetProperty("isEnabled").GetBoolean());
        Assert.All(relays, r => Assert.Contains(telegram, b => Text(b, "id") == Text(r, "botId")));
    }

    [Fact]
    public async Task ChatBindings_FollowTheExternalParties_AndReseedingWritesNothingNew()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, DemoRoster.AdminUserName);
        var superadmin = await SuperAdminAsync(server);
        // 身份演示种子写了外部主体，群绑定随之写出（每侧至多五个主体）：已生效、等确认、绑定码未用都有
        var bindings = await ListAsync(server, "/api/telegram-chat-bindings:list", admin);
        Assert.Equal(5, bindings.Count);
        Assert.Equal(["Active", "AwaitingConfirmation", "CodeIssued"], Distinct(bindings, "status").Order(StringComparer.Ordinal));
        Assert.All(bindings, static b => Assert.Equal("identity.external-party", Text(b, "ownerKind")));

        // 再跑一遍什么都不新增
        var before = await CountsAsync(server, admin, superadmin);
        await server.RunSeedersAsync();
        Assert.Equal(before, await CountsAsync(server, admin, superadmin));
    }

    private static async Task<JsonElement> ReadStatsAsync(BasicAppTestServer server, string id, string token)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/notifications/{id}:read-stats", token: token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
        return body;
    }

    private static async Task<string> CountsAsync(BasicAppTestServer server, string admin, string superadmin)
    {
        var counts = new List<string>();
        foreach (var token in new[] { admin, superadmin })
        {
            foreach (var path in new[] { "notifications", "emails", "sms", "message-templates", "email-configs", "sms-configs", "bot-configs", "telegram-chat-bindings" })
            {
                counts.Add($"{path}={(await ListAsync(server, $"/api/{path}:list", token)).Count}");
            }

            // 收件箱只数种子写的通知：流程待办与登录提醒由事件异步写入，种子跑完时还在陆续到
            var seeded = (await ListAsync(server, "/api/notifications:list", token)).Select(static n => Text(n, "id")).ToHashSet(StringComparer.Ordinal);
            counts.Add($"inbox={(await ListAsync(server, "/api/inbox:list", token)).Count(i => seeded.Contains(Text(i, "notificationId")))}");
        }

        counts.Add($"telegram-bots={(await ListAsync(server, "/api/telegram-bots:list", superadmin)).Count}");
        counts.Add($"telegram-relay-rules={(await ListAsync(server, "/api/telegram-relay-rules:list", superadmin)).Count}");
        var survey = Titled(await ListAsync(server, "/api/notifications:list", superadmin), "年度服务满意度调查");
        counts.Add($"survey={survey.GetProperty("recipientCount").GetInt32()}");
        return string.Join(", ", counts);
    }
}
