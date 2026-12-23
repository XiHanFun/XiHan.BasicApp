// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Organization;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Seeds;

/// <summary>
/// 演示角色种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 20 + 5（排在演示组织之后），<c>BasicApp:Seed:EnableDemoData</c> 打开才写
/// 主演示租户 <c>demo</c> 按 <see cref="DemoRoster"/> 建八个角色并按名册指派：数据范围五种都有（人事专员是自定义的研发中心与市场部），
/// 部门经理继承普通员工，实习生角色停用；另有一条限时指派（实习期内有效）与一条已过期的临时指派
/// 外部主体主账号这个角色指派给两个外部主体的主账号，它们登录后能管理自己的子账号
/// 平台一侧建运维与审计两个角色，指派给平台演示人员
/// 可选模块的权限码按字符串写，只授出权限目录里已登记、这一侧可用的那些（模块关掉即跳过）。角色按编码只首写，删掉的不补
/// </remarks>
/// <param name="roles">角色仓储</param>
/// <param name="members">指派仓储</param>
/// <param name="scopes">自定义数据范围仓储</param>
/// <param name="users">用户仓储</param>
/// <param name="grants">角色授予</param>
/// <param name="hierarchy">角色继承</param>
/// <param name="catalog">权限目录</param>
/// <param name="runner">按租户发起调用的运行器（读演示部门）</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoAccessSeeder(
    IRepository<SysRole, Guid> roles,
    IRepository<SysUserRole, Guid> members,
    IRepository<SysRoleDataScope, Guid> scopes,
    IRepository<SysUser, Guid> users,
    RoleGrants grants,
    RoleHierarchyService hierarchy,
    PermissionCatalog catalog,
    ITenantScopeRunner runner,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    private static readonly string[] _employee =
    [
        "workflow.workflow-definitions.read", "workflow.workflow-instances.read", "workflow.workflow-instances.execute",
        "chat.chat-conversations.read", "chat.chat-messages.read", "chat.chat-messages.send", "chat.chat-calls.read", "chat.chat-calls.call",
        "forms.form-templates.read", "reporting.reports.view", "files.files.read", "files.files.create",
    ];

    private static readonly string[] _departmentManager =
    [
        "identity.users.read", "organization.departments.read", "organization.positions.read", "organization.memberships.read",
        "workflow.workflow-assignees.read", "reporting.reports.read", "auditing.login-logs.read", "auditing.operation-logs.read",
    ];

    private static readonly string[] _finance =
    [
        "reporting.reports.read", "reporting.reports.view", "printing.print-templates.read", "files.files.read", "files.files.update",
        "workflow.workflow-instances.read", "settings.numbering-rules.read",
    ];

    private static readonly string[] _sales = ["forms.form-templates.read", "printing.print-templates.read", "reporting.reports.view", "notification.notifications.read"];

    private static readonly string[] _auditor =
    [
        "auditing.traces.read", "auditing.operation-logs.read", "auditing.login-logs.read", "auditing.access-logs.read", "auditing.exception-logs.read",
        "auditing.diff-logs.read", "auditing.permission-change-logs.read", "auditing.condition-hits.read", "auditing.open-api-logs.read",
        "chat.chat-audit.read", "access.roles.read", "access.permissions.read", "identity.users.read", "identity.sessions.read",
    ];

    private static readonly string[] _intern = ["workflow.workflow-definitions.read", "chat.chat-conversations.read", "chat.chat-messages.read"];

    private static readonly string[] _partyMaster =
    [
        AccessPermissions.SubAccountsRead, AccessPermissions.SubAccountsCreate, AccessPermissions.SubAccountsUpdate, AccessPermissions.SubAccountsResetCredentials,
    ];

    // 担任外部主体主账号这个角色的演示外部账号，都是各自主体的主账号
    private static readonly string[] _partyMasters = ["huaxin.zhangtao", "jinding.wanghai"];

    private static readonly string[] _platformOperator =
    [
        "tenancy.tenants.read", "tenancy.tenants.update", "tenancy.editions.read", "tenancy.tenant-members.read", "tenancy.tenant-members.create",
        "identity.users.read", "identity.sessions.read", "maintenance.jobs.read", "maintenance.jobs.update", "maintenance.job-runs.read", "maintenance.caches.read",
        "maintenance.server.read", "maintenance.versions.read", "maintenance.migrations.read", "files.storage-configs.read", "notification.notifications.read",
        "notification.notifications.create", "notification.notifications.update", "settings.configs.read", "settings.dicts.read",
    ];

    private static readonly string[] _platformObserver =
    [
        "auditing.traces.read", "auditing.operation-logs.read", "auditing.login-logs.read", "auditing.access-logs.read", "auditing.exception-logs.read",
        "auditing.diff-logs.read", "auditing.permission-change-logs.read", "auditing.outbound-call-logs.read", "auditing.open-api-logs.read",
        "tenancy.tenants.read", "identity.users.read", "access.roles.read", "access.permissions.read",
    ];

    /// <summary>
    /// 普通员工的角色编码
    /// </summary>
    public const string EmployeeRoleCode = DemoRoster.EmployeeRole;

    /// <summary>
    /// 人事专员的角色编码
    /// </summary>
    public const string HrSpecialistRoleCode = DemoRoster.HrSpecialistRole;

    /// <summary>
    /// 外部主体主账号的角色编码
    /// </summary>
    public const string PartyMasterRoleCode = "party_master";

    /// <summary>
    /// 平台运维的角色编码
    /// </summary>
    public const string PlatformOperatorRoleCode = "operator";

    /// <summary>
    /// 平台审计的角色编码
    /// </summary>
    public const string PlatformObserverRoleCode = "observer";

    /// <inheritdoc />
    public string Name => "access.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 2) + 5;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        const string tenant = DemoRoster.TenantId;
        var now = clock.GetUtcNow();
        var found = (await users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == tenant)), context.CancellationToken).ConfigureAwait(false))
            .ToDictionary(static u => u.UserName, static u => u.Id, StringComparer.Ordinal);
        // 名册里担任这个角色、账号也已经建好的人，指派不限时
        IReadOnlyList<Assignment> HoldersOf(string role) => [.. DemoRoster.People.Where(p => p.Roles.Contains(role) && found.ContainsKey(p.UserName)).Select(p => new Assignment(found[p.UserName], null, null))];

        var departments = await DepartmentsAsync(["rd", "mkt"], context).ConfigureAwait(false);
        if (!departments.TryGetValue(out var custom))
        {
            return departments.ToResult();
        }

        // 限时指派：实习生角色在实习期内有效；审计员给测试组的徐明临时开过一次，已过期
        var intern = HoldersOf(DemoRoster.InternRole).Select(a => a with { EffectiveAt = now.AddDays(-45), ExpiresAt = now.AddDays(45) }).ToList();
        var auditors = HoldersOf(DemoRoster.AuditorRole).ToList();
        if (found.TryGetValue("xuming", out var xuming))
        {
            auditors.Add(new Assignment(xuming, now.AddDays(-20), now.AddDays(-3)));
        }

        // 外部账号不在名册里，按登录名取
        var partyMasters = _partyMasters.Where(found.ContainsKey).Select(n => new Assignment(found[n], null, null)).ToList();

        // 主演示租户的八个角色：角色本身、要授的权限码、指派给谁、自定义数据范围的部门
        var plans = new List<(SysRole Role, IReadOnlyList<string> Permissions, IReadOnlyList<Assignment> Holders, IReadOnlyList<Guid> Custom)>
        {
            (new SysRole { OwnerTenantId = tenant, Code = DemoRoster.EmployeeRole, Name = "普通员工", Description = "只看本人数据；可查看与发起流程、使用聊天、查看报表与文件。", DataScope = DataScope.SelfOnly, Order = 20 }, _employee, HoldersOf(DemoRoster.EmployeeRole), []),
            (new SysRole { OwnerTenantId = tenant, Code = DemoRoster.DepartmentManagerRole, Name = "部门经理", Description = "继承普通员工；看本部门及下级的成员、任职与日志。", DataScope = DataScope.DepartmentAndChildren, Order = 25 }, _departmentManager, HoldersOf(DemoRoster.DepartmentManagerRole), []),
            (new SysRole { OwnerTenantId = tenant, Code = DemoRoster.HrSpecialistRole, Name = "人事专员", Description = "自定义数据范围：研发中心与市场部；维护成员与部门归属。", DataScope = DataScope.Custom, Order = 40 }, [IdentityPermissions.UsersRead, IdentityPermissions.UsersCreate, IdentityPermissions.UsersUpdate, OrganizationPermissions.DepartmentsRead, OrganizationPermissions.PositionsRead, OrganizationPermissions.MembershipsRead, OrganizationPermissions.MembershipsCreate, OrganizationPermissions.MembershipsUpdate, "tenancy.tenant-members.read"], HoldersOf(DemoRoster.HrSpecialistRole), custom),
            (new SysRole { OwnerTenantId = tenant, Code = DemoRoster.FinanceRole, Name = "财务", Description = "只看本部门数据；报表、打印模板与报销流程。", DataScope = DataScope.DepartmentOnly, Order = 50 }, _finance, HoldersOf(DemoRoster.FinanceRole), []),
            (new SysRole { OwnerTenantId = tenant, Code = DemoRoster.SalesRole, Name = "销售", Description = "只看本人的客户与单据；表单、打印与报表查看。", DataScope = DataScope.SelfOnly, Order = 55 }, _sales, HoldersOf(DemoRoster.SalesRole), []),
            (new SysRole { OwnerTenantId = tenant, Code = DemoRoster.AuditorRole, Name = "审计员", Description = "全部数据只读：各类日志、聊天审计、角色与权限。须开启双因素。", DataScope = DataScope.All, Order = 60, RequireTwoFactor = true }, _auditor, auditors, []),
            (new SysRole { OwnerTenantId = tenant, Code = DemoRoster.InternRole, Name = "实习生", Description = "实习期角色，已停用：指派还在，权限不生效。", DataScope = DataScope.SelfOnly, Order = 90, Status = RoleStatus.Disabled }, _intern, intern, []),
            (new SysRole { OwnerTenantId = tenant, Code = PartyMasterRoleCode, Name = "外部主体主账号", Description = "给供应商、客户等外部主体的主账号：自己开子账号、勾权限与重置密码。", DataScope = DataScope.SelfOnly, Order = 95 }, _partyMaster, partyMasters, []),
        };

        // 平台一侧的两个角色，指派给平台演示人员
        string[] platformNames = [.. DemoRoster.PlatformStaff.Select(static p => p.UserName)];
        var platformUsers = (await users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == TenantIds.Platform && platformNames.Contains(u.UserName))), context.CancellationToken).ConfigureAwait(false))
            .ToDictionary(static u => u.UserName, static u => u.Id, StringComparer.Ordinal);
        // 给出的平台演示人员里账号已经建好的
        IReadOnlyList<Assignment> PlatformHolders(params string[] names) => [.. names.Where(platformUsers.ContainsKey).Select(n => new Assignment(platformUsers[n], null, null))];
        var operatorHolders = PlatformHolders("platform.ops", "platform.support", "platform.dev");
        var observerHolders = PlatformHolders("platform.audit");
        plans.Add((new SysRole { OwnerTenantId = TenantIds.Platform, Code = PlatformOperatorRoleCode, Name = "平台运维", Description = "租户开通与运维、作业与缓存、平台通知。", DataScope = DataScope.All, Order = 20 }, _platformOperator, operatorHolders, []));
        plans.Add((new SysRole { OwnerTenantId = TenantIds.Platform, Code = PlatformObserverRoleCode, Name = "平台审计", Description = "平台一侧的日志与租户只读。", DataScope = DataScope.All, Order = 30 }, _platformObserver, observerHolders, []));

        // 逐个首写，这次新建出来的记进 created
        var created = new Dictionary<string, SysRole>(StringComparer.Ordinal);
        foreach (var (role, permissions, holders, customDepartments) in plans)
        {
            var ensured = await EnsureRoleAsync(role, permissions, holders, customDepartments, context).ConfigureAwait(false);
            if (!ensured.TryGetValue(out var written))
            {
                return ensured.ToResult();
            }

            if (written.TryGetValue(out var fresh))
            {
                created[fresh.Code] = fresh;
            }
        }

        // 部门经理继承普通员工：两个都是这次新建的才挂，运营改过的不动
        if (created.TryGetValue(DemoRoster.DepartmentManagerRole, out var manager) && created.TryGetValue(DemoRoster.EmployeeRole, out var employee))
        {
            var linked = await hierarchy.SetParentsAsync(manager, [employee.Id], context.CancellationToken).ConfigureAwait(false);
            if (linked.IsFailure)
            {
                return linked.ToResult();
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 首写一个演示角色，连同授权、数据范围与指派
    /// </summary>
    /// <remarks>
    /// 这一侧已有同编码的角色（含已删除的）就整个跳过，运营改过或删掉的都不再碰
    /// </remarks>
    /// <param name="role">要建的角色，主键在这里生成</param>
    /// <param name="permissions">要授予的权限码，没登记或这一侧用不了的跳过</param>
    /// <param name="holders">指派给谁，可带生效与到期时间</param>
    /// <param name="customDepartments">自定义数据范围的部门，不是自定义范围的角色给空列表</param>
    /// <param name="context">调用上下文</param>
    /// <returns>这次新建的角色；已有同编码的角色则无值；哪一步写入失败就返回那个失败</returns>
    private async Task<Result<Maybe<SysRole>>> EnsureRoleAsync(SysRole role, IReadOnlyList<string> permissions, IReadOnlyList<Assignment> holders, IReadOnlyList<Guid> customDepartments, InvocationContext context)
    {
        var owner = role.OwnerTenantId;
        var code = role.Code;
        var existing = EntityQuery.All<SysRole>().Where(new Specification<SysRole>(r => r.OwnerTenantId == owner && r.Code == code)) with { IncludeDeleted = true };
        // 连已删除的一起数：删掉的演示角色不再长回来
        if (await roles.CountAsync(existing, context.CancellationToken).ConfigureAwait(false) > 0)
        {
            return Maybe.None<SysRole>();
        }

        role.Id = ids.NewId();
        var added = await roles.AddAsync(role, context.CancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 只授目录里已登记、这一侧可用的：可选模块关掉时，它的权限码不在目录里
        var platformSide = owner == TenantIds.Platform;
        var available = permissions.Where(c => catalog.Find(c) is { } descriptor && PermissionCatalog.AllowsSide(descriptor, platformSide)).Distinct(StringComparer.Ordinal).ToList();
        if (available.Count > 0)
        {
            foreach (var outcome in await grants.GrantAsync(role, available, context.CancellationToken).ConfigureAwait(false))
            {
                if (outcome.Outcome.IsFailure)
                {
                    return outcome.Outcome.Error!;
                }
            }
        }

        // 自定义数据范围：每个部门一行，含下级部门
        var rows = customDepartments.Select(department => new SysRoleDataScope { Id = ids.NewId(), OwnerTenantId = owner, RoleId = role.Id, DepartmentId = department, IncludeChildren = true }).ToList();
        foreach (var outcome in rows.Count == 0 ? [] : await scopes.AddRangeAsync(rows, context.CancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome.Error!;
            }
        }

        // 最后指派，限时的带上生效与到期时间
        var assignments = holders.Select(h => new SysUserRole { Id = ids.NewId(), OwnerTenantId = owner, UserId = h.UserId, RoleId = role.Id, EffectiveAt = h.EffectiveAt, ExpiresAt = h.ExpiresAt }).ToList();
        foreach (var outcome in assignments.Count == 0 ? [] : await members.AddRangeAsync(assignments, context.CancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome.Error!;
            }
        }

        return Maybe.Some(role);
    }

    /// <summary>
    /// 按编码取演示租户的部门主键
    /// </summary>
    /// <remarks>
    /// 部门是租户库实体，没有租户上下文什么都查不到，所以经运行器以演示租户另开一次调用去读
    /// </remarks>
    /// <param name="codes">部门编码</param>
    /// <param name="context">调用上下文</param>
    /// <returns>找到的部门主键，没有的编码直接略过；那次调用失败（如租户不存在）就返回它的失败</returns>
    private async Task<Result<IReadOnlyList<Guid>>> DepartmentsAsync(IReadOnlyList<string> codes, InvocationContext context)
    {
        IReadOnlyList<Guid> found = [];
        var ran = await runner.RunAsync(DemoRoster.TenantId, async ctx =>
        {
            found = await (await TenantScopedQuery.ForAsync<SysDepartment>(ctx).ConfigureAwait(false)).Where(d => codes.Contains(d.Code)).Select(static d => d.Id).ToListAsync(ctx.CancellationToken).ConfigureAwait(false);
            return Result.Success();
        }, context.CancellationToken).ConfigureAwait(false);
        return ran.IsFailure ? ran.Error! : Result.Success(found);
    }

    /// <summary>
    /// 一条角色指派
    /// </summary>
    /// <param name="UserId">用户</param>
    /// <param name="EffectiveAt">生效时间，为空即立即生效</param>
    /// <param name="ExpiresAt">到期时间，为空即长期有效</param>
    private sealed record Assignment(Guid UserId, DateTimeOffset? EffectiveAt, DateTimeOffset? ExpiresAt);
}
