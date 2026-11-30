// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Plugins;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 插件订阅公开事件：示例插件 CrmPlugin 收到「建了用户」，记成客户管理的动态
/// </summary>
/// <remarks>
/// 方案 E5.4：宿主为全部公开事件预先竞争订阅（插件都在运行期加载），投给批准过这个事件的插件；握手订阅了没批准的事件即加载失败
/// </remarks>
public sealed class PluginEventTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-plugin-events-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task UserCreated_ReachesThePluginApprovedForIt_InTheTenantOfTheChange()
    {
        var (server, platform, contoso) = await StartAsync();
        await using var _ = server;
        await EnableAsync(server, platform, CrmPluginPackage.Build(), CrmPluginPackage.Grants);

        // 套餐放行插件的读码：租户才查得到动态
        var enterprise = await EditionsTests.EditionIdAsync(server, platform, "enterprise");
        var (_, edition) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/editions/{enterprise}", token: platform));
        var permissions = edition.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()!).Append(CrmPluginPackage.Read).Distinct().ToArray();
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/editions/{enterprise}:set-permissions", JsonSerializer.Serialize(new { permissions }), platform))).Response.StatusCode);

        // 租户管理员建用户：事件随写入进发件箱，宿主投给订阅了它的插件，插件按信封的租户记下
        var (created, user) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"plugin.bob","displayName":"Bob"}""", contoso));
        Assert.True(created.StatusCode == HttpStatusCode.Created, user.GetRawText());
        JsonElement activity = default;
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var (listed, list) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/crm-activities", token: contoso));
            Assert.True(listed.StatusCode == HttpStatusCode.OK, list.GetRawText());
            if (list.GetProperty("items").EnumerateArray().FirstOrDefault(static a => a.GetProperty("userName").GetString() == "plugin.bob") is { ValueKind: JsonValueKind.Object } found)
            {
                activity = found;
                break;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Equal(("user-joined", "Bob"), (activity.GetProperty("kind").GetString(), activity.GetProperty("displayName").GetString()));
    }

    [Fact]
    public async Task Subscription_NotApprovedForThePlugin_FailsTheLoad()
    {
        var (server, platform, _) = await StartAsync();
        await using var _ = server;

        // 旁挂清单不申请事件，握手却订阅了「建了用户」：订阅来自握手，加载之后才核对
        var id = await EnableAsync(server, platform, CrmPluginPackage.Build(static d => d.Remove("events")), [.. CrmPluginPackage.Grants.Where(static g => !g.StartsWith("event:", StringComparison.Ordinal))]);
        var (_, status) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/plugins/{id}:status", token: platform));
        Assert.Equal((false, PluginsErrors.SubscriptionNotApproved), (status.GetProperty("isLoaded").GetBoolean(), status.GetProperty("errorCode").GetString()));
    }

    private Task<(BasicAppTestServer Server, string Platform, string Tenant)> StartAsync()
        => SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection(
        [
            new("BasicApp:Files:LocalRootPath", Path.Combine(_root, "files")),
            new("BasicApp:Plugins:CacheDirectory", Path.Combine(_root, "cache")),
            .. CrmPluginPackage.Trust,
        ]));

    /// <summary>
    /// 装上并启用一个包
    /// </summary>
    private static async Task<string> EnableAsync(BasicAppTestServer server, string platform, byte[] package, string[] grants)
    {
        var (installed, installedBody) = await PluginsTests.InstallAsync(server, platform, await PluginsTests.UploadAsync(server, platform, package), grants);
        Assert.True(installed.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, installedBody.GetRawText());
        var id = installedBody.GetProperty("plugin").GetProperty("id").GetString()!;
        await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/plugins:enable", JsonSerializer.Serialize(new { ids = new[] { id } }), platform));
        return id;
    }
}
