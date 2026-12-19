// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Queries;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Reporting;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证报表的发布与解析、定义校验与数据集按调用方取数
/// </summary>
/// <remarks>
/// 报表：平台只有全局报表、写入另要全局管理；草稿发布成版本才对查看生效，发布即失效解析缓存，草稿与最新版本相同不再发布，旧版本可恢复到草稿；
/// 定义按登记的数据集校验（字段、类型、参数、作用侧），开放给租户的全局报表不能用只在平台的数据集；
/// 数据集：目录与取数只给持有它全部权限码、且在这一侧提供的，参数按登记核对、时间区间缺省取最近几天，交回的行只留登记的字段，超过行数上限即拒绝，分页明细不受上限限制；
/// 用户数据集只交回调用方租户的用户并套字段安全，参数与受保护的字段同名即拒绝；演示开关写三张已发布的全局报表（只首写）；关掉模块宿主照常启动；数据集注册表在启动时校验
/// </remarks>
public sealed class ReportingTests : IDisposable
{
    private const string Admin = "reporting-admin";
    private const string Designer = "reporting-designer";
    private const string Viewer = "reporting-viewer";
    private const string Blind = "reporting-blind";

    private static readonly string[] _kinds = ["x", "y"];

    private readonly TestDatabase _database = new();

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-reporting-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>
    /// 用测试数据集的最小报表定义
    /// </summary>
    private static string Definition(
        string title = "Sample",
        string dataset = SampleReportDataset.Code,
        string fields = """[{"name":"name","type":"string"},{"name":"amount","type":"number"}]""",
        string? parameters = null,
        string body = "table")
        => $$$"""
            {"schemaVersion":1,"id":"sample","title":"{{{title}}}","datasets":[{"id":"{{{dataset}}}","fields":{{{fields}}}{{{(parameters is null ? string.Empty : ",\"parameters\":" + parameters)}}}}],
            "body":{"type":"{{{body}}}","dataset":"{{{dataset}}}","columns":[{"id":"name","field":"name"}]}}
            """;

    private static void AddTestDatasets(Microsoft.AspNetCore.Builder.WebApplicationBuilder builder)
    {
        builder.Services.AddReportDataset<SampleReportDataset>(SampleReportDataset.Definition);
        builder.Services.AddReportDataset<PlatformReportDataset>(PlatformReportDataset.Definition);
        builder.Services.AddReportDataset<ProtectedReportDataset>(ProtectedReportDataset.Definition);
    }

