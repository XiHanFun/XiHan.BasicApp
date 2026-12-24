// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Tenancy.Operations.Tenants;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证套餐门控对有效权限的收窄与套餐管理
/// </summary>
/// <remarks>
/// 种子四档套餐（免费版缺省）、租户侧权限目录、开通即绑定缺省套餐、有效权限与判定都按白名单收窄（租户管理员的 <c>*</c> 也收窄）、
/// 改白名单与换套餐立即生效（换套餐不被提交前的门控判定回填）、不受限套餐、套餐的增改删与校验、启停（不能再分配、已绑定的不受影响、缺省必须启用）、租户主体碰不到套餐管理
/// </remarks>
public sealed class EditionsTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// 按编码取套餐主键（种子写入的套餐用）
    /// </summary>
    public static async Task<string> EditionIdAsync(BasicAppTestServer server, string token, string code)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/editions", token: token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return body.GetProperty("items").EnumerateArray().Single(e => e.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;
    }

    private static List<string?> Codes(JsonElement body, string property) => body.GetProperty(property).EnumerateArray().Select(static p => p.ValueKind == JsonValueKind.String ? p.GetString() : p.GetProperty("code").GetString()).ToList();

    /// <summary>
    /// 去掉只归外部主体主账号的码
    /// </summary>
    private static List<string?> WithoutSubAccounts(IEnumerable<string?> codes) => codes.Where(static c => !c!.StartsWith("access.sub-accounts.", StringComparison.Ordinal)).ToList();

    [Fact]
    public async Task DisabledEditions_CannotBeAssigned_ButBoundTenantsKeepThem()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (seeded, seededBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/editions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, seeded.StatusCode);
        Assert.All(seededBody.GetProperty("items").EnumerateArray(), static e => Assert.Equal("Active", e.GetProperty("status").GetString()));
        var freeId = await EditionIdAsync(server, superadmin, "free");
        var basicId = await EditionIdAsync(server, superadmin, "basic");

        async Task<(HttpStatusCode Status, JsonElement Body)> SetStatusAsync(string id, string status, bool isDefault = false)
        {
            var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/editions/{id}", token: superadmin));
            var edition = detail.GetProperty("edition");
            var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/editions/{id}", JsonSerializer.Serialize(new { name = edition.GetProperty("name").GetString(), isDefault, order = edition.GetProperty("order").GetInt32(), status }), superadmin));
            return (updated.StatusCode, updatedBody);
        }

        // 租户绑了 basic，有一个管理员；记下他的有效权限
        var (bound, boundBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"bound","name":"Bound","editionId":"{{basicId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, bound.StatusCode);
        var boundId = boundBody.GetProperty("id").GetString()!;
        var (initialized, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{boundId}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        var boundAdmin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "bound")).GetProperty("accessToken").GetString()!;
        async Task<List<string?>> PermissionsAsync()
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: boundAdmin));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return body.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()).ToList();
        }

        var before = await PermissionsAsync();
        Assert.NotEmpty(before);

        // 缺省套餐必须启用：不能停用缺省的，停用的不能设为缺省，新建时也一样（缺省标记留着，什么都没改）
        var (disableDefault, disableDefaultBody) = await SetStatusAsync(freeId, "Disabled", isDefault: true);
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_017"), (disableDefault, disableDefaultBody.GetProperty("code").GetString()));
        var (createDisabledDefault, createDisabledDefaultBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/editions", """{"code":"odd","name":"Odd","isDefault":true,"status":"Disabled"}""", superadmin));
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_017"), (createDisabledDefault.StatusCode, createDisabledDefaultBody.GetProperty("code").GetString()));

        // 新建时可以直接是停用的；停用 basic：列表带状态
        var (createdDisabled, createdDisabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/editions", """{"code":"retired","name":"Retired","status":"Disabled"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, createdDisabled.StatusCode);
        Assert.Equal("Disabled", createdDisabledBody.GetProperty("edition").GetProperty("status").GetString());
        var retiredId = createdDisabledBody.GetProperty("edition").GetProperty("id").GetString()!;
        var (disabled, disabledBody) = await SetStatusAsync(basicId, "Disabled");
        Assert.Equal(HttpStatusCode.OK, disabled);
        Assert.Equal("Disabled", disabledBody.GetProperty("edition").GetProperty("status").GetString());
        var (setDefaultDisabled, setDefaultDisabledBody) = await SetStatusAsync(basicId, "Disabled", isDefault: true);
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_017"), (setDefaultDisabled, setDefaultDisabledBody.GetProperty("code").GetString()));

        // 不能再分配：开通指定它、把别的租户换到它，都被拒绝
        var (createOnDisabled, createOnDisabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"late","name":"Late","editionId":"{{basicId}}"}""", superadmin));
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_016"), (createOnDisabled.StatusCode, createOnDisabledBody.GetProperty("code").GetString()));
        var (other, otherBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", """{"tenantId":"other","name":"Other"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        Assert.Equal(freeId, otherBody.GetProperty("editionId").GetString());
        var (changeToDisabled, changeToDisabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{otherBody.GetProperty("id").GetString()}:change-edition", $$"""{"editionId":"{{basicId}}"}""", superadmin));
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_016"), (changeToDisabled.StatusCode, changeToDisabledBody.GetProperty("code").GetString()));

        // 已绑定的不受影响：权限照旧，留在原来的套餐上不算分配；换走之后就回不来了
        Assert.Equal(before, await PermissionsAsync());
        var (keep, keepBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{boundId}:change-edition", $$"""{"editionId":"{{basicId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, keep.StatusCode);
        Assert.Equal(basicId, keepBody.GetProperty("editionId").GetString());
        var (leave, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{boundId}:change-edition", $$"""{"editionId":"{{freeId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, leave.StatusCode);
        var (comeBack, comeBackBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{boundId}:change-edition", $$"""{"editionId":"{{basicId}}"}""", superadmin));
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_016"), (comeBack.StatusCode, comeBackBody.GetProperty("code").GetString()));

        // 重新启用即可再分配；停用的 retired 从没被用过，照常能删
        var (enabled, _) = await SetStatusAsync(basicId, "Active");
        Assert.Equal(HttpStatusCode.OK, enabled);
        var (changeBack, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{boundId}:change-edition", $$"""{"editionId":"{{basicId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, changeBack.StatusCode);
        var (removed, removedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/editions?ids={retiredId}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(1, removedBody.GetProperty("succeeded").GetArrayLength());
    }

    [Fact]
    public async Task Editions_GateTenantPermissions_AndFollowChangesImmediately()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        // 租户侧目录（平台主体可看）：没有平台专属权限
        var (catalog, catalogBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/permissions?side=tenant", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        var tenantSide = Codes(catalogBody, "items");
        Assert.Contains("identity.users.create", tenantSide);
        Assert.DoesNotContain("tenancy.tenants.read", tenantSide);
        var reads = tenantSide.Where(static c => c!.EndsWith(".read", StringComparison.Ordinal)).ToList();

        // 种子：四档、免费版缺省；免费版只读，企业版是租户侧全部
        var (list, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/editions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var items = listBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["free", "basic", "pro", "enterprise"], items.Select(static e => e.GetProperty("code").GetString()).ToList());
        Assert.Equal(["free"], items.Where(static e => e.GetProperty("isDefault").GetBoolean()).Select(static e => e.GetProperty("code").GetString()).ToList());
        Assert.Equal(reads.Count, items[0].GetProperty("permissionCount").GetInt32());
        Assert.Equal(tenantSide.Count, items[3].GetProperty("permissionCount").GetInt32());
        var freeId = items[0].GetProperty("id").GetString()!;
        var basicId = items[1].GetProperty("id").GetString()!;
        var enterpriseId = items[3].GetProperty("id").GetString()!;
        var (freeDetail, freeDetailBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/editions/{freeId}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, freeDetail.StatusCode);
        Assert.Equal(reads, Codes(freeDetailBody, "permissions"));

        // 开通不指定套餐 → 缺省的免费版；租户管理员持 * 也只剩只读
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", """{"tenantId":"contoso","name":"Contoso"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(freeId, createdBody.GetProperty("editionId").GetString());
        var contosoId = createdBody.GetProperty("id").GetString()!;
        var (initialized, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{contosoId}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        var tenantAdmin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "contoso")).GetProperty("accessToken").GetString()!;

        async Task<List<string?>> EffectiveAsync()
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: tenantAdmin));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return Codes(body, "permissions");
        }

        // 管理子账号的码在套餐里、可以授出去，但只有外部主体的主账号用得上，员工持 * 也没有
        Assert.Equal(WithoutSubAccounts(reads), await EffectiveAsync());
        var (gated, gatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"bob","displayName":"Bob","password":"Bob@1234567"}""", tenantAdmin));
        Assert.Equal(HttpStatusCode.Forbidden, gated.StatusCode);
        Assert.Equal("SECURITY_DENIED_004", gatedBody.GetProperty("code").GetString());
        var (ownCatalog, ownCatalogBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/permissions", token: tenantAdmin));
        Assert.Equal(HttpStatusCode.OK, ownCatalog.StatusCode);
        Assert.Equal(reads, Codes(ownCatalogBody, "items"));
        var (platformCatalog, platformCatalogBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/permissions?side=platform", token: tenantAdmin));
        Assert.Equal(HttpStatusCode.Forbidden, platformCatalog.StatusCode);
        Assert.Equal("ACCESS_DENIED_001", platformCatalogBody.GetProperty("code").GetString());

        // 租户主体碰不到套餐管理（平台侧权限，白名单里也不会有）
        var (tenantSideEditions, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/editions", token: tenantAdmin));
        Assert.Equal(HttpStatusCode.Forbidden, tenantSideEditions.StatusCode);

        // 改白名单立即生效：免费版加上建用户
        var widened = reads.Append("identity.users.create").ToList();
        var (set, setBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/editions/{freeId}:set-permissions", JsonSerializer.Serialize(new { permissions = widened }), superadmin));
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal(widened.Count, setBody.GetProperty("edition").GetProperty("permissionCount").GetInt32());
        Assert.Equal(1, setBody.GetProperty("edition").GetProperty("tenantCount").GetInt32());
        Assert.Contains("identity.users.create", await EffectiveAsync());
        var (allowed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"bob","displayName":"Bob","password":"Bob@1234567"}""", tenantAdmin));
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);

        // 白名单只能放租户能生效的权限：平台专属与目录外的码都拒绝
        foreach (var bad in new[] { "tenancy.tenants.read", "nope.things.read" })
        {
            var (rejected, rejectedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/editions/{freeId}:set-permissions", JsonSerializer.Serialize(new { permissions = new[] { bad } }), superadmin));
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.Equal("TENANCY_VALIDATION_002", rejectedBody.GetProperty("code").GetString());
        }

        // 换套餐立即生效：企业版有授权管理；换成不受限即租户侧全部；不存在的套餐 404
        var (toEnterprise, toEnterpriseBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{contosoId}:change-edition", $$"""{"editionId":"{{enterpriseId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, toEnterprise.StatusCode);
        Assert.Equal(enterpriseId, toEnterpriseBody.GetProperty("editionId").GetString());
        Assert.Contains("access.roles.grant", await EffectiveAsync());
        var (toBasic, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{contosoId}:change-edition", $$"""{"editionId":"{{basicId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, toBasic.StatusCode);
        var basic = await EffectiveAsync();
        Assert.Contains("organization.departments.create", basic);
        Assert.DoesNotContain("access.roles.grant", basic);
        Assert.DoesNotContain("identity.impersonation.start", basic);
        var (unrestricted, unrestrictedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{contosoId}:change-edition", "{}", superadmin));
        Assert.Equal(HttpStatusCode.OK, unrestricted.StatusCode);
        Assert.Equal(JsonValueKind.Null, unrestrictedBody.GetProperty("editionId").ValueKind);
        Assert.Equal(WithoutSubAccounts(tenantSide), await EffectiveAsync());
        var (missing, missingBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{contosoId}:change-edition", $$"""{"editionId":"{{Guid.NewGuid()}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("TENANCY_NOTFOUND_004", missingBody.GetProperty("code").GetString());

        // 新建：编码唯一、文法校验；设为缺省即接管开通的缺省
        var (duplicate, duplicateBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/editions", """{"code":"free","name":"Again"}""", superadmin));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("TENANCY_CONFLICT_006", duplicateBody.GetProperty("code").GetString());
        var (invalid, invalidBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/editions", """{"code":"Bad Code","name":"Bad"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.True(invalidBody.GetProperty("errors").TryGetProperty("code", out _));
        var (custom, customBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/editions", """{"code":"custom","name":"Custom","isDefault":true,"order":50,"permissions":["identity.users.read","identity.users.read"]}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, custom.StatusCode);
        Assert.Equal(["identity.users.read"], Codes(customBody, "permissions"));
        var customId = customBody.GetProperty("edition").GetProperty("id").GetString()!;
        var (afterCreate, afterCreateBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/editions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, afterCreate.StatusCode);
        Assert.Equal(["custom"], afterCreateBody.GetProperty("items").EnumerateArray().Where(static e => e.GetProperty("isDefault").GetBoolean()).Select(static e => e.GetProperty("code").GetString()).ToList());
        var (globex, globexBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", """{"tenantId":"initech","name":"Initech"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, globex.StatusCode);
        Assert.Equal(customId, globexBody.GetProperty("editionId").GetString());

        // 取消缺省后没有缺省套餐：开通必须指定
        var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/editions/{customId}", """{"name":"Custom Plan","isDefault":false,"order":50}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("Custom Plan", updatedBody.GetProperty("edition").GetProperty("name").GetString());
        var (noDefault, noDefaultBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", """{"tenantId":"hooli","name":"Hooli"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, noDefault.StatusCode);
        Assert.Equal("TENANCY_VALIDATION_003", noDefaultBody.GetProperty("code").GetString());

        // 删除：还有租户在用的逐项拒绝，没人用的删掉，不存在的 404
        var (deleted, deletedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/editions?ids={customId}&ids={freeId}&ids={Guid.NewGuid()}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal([freeId], deletedBody.GetProperty("succeeded").EnumerateArray().Select(static e => e.GetString()).ToList());
        Assert.Equal(["TENANCY_CONFLICT_007", "TENANCY_NOTFOUND_004"], deletedBody.GetProperty("failed").EnumerateArray().Select(static f => f.GetProperty("code").GetString()).ToList());
        var (gone, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/editions/{freeId}", token: superadmin));
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task Editions_ChangeEdition_IsNotUndoneByACheckBeforeCommit()
    {
        // 不拨钟：租户侧别的请求恰在换套餐之后、提交之前判定权限，只读工作单元读到的仍是旧套餐；门控失效要落在提交之后，否则旧白名单被写回缓存，要等缓存过期才生效
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var enterpriseId = Guid.Parse(await EditionIdAsync(server, superadmin, "enterprise"));
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", """{"tenantId":"contoso","name":"Contoso"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var contosoId = Guid.Parse(createdBody.GetProperty("id").GetString()!);
        var (initialized, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{contosoId}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        var tenantAdmin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "contoso")).GetProperty("accessToken").GetString()!;

        async Task<List<string?>> EffectiveAsync()
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: tenantAdmin));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return Codes(body, "permissions");
        }

        Assert.DoesNotContain("access.roles.grant", await EffectiveAsync());

        // 在一次调用里把免费版换成企业版，提交之前插入租户侧另一个请求的门控判定
        IReadOnlySet<string>? concurrent = null;
        var changed = await server.InvokeAsync(async ctx =>
        {
            var outcome = await ActivatorUtilities.CreateInstance<ChangeTenantEdition>(ctx.Services).HandleAsync(new ChangeTenantEditionRequest(contosoId, enterpriseId), ctx);
            concurrent = await ctx.Services.GetRequiredService<IEditionGate>().AllowedAsync("contoso", ctx.CancellationToken);
            return outcome.ToResult();
        }, superadmin);
        changed.ThrowIfFailure();
        Assert.NotNull(concurrent);
        Assert.DoesNotContain("access.roles.grant", concurrent);

        Assert.Contains("access.roles.grant", await EffectiveAsync());
    }

    [Fact]
    public async Task Whitelists_HoldEveryRegisteredPermission_HoweverManyThereAre()
    {
        var bulk = new BulkPermissions();
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddSingleton<IRuntimePermissionSource>(bulk));
        await using var running = server;
        var enterpriseId = await EditionIdAsync(server, platform, "enterprise");
        var (_, catalogBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/permissions?side=tenant", token: platform));
        var everything = Codes(catalogBody, "items");

        async Task<List<string?>> SetAsync(IEnumerable<string?> permissions)
        {
            var (set, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/editions/{enterpriseId}:set-permissions", JsonSerializer.Serialize(new { permissions }), platform));
            Assert.True(set.StatusCode == HttpStatusCode.OK, body.GetRawText());
            return Codes(body, "permissions");
        }

        async Task<List<string?>> EffectiveAsync()
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: tenant));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return Codes(body, "permissions");
        }

        // 全选一次存下，绑定它的租户随即全部用得上；原样再存一次不会撞上已有的行
        Assert.Equal(everything, await SetAsync(everything));
        Assert.Equal(WithoutSubAccounts(everything), await EffectiveAsync());
        Assert.Equal(everything, await SetAsync(everything));

        // 新建时也能一次给全
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/editions", JsonSerializer.Serialize(new { code = "everything", name = "Everything", permissions = everything }), platform));
        Assert.True(created.StatusCode == HttpStatusCode.Created, createdBody.GetRawText());
        Assert.Equal(everything, Codes(createdBody, "permissions"));

        // 列表上每个套餐的条数与它自己的白名单一致
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/editions", token: platform));
        foreach (var edition in listBody.GetProperty("items").EnumerateArray())
        {
            var (_, detailBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/editions/{edition.GetProperty("id").GetString()}", token: platform));
            Assert.Equal(detailBody.GetProperty("permissions").GetArrayLength(), edition.GetProperty("permissionCount").GetInt32());
        }

        // 缩到一个：其余的全部删掉，租户随即只剩这一个
        Assert.Equal(["identity.users.read"], await SetAsync(["identity.users.read"]));
        Assert.Equal(["identity.users.read"], await EffectiveAsync());
    }

}
