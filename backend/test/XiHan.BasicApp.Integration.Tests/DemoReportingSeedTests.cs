// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证全局与租户报表、发布状态与数据大屏的演示种子
/// </summary>
/// <remarks>
/// 打开 <c>BasicApp:Seed:EnableDemoData</c> 才写；跑两遍不重复，运营删掉的不补
/// </remarks>
public sealed class DemoReportingSeedTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string token)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/reports:list", """{"page":{"index":1,"size":50}}""", token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static async Task<List<JsonElement>> BrowseAsync(BasicAppTestServer server, string token, string query = "")
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/reports:browse{query}", token: token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static JsonElement Find(List<JsonElement> items, string code) => items.Single(r => r.GetProperty("reportCode").GetString() == code);

    [Fact]
    public async Task DemoData_WritesPublishedGlobalReports_Once()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");

        var all = await ListAsync(server, platform);
        // 三张开放、已发布的全局报表在前，之后是状态演示与大屏演示种子补的三张
        Assert.Equal(["demo.login-overview", "demo.users", "demo.workflow-instances", "demo.operation-logs-by-user", "demo.login-matrix", "demo.notification-reach"], all.Select(static r => r.GetProperty("reportCode").GetString()));
        var reports = all[..3];
        Assert.Equal(["Dashboard", "Table", "Crosstab"], reports.Select(static r => r.GetProperty("bodyType").GetString()));
        Assert.Equal(["security", "general", "workflow"], reports.Select(static r => r.GetProperty("categoryCode").GetString()));
        Assert.Equal([10, 20, 30, 40, 50, 60], all.Select(static r => r.GetProperty("order").GetInt32()));
        Assert.All(reports, static r =>
        {
            Assert.True(r.GetProperty("allowTenantUse").GetBoolean());
            Assert.Equal(1, r.GetProperty("publishedVersion").GetInt32());
            Assert.False(r.GetProperty("draftDirty").GetBoolean());
        });

        // 只首写：删掉一张再跑种子不补回
        var (disabled, disabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/reports/{reports[1].GetProperty("id").GetString()}:set-status", JsonSerializer.Serialize(new { concurrencyStamp = reports[1].GetProperty("concurrencyStamp").GetString(), status = "Disabled" }), platform));
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        var (deleted, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/reports?ids={disabledBody.GetProperty("id").GetString()}", token: platform));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        await server.RunSeedersAsync();
        Assert.Equal(5, (await ListAsync(server, platform)).Count);
    }

    [Fact]
    public async Task Reports_CoverBodyTypesAndPublishStates_AndScreensShowDemoData()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        // 演示租户自己的七张：四种主体、多版本、未发布修改、只有草稿与停用
        var reports = await ListAsync(server, admin);
        Assert.Equal(7, reports.Count);
        Assert.Equal(["Crosstab", "Dashboard", "Group", "Table"], reports.Select(r => r.GetProperty("bodyType").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal([0, 1, 2, 3], reports.Select(r => r.GetProperty("publishedVersion").GetInt32()).Distinct().Order());
        Assert.All(reports, r => Assert.False(r.GetProperty("isGlobal").GetBoolean()));
        Assert.True(Find(reports, "demo.users-by-department").GetProperty("draftDirty").GetBoolean());
        Assert.True(Find(reports, "demo.login-matrix").GetProperty("draftDirty").GetBoolean());
        Assert.False(Find(reports, "demo.operation-logs-by-user").GetProperty("draftDirty").GetBoolean());
        Assert.Equal("Disabled", Find(reports, "demo.notifications").GetProperty("status").GetString());
        Assert.Equal(30, Find(reports, "demo.operation-monitor").GetProperty("refreshSeconds").GetInt32());

        // 多版本：最新一版是当前版本
        var (_, versionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/reports/{Find(reports, "demo.operation-logs-by-user").GetProperty("id").GetString()}:list-versions", token: admin));
        var versions = versionsBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(3, versions.Count);
        Assert.Equal(3, versions.Single(v => v.GetProperty("isCurrent").GetBoolean()).GetProperty("version").GetInt32());

        // 报表中心：本租户已发布启用的加上开放的全局报表，同编码的用户清单取本租户的
        var center = await BrowseAsync(server, admin);
        var users = Find(center, "demo.users");
        Assert.Equal(("本公司花名册", false, 2), (users.GetProperty("reportName").GetString(), users.GetProperty("isGlobal").GetBoolean(), users.GetProperty("version").GetInt32()));
        Assert.DoesNotContain(center, r => r.GetProperty("reportCode").GetString() is "demo.login-matrix" or "demo.notifications");

        // 大屏：本租户两块加上开放的全局两块
        var screens = await BrowseAsync(server, admin, "?bodyType=Dashboard");
        Assert.Equal(["demo.login-overview", "demo.notification-reach", "demo.operation-monitor", "demo.people-overview"], screens.Select(r => r.GetProperty("reportCode").GetString()).Order(StringComparer.Ordinal));

        // 大屏用的数据集在演示数据上有数
        var (query, queryBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/report-datasets:query", """{"datasetCode":"identity.users"}""", admin));
        Assert.Equal(HttpStatusCode.OK, query.StatusCode);
        Assert.True(queryBody.GetProperty("total").GetInt64() >= 30);
        var (notices, noticesBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/report-datasets:query", """{"datasetCode":"notification.notifications"}""", admin));
        Assert.Equal(HttpStatusCode.OK, notices.StatusCode);
        Assert.True(noticesBody.GetProperty("total").GetInt64() > 0);

        // 操作日志的资源是显示名，资源占比按它分得开
        var (operations, operationsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/report-datasets:query", """{"datasetCode":"auditing.operation-logs"}""", admin));
        Assert.Equal(HttpStatusCode.OK, operations.StatusCode);
        var resources = operationsBody.GetProperty("rows").EnumerateArray().Select(static r => r.GetProperty("resource").GetString()).Distinct().ToList();
        Assert.DoesNotContain(resources, string.IsNullOrEmpty);
        Assert.True(resources.Count > 3);

        // 平台一侧：三张全局之外，不开放的分组报表、停用的交叉表与开放的通知触达大屏
        var superadmin = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var platform = await ListAsync(server, superadmin);
        Assert.Equal(6, platform.Count);
        var internalOnly = Find(platform, "demo.operation-logs-by-user");
        Assert.Equal((false, true, 2), (internalOnly.GetProperty("allowTenantUse").GetBoolean(), internalOnly.GetProperty("draftDirty").GetBoolean(), internalOnly.GetProperty("publishedVersion").GetInt32()));
        Assert.Equal("Disabled", Find(platform, "demo.login-matrix").GetProperty("status").GetString());
        Assert.Equal(["demo.login-overview", "demo.notification-reach"], (await BrowseAsync(server, superadmin, "?bodyType=Dashboard")).Select(r => r.GetProperty("reportCode").GetString()).Order(StringComparer.Ordinal));

        // 删掉停用的一张，再跑种子不补回
        var (removed, removedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/reports?ids={Find(reports, "demo.notifications").GetProperty("id").GetString()}", token: admin));
        Assert.Equal((HttpStatusCode.OK, 0), (removed.StatusCode, removedBody.GetProperty("failed").GetArrayLength()));
        await server.RunSeedersAsync();
        Assert.Equal(6, (await ListAsync(server, admin)).Count);
        Assert.Equal(6, (await ListAsync(server, superadmin)).Count);
    }
}