    private async Task<BasicAppTestServer> StartAsync(IEnumerable<KeyValuePair<string, string?>>? settings = null)
    {
        var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: settings, configure: AddTestDatasets);
        await server.SeedDefaultsAsync();
        await server.SeedAsync([], [
            .. ReportingPermissions.All.SelectMany(static p => TestGrants.BothSides(GrantSubject.ForRole(Admin), p.Code)),
            .. TestGrants.BothSides(GrantSubject.ForRole(Admin), "identity.users.read"),
            .. ReportingPermissions.All.Where(static p => p.Code != ReportingPermissions.ReportsGlobalManage).SelectMany(static p => TestGrants.BothSides(GrantSubject.ForRole(Designer), p.Code)),
            .. TestGrants.BothSides(GrantSubject.ForRole(Designer), "identity.users.read"),
            .. TestGrants.BothSides(GrantSubject.ForRole(Viewer), ReportingPermissions.ReportsView),
            .. TestGrants.BothSides(GrantSubject.ForRole(Viewer), "identity.users.read"),
            .. TestGrants.BothSides(GrantSubject.ForRole(Blind), ReportingPermissions.ReportsView),
        ]);
        return server;
    }

    private static Task<(HttpResponseMessage Response, JsonElement Body)> CreateAsync(BasicAppTestServer server, string token, string code, string? json = null, bool open = false, string? category = null, int? refreshSeconds = null)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/reports", JsonSerializer.Serialize(new { reportCode = code, reportName = code + " report", draftJson = json ?? Definition(), allowTenantUse = open, categoryCode = category, refreshSeconds }), token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> UpdateAsync(BasicAppTestServer server, string token, JsonElement report, string json, bool open)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/reports/{report.GetProperty("id").GetString()}", JsonSerializer.Serialize(new { concurrencyStamp = report.GetProperty("concurrencyStamp").GetString(), reportName = report.GetProperty("reportName").GetString(), draftJson = json, allowTenantUse = open }), token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> PublishAsync(BasicAppTestServer server, string token, JsonElement report, string? note = null)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/reports/{report.GetProperty("id").GetString()}:publish", JsonSerializer.Serialize(new { concurrencyStamp = report.GetProperty("concurrencyStamp").GetString(), note }), token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> SetStatusAsync(BasicAppTestServer server, string token, JsonElement report, string status)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/reports/{report.GetProperty("id").GetString()}:set-status", JsonSerializer.Serialize(new { concurrencyStamp = report.GetProperty("concurrencyStamp").GetString(), status }), token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> ResolveAsync(BasicAppTestServer server, string token, string code, string scope = "Auto")
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/reports:resolve?reportCode={Uri.EscapeDataString(code)}&scope={scope}", token: token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> ListAsync(BasicAppTestServer server, string token)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/reports:list", """{"page":{"index":1,"size":50}}""", token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> QueryAsync(BasicAppTestServer server, string token, string dataset, object? parameters = null)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/report-datasets:query", JsonSerializer.Serialize(new { datasetCode = dataset, parameters }), token));

    private static string Title(JsonElement resolved)
    {
        using var document = JsonDocument.Parse(resolved.GetProperty("reportJson").GetString()!);
        return document.RootElement.GetProperty("title").GetString()!;
    }

    private static string? Code(JsonElement body) => body.GetProperty("code").GetString();

    [Fact]
    public async Task Reports_PublishDraftsIntoVersions_ResolveByScope_AndRestoreVersions()
    {
        await using var server = await StartAsync();
        var platform = TestTokens.Issue("root", null, Admin);
        var acme = TestTokens.Issue("alice", "acme", Designer);
        var acmeViewer = TestTokens.Issue("ann", "acme", Viewer);
        var globexViewer = TestTokens.Issue("gil", "globex", Viewer);

        // 平台建开放的全局报表：草稿还没发布，查看一侧解析不到
        var (created, global) = await CreateAsync(server, platform, "sales", Definition("v1"), open: true);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(global.GetProperty("isGlobal").GetBoolean());
        Assert.True(global.GetProperty("draftDirty").GetBoolean());
        Assert.Equal(0, global.GetProperty("publishedVersion").GetInt32());
        Assert.Equal("Table", global.GetProperty("bodyType").GetString());
        var (unpublished, unpublishedBody) = await ResolveAsync(server, acmeViewer, "sales");
        Assert.Equal(HttpStatusCode.NotFound, unpublished.StatusCode);
        Assert.Equal("REPORTING_NOTFOUND_002", Code(unpublishedBody));

        // 发布第 1 版；草稿没变再发布即冲突
        var (published, publishedBody) = await PublishAsync(server, platform, global, "first");
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal(1, publishedBody.GetProperty("publishedVersion").GetInt32());
        Assert.False(publishedBody.GetProperty("draftDirty").GetBoolean());
        var (again, againBody) = await PublishAsync(server, platform, publishedBody);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("REPORTING_CONFLICT_003", Code(againBody));

        // 租户自动作用域：没有自己的就用开放的全局报表
        var (fallback, fallbackBody) = await ResolveAsync(server, acmeViewer, "sales");
        Assert.Equal(HttpStatusCode.OK, fallback.StatusCode);
        Assert.Equal("Global", fallbackBody.GetProperty("resolvedScope").GetString());
        Assert.Equal(1, fallbackBody.GetProperty("version").GetInt32());
        Assert.Equal("v1", Title(fallbackBody));

        // 租户建同编码的报表并发布：自动先取本租户，全局作用域仍取全局，别的租户的租户作用域不回退
        var (acmeCreated, acmeReport) = await CreateAsync(server, acme, "sales", Definition("acme"), open: true);
        Assert.Equal(HttpStatusCode.Created, acmeCreated.StatusCode);
        Assert.False(acmeReport.GetProperty("isGlobal").GetBoolean());
        Assert.False(acmeReport.GetProperty("allowTenantUse").GetBoolean());
        var (acmePublished, acmePublishedBody) = await PublishAsync(server, acme, acmeReport);
        Assert.Equal(HttpStatusCode.OK, acmePublished.StatusCode);
        var (own, ownBody) = await ResolveAsync(server, acmeViewer, "sales");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal("Tenant", ownBody.GetProperty("resolvedScope").GetString());
        Assert.Equal("acme", Title(ownBody));
        Assert.Equal("v1", Title((await ResolveAsync(server, acmeViewer, "sales", "Global")).Body));
        var (tenantOnly, tenantOnlyBody) = await ResolveAsync(server, globexViewer, "sales", "Tenant");
        Assert.Equal(HttpStatusCode.NotFound, tenantOnly.StatusCode);
        Assert.Equal("REPORTING_NOTFOUND_002", Code(tenantOnlyBody));
        var (platformTenant, platformTenantBody) = await ResolveAsync(server, platform, "sales", "Tenant");
        Assert.Equal(HttpStatusCode.BadRequest, platformTenant.StatusCode);
        Assert.Equal("REPORTING_VALIDATION_004", Code(platformTenantBody));

        // 改草稿不影响已发布的版本；再发布后别的租户立刻解析到第 2 版
        var (edited, editedBody) = await UpdateAsync(server, platform, publishedBody, Definition("v2", body: "dashboard"), open: true);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.True(editedBody.GetProperty("draftDirty").GetBoolean());
        Assert.Equal("Dashboard", editedBody.GetProperty("bodyType").GetString());
        var (stillV1, stillV1Body) = await ResolveAsync(server, globexViewer, "sales");
        Assert.Equal(HttpStatusCode.OK, stillV1.StatusCode);
        Assert.Equal("v1", Title(stillV1Body));
        Assert.Equal("Table", stillV1Body.GetProperty("bodyType").GetString());
        var (second, secondBody) = await PublishAsync(server, platform, editedBody, "second");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(2, secondBody.GetProperty("publishedVersion").GetInt32());
        var (v2, v2Body) = await ResolveAsync(server, globexViewer, "sales");
        Assert.Equal(HttpStatusCode.OK, v2.StatusCode);
        Assert.Equal("v2", Title(v2Body));
        Assert.Equal("Dashboard", v2Body.GetProperty("bodyType").GetString());

        // 版本：新的在前，第 2 版是当前；恢复第 1 版只改草稿，查看仍是第 2 版
        var id = global.GetProperty("id").GetString()!;
        var (versions, versionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/reports/{id}:list-versions", token: platform));
        Assert.Equal(HttpStatusCode.OK, versions.StatusCode);
        var items = versionsBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([2, 1], items.Select(static v => v.GetProperty("version").GetInt32()));
        Assert.Equal([true, false], items.Select(static v => v.GetProperty("isCurrent").GetBoolean()));
        Assert.Equal("second", items[0].GetProperty("note").GetString());
        var (restored, restoredBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/reports/{id}:restore-version", JsonSerializer.Serialize(new { concurrencyStamp = secondBody.GetProperty("concurrencyStamp").GetString(), version = 1 }), platform));
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        Assert.True(restoredBody.GetProperty("draftDirty").GetBoolean());
        Assert.Equal("Table", restoredBody.GetProperty("bodyType").GetString());
        Assert.Contains("\"v1\"", restoredBody.GetProperty("draftJson").GetString(), StringComparison.Ordinal);
        Assert.Equal("v2", Title((await ResolveAsync(server, globexViewer, "sales")).Body));
        var (missingVersion, missingVersionBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/reports/{id}:restore-version", JsonSerializer.Serialize(new { concurrencyStamp = restoredBody.GetProperty("concurrencyStamp").GetString(), version = 9 }), platform));
        Assert.Equal(HttpStatusCode.NotFound, missingVersion.StatusCode);
        Assert.Equal("REPORTING_NOTFOUND_003", Code(missingVersionBody));

        // 旧并发戳再写即冲突
        var (stale, staleBody) = await UpdateAsync(server, platform, global, Definition("lost"), open: true);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.StartsWith("PERSISTENCE_CONFLICT_", Code(staleBody), StringComparison.Ordinal);

        // 停用租户报表：自动回退到全局报表；目录里只留启用的那一张
        var (disabled, _) = await SetStatusAsync(server, acme, acmePublishedBody, "Disabled");
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        Assert.Equal("Global", (await ResolveAsync(server, acmeViewer, "sales")).Body.GetProperty("resolvedScope").GetString());
        var (browse, browseBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/reports:browse", token: acmeViewer));
        Assert.Equal(HttpStatusCode.OK, browse.StatusCode);
        var entry = Assert.Single(browseBody.GetProperty("items").EnumerateArray());
        Assert.True(entry.GetProperty("isGlobal").GetBoolean());
        Assert.Equal(2, entry.GetProperty("version").GetInt32());
        Assert.Equal("Dashboard", entry.GetProperty("bodyType").GetString());

        // 删除：启用的逐项拒绝，停用的可删
        var (enabledDelete, enabledDeleteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/reports?ids={id}", token: platform));
        Assert.Equal(HttpStatusCode.OK, enabledDelete.StatusCode);
        Assert.Equal("REPORTING_CONFLICT_002", Code(enabledDeleteBody.GetProperty("failed")[0]));
        var acmeId = acmeReport.GetProperty("id").GetString()!;
        var (deleted, deletedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/reports?ids={acmeId}", token: acme));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(acmeId, deletedBody.GetProperty("succeeded")[0].GetString());
        Assert.Equal("Global", (await ResolveAsync(server, acmeViewer, "sales")).Body.GetProperty("resolvedScope").GetString());
    }

    [Fact]
    public async Task Reports_ValidateDefinitionsAgainstRegisteredDatasets_AndTheirSides()
    {
        await using var server = await StartAsync();
        await server.RunSeedersAsync();
        var platform = TestTokens.Issue("root", null, Admin);
        var acme = TestTokens.Issue("alice", "acme", Designer);

        // 结构：合法 JSON、根是对象、schemaVersion 为 1、有 id、主体是四种之一、datasets 与字段写法正确、数据集不重复
        foreach (var json in new[]
        {
            "not json",
            "[1]",
            """{"schemaVersion":2,"id":"x","datasets":[],"body":{"type":"table"}}""",
            """{"schemaVersion":1,"datasets":[],"body":{"type":"table"}}""",
            """{"schemaVersion":1,"id":"x","datasets":[],"body":{"type":"chart"}}""",
            """{"schemaVersion":1,"id":"x","datasets":{},"body":{"type":"table"}}""",
            """{"schemaVersion":1,"id":"x","datasets":[{"fields":[]}],"body":{"type":"table"}}""",
            """{"schemaVersion":1,"id":"x","datasets":[{"id":"test.sample","fields":[{"name":"name"}]}],"body":{"type":"table"}}""",
            """{"schemaVersion":1,"id":"x","datasets":[{"id":"test.sample","fields":[]},{"id":"test.sample","fields":[]}],"body":{"type":"table"}}""",
        })
        {
            var (invalid, invalidBody) = await CreateAsync(server, platform, "bad", json);
            Assert.True(invalid.StatusCode == HttpStatusCode.BadRequest, json + " → " + invalidBody);
            Assert.Equal("REPORTING_VALIDATION_002", Code(invalidBody));
        }

        // 数据集登记：没登记的数据集、没有的字段、类型不符、没有的参数、参数类型或多选不符都拒绝；计算字段不核对
        foreach (var json in new[]
        {
            Definition(dataset: "nope.dataset"),
            Definition(fields: """[{"name":"ghost","type":"string"}]"""),
            Definition(fields: """[{"name":"amount","type":"string"}]"""),
            Definition(parameters: """[{"name":"ghost","type":"string"}]"""),
            Definition(parameters: """[{"name":"count","type":"string"}]"""),
            Definition(parameters: """[{"name":"kinds","type":"string"}]"""),
        })
        {
            var (mismatch, mismatchBody) = await CreateAsync(server, platform, "mismatch", json);
            Assert.True(mismatch.StatusCode == HttpStatusCode.BadRequest, json + " → " + mismatchBody);
            Assert.Equal("REPORTING_VALIDATION_003", Code(mismatchBody));
        }

        var (formula, _) = await CreateAsync(server, platform, "formula", Definition(fields: """[{"name":"name","type":"string"},{"name":"double","type":"number","formula":"[amount] * 2"}]""", parameters: """[{"name":"kinds","type":"string","multiple":true}]"""));
        Assert.Equal(HttpStatusCode.Created, formula.StatusCode);

        // 作用侧：租户用不了只在平台的数据集；平台不开放时可以用，开放给租户即拒绝
        var platformOnly = Definition(dataset: PlatformReportDataset.Code, fields: """[{"name":"name","type":"string"}]""");
        var (tenantSide, tenantSideBody) = await CreateAsync(server, acme, "ops", platformOnly);
        Assert.Equal(HttpStatusCode.BadRequest, tenantSide.StatusCode);
        Assert.Equal("REPORTING_VALIDATION_003", Code(tenantSideBody));
        var (open, openBody) = await CreateAsync(server, platform, "ops", platformOnly, open: true);
        Assert.Equal(HttpStatusCode.BadRequest, open.StatusCode);
        Assert.Equal("REPORTING_VALIDATION_008", Code(openBody));
        var (closed, closedBody) = await CreateAsync(server, platform, "ops", platformOnly);
        Assert.Equal(HttpStatusCode.Created, closed.StatusCode);
        var (opening, openingBody) = await UpdateAsync(server, platform, closedBody, platformOnly, open: true);
        Assert.Equal(HttpStatusCode.BadRequest, opening.StatusCode);
        Assert.Equal("REPORTING_VALIDATION_008", Code(openingBody));

        // 分类取平台字典里启用的项；编码不含空白、本侧唯一
        var (category, categoryBody) = await CreateAsync(server, platform, "categorized", category: "security");
        Assert.Equal(HttpStatusCode.Created, category.StatusCode);
        Assert.Equal("security", categoryBody.GetProperty("categoryCode").GetString());
        var (badCategory, badCategoryBody) = await CreateAsync(server, platform, "uncategorized", category: "nope");
        Assert.Equal(HttpStatusCode.BadRequest, badCategory.StatusCode);
        Assert.Equal("REPORTING_VALIDATION_005", Code(badCategoryBody));
        var (spaced, spacedBody) = await CreateAsync(server, platform, "has space");
        Assert.Equal(HttpStatusCode.BadRequest, spaced.StatusCode);
        Assert.True(spacedBody.GetProperty("errors").TryGetProperty("reportCode", out _));
        var (duplicate, duplicateBody) = await CreateAsync(server, platform, "categorized");
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("REPORTING_CONFLICT_001", Code(duplicateBody));

        // 写全局报表另要全局管理，租户一侧不需要
        var (platformDesigner, platformDesignerBody) = await CreateAsync(server, TestTokens.Issue("pat", null, Designer), "designer");
        Assert.Equal(HttpStatusCode.Forbidden, platformDesigner.StatusCode);
        Assert.Equal("REPORTING_DENIED_001", Code(platformDesignerBody));
        var (tenantDesigner, tenantDesignerBody) = await CreateAsync(server, acme, "designer");
        Assert.Equal(HttpStatusCode.Created, tenantDesigner.StatusCode);

        // 详情：租户看不开放的全局报表即拒绝，别的租户的报表当作不存在；列表只有本侧的
        var (closedGet, closedGetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/reports/{closedBody.GetProperty("id").GetString()}", token: acme));
        Assert.Equal(HttpStatusCode.Forbidden, closedGet.StatusCode);
        Assert.Equal("REPORTING_DENIED_002", Code(closedGetBody));
        var (foreignGet, foreignGetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/reports/{tenantDesignerBody.GetProperty("id").GetString()}", token: TestTokens.Issue("gus", "globex", Designer)));
        Assert.Equal(HttpStatusCode.NotFound, foreignGet.StatusCode);
        Assert.Equal("REPORTING_NOTFOUND_001", Code(foreignGetBody));
        var (acmeList, acmeListBody) = await ListAsync(server, acme);
        Assert.Equal(HttpStatusCode.OK, acmeList.StatusCode);
        Assert.Equal(["designer"], acmeListBody.GetProperty("items").EnumerateArray().Select(static r => r.GetProperty("reportCode").GetString()));
        Assert.False(acmeListBody.GetProperty("items")[0].TryGetProperty("draftJson", out _));
    }

    [Fact]
    public async Task Datasets_FollowTheCallersPermissionsAndSide_AndCheckParameters()
    {
        await using var server = await StartAsync([new("BasicApp:Reporting:MaxRows", "5")]);
        var platform = TestTokens.Issue("root", null, Admin);
        var viewer = TestTokens.Issue("ann", "acme", Viewer);
        var blind = TestTokens.Issue("bob", "acme", Blind);

        // 目录：只列这一侧提供、且持有全部权限码的；有效上限是配置与登记里小的那个
        var (catalog, catalogBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/report-datasets", token: viewer));
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        var codes = catalogBody.GetProperty("items").EnumerateArray().Select(static d => d.GetProperty("code").GetString()).ToList();
        Assert.Contains(SampleReportDataset.Code, codes);
        Assert.Contains(UserReportDataset.Definition.Code, codes);
        Assert.DoesNotContain(PlatformReportDataset.Code, codes);
        Assert.DoesNotContain("auditing.login-logs", codes);
        var sample = catalogBody.GetProperty("items").EnumerateArray().Single(static d => d.GetProperty("code").GetString() == SampleReportDataset.Code);
        Assert.Equal(5, sample.GetProperty("maxRows").GetInt32());
        Assert.Equal(7, sample.GetProperty("timeRange").GetProperty("defaultDays").GetInt32());
        Assert.Equal(["a", "b"], sample.GetProperty("parameters").EnumerateArray().Single(static p => p.GetProperty("name").GetString() == "tag").GetProperty("options").EnumerateArray().Select(static o => o.GetString()));
        var platformCodes = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/report-datasets", token: platform))).Body.GetProperty("items").EnumerateArray().Select(static d => d.GetProperty("code").GetString()).ToList();
        Assert.Contains(PlatformReportDataset.Code, platformCodes);
        Assert.DoesNotContain(SampleReportDataset.Code, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/report-datasets", token: blind))).Body.GetProperty("items").EnumerateArray().Select(static d => d.GetProperty("code").GetString()));
        var (guest, guestBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/report-datasets", token: TestTokens.Issue("gus", "acme", "guest")));
        Assert.Equal(HttpStatusCode.Forbidden, guest.StatusCode);
        Assert.Equal("SECURITY_DENIED_004", Code(guestBody));
        var (anonymous, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/report-datasets:query", JsonSerializer.Serialize(new { datasetCode = SampleReportDataset.Code })));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        // 取数：只留登记的字段（缺的给 null），参数按登记换算；不给日期即最近 7 天
        var (query, queryBody) = await QueryAsync(server, viewer, SampleReportDataset.Code, new { count = 3, tag = "a", kinds = _kinds });
        Assert.True(query.StatusCode == HttpStatusCode.OK, queryBody.ToString());
        Assert.Equal(3, queryBody.GetProperty("total").GetInt64());
        var row = queryBody.GetProperty("rows")[0];
        Assert.Equal(["amount", "kinds", "missing", "name", "rangeEnd", "rangeStart", "tag"], row.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("row-0", row.GetProperty("name").GetString());
        Assert.Equal("a", row.GetProperty("tag").GetString());
        Assert.Equal(2, row.GetProperty("kinds").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("missing").ValueKind);
        var start = DateTimeOffset.Parse(row.GetProperty("rangeStart").GetString()!, CultureInfo.InvariantCulture);
        var end = DateTimeOffset.Parse(row.GetProperty("rangeEnd").GetString()!, CultureInfo.InvariantCulture);
        Assert.Equal(TimeSpan.FromDays(7), end - start);
        Assert.True(end > DateTimeOffset.UtcNow);

        // 给了日期：按业务日的起止换成时刻，最多 31 天
        var (ranged, rangedBody) = await QueryAsync(server, viewer, SampleReportDataset.Code, new { from = "2026-01-01", to = "2026-01-31" });
        Assert.Equal(HttpStatusCode.OK, ranged.StatusCode);
        var rangedRow = rangedBody.GetProperty("rows")[0];
        Assert.Equal(TimeSpan.FromDays(31), DateTimeOffset.Parse(rangedRow.GetProperty("rangeEnd").GetString()!, CultureInfo.InvariantCulture) - DateTimeOffset.Parse(rangedRow.GetProperty("rangeStart").GetString()!, CultureInfo.InvariantCulture));
        foreach (var parameters in new object[]
        {
            new { from = "2026-01-01", to = "2026-02-01" },
            new { from = "2026-02-01", to = "2026-01-01" },
            new { from = "2026/01/01" },
            new { from = "0001-01-01", to = "0001-01-02" },
            new { from = "9999-12-30", to = "9999-12-31" },
            new { to = "0001-01-03" },
            new { ghost = "x" },
            new { tag = "c" },
            new { count = "3" },
            new { kinds = "x" },
        })
        {
            var (invalid, invalidBody) = await QueryAsync(server, viewer, SampleReportDataset.Code, parameters);
            Assert.True(invalid.StatusCode == HttpStatusCode.BadRequest, JsonSerializer.Serialize(parameters) + " → " + invalidBody);
            Assert.Equal("REPORTING_VALIDATION_006", Code(invalidBody));
        }

        // 权限与作用侧：缺数据集的权限码、不在这一侧、没登记
        var (denied, deniedBody) = await QueryAsync(server, blind, SampleReportDataset.Code);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("REPORTING_DENIED_003", Code(deniedBody));
        var (side, sideBody) = await QueryAsync(server, TestTokens.Issue("alice", "acme", Admin), PlatformReportDataset.Code);
        Assert.Equal(HttpStatusCode.Forbidden, side.StatusCode);
        Assert.Equal("REPORTING_DENIED_004", Code(sideBody));
        var (unknown, unknownBody) = await QueryAsync(server, viewer, "nope.dataset");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("REPORTING_NOTFOUND_004", Code(unknownBody));

        // 行数上限：超过即拒绝、不截断；分页明细不受上限限制
        var (tooMany, tooManyBody) = await QueryAsync(server, viewer, SampleReportDataset.Code, new { count = 7 });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal("REPORTING_VALIDATION_007", Code(tooManyBody));
        var (page, pageBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/report-dataset-rows:list", JsonSerializer.Serialize(new { datasetCode = SampleReportDataset.Code, parameters = new { count = 7 }, page = new { index = 2, size = 5 } }), viewer));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal(7, pageBody.GetProperty("total").GetInt64());
        Assert.Equal(["row-5", "row-6"], pageBody.GetProperty("items").EnumerateArray().Select(static r => r.GetProperty("name").GetString()));
        var (pageDenied, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/report-dataset-rows:list", JsonSerializer.Serialize(new { datasetCode = SampleReportDataset.Code, page = new { index = 1, size = 5 } }), blind));
        Assert.Equal(HttpStatusCode.Forbidden, pageDenied.StatusCode);
    }

    [Fact]
    public async Task Browse_AndResolve_OnlyOfferReportsWhoseDatasetsTheCallerCanRead()
    {
        await using var server = await StartAsync();
        var platform = TestTokens.Issue("root", null, Admin);
        var (_, report) = await CreateAsync(server, platform, "readable", open: true, category: null, refreshSeconds: 30);
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync(server, platform, report)).Response.StatusCode);

        var (viewerBrowse, viewerBrowseBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/reports:browse?bodyType=Table", token: TestTokens.Issue("ann", "acme", Viewer)));
        Assert.Equal(HttpStatusCode.OK, viewerBrowse.StatusCode);
        var item = Assert.Single(viewerBrowseBody.GetProperty("items").EnumerateArray());
        Assert.Equal(30, item.GetProperty("refreshSeconds").GetInt32());
        var (dashboards, dashboardsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/reports:browse?bodyType=Dashboard", token: TestTokens.Issue("ann", "acme", Viewer)));
        Assert.Equal(HttpStatusCode.OK, dashboards.StatusCode);
        Assert.Empty(dashboardsBody.GetProperty("items").EnumerateArray());

        var blind = TestTokens.Issue("bob", "acme", Blind);
        var (blindBrowse, blindBrowseBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/reports:browse", token: blind));
        Assert.Equal(HttpStatusCode.OK, blindBrowse.StatusCode);
        Assert.Empty(blindBrowseBody.GetProperty("items").EnumerateArray());
        var (blindResolve, blindResolveBody) = await ResolveAsync(server, blind, "readable");
        Assert.Equal(HttpStatusCode.Forbidden, blindResolve.StatusCode);
        Assert.Equal("REPORTING_DENIED_003", Code(blindResolveBody));
        var (noView, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/reports:browse", token: TestTokens.Issue("gus", "acme", "viewer")));
        Assert.Equal(HttpStatusCode.Forbidden, noView.StatusCode);
    }

    [Fact]
    public async Task UsersDataset_ReturnsOnlyTheCallersTenantUsers()
    {
        await using var server = await StartAsync();
        foreach (var (tenant, name) in new[] { ("acme", "acme.report"), ("globex", "globex.report") })
        {
            var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName = name, displayName = name }), TestTokens.Issue("admin-" + tenant, tenant, "admin")));
            Assert.True(created.StatusCode == HttpStatusCode.Created, createdBody.ToString());
        }

        var (acme, acmeBody) = await QueryAsync(server, TestTokens.Issue("ann", "acme", Viewer), UserReportDataset.Definition.Code);
        Assert.True(acme.StatusCode == HttpStatusCode.OK, acmeBody.ToString());
        var names = acmeBody.GetProperty("rows").EnumerateArray().Select(static r => r.GetProperty("userName").GetString()).ToList();
        Assert.Contains("acme.report", names);
        Assert.DoesNotContain("globex.report", names);
        Assert.DoesNotContain("superadmin", names);
        var globex = (await QueryAsync(server, TestTokens.Issue("gil", "globex", Viewer), UserReportDataset.Definition.Code)).Body.GetProperty("rows").EnumerateArray().Select(static r => r.GetProperty("userName").GetString()).ToList();
        Assert.Contains("globex.report", globex);
        Assert.DoesNotContain("acme.report", globex);
        var (badStatus, badStatusBody) = await QueryAsync(server, TestTokens.Issue("ann", "acme", Viewer), UserReportDataset.Definition.Code, new { status = "Sleeping" });
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
        Assert.Equal("REPORTING_VALIDATION_006", Code(badStatusBody));
    }

    [Fact]
    public async Task UsersDataset_AppliesFieldSecurity_AndRefusesFilteringByProtectedFields()
    {
        var (server, _, admin) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: AddTestDatasets);
        await using var running = server;
        var (erin, erinBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"erin","displayName":"Erin","email":"erin@contoso.com","phoneNumber":"13800001111"}""", admin));
        Assert.True(erin.StatusCode == HttpStatusCode.Created, erinBody.ToString());
        var (_, finnBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"finn","displayName":"Finn","password":"Finn@123456"}""", admin));
        var (_, roleBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"report-viewer","name":"Report viewer","dataScope":"All"}""", admin));
        var roleId = roleBody.GetProperty("id").GetString()!;
        var (granted, grantedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:grant", """{"permissions":["identity.users.read","reporting.reports.view"]}""", admin));
        Assert.True(granted.IsSuccessStatusCode, grantedBody.ToString());
        await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:assign", $$"""{"userIds":["{{finnBody.GetProperty("id").GetString()}}"]}""", admin));
        var finn = (await AuthFlowTests.LoginAsync(server, "finn", "Finn@123456", "contoso")).GetProperty("accessToken").GetString()!;
        var (rule, ruleBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/field-security", $$"""{"targetKind":"Role","targetId":"{{roleId}}","entity":"identity.users","field":"email","strategy":"PartialMask","keepHead":2,"keepTail":4}""", admin));
        Assert.True(rule.StatusCode == HttpStatusCode.Created, ruleBody.ToString());

        // 受保护的字段按策略打码，没规则的字段照常；没有这条规则的人看到原值
        var (query, queryBody) = await QueryAsync(server, finn, UserReportDataset.Definition.Code);
        Assert.True(query.StatusCode == HttpStatusCode.OK, queryBody.ToString());
        var row = queryBody.GetProperty("rows").EnumerateArray().Single(static r => r.GetProperty("userName").GetString() == "erin");
        Assert.Equal("er**********.com", row.GetProperty("email").GetString());
        Assert.Equal("13800001111", row.GetProperty("phoneNumber").GetString());
        var full = (await QueryAsync(server, admin, UserReportDataset.Definition.Code)).Body.GetProperty("rows").EnumerateArray().Single(static r => r.GetProperty("userName").GetString() == "erin");
        Assert.Equal("erin@contoso.com", full.GetProperty("email").GetString());

        // 按受保护的字段筛选会泄露它的值：参数与字段同名即与列表的查询门控一样拒绝
        var (filtered, filteredBody) = await QueryAsync(server, finn, ProtectedReportDataset.Code, new { email = "erin@contoso.com" });
        Assert.Equal(HttpStatusCode.Forbidden, filtered.StatusCode);
        Assert.Equal("REPORTING_DENIED_005", Code(filteredBody));
        var (unfiltered, unfilteredBody) = await QueryAsync(server, finn, ProtectedReportDataset.Code);
        Assert.Equal(HttpStatusCode.OK, unfiltered.StatusCode);
        Assert.Equal("er**********.com", unfilteredBody.GetProperty("rows")[0].GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.OK, (await QueryAsync(server, admin, ProtectedReportDataset.Code, new { email = "erin@contoso.com" })).Response.StatusCode);
    }

    [Fact]
    public async Task ExportCenter_PagesThroughDatasetRows_BeyondTheQueryLimit()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            AddTestDatasets(builder);
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root), new("BasicApp:Reporting:MaxRows", "5")]);
        });
        await using var running = server;
        var request = new
        {
            businessType = "report-dataset-rows.list",
            format = "Csv",
            scope = "All",
            taskName = "sample",
            querySnapshot = JsonSerializer.Serialize(new { datasetCode = SampleReportDataset.Code, parameters = new { count = 7 }, page = new { index = 1, size = 20 } }),
            columns = new object[] { new { key = "name", title = "Name" }, new { key = "amount", title = "Amount" } },
        };
        var (submitted, task) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(request), platform));
        Assert.True(submitted.IsSuccessStatusCode, task.ToString());
        JsonElement done = default;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            done = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/export-tasks/{task.GetProperty("id").GetString()}", token: platform))).Body;
            if (done.GetProperty("status").GetString() is "Success" or "Failed")
            {
                break;
            }

            await Task.Delay(100);
        }

        Assert.True(done.GetProperty("status").GetString() == "Success", done.ToString());
        var link = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/files/{done.GetProperty("fileId").GetString()}:presign", token: platform))).Body.GetProperty("url").GetString()!;
        var bytes = await server.Client.GetByteArrayAsync(link);
        var csv = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Equal(8, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("row-6,6\r\n", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DemoData_WritesPublishedGlobalReports_Once()
    {
        await using var server = await StartAsync([new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        var platform = TestTokens.Issue("root", null, Admin);

        var (list, listBody) = await ListAsync(server, platform);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        // 三张开放、已发布的全局报表在前，之后是状态演示与大屏演示种子补的三张
        var all = listBody.GetProperty("items").EnumerateArray().ToList();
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

        // 租户能看用户清单（持有用户读取），解析到的是嵌入资源原样
        var (resolved, resolvedBody) = await ResolveAsync(server, TestTokens.Issue("ann", "acme", Viewer), "demo.users");
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        Assert.Equal("Global", resolvedBody.GetProperty("resolvedScope").GetString());
        Assert.Equal("用户清单", Title(resolvedBody));

        // 只首写：删掉一张再跑种子不补回
        var (disabled, disabledBody) = await SetStatusAsync(server, platform, reports[1], "Disabled");
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        var (deleted, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/reports?ids={disabledBody.GetProperty("id").GetString()}", token: platform));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        await server.RunSeedersAsync();
        Assert.Equal(5, (await ListAsync(server, platform)).Body.GetProperty("total").GetInt64());
    }

    [Fact]
    public async Task ReportingModule_CanBeSwitchedOff()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Reporting:Enabled", "false")]);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (permissions, permissionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, permissions.StatusCode);
        Assert.DoesNotContain(permissionsBody.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()), static p => p!.StartsWith("reporting.", StringComparison.Ordinal));
        Assert.DoesNotContain(permissionsBody.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()), static p => p!.StartsWith("reporting.", StringComparison.Ordinal));
        var (browse, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/reports:browse", token: superadmin));
        Assert.Equal(HttpStatusCode.NotFound, browse.StatusCode);

        await Assert.ThrowsAsync<ArgumentException>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Reporting:Enabled", "maybe")]));
        await Assert.ThrowsAnyAsync<Exception>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Reporting:MaxRows", "0")]));
    }

    [Fact]
    public async Task ReportingModule_IsOnByDefault_WithItsPagesAndPermissions()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (permissions, permissionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, permissions.StatusCode);
        var pages = permissionsBody.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()).ToList();
        Assert.Contains("reporting.reports", pages);
        Assert.Contains("reporting.report-center", pages);
        Assert.Contains("reporting.screens", pages);
        Assert.Contains(ReportingPermissions.ReportsGlobalManage, permissionsBody.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()));
        foreach (var (key, route) in new[] { ("reporting.reports", "/reporting/reports"), ("reporting.report-center", "/reporting/report-center"), ("reporting.screens", "/reporting/screens") })
        {
            var page = MenuTrees.Find(permissionsBody.GetProperty("menus"), key);
            Assert.Equal(route, page.GetProperty("route").GetString());
            Assert.Equal(route.TrimStart('/') + "/index", page.GetProperty("component").GetString());
        }
    }

    [Fact]
    public async Task DatasetRegistry_RejectsInvalidRegistrations_AtStartup()
    {
        var duplicate = await Assert.ThrowsAnyAsync<Exception>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddReportDataset<SampleReportDataset>(UserReportDataset.Definition)));
        Assert.Contains("'identity.users' is registered more than once", duplicate.ToString(), StringComparison.Ordinal);

        foreach (var (definition, message) in new[]
        {
            (SampleReportDataset.Definition with { Code = "test.unregistered", Permissions = ["nope.things.read"] }, "requires permission 'nope.things.read', which is not registered"),
            (SampleReportDataset.Definition with { Code = "test.side", Permissions = [ReportingPermissions.ReportsGlobalManage] }, "only exists on Platform"),
            (SampleReportDataset.Definition with { Code = "test.entity", FieldSecurityEntity = "nope.entity" }, "field security entity 'nope.entity'"),
            (SampleReportDataset.Definition with { Code = "test.empty", Fields = [] }, "needs at least one field"),
            (SampleReportDataset.Definition with { Code = "test.range", TimeRange = new ReportDatasetTimeRange("from", "ghost", 31, 7) }, "test.range"),
        })
        {
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddReportDataset<SampleReportDataset>(definition)));
            Assert.Contains(message, failure.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// 测试数据集：按参数 <c>count</c> 生成行，把时间区间与参数写进行里，另带一个没登记的字段
    /// </summary>
    internal sealed class SampleReportDataset : IReportDataset
    {
        public const string Code = "test.sample";

        public static ReportDatasetDefinition Definition { get; } = new(
            Code,
            "Sample",
            PermissionScope.Both,
            ["identity.users.read"],
            [
                new("name", ReportFieldTypes.Text, "Name"),
                new("amount", ReportFieldTypes.Number, "Amount"),
                new("rangeStart", ReportFieldTypes.DateTime, "Range start"),
                new("rangeEnd", ReportFieldTypes.DateTime, "Range end"),
                new("tag", ReportFieldTypes.Text, "Tag"),
                new("kinds", ReportFieldTypes.Number, "Kinds"),
                new("missing", ReportFieldTypes.Text, "Missing"),
            ],
            [
                new("from", ReportFieldTypes.Date, "From"),
                new("to", ReportFieldTypes.Date, "To"),
                new("count", ReportFieldTypes.Number, "Count"),
                new("tag", ReportFieldTypes.Text, "Tag", Options: ["a", "b"]),
                new("kinds", ReportFieldTypes.Text, "Kinds", Multiple: true),
            ],
            new ReportDatasetTimeRange("from", "to", MaxDays: 31, DefaultDays: 7),
            MaxRows: 1000);

        public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
        {
            var count = (int)(query.Number("count") ?? 3);
            var range = query.TimeRange!;
            var tag = query.Text("tag") is { } text ? JsonSerializer.Serialize(text) : "null";
            var kinds = query.Texts("kinds").Count;
            var rows = Enumerable.Range(query.Offset, Math.Max(0, Math.Min(query.Limit, count - query.Offset)))
                .Select(i => JsonElement.Parse($$"""{"name":"row-{{i}}","amount":{{i}},"rangeStart":"{{range.Start:O}}","rangeEnd":"{{range.End:O}}","tag":{{tag}},"kinds":{{kinds}},"secret":"hidden"}"""))
                .ToList();
            return ValueTask.FromResult<Result<ReportDatasetRows>>(new ReportDatasetRows(rows, count));
        }
    }

    /// <summary>
    /// 套用户字段安全实体的测试数据集：参数与受保护的字段同名
    /// </summary>
    internal sealed class ProtectedReportDataset : IReportDataset
    {
        public const string Code = "test.protected";

        public static ReportDatasetDefinition Definition { get; } = new(
            Code,
            "Protected",
            PermissionScope.Both,
            ["identity.users.read"],
            [new("userName", ReportFieldTypes.Text, "User name"), new("email", ReportFieldTypes.Text, "Email")],
            [new("email", ReportFieldTypes.Text, "Email")],
            FieldSecurityEntity: "identity.users");

        public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
            => ValueTask.FromResult<Result<ReportDatasetRows>>(new ReportDatasetRows([JsonElement.Parse("""{"userName":"erin","email":"erin@contoso.com"}""")], 1));
    }

    /// <summary>
    /// 只在平台一侧的测试数据集
    /// </summary>
    internal sealed class PlatformReportDataset : IReportDataset
    {
        public const string Code = "test.platform-only";

        public static ReportDatasetDefinition Definition { get; } = new(
            Code,
            "Platform only",
            PermissionScope.Platform,
            [ReportingPermissions.ReportsGlobalManage],
            [new("name", ReportFieldTypes.Text, "Name")]);

        public ValueTask<Result<ReportDatasetRows>> QueryAsync(ReportDatasetQuery query, InvocationContext context)
            => ValueTask.FromResult<Result<ReportDatasetRows>>(new ReportDatasetRows([JsonElement.Parse("""{"name":"ops"}""")], 1));
    }
}
