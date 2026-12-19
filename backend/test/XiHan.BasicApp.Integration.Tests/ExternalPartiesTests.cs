// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 外部主体与外部账号
/// </summary>
/// <remarks>
/// 夹具登记包 <c>crm</c> 的两个权限码，只有 <c>crm.orders.read</c> 对外开放；类别由平台运营在内建字典里加，用例加一个 <c>partner</c>（首页 <c>/partner/home</c>）：
/// 外部账号只拿得到对外开放的码，子账号再以主账号此刻持有的为上限；直接授予不对外开放的码逐项被拒，委托它（或带着它的角色）写入即拒绝；
/// 主体停用、主账号停用即不能登录；双因素可以只要求某个类别；首页取类别的附加值；停用的类别不能再选、已归此类的主体照旧；用户列表标出外部账号
/// </remarks>
public sealed class ExternalPartiesTests : IDisposable
{
    private const string OrdersRead = "crm.orders.read";

    private const string OrdersExport = "crm.orders.export";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static string? Code(JsonElement body) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty("code", out var code) ? code.GetString() : null;

    /// <summary>
    /// 平台运营往类别字典里加一项
    /// </summary>
    /// <returns>字典与项的主键</returns>
    private static async Task<(string DictId, string ItemId)> AddCategoryAsync(BasicAppTestServer server, string platform, string code, string? homePath = null)
    {
        var (listed, listedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts:list", $$"""{"page":{"index":1,"size":50},"filters":[{"field":"code","operator":"eq","value":"{{ExternalAccounts.CategoryDict}}"}]}""", platform));
        Assert.True(listed.StatusCode == HttpStatusCode.OK, listedBody.ToString());
        var dict = Assert.Single(listedBody.GetProperty("items").EnumerateArray());
        Assert.True(dict.GetProperty("isBuiltIn").GetBoolean());
        var dictId = dict.GetProperty("id").GetString()!;
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items", JsonSerializer.Serialize(new { dictId, code, name = code.ToUpperInvariant(), value = homePath }), platform));
        Assert.True(created.StatusCode == HttpStatusCode.Created, createdBody.ToString());
        return (dictId, createdBody.GetProperty("id").GetString()!);
    }

    [Fact]
    public async Task ExternalAccounts_HoldOnlyExternalCodes_CappedByTheMaster_AndFollowThePartyStatus()
    {
        var (server, platform, admin) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddPermissionCatalog("crm", [
                new PermissionDescriptor(OrdersRead, "Read orders", PermissionScope.Both, external: true),
                new PermissionDescriptor(OrdersExport, "Export orders", PermissionScope.Both),
            ]);
        });
        await using var running = server;
        async Task<string> CreateUser(string name) => (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", $$"""{"userName":"{{name}}","displayName":"{{name}}","password":"User@123456"}""", admin))).Body.GetProperty("id").GetString()!;
        var alice = await CreateUser("alice");
        var bob = await CreateUser("bob");

        // 类别字典开箱是空的：平台运营加了项，租户这一侧即可选，名称与首页取字典项
        async Task<List<JsonElement>> CategoriesAsync()
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/external-parties:categories", token: admin));
            Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
            return body.GetProperty("items").EnumerateArray().ToList();
        }

        Assert.Empty(await CategoriesAsync());
        var (_, partnerItem) = await AddCategoryAsync(server, platform, "partner", "/partner/home");
        var listedCategory = Assert.Single(await CategoriesAsync());
        Assert.Equal(("partner", "PARTNER", "/partner/home", false), (listedCategory.GetProperty("code").GetString(), listedCategory.GetProperty("label").GetString(), listedCategory.GetProperty("homePath").GetString(), listedCategory.GetProperty("disabled").GetBoolean()));

        // 主体：类别要在字典里，编码本侧唯一
        var (unknown, unknownBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/external-parties", """{"code":"acme","name":"Acme","category":"vendor"}""", admin));
        Assert.Equal((HttpStatusCode.BadRequest, "IDENTITY_VALIDATION_030"), (unknown.StatusCode, Code(unknownBody)));
        var (party, partyBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/external-parties", """{"code":"acme","name":"Acme","category":"partner"}""", admin));
        Assert.True(party.StatusCode == HttpStatusCode.Created, partyBody.ToString());
        var partyId = partyBody.GetProperty("id").GetString()!;
        var (taken, takenBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/external-parties", """{"code":"acme","name":"Again","category":"partner"}""", admin));
        Assert.Equal((HttpStatusCode.Conflict, "IDENTITY_CONFLICT_020"), (taken.StatusCode, Code(takenBody)));

        // 挂入账号：第一个成为主账号
        var (attached, attachedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/external-parties/{partyId}:attach-accounts", $$"""{"userIds":["{{alice}}","{{bob}}"]}""", admin));
        Assert.True(attached.StatusCode == HttpStatusCode.OK, attachedBody.ToString());
        Assert.Equal(2, attachedBody.GetProperty("succeeded").GetArrayLength());
        var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/external-parties/{partyId}", token: admin));
        Assert.Equal(alice, detail.GetProperty("party").GetProperty("masterUserId").GetString());
        Assert.Equal(["alice", "bob"], detail.GetProperty("accounts").EnumerateArray().Select(static a => a.GetProperty("userName").GetString()).ToList());

        // 主账号经角色拿到对外开放与不开放的码：只留对外开放的；首页按类别
        var role = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"partner","name":"Partner"}""", admin))).Body.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{role}:grant", $$"""{"permissions":["{{OrdersRead}}","{{OrdersExport}}","identity.users.read"]}""", admin))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{role}:assign", $$"""{"userIds":["{{alice}}"]}""", admin))).Response.StatusCode);
        async Task<(List<string?> Permissions, string? Home)> PermissionsOf(string userName)
        {
            var token = (await AuthFlowTests.LoginAsync(server, userName, "User@123456", "contoso")).GetProperty("accessToken").GetString()!;
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: token));
            Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
            var home = body.TryGetProperty("homePath", out var path) && path.ValueKind == JsonValueKind.String ? path.GetString() : null;
            return (body.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()).ToList(), home);
        }

        var master = await PermissionsOf("alice");
        Assert.Equal([OrdersRead], master.Permissions);
        Assert.Equal("/partner/home", master.Home);

        // 类别停用：不能再选给主体，已归此类的主体照常能改、首页照旧
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/dict-items/{partnerItem}", """{"name":"PARTNER","value":"/partner/home","status":"Disabled"}""", platform))).Response.StatusCode);
        Assert.True(Assert.Single(await CategoriesAsync()).GetProperty("disabled").GetBoolean());
        var (closedCategory, closedCategoryBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/external-parties", """{"code":"globex","name":"Globex","category":"partner"}""", admin));
        Assert.Equal((HttpStatusCode.BadRequest, "IDENTITY_VALIDATION_030"), (closedCategory.StatusCode, Code(closedCategoryBody)));
        var (renamed, renamedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/external-parties/{partyId}", """{"name":"Acme Corp","category":"partner"}""", admin));
        Assert.True(renamed.StatusCode == HttpStatusCode.OK, renamedBody.ToString());
        Assert.Equal("/partner/home", (await PermissionsOf("alice")).Home);

        // 直接授予：不对外开放的码逐项被拒；子账号以主账号持有的为上限
        var (granted, grantedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/user-grants:grant", $$"""{"userId":"{{bob}}","permissions":["{{OrdersRead}}","{{OrdersExport}}"]}""", admin));
        Assert.True(granted.StatusCode == HttpStatusCode.OK, grantedBody.ToString());
        Assert.Equal("ACCESS_VALIDATION_064", Assert.Single(grantedBody.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        Assert.Equal([OrdersRead], (await PermissionsOf("bob")).Permissions);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{role}:unassign", $$"""{"userIds":["{{alice}}"]}""", admin))).Response.StatusCode);
        Assert.Empty((await PermissionsOf("bob")).Permissions);

        // 双因素只要求 partner 类别
        var (policy, policyBody) = await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TwoFactorPolicy.ConfigKey, """{"requiredCategories":["partner"]}""");
        Assert.True(policy == HttpStatusCode.OK, policyBody.ToString());
        Assert.True((await AuthFlowTests.LoginAsync(server, "bob", "User@123456", "contoso")).GetProperty("twoFactorEnrollmentRequired").GetBoolean());
        Assert.False((await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "contoso")).GetProperty("twoFactorEnrollmentRequired").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TwoFactorPolicy.ConfigKey, """{"requiredForAll":false}""")).Status);

        // 主账号停用：子账号不能登录；主体停用：都不能登录
        async Task<string?> LoginCode(string userName)
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:login", $$"""{"userName":"{{userName}}","password":"User@123456","tenant":"contoso"}"""));
            return response.StatusCode == HttpStatusCode.OK ? null : Code(body);
        }

        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:disable", $$"""{"ids":["{{alice}}"]}""", admin))).Response.StatusCode);
        Assert.Equal("IDENTITY_DENIED_027", await LoginCode("bob"));
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:enable", $$"""{"ids":["{{alice}}"]}""", admin))).Response.StatusCode);
        Assert.Null(await LoginCode("bob"));

        // 已登录的续期同样核对：主体停用后不再续签，刷新令牌还在有效期里也不行
        var signedIn = (await AuthFlowTests.LoginAsync(server, "alice", "User@123456", "contoso")).GetProperty("refreshToken").GetString()!;
        async Task<(HttpStatusCode Status, JsonElement Body)> RefreshAsync(string refreshToken)
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:refresh", JsonSerializer.Serialize(new { refreshToken })));
            return (response.StatusCode, body);
        }

        var (renewed, renewedBody) = await RefreshAsync(signedIn);
        Assert.True(renewed == HttpStatusCode.OK, renewedBody.ToString());
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/external-parties:set-status", $$"""{"ids":["{{partyId}}"],"status":"Disabled"}""", admin))).Response.StatusCode);
        Assert.Equal("IDENTITY_DENIED_026", await LoginCode("alice"));
        var (refused, refusedBody) = await RefreshAsync(renewedBody.GetProperty("refreshToken").GetString()!);
        Assert.Equal((HttpStatusCode.Forbidden, "IDENTITY_DENIED_026"), (refused, Code(refusedBody)));
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/external-parties:set-status", $$"""{"ids":["{{partyId}}"],"status":"Active"}""", admin))).Response.StatusCode);

        // 外部主体也是数据范围维度；还挂着账号的不能删，移出后回到员工
        var (_, options) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/data-scope-dimensions:options?dimension={ExternalAccounts.PartyDimension}&keyword=acm", token: admin));
        Assert.Equal(partyId, Assert.Single(options.GetProperty("items").EnumerateArray()).GetProperty("key").GetString());

        // 也是 Telegram 群绑定的主体类型
        var (_, bindingOptions) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/telegram-chat-bindings:options", token: admin));
        Assert.Contains(bindingOptions.GetProperty("ownerKinds").EnumerateArray(), static k => k.GetProperty("kind").GetString() == ExternalAccounts.PartyDimension);
        var (_, owners) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/telegram-chat-bindings:owners?ownerKind={ExternalAccounts.PartyDimension}&keyword=acm", token: admin));
        Assert.Equal(partyId, Assert.Single(owners.GetProperty("items").EnumerateArray()).GetProperty("key").GetString());
        var (_, deleted) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/external-parties?ids={partyId}", token: admin));
        Assert.Equal("IDENTITY_CONFLICT_021", Assert.Single(deleted.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/external-parties/{partyId}:detach-accounts", $$"""{"userIds":["{{alice}}","{{bob}}"]}""", admin))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{role}:assign", $$"""{"userIds":["{{bob}}"]}""", admin))).Response.StatusCode);
        var staff = await PermissionsOf("bob");
        Assert.Contains(OrdersExport, staff.Permissions);
        Assert.Contains("identity.users.read", staff.Permissions);
        Assert.Null(staff.Home);
        var (_, deletedAgain) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/external-parties?ids={partyId}", token: admin));
        Assert.Equal(partyId, Assert.Single(deletedAgain.GetProperty("succeeded").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task UserList_MarksExternalAccounts_AndTheCatalogMarksTheCodesOpenToThem()
    {
        // 委托弹窗选接收人用 users.list：外部账号带标记，权限目录给出对外开放的码，前端据此收窄可委托的码
        var (server, platform, admin) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddPermissionCatalog("crm", [
                new PermissionDescriptor(OrdersRead, "Read orders", PermissionScope.Both, external: true),
                new PermissionDescriptor(OrdersExport, "Export orders", PermissionScope.Both),
            ]);
        });
        await using var running = server;
        await AddCategoryAsync(server, platform, "partner");
        async Task<string> CreateUser(string name) => (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", $$"""{"userName":"{{name}}","displayName":"{{name}}","password":"User@123456"}""", admin))).Body.GetProperty("id").GetString()!;
        var alice = await CreateUser("ext.alice");
        var carol = await CreateUser("ext.carol");
        var partyId = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/external-parties", """{"code":"acme","name":"Acme","category":"partner"}""", admin))).Body.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/external-parties/{partyId}:attach-accounts", $$"""{"userIds":["{{carol}}"]}""", admin))).Response.StatusCode);

        async Task<Dictionary<string, bool>> ExternalFlagsAsync()
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", """{"page":{"index":1,"size":50},"filters":[],"sorts":[],"keyword":"ext."}""", admin));
            Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
            return body.GetProperty("items").EnumerateArray().ToDictionary(static u => u.GetProperty("id").GetString()!, static u => u.GetProperty("isExternalAccount").GetBoolean());
        }

        Assert.Equal(new Dictionary<string, bool> { [alice] = false, [carol] = true }, await ExternalFlagsAsync());

        // 移出主体即回到员工
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/external-parties/{partyId}:detach-accounts", $$"""{"userIds":["{{carol}}"]}""", admin))).Response.StatusCode);
        Assert.Equal(new Dictionary<string, bool> { [alice] = false, [carol] = false }, await ExternalFlagsAsync());

        var (catalogResponse, catalog) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/permissions", token: admin));
        Assert.True(catalogResponse.StatusCode == HttpStatusCode.OK, catalog.ToString());
        var external = catalog.GetProperty("items").EnumerateArray().ToDictionary(static p => p.GetProperty("code").GetString()!, static p => p.TryGetProperty("external", out var value) && value.GetBoolean());
        Assert.Equal((true, false), (external[OrdersRead], external[OrdersExport]));
    }

    [Fact]
    public async Task Delegations_ToExternalAccounts_RejectCodesNotOpenToThem_WhenWritten()
    {
        var (server, platform, admin) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddPermissionCatalog("crm", [
                new PermissionDescriptor(OrdersRead, "Read orders", PermissionScope.Both, external: true),
                new PermissionDescriptor(OrdersExport, "Export orders", PermissionScope.Both),
            ]);
        });
        await using var running = server;
        await AddCategoryAsync(server, platform, "partner");
        async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string path, string body)
        {
            var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body, admin));
            return (response.StatusCode, json);
        }

        async Task<string> CreateUser(string name) => (await SendAsync(HttpMethod.Post, "/api/users", $$"""{"userName":"{{name}}","displayName":"{{name}}","password":"User@123456"}""")).Body.GetProperty("id").GetString()!;
        async Task<string> CreateRole(string code, params string[] permissions)
        {
            var id = (await SendAsync(HttpMethod.Post, "/api/roles", $$"""{"code":"{{code}}","name":"{{code}}"}""")).Body.GetProperty("id").GetString()!;
            if (permissions.Length > 0)
            {
                Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/roles/{id}:grant", JsonSerializer.Serialize(new { permissions }))).Status);
            }

            return id;
        }

        var alice = await CreateUser("alice");
        var bob = await CreateUser("bob");
        var carol = await CreateUser("carol");
        var partyId = (await SendAsync(HttpMethod.Post, "/api/external-parties", """{"code":"acme","name":"Acme","category":"partner"}""")).Body.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/external-parties/{partyId}:attach-accounts", $$"""{"userIds":["{{carol}}"]}""")).Status);

        // 委托人 alice 是员工，持有三个角色：sales 两个码都有，reader 只有对外开放的，reseller 自己没有授予、从 sales 继承
        var sales = await CreateRole("sales", OrdersRead, OrdersExport);
        var reader = await CreateRole("reader", OrdersRead);
        var reseller = await CreateRole("reseller");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/roles/{reseller}:set-parents", $$"""{"parentIds":["{{sales}}"]}""")).Status);
        foreach (var role in new[] { sales, reader, reseller })
        {
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/roles/{role}:assign", $$"""{"userIds":["{{alice}}"]}""")).Status);
        }

        async Task<(HttpStatusCode Status, JsonElement Body)> DelegateAsync(string delegatee, string? permission = null, string? roleId = null)
            => await SendAsync(HttpMethod.Post, "/api/delegations", JsonSerializer.Serialize(new { delegatorId = alice, delegateeId = delegatee, permission, roleId, expiresAt = DateTimeOffset.UtcNow.AddHours(1) }));

        // 外部账号：不对外开放的码、带着它的角色（含继承来的）写入即拒绝，提示列出被拒的码
        foreach (var (permission, roleId) in new (string?, string?)[] { (OrdersExport, null), (null, sales), (null, reseller) })
        {
            var (status, body) = await DelegateAsync(carol, permission, roleId);
            Assert.Equal((HttpStatusCode.BadRequest, "ACCESS_VALIDATION_065"), (status, Code(body)));
            Assert.Equal((1, OrdersExport), (body.GetProperty("details").GetProperty("count").GetInt32(), body.GetProperty("details").GetProperty("codes").GetString()));
            Assert.Contains(OrdersExport, body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        }

        // 对外开放的码与只有它的角色照常委托；员工不受这条限制
        Assert.Equal(HttpStatusCode.Created, (await DelegateAsync(carol, permission: OrdersRead)).Status);
        Assert.Equal(HttpStatusCode.Created, (await DelegateAsync(carol, roleId: reader)).Status);
        Assert.Equal(HttpStatusCode.Created, (await DelegateAsync(bob, permission: OrdersExport)).Status);
        var token = (await AuthFlowTests.LoginAsync(server, "carol", "User@123456", "contoso")).GetProperty("accessToken").GetString()!;
        var (_, permissions) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: token));
        Assert.Equal([OrdersRead], permissions.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()));
    }
}
