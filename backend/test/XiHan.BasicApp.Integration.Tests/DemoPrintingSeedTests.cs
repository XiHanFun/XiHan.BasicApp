// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证租户打印模板与按作用域覆盖的演示种子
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
