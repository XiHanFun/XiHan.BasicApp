// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// Contracts 里给流程用的三组目录与待办投递
/// </summary>
/// <remarks>
/// 在样板租户上核对：组织目录（部门成员、负责人、岗位任职、部门链）只读调用所在租户、只取启用的部门与岗位；
/// 角色成员目录只取当前一侧启用的角色与有效期内的指派；可见的在用账号不含运维支持成员、停用的账号与别的租户的人；
/// 待办投递在调用所在一侧给收件人各写一条「待办」站内信
/// </remarks>
public sealed class DirectoryContractsTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Directories_ReadTheCallersSide_AndKeepOnlyActiveVisibleUsers()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var sample = await SampleTenant.CreateAsync(server, (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!);
        await sample.AddOrganizationAsync();
        var people = sample.People;
        var (admin, manager, lead, hr) = (people["admin"], people["manager"], people["lead"], people["hana"]);
        var superAdmin = (await UsersAsync(server, TenantIds.Platform, ["superadmin"]))["superadmin"];
        HashSet<Guid> Of(params string[] names) => [.. names.Select(n => people[n])];

        await SettingsTestHost.InvokeAsync(server, SampleTenant.TenantId, async ctx =>
        {
            var organization = ctx.Services.GetRequiredService<IOrganizationDirectory>();
            Assert.Equal(Of("manager", "lead", "dev"), (await organization.DepartmentMembersAsync(ctx, ["rd"])).ToHashSet());
            Assert.Equal(Of("hana", "recruiter"), (await organization.DepartmentMembersAsync(ctx, ["hr", "nowhere"])).ToHashSet());
            Assert.Equal(Of("admin", "recruiter", "manager"), (await organization.DepartmentLeadersAsync(ctx, ["hq", "mkt", "rd"])).ToHashSet());
            Assert.Equal([admin], await organization.PositionHoldersAsync(ctx, ["gm"]));
            // 兼任的岗位也算；停用部门里的任职不算（veteran）
            Assert.Equal(Of("manager", "recruiter", "lead", "dev"), (await organization.PositionHoldersAsync(ctx, ["manager", "engineer"])).ToHashSet());
            var path = await organization.LeaderPathAsync(ctx, lead);
            Assert.Equal([(true, manager), (true, admin)], path.Select(static s => (s.IsActive, s.LeaderUserId!.Value)).ToList());
            Assert.Empty(await organization.LeaderPathAsync(ctx, Guid.NewGuid()));
            Assert.Equal(SampleTenant.Departments, (await organization.DepartmentsAsync(ctx)).Select(static d => d.Code));
            Assert.Equal(SampleTenant.Positions, (await organization.PositionsAsync(ctx)).Select(static p => p.Code));

            var roles = ctx.Services.GetRequiredService<IRoleMemberDirectory>();
            Assert.Equal(Of("hana", "lead", "manager"), (await roles.MembersAsync(ctx, ["employee"])).ToHashSet());
            Assert.Equal(Of("hana", "recruiter", "admin"), (await roles.MembersAsync(ctx, ["hr-specialist", "admin", "nobody"])).ToHashSet());
            // 停用的 intern 角色不算
            Assert.Equal(["admin", "employee", "hr-specialist"], (await roles.RolesAsync(ctx)).Select(static r => r.Code).Order(StringComparer.Ordinal).ToList());

            // 停用部门：成员与负责人不再取到，部门链上照样有这一级、标为停用
            var departments = ctx.Services.GetRequiredService<IRepository<SysDepartment, Guid>>();
            var rd = (await departments.ListAsync(EntityQuery.All<SysDepartment>().Where(new Specification<SysDepartment>(d => d.Code == "rd")), ctx.CancellationToken)).Single();
            rd.Status = OrganizationStatus.Disabled;
            (await departments.UpdateAsync(rd, ctx.CancellationToken)).ThrowIfFailure();
            Assert.Empty(await organization.DepartmentMembersAsync(ctx, ["rd"]));
            Assert.Equal([admin], await organization.DepartmentLeadersAsync(ctx, ["rd", "hq"]));
            Assert.Equal([false, true], (await organization.LeaderPathAsync(ctx, lead)).Select(static s => s.IsActive).ToList());
            return true;
        });

        // 指派过期即不算成员
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var members = ctx.Services.GetRequiredService<IRepository<SysUserRole, Guid>>();
            var hrEmployee = (await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.OwnerTenantId == SampleTenant.TenantId && m.UserId == hr)), ctx.CancellationToken)).ToList();
            foreach (var row in hrEmployee)
            {
                row.ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1);
                (await members.UpdateAsync(row, ctx.CancellationToken)).ThrowIfFailure();
            }

            return true;
        });
        await SettingsTestHost.InvokeAsync(server, SampleTenant.TenantId, async ctx =>
        {
            var roles = ctx.Services.GetRequiredService<IRoleMemberDirectory>();
            Assert.Equal(Of("lead", "manager"), (await roles.MembersAsync(ctx, ["employee"])).ToHashSet());
            Assert.Equal(Of("recruiter"), (await roles.MembersAsync(ctx, ["hr-specialist"])).ToHashSet());
            return true;
        });

        // 平台一侧没有组织；角色只看平台自己的
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            Assert.Empty(await ctx.Services.GetRequiredService<IOrganizationDirectory>().DepartmentsAsync(ctx));
            Assert.Empty(await ctx.Services.GetRequiredService<IOrganizationDirectory>().DepartmentMembersAsync(ctx, ["rd"]));
            Assert.DoesNotContain(await ctx.Services.GetRequiredService<IRoleMemberDirectory>().RolesAsync(ctx), static r => r.Code == "employee");
            return true;
        });

        // 可见的账号：运维支持成员（超管）不算，取在用的另外不算停用的；关键字不匹配邮箱；平台一侧只有平台账号
        await SettingsTestHost.InvokeAsync(server, SampleTenant.TenantId, async ctx =>
        {
            var users = ctx.Services.GetRequiredService<IRepository<SysUser, Guid>>();
            var disabled = (await users.FindAsync(lead, ctx.CancellationToken)).ValueOrThrow();
            disabled.Status = UserStatus.Disabled;
            (await users.UpdateAsync(disabled, ctx.CancellationToken)).ThrowIfFailure();
            var withEmail = (await users.FindAsync(manager, ctx.CancellationToken)).ValueOrThrow();
            withEmail.Email = "boss@example.com";
            (await users.UpdateAsync(withEmail, ctx.CancellationToken)).ThrowIfFailure();
            return true;
        });
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var directory = ctx.Services.GetRequiredService<IUserDirectory>();
            Assert.Equal(new HashSet<Guid> { admin, manager, hr }, await directory.ActiveInSideAsync(SampleTenant.TenantId, [admin, manager, lead, hr, superAdmin], ctx.CancellationToken));
            Assert.Empty(await directory.ActiveInSideAsync(TenantIds.Platform, [admin, manager], ctx.CancellationToken));
            Assert.Equal(new HashSet<Guid> { admin, manager, lead, hr }, await directory.InSideAsync(SampleTenant.TenantId, [admin, manager, lead, hr, superAdmin], ctx.CancellationToken));
            Assert.Empty(await directory.InSideAsync(TenantIds.Platform, [admin, lead], ctx.CancellationToken));
            Assert.Empty(await directory.SearchActiveInSideAsync(SampleTenant.TenantId, "example.com", 50, ctx.CancellationToken));
            Assert.Equal(["admin", "dev", "hana", "manager", "recruiter", "veteran"], (await directory.SearchActiveInSideAsync(SampleTenant.TenantId, null, 50, ctx.CancellationToken)).Select(static u => u.UserName));
            // 关键字的大小写照库的规则（PostgreSQL 区分、SQLite 不区分），这里与账号名同大小写
            Assert.Equal(["manager"], (await directory.SearchActiveInSideAsync(SampleTenant.TenantId, "manag", 50, ctx.CancellationToken)).Select(static u => u.UserName).ToList());
            Assert.Equal(people.Keys.Order(StringComparer.Ordinal), (await directory.SearchInSideAsync(SampleTenant.TenantId, null, 50, ctx.CancellationToken)).Select(static u => u.UserName));
            Assert.Equal(["lead"], (await directory.SearchInSideAsync(SampleTenant.TenantId, "lea", 50, ctx.CancellationToken)).Select(static u => u.UserName).ToList());
            Assert.Empty(await directory.SearchInSideAsync(TenantIds.Platform, "lead", 50, ctx.CancellationToken));
            Assert.Contains(await directory.SearchActiveInSideAsync(TenantIds.Platform, "super", 50, ctx.CancellationToken), static u => u.UserName == "superadmin");
            return true;
        });
    }

    [Fact]
    public async Task InboxDelivery_WritesATodoForEachRecipient_OnTheCallersSide()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var people = (await SampleTenant.CreateAsync(server, (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!)).People;

        var delivered = await SettingsTestHost.InvokeAsync(server, SampleTenant.TenantId, async ctx =>
            (await ctx.Services.GetRequiredService<IInboxDelivery>().DeliverAsync(ctx, new InboxMessage([people["manager"], people["lead"], people["lead"]], "Pending approval", "Expense 12000", "/workflow/approvals?tab=todo", "workflow", "instance-1"))).ValueOrThrow());
        Assert.Equal(2, delivered);
        Assert.Equal(0, await SettingsTestHost.InvokeAsync(server, SampleTenant.TenantId, async ctx => (await ctx.Services.GetRequiredService<IInboxDelivery>().DeliverAsync(ctx, new InboxMessage([], "Nobody", null, null, "workflow", "instance-2"))).ValueOrThrow()));

        await SettingsTestHost.InvokeAsync(server, SampleTenant.TenantId, async ctx =>
        {
            var notification = Assert.Single(await (await TenantScopedQuery.ForAsync<SysNotification>(ctx).ConfigureAwait(false)).Where(n => n.BusinessId == "instance-1").ToListAsync(ctx.CancellationToken));
            Assert.Equal((NotificationType.Todo, "/workflow/approvals?tab=todo", "workflow", "instance-1", true), (notification.NotificationType, notification.Link, notification.BusinessType, notification.BusinessId, notification.IsPublished));
            var inbox = await (await TenantScopedQuery.ForAsync<SysUserNotification>(ctx).ConfigureAwait(false)).Where(n => n.NotificationId == notification.Id).Select(static n => n.UserId).ToListAsync(ctx.CancellationToken);
            Assert.Equal(new HashSet<Guid> { people["manager"], people["lead"] }, inbox.ToHashSet());
            return true;
        });
    }

    [Fact]
    public async Task InboxDelivery_ThatReachesNobody_LeavesNoNotificationBehind()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        await SampleTenant.CreateAsync(server, (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!);

        // 收件人不在这一侧（账号停用、已移出租户时一样）：投递失败，调用方不当回事、照常提交自己的事务
        var failure = await SettingsTestHost.InvokeAsync(server, SampleTenant.TenantId, async ctx =>
            (await ctx.Services.GetRequiredService<IInboxDelivery>().DeliverAsync(ctx, new InboxMessage([Guid.NewGuid()], "Nobody home", null, null, "workflow", "instance-3"))).Error);
        Assert.Equal(NotificationErrors.NoRecipients, failure?.Code);

        // 提交之后库里没有留下一条谁也看不到、也没法再发的通知
        var left = await SettingsTestHost.InvokeAsync(server, SampleTenant.TenantId, async ctx =>
            await (await TenantScopedQuery.ForAsync<SysNotification>(ctx)).Where(n => n.BusinessId == "instance-3").CountAsync(ctx.CancellationToken));
        Assert.Equal(0, left);
    }

    private static async Task<Dictionary<string, Guid>> UsersAsync(BasicAppTestServer server, string side, IReadOnlyList<string> names)
        => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            (await ctx.Services.GetRequiredService<IRepository<SysUser, Guid>>().ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == side && names.Contains(u.UserName))), ctx.CancellationToken))
                .ToDictionary(static u => u.UserName, static u => u.Id, StringComparer.Ordinal));
}
