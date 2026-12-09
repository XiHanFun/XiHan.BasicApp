// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Forms;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证表单模板的草稿与发布、两侧隔离、权限、列表查询与模块开关
/// </summary>
/// <remarks>
/// 草稿保存只做结构校验，发布要至少一个字段、与最新版本相同即冲突，版本不可改；并发戳过期即冲突；编码本侧唯一、只删停用的、删后同编码可重建；
/// 各侧（平台与每个租户）只看得见自己的模板；读与写各要对应权限；关掉模块宿主照常启动、页面与权限不下发
/// </remarks>
public sealed class FormsTests : IDisposable
{
    private const string Admin = "forms-admin";
    private const string Reader = "forms-reader";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private async Task<BasicAppTestServer> StartAsync()
    {
        var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.SeedAsync([], [
            .. FormsPermissions.All.SelectMany(static p => TestGrants.BothSides(GrantSubject.ForRole(Admin), p.Code)),
            .. TestGrants.BothSides(GrantSubject.ForRole(Reader), FormsPermissions.TemplatesRead),
        ]);
        return server;
    }

    private static Task<(HttpResponseMessage Response, JsonElement Body)> CreateAsync(BasicAppTestServer server, string token, string code, string name = "Leave", string? schema = null, string? category = null)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/form-templates", JsonSerializer.Serialize(new { templateCode = code, templateName = name, draftSchema = schema, category }), token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> UpdateAsync(BasicAppTestServer server, string token, JsonElement template, string schema, string? stamp = null)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/form-templates/{template.GetProperty("id").GetString()}", JsonSerializer.Serialize(new { concurrencyStamp = stamp ?? template.GetProperty("concurrencyStamp").GetString(), templateName = template.GetProperty("templateName").GetString(), draftSchema = schema, category = "HR" }), token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> PublishAsync(BasicAppTestServer server, string token, JsonElement template)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/form-templates/{template.GetProperty("id").GetString()}:publish", JsonSerializer.Serialize(new { concurrencyStamp = template.GetProperty("concurrencyStamp").GetString() }), token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> SetStatusAsync(BasicAppTestServer server, string token, JsonElement template, string status)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/form-templates/{template.GetProperty("id").GetString()}:set-status", JsonSerializer.Serialize(new { concurrencyStamp = template.GetProperty("concurrencyStamp").GetString(), status }), token));

    private static Task<(HttpResponseMessage Response, JsonElement Body)> ListAsync(BasicAppTestServer server, string token, string body = """{"page":{"index":1,"size":50}}""")
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/form-templates:list", body, token));

    private static List<string?> Codes(JsonElement page) => page.GetProperty("items").EnumerateArray().Select(static t => t.GetProperty("templateCode").GetString()).ToList();

    [Fact]
    public async Task Templates_SaveDrafts_PublishImmutableVersions_AndGuardConcurrency()
    {
        await using var server = await StartAsync();
        var acme = TestTokens.Issue("alice", "acme", Admin);

        // 不给文档即空白表单，还没有已发布版本；没有字段发布不了
        var (created, template) = await CreateAsync(server, acme, "leave");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(0, template.GetProperty("publishedVersion").GetInt32());
        Assert.Equal("Active", template.GetProperty("status").GetString());
        Assert.Contains("\"children\":[]", template.GetProperty("draftSchema").GetString(), StringComparison.Ordinal);
        var (empty, emptyBody) = await PublishAsync(server, acme, template);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("FORMS_VALIDATION_001", emptyBody.GetProperty("code").GetString());

        // 保存草稿再发布：版本 1；草稿没改再发布即冲突
        var (saved, savedBody) = await UpdateAsync(server, acme, template, FormValuesTests.LeaveSchema);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal("HR", savedBody.GetProperty("category").GetString());
        var (published, publishedBody) = await PublishAsync(server, acme, savedBody);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal(1, publishedBody.GetProperty("publishedVersion").GetInt32());
        var (again, againBody) = await PublishAsync(server, acme, publishedBody);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("FORMS_CONFLICT_003", againBody.GetProperty("code").GetString());

        // 带旧的并发戳保存或发布即冲突
        var (stale, staleBody) = await UpdateAsync(server, acme, savedBody, FormValuesTests.LeaveSchema.Replace("\"Reason\"", "\"Why\"", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("FORMS_CONFLICT_004", staleBody.GetProperty("code").GetString());
        var (stalePublish, stalePublishBody) = await PublishAsync(server, acme, savedBody);
        Assert.Equal(HttpStatusCode.Conflict, stalePublish.StatusCode);
        Assert.Equal("FORMS_CONFLICT_004", stalePublishBody.GetProperty("code").GetString());

        // 改草稿发布版本 2，版本 1 原样保留
        var second = FormValuesTests.LeaveSchema.Replace("\"Reason\"", "\"Why\"", StringComparison.Ordinal);
        var (edited, editedBody) = await UpdateAsync(server, acme, publishedBody, second);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var (v2, v2Body) = await PublishAsync(server, acme, editedBody);
        Assert.Equal(HttpStatusCode.OK, v2.StatusCode);
        Assert.Equal(2, v2Body.GetProperty("publishedVersion").GetInt32());
        var id = v2Body.GetProperty("id").GetString();
        var (versions, versionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}:list-versions", token: acme));
        Assert.Equal(HttpStatusCode.OK, versions.StatusCode);
        Assert.Equal([2, 1], versionsBody.GetProperty("items").EnumerateArray().Select(static v => v.GetProperty("version").GetInt32()));
        Assert.All(versionsBody.GetProperty("items").EnumerateArray(), static v => Assert.Equal(7, v.GetProperty("fieldCount").GetInt32()));
        var (first, firstBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}:get-version?version=1", token: acme));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(FormValuesTests.LeaveSchema, firstBody.GetProperty("schema").GetString());
        Assert.Equal("Reason", firstBody.GetProperty("fields")[0].GetProperty("label").GetString());
        Assert.Equal("leave", firstBody.GetProperty("templateCode").GetString());
        var (missing, missingBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}:get-version?version=3", token: acme));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("FORMS_NOTFOUND_002", missingBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Templates_ValidateSchemasAndCodes_AndDeleteOnlyDisabled()
    {
        await using var server = await StartAsync();
        var acme = TestTokens.Issue("alice", "acme", Admin);

        foreach (var schema in new[] { "not json", """{"schemaVersion":2,"children":[]}""", """{"schemaVersion":1,"children":[{"id":"a","type":"field","kind":"text","key":"k"},{"id":"b","type":"field","kind":"text","key":"k"}]}""" })
        {
            var (invalid, invalidBody) = await CreateAsync(server, acme, "bad", schema: schema);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Equal("FORMS_VALIDATION_001", invalidBody.GetProperty("code").GetString());
        }

        foreach (var code in new[] { "has space", "-leading", new string('x', 101) })
        {
            var (badCode, badCodeBody) = await CreateAsync(server, acme, code);
            Assert.Equal(HttpStatusCode.BadRequest, badCode.StatusCode);
            Assert.True(badCodeBody.GetProperty("errors").TryGetProperty("templateCode", out _), code);
        }

        var (created, template) = await CreateAsync(server, acme, "hr.leave-v1", schema: FormValuesTests.LeaveSchema);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var (duplicate, duplicateBody) = await CreateAsync(server, acme, "hr.leave-v1");
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("FORMS_CONFLICT_001", duplicateBody.GetProperty("code").GetString());
        var (badDraft, badDraftBody) = await UpdateAsync(server, acme, template, "[]");
        Assert.Equal(HttpStatusCode.BadRequest, badDraft.StatusCode);
        Assert.Equal("FORMS_VALIDATION_001", badDraftBody.GetProperty("code").GetString());

        // 启用的逐项拒绝；停用后可删，删后同编码可以重建
        var id = template.GetProperty("id").GetString()!;
        var (enabled, enabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/form-templates?ids={id}", token: acme));
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        Assert.Equal("FORMS_CONFLICT_002", enabledBody.GetProperty("failed")[0].GetProperty("code").GetString());
        var (disabled, disabledBody) = await SetStatusAsync(server, acme, template, "Disabled");
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        Assert.Equal("Disabled", disabledBody.GetProperty("status").GetString());
        var (deleted, deletedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/form-templates?ids={id}", token: acme));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(id, deletedBody.GetProperty("succeeded")[0].GetString());
        var (gone, goneBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}", token: acme));
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal("FORMS_NOTFOUND_001", goneBody.GetProperty("code").GetString());
        var (recreated, _) = await CreateAsync(server, acme, "hr.leave-v1");
        Assert.Equal(HttpStatusCode.Created, recreated.StatusCode);
    }

    [Fact]
    public async Task Templates_AreIsolatedBySide_AndNeedTheirPermissions()
    {
        await using var server = await StartAsync();
        var platform = TestTokens.Issue("root", null, Admin);
        var acme = TestTokens.Issue("alice", "acme", Admin);
        var globex = TestTokens.Issue("gary", "globex", Admin);
        var (created, template) = await CreateAsync(server, acme, "leave", schema: FormValuesTests.LeaveSchema);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = template.GetProperty("id").GetString();

        // 别的租户与平台看不见、改不了，可以建同编码的模板
        foreach (var other in new[] { globex, platform })
        {
            var (get, getBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}", token: other));
            Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
            Assert.Equal("FORMS_NOTFOUND_001", getBody.GetProperty("code").GetString());
            var (publish, _) = await PublishAsync(server, other, template);
            Assert.Equal(HttpStatusCode.NotFound, publish.StatusCode);
            var (list, listBody) = await ListAsync(server, other);
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            Assert.Empty(Codes(listBody));
            var (own, _) = await CreateAsync(server, other, "leave");
            Assert.Equal(HttpStatusCode.Created, own.StatusCode);
        }

        // 只读角色能看不能写；没有授予的连列表都看不了
        var reader = TestTokens.Issue("rita", "acme", Reader);
        var (readable, readableBody) = await ListAsync(server, reader);
        Assert.Equal(HttpStatusCode.OK, readable.StatusCode);
        Assert.Equal(["leave"], Codes(readableBody));
        var (detail, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/form-templates/{id}", token: reader));
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var (write, _) = await CreateAsync(server, reader, "other");
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        var (publishDenied, _) = await PublishAsync(server, reader, template);
        Assert.Equal(HttpStatusCode.Forbidden, publishDenied.StatusCode);
        var (stranger, _) = await ListAsync(server, TestTokens.Issue("sam", "acme"));
        Assert.Equal(HttpStatusCode.Forbidden, stranger.StatusCode);
    }

    [Fact]
    public async Task List_FiltersByKeywordStatusAndCategory_SortsByWhitelist()
    {
        await using var server = await StartAsync();
        var acme = TestTokens.Issue("alice", "acme", Admin);
        var (_, leave) = await CreateAsync(server, acme, "leave", "Leave request", category: "HR");
        await CreateAsync(server, acme, "expense", "Expense claim", category: "Finance");
        await CreateAsync(server, acme, "trip", "Business trip", category: "HR");
        await SetStatusAsync(server, acme, leave, "Disabled");

        var (byStatus, byStatusBody) = await ListAsync(server, acme, """{"page":{"index":1,"size":50},"filters":[{"field":"status","operator":"eq","value":"Disabled"}]}""");
        Assert.Equal(HttpStatusCode.OK, byStatus.StatusCode);
        Assert.Equal(["leave"], Codes(byStatusBody));
        var (byCategory, byCategoryBody) = await ListAsync(server, acme, """{"page":{"index":1,"size":50},"filters":[{"field":"category","operator":"eq","value":"HR"}],"sorts":[{"field":"templateName","descending":true}]}""");
        Assert.Equal(HttpStatusCode.OK, byCategory.StatusCode);
        Assert.Equal(["leave", "trip"], Codes(byCategoryBody));
        var (byKeyword, byKeywordBody) = await ListAsync(server, acme, """{"page":{"index":1,"size":50},"keyword":"claim"}""");
        Assert.Equal(HttpStatusCode.OK, byKeyword.StatusCode);
        Assert.Equal(["expense"], Codes(byKeywordBody));
        Assert.False(byKeywordBody.GetProperty("items")[0].TryGetProperty("draftSchema", out _));

        var (badFilter, badFilterBody) = await ListAsync(server, acme, """{"page":{"index":1,"size":50},"filters":[{"field":"draftSchema","operator":"eq","value":"x"}]}""");
        Assert.Equal(HttpStatusCode.BadRequest, badFilter.StatusCode);
        Assert.Equal("FORMS_VALIDATION_004", badFilterBody.GetProperty("code").GetString());
        var (badSort, badSortBody) = await ListAsync(server, acme, """{"page":{"index":1,"size":50},"sorts":[{"field":"draftSchema"}]}""");
        Assert.Equal(HttpStatusCode.BadRequest, badSort.StatusCode);
        Assert.Equal("FORMS_VALIDATION_004", badSortBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task FormsModule_CanBeSwitchedOff()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Forms:Enabled", "false")]);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (permissions, permissionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, permissions.StatusCode);
        Assert.DoesNotContain("forms.templates", permissionsBody.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()));
        Assert.DoesNotContain(permissionsBody.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()), static p => p!.StartsWith("forms.", StringComparison.Ordinal));
        var (list, _) = await ListAsync(server, superadmin);
        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        var (docs, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/openapi.json"));
        Assert.Equal(HttpStatusCode.OK, docs.StatusCode);

        await Assert.ThrowsAsync<ArgumentException>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Forms:Enabled", "maybe")]));
    }

    [Fact]
    public async Task FormsModule_IsOnByDefault_WithItsPageAndPermissions()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (permissions, permissionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, permissions.StatusCode);
        Assert.Contains("forms.templates", permissionsBody.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()));
        Assert.Contains(FormsPermissions.TemplatesUpdate, permissionsBody.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()));
        var page = MenuTrees.Find(permissionsBody.GetProperty("menus"), "forms.templates");
        Assert.Equal("/forms/templates", page.GetProperty("route").GetString());
        Assert.Equal("forms/templates/index", page.GetProperty("component").GetString());
    }
}
