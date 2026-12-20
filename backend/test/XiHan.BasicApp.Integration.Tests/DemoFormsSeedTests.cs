// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证表单模板库的演示种子
/// </summary>
/// <remarks>
/// 打开 <c>BasicApp:Seed:EnableDemoData</c> 才写；跑两遍不重复，运营删掉的不补
/// </remarks>
public sealed class DemoFormsSeedTests : IDisposable
{
    private const string ListAll = """{"page":{"index":1,"size":50}}""";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string token)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/form-templates:list", ListAll, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static JsonElement Find(List<JsonElement> items, string code) => items.Single(t => t.GetProperty("templateCode").GetString() == code);

    [Fact]
    public async Task Templates_CoverVersionsDraftsAndDisabled_OnTenantAndPlatform_AndAreWrittenOnce()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        // 演示租户：请假单之外七张，已发布 0～3 版、启用与停用都有
        var templates = await ListAsync(server, admin);
        Assert.Equal(8, templates.Count);
        Assert.Equal([0, 1, 2, 3], templates.Select(t => t.GetProperty("publishedVersion").GetInt32()).Distinct().Order());
        Assert.Equal(["Active", "Disabled"], templates.Select(t => t.GetProperty("status").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.All(templates, t => Assert.True(t.GetProperty("createdAt").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddDays(-31)));

        // 多个版本：每发布一版多一个字段，最新版与草稿相同；维护人是名册里的人
        var users = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", """{"page":{"index":1,"size":200}}""", admin))).Body.GetProperty("items").EnumerateArray().ToList();
        var xiaoyan = users.Single(u => u.GetProperty("userName").GetString() == "xiaoyan").GetProperty("id").GetString();
        var expense = Find(templates, "demo.expense-claim");
        var id = expense.GetProperty("id").GetString();
        var (_, versionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}:list-versions", token: admin));
        var versions = versionsBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([3, 2, 1], versions.Select(v => v.GetProperty("version").GetInt32()));
        Assert.Equal([7, 6, 5], versions.Select(v => v.GetProperty("fieldCount").GetInt32()));
        Assert.All(versions, v => Assert.Equal(xiaoyan, v.GetProperty("createdBy").GetString()));
        var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}", token: admin));
        var (_, latest) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}:get-version?version=3", token: admin));
        Assert.Equal(detail.GetProperty("draftSchema").GetString(), latest.GetProperty("schema").GetString());

        // 有未发布的修改：草稿比最新版多一个字段
        var trip = Find(templates, "demo.business-trip");
        var tripId = trip.GetProperty("id").GetString();
        var (_, tripVersion) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{tripId}:get-version?version=1", token: admin));
        Assert.Equal(5, tripVersion.GetProperty("fields").GetArrayLength());
        var (_, tripDetail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{tripId}", token: admin));
        Assert.NotEqual(tripDetail.GetProperty("draftSchema").GetString(), tripVersion.GetProperty("schema").GetString());

        // 只有草稿的与停用的
        Assert.Equal(0, Find(templates, "demo.seal-request").GetProperty("publishedVersion").GetInt32());
        Assert.Equal("Disabled", Find(templates, "demo.visitor-registration").GetProperty("status").GetString());

        // 平台一侧三张：已发布、只有草稿、停用
        var superadmin = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var platform = await ListAsync(server, superadmin);
        Assert.Equal(["platform.customer-feedback", "platform.incident-report", "platform.tenant-opening"], platform.Select(t => t.GetProperty("templateCode").GetString()).Order(StringComparer.Ordinal));
        Assert.Equal([0, 1, 2], platform.Select(t => t.GetProperty("publishedVersion").GetInt32()).Order());
        Assert.Equal("Disabled", Find(platform, "platform.incident-report").GetProperty("status").GetString());

        // 删掉停用的一张，再跑种子不补回
        var (removed, removedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/form-templates?ids={Find(templates, "demo.visitor-registration").GetProperty("id").GetString()}", token: admin));
        Assert.Equal((HttpStatusCode.OK, 0), (removed.StatusCode, removedBody.GetProperty("failed").GetArrayLength()));
        await server.RunSeedersAsync();
        Assert.Equal(7, (await ListAsync(server, admin)).Count);
        Assert.Equal(3, (await ListAsync(server, superadmin)).Count);
    }
}
