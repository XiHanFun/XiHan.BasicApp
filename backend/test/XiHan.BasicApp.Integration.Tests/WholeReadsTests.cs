// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Jobs;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证行数超过一次查询的上限时照样读全
/// </summary>
/// <remarks>
/// 一次查询至多取 1000 行，多出的不报错、只是读不到。每条用例把一类数据写到超过这个数，再核对结论没有因此变样：
/// 部门人数与移动、租户名单与到期、成员、会话吊销、角色成员、授权规则、菜单，以及字典、助手与机器人
/// </remarks>
public sealed class WholeReadsTests : IDisposable
{
    private const int Many = BulkRows.PerQuery + 1;

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<JsonElement> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? json, string token)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(method, path, json, token));
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body;
    }

    [Fact]
    public async Task Departments_CountEveryMember_AndMoveTheWholeSubtree()
    {
        var (server, _, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var hq = (await SendAsync(server, HttpMethod.Post, "/api/departments", """{"code":"hq","name":"HQ"}""", tenant)).GetProperty("id").GetGuid();
        var rd = (await SendAsync(server, HttpMethod.Post, "/api/departments", """{"code":"rd","name":"R&D"}""", tenant)).GetProperty("id").GetGuid();
        // rd 下一大批子部门，各带到自己与到 rd 的闭包行；rd 自己也有一大批成员
        var teams = BulkRows.Create(Many, i => new SysDepartment { Id = Guid.CreateVersion7(), Code = $"team{i:D4}", Name = $"Team {i:D4}", ParentId = rd });
        await BulkRows.AddAsync(server, "contoso", teams);
        await BulkRows.AddAsync(server, "contoso", teams.ConvertAll(static t => new SysDepartmentHierarchy { Id = Guid.CreateVersion7(), AncestorId = t.Id, DescendantId = t.Id }));
        await BulkRows.AddAsync(server, "contoso", teams.ConvertAll(t => new SysDepartmentHierarchy { Id = Guid.CreateVersion7(), AncestorId = rd, DescendantId = t.Id, Depth = 1 }));
        await BulkRows.AddAsync(server, "contoso", BulkRows.Create(Many, i => new SysUserDepartment { Id = Guid.CreateVersion7(), UserId = Guid.CreateVersion7(), DepartmentId = rd }));

        // 移到 hq 下：整棵子树都接到 hq
        await SendAsync(server, HttpMethod.Post, $"/api/departments/{rd}:move", $$"""{"parentId":"{{hq}}"}""", tenant);
        Assert.Equal(Many + 2, await UnderHqAsync());

        // 树里一个部门不少，人数也数得全
        var tree = await SendAsync(server, HttpMethod.Get, "/api/departments:tree", null, tenant);
        Assert.Equal(Many + 2, tree.GetProperty("total").GetInt64());
        var moved = Assert.Single(Assert.Single(tree.GetProperty("items").EnumerateArray()).GetProperty("children").EnumerateArray());
        Assert.Equal((Many, Many), (moved.GetProperty("memberCount").GetInt32(), moved.GetProperty("children").GetArrayLength()));

        // 移回顶层：整棵子树都从 hq 上摘下来，只剩 hq 到自己的一行
        await SendAsync(server, HttpMethod.Post, $"/api/departments/{rd}:move", """{"parentId":null}""", tenant);
        Assert.Equal(1, await UnderHqAsync());

        Task<long> UnderHqAsync() => BulkRows.CountAsync(server, "contoso", EntityQuery.All<SysDepartmentHierarchy>().Where(new Specification<SysDepartmentHierarchy>(h => h.AncestorId == hq)));
    }

    [Fact]
    public async Task Tenants_AreAllListed_AndAllExpire()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, static i => new SysTenant { Id = Guid.CreateVersion7(), TenantId = $"bulk{i:D4}", Name = $"Bulk {i:D4}", ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) }));
        var total = await BulkRows.CountAsync(server, null, EntityQuery.All<SysTenant>());

        // 配额审计与「全部租户」的名单都不少
        Assert.Equal(total, (await SendAsync(server, HttpMethod.Get, "/api/tenants:quotas", null, platform)).GetProperty("items").GetArrayLength());
        var selected = await SettingsTestHost.InvokeAsync(server, null, async ctx => await ctx.Services.GetRequiredService<ITenantDirectory>().SelectAsync(ctx, TenantSelection.All, []));
        Assert.Equal(total, selected.Tenants.Count);

        // 到期作业一轮就把过期的全部停掉
        var ran = await SettingsTestHost.InvokeAsync(server, null, async ctx => await ctx.Services.GetRequiredService<TenantExpiryJob>().RunAsync(JobRun.Create(new JobName(TenantExpiryJob.Name), DateTimeOffset.UtcNow, JobTrigger.Manual), ctx));
        Assert.True(ran.IsSuccess, ran.Error?.Code);
        Assert.Equal(Many, await BulkRows.CountAsync(server, null, EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(static t => t.Status == TenantStatus.Expired))));
    }

    [Fact]
    public async Task TenantMembers_AreAllListed()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var users = BulkRows.Create(Many, static i => new SysUser { Id = Guid.CreateVersion7(), UserName = $"guest{i:D4}", DisplayName = $"Guest {i:D4}", HomeTenantId = TenantIds.Platform });
        await BulkRows.AddAsync(server, null, users);
        await BulkRows.AddAsync(server, null, users.ConvertAll(static u => new SysTenantMember { Id = Guid.CreateVersion7(), TenantId = "contoso", UserId = u.Id }));

        Assert.Equal(Many, (await SendAsync(server, HttpMethod.Get, "/api/tenant-members?tenantId=contoso", null, platform)).GetProperty("items").GetArrayLength());
        var members = await SettingsTestHost.InvokeAsync(server, null, async ctx => await ctx.Services.GetRequiredService<ITenantMembershipResolver>().MembersOfAsync("contoso", ctx.CancellationToken));
        Assert.Equal(users.Select(static u => u.Id).Order(), members.Order());
    }

    [Fact]
    public async Task Sessions_AreAllRevoked()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        // 用账号密码反复登录的脚本会攒下一大批会话
        var userId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await BulkRows.AddAsync(server, null, new[] { new SysUser { Id = userId, UserName = "robot", DisplayName = "Robot", HomeTenantId = TenantIds.Platform } });
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, i => new SysUserSession { Id = Guid.CreateVersion7(), UserId = userId, RefreshTokenHash = $"hash{i:D4}", IssuedAt = now, RefreshExpiresAt = now.AddDays(1) }));

        var (devices, revoked) = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var accounts = ctx.Services.GetRequiredService<UserAccountService>();
            var active = await accounts.DevicesOfAsync(userId, ctx.CancellationToken);
            return (active.Count, await accounts.RevokeSessionsAsync(userId, "test", ctx.CancellationToken));
        });
        Assert.Equal(Many, devices);
        Assert.True(revoked.IsSuccess, revoked.Error?.Code);
        // 一个都不能剩：剩下的会话改密之后还能接着用
        Assert.Equal(0, await BulkRows.CountAsync(server, null, EntityQuery.All<SysUserSession>().Where(new Specification<SysUserSession>(s => s.UserId == userId && !s.RevokedAt.HasValue))));
    }

    [Fact]
    public async Task RoleMembers_AreAllCounted_Unassigned_AndRemovedWithTheRole()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var roleId = (await SendAsync(server, HttpMethod.Post, "/api/roles", """{"code":"crowd","name":"Crowd"}""", platform)).GetProperty("id").GetGuid();
        var users = BulkRows.Create(Many, static _ => Guid.CreateVersion7());
        await BulkRows.AddAsync(server, null, users.ConvertAll(u => new SysUserRole { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, UserId = u, RoleId = roleId }));

        // 人数基数按全部成员算
        Assert.Equal(Many, await SettingsTestHost.InvokeAsync(server, null, async ctx => await ctx.Services.GetRequiredService<ConstraintEnforcer>().MemberCountAsync(TenantIds.Platform, roleId, ctx.CancellationToken)));

        // 移出排在最前与最后的两人，两人都真的移出
        await SendAsync(server, HttpMethod.Post, $"/api/roles/{roleId}:unassign", JsonSerializer.Serialize(new { userIds = new[] { users[0], users[^1] } }), platform);
        Assert.Equal(Many - 2, await MembersAsync());

        // 补满再删角色：指派一条不留
        await BulkRows.AddAsync(server, null, BulkRows.Create(2, _ => new SysUserRole { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, UserId = Guid.CreateVersion7(), RoleId = roleId }));
        await SendAsync(server, HttpMethod.Delete, $"/api/roles?ids={roleId}", null, platform);
        Assert.Equal(0, await MembersAsync());

        Task<long> MembersAsync() => BulkRows.CountAsync(server, null, EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.RoleId == roleId)));
    }

    [Fact]
    public async Task AccessRules_AreAllLoaded()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        var subject = Guid.CreateVersion7();
        var later = DateTimeOffset.UtcNow.AddDays(1);
        // 同一实体上许多人各有一条字段规则；同一个人收到许多份委托、挂着许多条件；角色继承连成一大片
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, static _ => new SysFieldSecurityRule { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, TargetKind = FieldSecurityTargetKind.User, TargetId = Guid.CreateVersion7(), Entity = "bulk", Field = "phone" }));
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, i => new SysPermissionDelegation { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, DelegatorId = Guid.CreateVersion7(), DelegateeId = subject, Permission = $"bulk.items-{i:D4}.read", ExpiresAt = later }));
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, i => new SysPermissionCondition { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, SubjectKind = GrantSubjectKind.User, SubjectId = subject, Permission = $"bulk.items-{i:D4}.read", AttributeName = "bulk" }));
        var parent = Guid.CreateVersion7();
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, _ => new SysRoleInheritance { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, RoleId = Guid.CreateVersion7(), ParentId = parent }));

        var services = server.Services;
        var cancellationToken = TestContext.Current.CancellationToken;
        Assert.Equal(Many, (await services.GetRequiredService<FieldSecurityRules>().OfAsync(TenantIds.Platform, "bulk", cancellationToken)).Count);
        Assert.Equal(Many, (await services.GetRequiredService<Delegations>().OfAsync(TenantIds.Platform, subject, cancellationToken)).Count);
        Assert.Equal(Many, (await services.GetRequiredService<PermissionConditions>().OfAsync(TenantIds.Platform, GrantSubjectKind.User, subject, cancellationToken)).Count);
        Assert.Equal(Many, (await services.GetRequiredService<RoleHierarchy>().GraphOfAsync(TenantIds.Platform, cancellationToken)).DescendantsOf(parent).Count);
    }

    [Fact]
    public async Task Menus_AreAllDelivered()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        // 运营建的菜单先占满一次查询，各包登记的页面都排在后面
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, static i => new SysMenu { Id = Guid.CreateVersion7(), Code = $"!{i:D4}", Kind = MenuKind.Directory, Title = "own" }));
        await server.RunSeedersAsync();
        var platform = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        var codes = (await SendAsync(server, HttpMethod.Get, "/api/auth:permissions", null, platform)).GetProperty("pages").EnumerateArray().Select(static c => c.GetString()).ToList();
        Assert.Contains("access.roles", codes);
        Assert.Contains("access.menus", codes);
        Assert.Equal(await BulkRows.CountAsync(server, null, EntityQuery.All<SysMenu>()), NodesOf((await SendAsync(server, HttpMethod.Get, "/api/menus", null, platform)).GetProperty("items")));

        static long NodesOf(JsonElement nodes) => nodes.EnumerateArray().Sum(static n => 1 + NodesOf(n.GetProperty("children")));
    }

    [Fact]
    public async Task Dicts_Assistants_AndBots_AreAllRead()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, static i => new SysDict { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, Code = $"bulk{i:D4}", Name = "own" }));
        // 一大批助手用着 busy，只有最后一个用着 rare
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, static i => new SysAiAssistant { Id = Guid.CreateVersion7(), Code = $"bulk{i:D4}", Name = "own", ProviderCode = i == Many - 1 ? "rare" : "busy" }));
        await BulkRows.AddAsync(server, null, BulkRows.Create(Many, static i => new SysTelegramBot { Id = Guid.CreateVersion7(), Name = $"bulk{i:D4}", Token = "own", BroadcastChatIds = "-1" }));

        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            Assert.Equal(await BulkRows.CountAsync(server, null, EntityQuery.All<SysDict>()), (await ctx.Services.GetRequiredService<IDictItemReader>().DictsAsync(TenantIds.Platform, ctx.CancellationToken)).Count);
            // 两个供应商都还被引用着，都不能删
            var referenced = await ctx.Services.GetRequiredService<AiProviderReferences>().FindAsync(["busy", "rare"], ctx.CancellationToken);
            Assert.True(referenced.TryGetValue(out var used), referenced.Error?.Code);
            Assert.Equal(["busy", "rare"], used.Order(StringComparer.Ordinal));
            Assert.Equal(Many, (await ctx.Services.GetRequiredService<TelegramBotService>().BroadcastTargetsAsync(ctx.CancellationToken)).Count);
            return true;
        });
    }
}
