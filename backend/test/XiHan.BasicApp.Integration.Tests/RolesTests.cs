// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证角色的管理、授予与指派
/// </summary>
/// <remarks>
/// 创建 / 唯一码 / 授予与撤销（目录校验、逐项结果）/ 指派与解除（角色进令牌、刷新后生效）/ 到期后再指派 / 成员 / 删除（内建不可删）；租户侧角色只在本租户可见
/// </remarks>
public sealed class RolesTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private async Task<BasicAppTestServer> StartAsync()
    {
        var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        return server;
    }

    [Fact]
    public async Task PlatformRole_GrantsFlowThroughTheToken_AndRevocationTakesEffect()
    {
        await using var server = await StartAsync();
        var adminLogin = await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123");
        var admin = adminLogin.GetProperty("accessToken").GetString()!;

        // 超级管理员的令牌带内建 admin 角色（种子指派）
        var (me, meBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: admin));
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(1, meBody.GetProperty("roles").GetArrayLength());
        Assert.True(Guid.TryParse(meBody.GetProperty("roles")[0].GetString(), out _));

        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"auditor","name":"Auditor","order":10}""", admin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("platform", createdBody.GetProperty("ownerTenantId").GetString());
        Assert.False(createdBody.GetProperty("isBuiltIn").GetBoolean());
        var roleId = createdBody.GetProperty("id").GetString()!;

        var (duplicate, duplicateBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"auditor","name":"Again"}""", admin));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("ACCESS_CONFLICT_001", duplicateBody.GetProperty("code").GetString());

        // 授予：目录里的通过，不在目录的逐项失败；重复授予算成功
        var (granted, grantedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:grant", """{"permissions":["identity.users.read","nope.things.read"]}""", admin));
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        Assert.Equal(["identity.users.read"], grantedBody.GetProperty("succeeded").EnumerateArray().Select(static e => e.GetString()).ToList());
        Assert.Equal("ACCESS_VALIDATION_001", grantedBody.GetProperty("failed")[0].GetProperty("code").GetString());
        var (again, againBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:grant", """{"permissions":["identity.users.read"]}""", admin));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(1, againBody.GetProperty("succeeded").GetArrayLength());

        var (detail, detailBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/roles/{roleId}", token: admin));
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Equal(["identity.users.read"], detailBody.GetProperty("permissions").EnumerateArray().Select(static e => e.GetString()).ToList());
        Assert.Equal(0, detailBody.GetProperty("memberCount").GetInt64());

        // 指派：平台用户 bob 进角色；不存在的用户逐项 NOTFOUND
        var (bobCreated, bobBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"bob","displayName":"Bob","password":"Bob@123456"}""", admin));
        Assert.Equal(HttpStatusCode.Created, bobCreated.StatusCode);
        var bobId = bobBody.GetProperty("id").GetString()!;
        var (assigned, assignedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:assign", $$"""{"userIds":["{{bobId}}","{{Guid.NewGuid()}}"]}""", admin));
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        Assert.Equal([bobId], assignedBody.GetProperty("succeeded").EnumerateArray().Select(static e => e.GetString()).ToList());
        Assert.Equal("ACCESS_NOTFOUND_002", assignedBody.GetProperty("failed")[0].GetProperty("code").GetString());

        var (members, membersBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/roles/{roleId}:members", token: admin));
        Assert.Equal(HttpStatusCode.OK, members.StatusCode);
        Assert.Equal(1, membersBody.GetProperty("total").GetInt64());
        Assert.Equal("bob", membersBody.GetProperty("items")[0].GetProperty("userName").GetString());

        // bob 登录：令牌带角色 ID，经角色授予能列用户、不能建用户
        var bobLogin = await AuthFlowTests.LoginAsync(server, "bob", "Bob@123456");
        var bob = bobLogin.GetProperty("accessToken").GetString()!;
        var (bobMe, bobMeBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: bob));
        Assert.Equal(roleId, bobMeBody.GetProperty("roles")[0].GetString());
        var (list, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", "{}", bob));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var (forbidden, forbiddenBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"carl","displayName":"Carl"}""", bob));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal("SECURITY_DENIED_004", forbiddenBody.GetProperty("code").GetString());

        // 撤销后立即生效（框架授予缓存随撤销失效）
        var (revoked, revokedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:revoke", """{"permissions":["identity.users.read"]}""", admin));
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        Assert.Equal(1, revokedBody.GetProperty("succeeded").GetArrayLength());
        var (denied, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", "{}", bob));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        // 解除指派立即生效：当前令牌虽仍带角色声明，权限过滤器按指派求交把它拿掉；刷新后声明里也没有了
        await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:grant", """{"permissions":["identity.users.read"]}""", admin));
        var (regranted, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", "{}", bob));
        Assert.Equal(HttpStatusCode.OK, regranted.StatusCode);
        var (unassigned, unassignedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:unassign", $$"""{"userIds":["{{bobId}}"]}""", admin));
        Assert.Equal(HttpStatusCode.OK, unassigned.StatusCode);
        Assert.Equal(1, unassignedBody.GetProperty("succeeded").GetArrayLength());
        var (droppedAtOnce, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", "{}", bob));
        Assert.Equal(HttpStatusCode.Forbidden, droppedAtOnce.StatusCode);
        var (refreshed, refreshedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:refresh", $$"""{"refreshToken":"{{bobLogin.GetProperty("refreshToken").GetString()}}"}"""));
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var (afterRefresh, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", "{}", refreshedBody.GetProperty("accessToken").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, afterRefresh.StatusCode);

        // 删除：自建角色可删，内建 admin 不可删
        var adminRoleId = meBody.GetProperty("roles")[0].GetString();
        var (deleted, deletedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/roles?ids={roleId}&ids={adminRoleId}", token: admin));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal([roleId], deletedBody.GetProperty("succeeded").EnumerateArray().Select(static e => e.GetString()).ToList());
        Assert.Equal("ACCESS_CONFLICT_002", deletedBody.GetProperty("failed")[0].GetProperty("code").GetString());

        var (roles, rolesBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles:list", """{"sorts":[{"field":"code"}]}""", admin));
        Assert.Equal(HttpStatusCode.OK, roles.StatusCode);
        Assert.Equal(["admin"], rolesBody.GetProperty("items").EnumerateArray().Select(static r => r.GetProperty("code").GetString()).ToList());
        Assert.True(rolesBody.GetProperty("items")[0].GetProperty("isBuiltIn").GetBoolean());
    }

    [Fact]
    public async Task AssigningAgain_RenewsExpiredMembers_AndLeavesTheOthersAlone()
    {
        await using var server = await StartAsync();
        var admin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (_, role) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"auditor","name":"Auditor"}""", admin));
        var roleId = role.GetProperty("id").GetString()!;
        await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:grant", """{"permissions":["identity.users.read"]}""", admin));
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in new[] { "bob", "carol" })
        {
            ids[name] = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", $$"""{"userName":"{{name}}","displayName":"{{name}}","password":"Pass@123456"}""", admin))).Body.GetProperty("id").GetString()!;
        }

        async Task AssignAsync(DateTimeOffset? expiresAt)
        {
            var (assigned, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:assign", JsonSerializer.Serialize(new { userIds = ids.Values, expiresAt }), admin));
            Assert.Equal((HttpStatusCode.OK, 2), (assigned.StatusCode, body.GetProperty("succeeded").GetArrayLength()));
        }

        async Task<Dictionary<string, JsonElement>> ExpiriesAsync()
            => (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/roles/{roleId}:members", token: admin))).Body.GetProperty("items").EnumerateArray().ToDictionary(static m => m.GetProperty("userName").GetString()!, static m => m.GetProperty("expiresAt"), StringComparer.Ordinal);

        // 两人都有一年的有效期，bob 的已经到期
        var nextYear = new DateTimeOffset(DateTime.UtcNow.Date.AddYears(1), TimeSpan.Zero);
        await AssignAsync(nextYear);
        (await server.InvokeAsync(async ctx =>
        {
            var members = ctx.Services.GetRequiredService<IRepository<SysUserRole, Guid>>();
            var bobId = Guid.Parse(ids["bob"]);
            var row = Assert.Single(await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.UserId == bobId)), ctx.CancellationToken));
            row.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            return await members.UpdateAsync(row, ctx.CancellationToken);
        })).ThrowIfFailure();
        var expired = (await AuthFlowTests.LoginAsync(server, "bob", "Pass@123456")).GetProperty("accessToken").GetString()!;
        Assert.Equal(HttpStatusCode.Forbidden, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", "{}", expired))).Response.StatusCode);

        // 再指派：到期的按这次的有效期续上、重新有权限，没到期的有效期不变
        await AssignAsync(expiresAt: null);
        var renewed = (await AuthFlowTests.LoginAsync(server, "bob", "Pass@123456")).GetProperty("accessToken").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", "{}", renewed))).Response.StatusCode);
        var expiries = await ExpiriesAsync();
        Assert.Equal(JsonValueKind.Null, expiries["bob"].ValueKind);
        Assert.Equal(nextYear, expiries["carol"].GetDateTimeOffset());
    }

    [Fact]
    public async Task TenantRoles_AreScopedToTheirTenant()
    {
        await using var server = await StartAsync();
        await server.SeedAsync([], [
            new PermissionGrant { Subject = GrantSubject.ForRole("admin"), Permission = "access.roles.create", TenantId = "acme" },
            new PermissionGrant { Subject = GrantSubject.ForRole("admin"), Permission = "access.roles.read", TenantId = "acme" },
            new PermissionGrant { Subject = GrantSubject.ForRole("admin"), Permission = "access.roles.grant", TenantId = "acme" },
            new PermissionGrant { Subject = GrantSubject.ForRole("admin"), Permission = "access.roles.assign", TenantId = "acme" },
            new PermissionGrant { Subject = GrantSubject.ForRole("admin"), Permission = "access.roles.read", TenantId = "globex" },
        ]);
        var acme = TestTokens.Issue("alice", "acme", "admin");
        var globex = TestTokens.Issue("carol", "globex", "admin");

        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"editor","name":"Editor"}""", acme));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("acme", createdBody.GetProperty("ownerTenantId").GetString());
        var roleId = createdBody.GetProperty("id").GetString()!;

        var (granted, grantedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:grant", """{"permissions":["identity.users.read"]}""", acme));
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        Assert.Equal(1, grantedBody.GetProperty("succeeded").GetArrayLength());

        // 别的租户看不到：列表为空、按 ID 取是 404；平台主体也看不到租户角色
        var (otherList, otherListBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles:list", "{}", globex));
        Assert.Equal(HttpStatusCode.OK, otherList.StatusCode);
        Assert.Equal(0, otherListBody.GetProperty("total").GetInt64());
        var (otherGet, otherGetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/roles/{roleId}", token: globex));
        Assert.Equal(HttpStatusCode.NotFound, otherGet.StatusCode);
        Assert.Equal("ACCESS_NOTFOUND_001", otherGetBody.GetProperty("code").GetString());
        var (ownList, ownListBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles:list", """{"keyword":"edit"}""", acme));
        Assert.Equal(1, ownListBody.GetProperty("total").GetInt64());
        Assert.Equal("editor", ownListBody.GetProperty("items")[0].GetProperty("code").GetString());

        // 成员只能是本租户的用户：globex 的用户指派进 acme 的角色逐项 NOTFOUND，acme 的用户成功
        var (dave, daveBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"dave","displayName":"Dave"}""", globex));
        Assert.Equal(HttpStatusCode.Created, dave.StatusCode);
        var (erin, erinBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"erin","displayName":"Erin","password":"Erin@123456"}""", acme));
        Assert.Equal(HttpStatusCode.Created, erin.StatusCode);
        var (assigned, assignedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{roleId}:assign", $$"""{"userIds":["{{daveBody.GetProperty("id").GetString()}}","{{erinBody.GetProperty("id").GetString()}}"]}""", acme));
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        Assert.Equal(1, assignedBody.GetProperty("succeeded").GetArrayLength());
        Assert.Equal("ACCESS_NOTFOUND_002", assignedBody.GetProperty("failed")[0].GetProperty("code").GetString());

        // erin 以租户登录：令牌带租户角色，能在本租户列用户
        var erinLogin = await AuthFlowTests.LoginAsync(server, "erin", "Erin@123456", "acme");
        var erinToken = erinLogin.GetProperty("accessToken").GetString()!;
        var (erinMe, erinMeBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: erinToken));
        Assert.Equal(HttpStatusCode.OK, erinMe.StatusCode);
        Assert.Equal([roleId], erinMeBody.GetProperty("roles").EnumerateArray().Select(static r => r.GetString()).ToList());
        var (list, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", "{}", erinToken));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(JsonValueKind.Number, listBody.GetProperty("total").ValueKind);
        // 租户角色的授予是租户行：同名角色 ID 不会跨租户命中，erin 也没有创建权限
        var (forbidden, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"frank","displayName":"Frank"}""", erinToken));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task OneCall_GrantsDeniesAndRevokesEveryPermission_HoweverManyThereAre()
    {
        var bulk = new BulkPermissions();
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddSingleton<IRuntimePermissionSource>(bulk));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var admin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (_, catalogBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/permissions?side=platform", token: admin));
        var everything = catalogBody.GetProperty("items").EnumerateArray().Select(static p => p.GetProperty("code").GetString()!).ToList();
        var (_, roleBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"operator","name":"Operator"}""", admin));
        var roleId = roleBody.GetProperty("id").GetString()!;
        var (_, userBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"dana","displayName":"Dana"}""", admin));
        var userId = userBody.GetProperty("id").GetString()!;

        async Task RunAsync(string path, object body)
        {
            var (response, result) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, JsonSerializer.Serialize(body), admin));
            Assert.True(response.StatusCode == HttpStatusCode.OK, result.GetRawText());
            Assert.Empty(result.GetProperty("failed").EnumerateArray());
            Assert.Equal(everything.Count, result.GetProperty("succeeded").GetArrayLength());
        }

        async Task<(List<string> Granted, int Denied)> RoleAsync()
        {
            var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/roles/{roleId}", token: admin));
            return (detail.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()!).ToList(), detail.GetProperty("rules").GetArrayLength());
        }

        async Task<List<string>> UserAsync(string action)
        {
            var (_, listed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/user-grants?userId={userId}", token: admin));
            return listed.GetProperty("grants").EnumerateArray().Where(g => g.GetProperty("action").GetString() == action).Select(static g => g.GetProperty("permission").GetString()!).ToList();
        }

        // 角色：全部授予、改成全部拒绝、再全部撤销，每一步读回来都是完整的
        await RunAsync($"/api/roles/{roleId}:grant", new { permissions = everything });
        Assert.Equal(everything, (await RoleAsync()).Granted);
        await RunAsync($"/api/roles/{roleId}:deny", new { permissions = everything });
        var denied = await RoleAsync();
        Assert.Empty(denied.Granted);
        Assert.Equal(everything.Count, denied.Denied);
        await RunAsync($"/api/roles/{roleId}:revoke", new { permissions = everything });
        var revoked = await RoleAsync();
        Assert.Empty(revoked.Granted);
        Assert.Equal(0, revoked.Denied);

        // 用户的直接授权同样
        await RunAsync("/api/user-grants:grant", new { userId, permissions = everything });
        Assert.Equal(everything, await UserAsync("Grant"));
        await RunAsync("/api/user-grants:deny", new { userId, permissions = everything });
        Assert.Empty(await UserAsync("Grant"));
        Assert.Equal(everything, await UserAsync("Deny"));
        await RunAsync("/api/user-grants:revoke", new { userId, permissions = everything });
        Assert.Empty(await UserAsync("Deny"));
    }

}
