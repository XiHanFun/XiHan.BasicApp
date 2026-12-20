// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证全局与租户打印模板、演示数据源与按作用域覆盖的演示种子
/// </summary>
/// <remarks>
/// 打开 <c>BasicApp:Seed:EnableDemoData</c> 才写；跑两遍不重复，运营删掉的不补
/// </remarks>
public sealed class DemoPrintingSeedTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string token, string? scope = null)
    {
        var body = scope is null ? """{"page":{"index":1,"size":50}}""" : $$"""{"page":{"index":1,"size":50},"filters":[{"field":"scope","operator":"eq","value":"{{scope}}"}]}""";
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/print-templates:list", body, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. json.GetProperty("items").EnumerateArray()];
    }

    private static async Task<JsonElement> ResolveAsync(BasicAppTestServer server, string token, string code)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/print-templates:resolve?templateCode={code}&scope=Auto", token: token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return body;
    }

    [Fact]
    public async Task DemoData_WritesGlobalTemplatesAndFiveDataSources_Once()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");

        // 六张开放、启用的全局模板之后，另有一张不向租户开放与一张停用的（作用域演示种子写的）
        var all = await ListAsync(server, platform);
        Assert.Equal(["demo.pickup-receipt", "demo.delivery-note", "demo.formats", "demo.inspection", "demo.outage-notice", "demo.element-overview", "demo.inspection-internal", "demo.outage-notice-legacy"], all.Select(static t => t.GetProperty("templateCode").GetString()));
        var templates = all[..6];
        Assert.All(all, static t => Assert.True(t.GetProperty("isGlobal").GetBoolean()));
        Assert.All(templates, static t =>
        {
            Assert.True(t.GetProperty("allowTenantUse").GetBoolean());
            Assert.Equal("Active", t.GetProperty("status").GetString());
        });
        Assert.Equal([10, 20, 30, 40, 50, 60, 70, 80], all.Select(static t => t.GetProperty("order").GetInt32()));
        Assert.Equal((false, "Active"), (all[6].GetProperty("allowTenantUse").GetBoolean(), all[6].GetProperty("status").GetString()));
        Assert.Equal((true, "Disabled"), (all[7].GetProperty("allowTenantUse").GetBoolean(), all[7].GetProperty("status").GetString()));

        // 数据源：内置一个 + 演示五个，每张演示模板绑的数据源都在目录里
        var (catalog, catalogBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/print-data-sources", token: platform));
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        var sources = catalogBody.GetProperty("items").EnumerateArray().Select(static s => s.GetProperty("code").GetString()).ToList();
        Assert.Equal(["demo.delivery-note", "demo.formats", "demo.inspection", "demo.outage-notice", "demo.pickup-receipt", "system.print-demo"], sources);
        Assert.All(all, t => Assert.Contains(t.GetProperty("dataSourceCode").GetString(), sources));

        // 租户按编码解析到开放的全局模板，模板 JSON 是嵌入资源原样
        var resolved = await ResolveAsync(server, await LoginAsync(server, "admin", "Demo@123456", "demo"), "demo.element-overview");
        Assert.Equal("Global", resolved.GetProperty("resolvedScope").GetString());
        using (var document = JsonDocument.Parse(resolved.GetProperty("templateJson").GetString()!))
        {
            Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
        }

        // 只首写：删掉一张再跑种子不补回
        var first = templates[0];
        var (disabled, disabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/print-templates/{first.GetProperty("id").GetString()}:set-status", JsonSerializer.Serialize(new { concurrencyStamp = first.GetProperty("concurrencyStamp").GetString(), status = "Disabled" }), platform));
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        var (deleted, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/print-templates?ids={disabledBody.GetProperty("id").GetString()}", token: platform));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        await server.RunSeedersAsync();
        Assert.Equal(7, (await ListAsync(server, platform)).Count);
    }

    [Fact]
    public async Task TenantTemplates_OverrideGlobals_ByScope_AndAreWrittenOnce()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        // 演示租户自己的六张：启用与停用都有，都不是全局的
        var own = await ListAsync(server, admin);
        Assert.Equal(["demo.delivery-note", "demo.pickup-receipt", "demo.sales-order", "demo.asset-inspection", "demo.price-notice", "demo.element-sandbox"], own.Select(t => t.GetProperty("templateCode").GetString()));
        Assert.All(own, t => Assert.False(t.GetProperty("isGlobal").GetBoolean()));
        Assert.Equal(["Active", "Disabled"], own.Select(t => t.GetProperty("status").GetString()).Distinct().Order(StringComparer.Ordinal));

        // 全局一侧：开放且启用的六张可见，不开放的与停用的看不到
        var globals = await ListAsync(server, admin, "Global");
        Assert.Equal(6, globals.Count);
        Assert.DoesNotContain(globals, t => t.GetProperty("templateCode").GetString() is "demo.inspection-internal" or "demo.outage-notice-legacy");

        // 同编码覆盖：启用的覆盖取本租户的，停用的覆盖退回全局的
        var delivery = await ResolveAsync(server, admin, "demo.delivery-note");
        Assert.Equal(("Tenant", "送货单（本公司版）"), (delivery.GetProperty("resolvedScope").GetString(), delivery.GetProperty("templateName").GetString()));
        var pickup = await ResolveAsync(server, admin, "demo.pickup-receipt");
        Assert.Equal(("Global", "取件凭条"), (pickup.GetProperty("resolvedScope").GetString(), pickup.GetProperty("templateName").GetString()));
        var sales = await ResolveAsync(server, admin, "demo.sales-order");
        Assert.Equal(("Tenant", "demo.delivery-note"), (sales.GetProperty("resolvedScope").GetString(), sales.GetProperty("dataSourceCode").GetString()));

        // 删掉停用的一张，再跑种子不补回
        var (removed, removedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/print-templates?ids={own.Single(t => t.GetProperty("templateCode").GetString() == "demo.price-notice").GetProperty("id").GetString()}", token: admin));
        Assert.Equal((HttpStatusCode.OK, 0), (removed.StatusCode, removedBody.GetProperty("failed").GetArrayLength()));
        await server.RunSeedersAsync();
        Assert.Equal(5, (await ListAsync(server, admin)).Count);
    }
}
