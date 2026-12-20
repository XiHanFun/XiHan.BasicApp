// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证开放平台的演示种子
/// </summary>
/// <remarks>
/// 覆盖 OAuth 应用、签名密钥、授权同意、Webhook 订阅、投递记录与入站 Webhook
/// 看 <c>BasicApp:Seed:EnableDemoData</c>，打开才写，每页都有数据、各种状态都有、彼此对得上
/// 只首写：再跑不重复、删掉的不补；投递记录只有终态，种子本身不发出任何推送
/// </remarks>
public sealed class DemoOpenPlatformSeedTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// 记下每次出站推送的假接收方
    /// </summary>
    private sealed class Recorder : HttpMessageHandler
    {
        private readonly ConcurrentQueue<Uri> _received = new();

        public IReadOnlyList<Uri> All => [.. _received];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _received.Enqueue(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<JsonElement> ListAsync(BasicAppTestServer server, string path, string token, string body = """{"page":{"index":1,"size":100}}""")
    {
        var (response, page) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, body, token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, page.GetRawText());
        return page;
    }

    private static List<JsonElement> Items(JsonElement page) => [.. page.GetProperty("items").EnumerateArray()];

    private static HashSet<string> Strings(IEnumerable<JsonElement> items, string field) => [.. items.Select(i => i.GetProperty(field).GetString()!)];

    private static JsonElement One(IEnumerable<JsonElement> items, string field, string value) => items.Single(i => i.GetProperty(field).GetString() == value);

    [Fact]
    public async Task OAuth_AppsKeysAndConsents_CoverEveryState_AndAreWrittenOnce()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        // 对外约定的四个 ClientId：开放接口调用日志按它们对得上
        var apps = Items(await ListAsync(server, "/api/oauth-apps:list", platform));
        Assert.InRange(apps.Count, 10, 30);
        Assert.Equal("客户门户", One(apps, "clientId", "demo-portal").GetProperty("appName").GetString());
        Assert.True(One(apps, "clientId", "demo-portal").GetProperty("isEnabled").GetBoolean());
        Assert.True(One(apps, "clientId", "demo-erp").GetProperty("isEnabled").GetBoolean());
        var bi = One(apps, "clientId", "demo-bi");
        Assert.True(bi.GetProperty("isEnabled").GetBoolean());
        Assert.Equal(["openid", "profile"], bi.GetProperty("scopes").EnumerateArray().Select(static s => s.GetString()).Order(StringComparer.Ordinal));
        Assert.False(One(apps, "clientId", "demo-legacy").GetProperty("isEnabled").GetBoolean());
        Assert.Equal(["Desktop", "Mobile", "Service", "Web"], Strings(apps, "appType").Order(StringComparer.Ordinal));
        Assert.Equal(["Confidential", "Public"], Strings(apps, "clientType").Order(StringComparer.Ordinal));
        // 个人应用归在注册地对应的人名下，平台与演示租户的都有
        var personal = apps.Where(static a => a.GetProperty("ownerUserId").ValueKind != JsonValueKind.Null).ToList();
        Assert.Contains(personal, static a => a.GetProperty("ownerUserName").GetString() == "lead");
        Assert.Contains(personal, static a => a.GetProperty("ownerUserName").GetString() == "platform.ops");
        // 回调地址都是占位域名或本机回环
        Assert.All(apps.SelectMany(static a => a.GetProperty("redirectUris").EnumerateArray()), static uri => Assert.Matches(@"^(https://[a-z0-9.-]+\.example\.com/|http://(127\.0\.0\.1|localhost):\d+/|com\.example\.)", uri.GetString()!));

        // 签名密钥四种状态各一把
        var (keysResponse, keys) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/oauth-signing-keys", token: platform));
        Assert.Equal(HttpStatusCode.OK, keysResponse.StatusCode);
        Assert.Equal(["Pending", "Retained", "Retired", "Signing"], Strings(keys.GetProperty("items").EnumerateArray(), "status").Order(StringComparer.Ordinal));

        // 授权同意：演示管理员授权过的应用都在列表里
        var (_, consents) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/oauth-consents", token: admin));
        var consented = Strings(consents.GetProperty("items").EnumerateArray(), "clientId");
        Assert.Equal(["demo-bi", "demo-helpdesk", "demo-mobile", "demo-portal"], consented.Order(StringComparer.Ordinal));
        Assert.All(consents.GetProperty("items").EnumerateArray(), static c => Assert.Contains("openid", c.GetProperty("scopes").EnumerateArray().Select(static s => s.GetString())));

        // 删掉一个，再跑种子：不补、不重复，签名密钥也不再加
        var legacyId = One(apps, "clientId", "demo-legacy").GetProperty("id").GetString();
        var (deleted, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/oauth-apps?ids={legacyId}", token: platform));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        await server.RunSeedersAsync();
        var again = Items(await ListAsync(server, "/api/oauth-apps:list", platform));
        Assert.Equal(apps.Count - 1, again.Count);
        Assert.DoesNotContain(again, static a => a.GetProperty("clientId").GetString() == "demo-legacy");
        var (_, keysAgain) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/oauth-signing-keys", token: platform));
        Assert.Equal(keys.GetProperty("items").GetArrayLength(), keysAgain.GetProperty("items").GetArrayLength());
        var (_, consentsAgain) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/oauth-consents", token: admin));
        Assert.Equal(consents.GetProperty("items").GetArrayLength(), consentsAgain.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Webhooks_CoverEveryState_OnBothSides_OnlyTerminal_AndNeverCallOut()
    {
        var recorder = new Recorder();
        await using var server = await BasicAppTestServer.StartAsync(
            _database.ConnectionString,
            settings: [new("BasicApp:Seed:EnableDemoData", "true")],
            configure: builder => builder.Services.PostConfigure<HttpClientFactoryOptions>(WebhookSender.HttpClientName, options => options.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = recorder)));
        await server.RunSeedersAsync();
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        var failures = new HashSet<string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, (int Subscriptions, int Deliveries)>(StringComparer.Ordinal);
        foreach (var (side, token) in new[] { ("platform", platform), ("demo", admin) })
        {
            var subscriptions = Items(await ListAsync(server, "/api/webhook-subscriptions:list", token));
            Assert.Equal(["AutoDisabled", "Disabled", "Enabled"], Strings(subscriptions, "status").Order(StringComparer.Ordinal));
            Assert.All(subscriptions, static s => Assert.Matches(@"^https://[a-z0-9-]+\.example\.com/", s.GetProperty("url").GetString()!));
            // 自动停用的连续失败到了阈值，并记着停用时间
            Assert.All(subscriptions.Where(static s => s.GetProperty("status").GetString() == "AutoDisabled"), static s =>
            {
                Assert.True(s.GetProperty("consecutiveFailures").GetInt32() >= s.GetProperty("failureThreshold").GetInt32());
                Assert.NotEqual(JsonValueKind.Null, s.GetProperty("autoDisabledAt").ValueKind);
            });

            var page = await ListAsync(server, "/api/webhook-deliveries:list", token);
            var deliveries = Items(page);
            Assert.Equal(page.GetProperty("total").GetInt32(), deliveries.Count);
            Assert.InRange(deliveries.Count, 10, 100);
            // 只有终态：没有会被投递作业捡起来的待投递
            Assert.Equal(["Canceled", "Failed", "Succeeded"], Strings(deliveries, "status").Order(StringComparer.Ordinal));
            Assert.All(deliveries, static d => Assert.Equal(JsonValueKind.Null, d.GetProperty("nextAt").ValueKind));
            // 每条都挂在本侧的订阅上，重投指向本侧的原投递
            var subscriptionIds = Strings(subscriptions, "id");
            var deliveryIds = Strings(deliveries, "id");
            Assert.All(deliveries, d => Assert.Contains(d.GetProperty("subscriptionId").GetString()!, subscriptionIds));
            var redeliveries = deliveries.Where(static d => d.GetProperty("redeliveryOf").ValueKind != JsonValueKind.Null).ToList();
            Assert.NotEmpty(redeliveries);
            Assert.All(redeliveries, d => Assert.Contains(d.GetProperty("redeliveryOf").GetString()!, deliveryIds));
            // 停用前的订阅也留着当时的投递
            Assert.Contains(deliveries, d => subscriptions.Any(s => s.GetProperty("id").GetString() == d.GetProperty("subscriptionId").GetString() && s.GetProperty("status").GetString() == "Disabled"));
            failures.UnionWith(deliveries.Where(static d => d.GetProperty("failure").ValueKind == JsonValueKind.String).Select(static d => d.GetProperty("failure").GetString()!));
            counts[side] = (subscriptions.Count, deliveries.Count);
        }

        Assert.Superset(new HashSet<string>(["Blocked", "Network", "Status", "Text", "Timeout"]), failures);

        // 入站 Webhook 只在平台一侧
        var inbound = Items(await ListAsync(server, "/api/inbound-webhooks:list", platform));
        Assert.InRange(inbound.Count, 10, 30);
        Assert.Equal(["Failed", "Rejected", "Succeeded", "Verified"], Strings(inbound, "status").Order(StringComparer.Ordinal));
        Assert.All(inbound, static i => Assert.Equal("telegram", i.GetProperty("kind").GetString()));
        Assert.All(inbound.Where(static i => i.GetProperty("status").GetString() == "Failed"), static i => Assert.NotNull(i.GetProperty("errorCode").GetString()));

        // 再跑种子：两侧都不重复
        await server.RunSeedersAsync();
        Assert.Equal(counts["platform"].Subscriptions, Items(await ListAsync(server, "/api/webhook-subscriptions:list", platform)).Count);
        Assert.Equal(counts["platform"].Deliveries, Items(await ListAsync(server, "/api/webhook-deliveries:list", platform)).Count);
        Assert.Equal(counts["demo"].Subscriptions, Items(await ListAsync(server, "/api/webhook-subscriptions:list", admin)).Count);
        Assert.Equal(counts["demo"].Deliveries, Items(await ListAsync(server, "/api/webhook-deliveries:list", admin)).Count);
        Assert.Equal(inbound.Count, Items(await ListAsync(server, "/api/inbound-webhooks:list", platform)).Count);

        // 种子没有入队任何推送
        Assert.Empty(recorder.All);
    }
}
