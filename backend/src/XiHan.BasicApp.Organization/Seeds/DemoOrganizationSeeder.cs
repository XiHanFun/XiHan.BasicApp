// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Organization.Domain.Services;
using XiHan.BasicApp.Organization.Infrastructure;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Organization.Seeds;

/// <summary>
/// 演示组织种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 20，<c>BasicApp:Seed:EnableDemoData</c> 打开才写
/// 主演示租户 <c>demo</c> 按 <see cref="DemoRoster"/> 建四级部门树（含一个停用的部门）、岗位（含一个停用的岗位）、负责人与每个成员的主部门任职，另有几条兼任；
/// 其余正常状态的演示租户各建一个总部与两个部门，成员排进去。已停用与已到期的租户进不去（租户解析拒绝），不写
/// 部门是租户库实体，种子调用本身没有租户，所以经 <see cref="ITenantScopeRunner"/> 按租户另起一次调用写入
/// 只首写：部门与岗位按编码、任职按成员（含已删除的），写过就不再碰
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
public sealed class DemoOrganizationSeeder(ITenantScopeRunner runner, SeedOptions options, TimeProvider clock) : ISeeder
{
    // 其余演示租户的部门：总部之下两个，成员轮流排进去
    private static readonly (string Code, string Name, string Type)[] _smallTree = [("hq", "总部", "Company"), ("biz", "业务部", "Department"), ("admin-office", "综合办公室", "Office")];

    /// <inheritdoc />
    public string Name => "organization.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 2);

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 演示数据开关没打开，什么都不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 部门、岗位与任职都在租户库：以各个租户的身份另起调用写入，先写主演示租户
        var now = clock.GetUtcNow();
        var demo = await runner.RunAsync(DemoRoster.TenantId, ctx => SeedDemoAsync(ctx, now), context.CancellationToken).ConfigureAwait(false);
        if (demo.IsFailure)
        {
            return demo;
        }

        // 其余演示租户只写正常状态的，停用与到期的进不去
        foreach (var tenant in DemoRoster.OtherTenants.Where(static t => t.State == DemoTenantState.Active))
        {
            var seeded = await runner.RunAsync(tenant.TenantId, ctx => SeedSmallAsync(ctx, tenant, now), context.CancellationToken).ConfigureAwait(false);
            if (seeded.IsFailure)
            {
                return seeded;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 写入主演示租户的部门、岗位与任职
    /// </summary>
    /// <param name="context">主演示租户的调用上下文</param>
    /// <param name="now">演示时间线的当前时刻，入职时间从它往前推</param>
    /// <returns>哪一步写入失败就返回那个失败</returns>
    private static async ValueTask<Result> SeedDemoAsync(InvocationContext context, DateTimeOffset now)
    {
        var users = await UsersOfAsync(context, DemoRoster.TenantId).ConfigureAwait(false);
        // 登录名换成用户 ID；没写登录名或账号不在库里为空
        Guid? UserOf(string? userName) => userName is not null && users.TryGetValue(userName, out var id) ? id : null;

        // 先写部门与岗位，任职要引用它们的主键
        var departments = await EnsureDepartmentsAsync(
            context,
            DemoRoster.TenantId,
            DemoRoster.Departments.Select(d => new SysDepartment
            {
                Code = d.Code,
                Name = d.Name,
                DepartmentType = Enum.Parse<DepartmentType>(d.Type),
                Order = d.Order,
                LeaderUserId = UserOf(d.Leader),
                Status = d.Active ? OrganizationStatus.Active : OrganizationStatus.Disabled,
                Phone = d.Parent is null ? "021-60000000" : $"021-6000{d.Order:D4}",
                Email = $"{d.Code}@{DemoRoster.TenantId}.example.com",
                Address = d.Parent is null ? "上海市浦东新区世纪大道 100 号" : null,
                Description = d.Parent is null ? DemoRoster.Remark : d.Active ? null : "组织调整后撤并，成员已转入其他部门。",
            }).ToList(),
            DemoRoster.Departments.ToDictionary(static d => d.Code, static d => d.Parent, StringComparer.Ordinal)).ConfigureAwait(false);
        if (!departments.TryGetValue(out var departmentIds))
        {
            return departments.ToResult();
        }

        var positions = await EnsurePositionsAsync(
            context,
            DemoRoster.Positions.Select(p => new SysPosition { Code = p.Code, Name = p.Name, Order = p.Order, Status = p.Active ? OrganizationStatus.Active : OrganizationStatus.Disabled, Description = p.Active ? null : "外包合作已结束，岗位停用。" }).ToList()).ConfigureAwait(false);
        if (!positions.TryGetValue(out var positionIds))
        {
            return positions.ToResult();
        }

        // 每个成员在主部门的任职；账号或部门不在库里的跳过
        var rows = new List<SysUserDepartment>();
        foreach (var person in DemoRoster.People)
        {
            if (users.TryGetValue(person.UserName, out var userId) && departmentIds.TryGetValue(person.Department, out var departmentId))
            {
                rows.Add(new SysUserDepartment
                {
                    UserId = userId,
                    DepartmentId = departmentId,
                    PositionId = positionIds.TryGetValue(person.Position, out var positionId) ? positionId : null,
                    IsPrimary = true,
                    EmployeeNumber = person.EmployeeNumber,
                    JobGrade = person.JobGrade,
                    HiredAt = new DateTimeOffset(now.UtcDateTime.Date.AddDays(-person.HiredDaysAgo), TimeSpan.Zero),
                    Remark = person.State == DemoPersonState.Disabled ? "已离职" : null,
                });
            }
        }

        // 兼任：主部门之外的任职，不带主标记
        foreach (var (userName, department, position) in DemoRoster.SecondaryAssignments)
        {
            if (users.TryGetValue(userName, out var userId) && departmentIds.TryGetValue(department, out var departmentId))
            {
                rows.Add(new SysUserDepartment { UserId = userId, DepartmentId = departmentId, PositionId = positionIds.TryGetValue(position, out var positionId) ? positionId : null, IsPrimary = false, Order = 1, Remark = "兼任" });
            }
        }

        return await EnsureMembershipsAsync(context, rows).ConfigureAwait(false);
    }

    /// <summary>
    /// 写入其余演示租户的部门与任职
    /// </summary>
    /// <param name="context">这个租户的调用上下文</param>
    /// <param name="tenant">演示租户</param>
    /// <param name="now">演示时间线的当前时刻，入职时间从它往前推</param>
    /// <returns>哪一步写入失败就返回那个失败</returns>
    private static async ValueTask<Result> SeedSmallAsync(InvocationContext context, DemoTenant tenant, DateTimeOffset now)
    {
        var users = await UsersOfAsync(context, tenant.TenantId).ConfigureAwait(false);
        // 总部用租户的名称、由管理员负责，另两个部门挂在总部之下
        var departments = await EnsureDepartmentsAsync(
            context,
            tenant.TenantId,
            _smallTree.Select((d, i) => new SysDepartment
            {
                Code = d.Code,
                Name = i == 0 ? tenant.Name : d.Name,
                DepartmentType = Enum.Parse<DepartmentType>(d.Type),
                Order = i * 10,
                LeaderUserId = i == 0 && users.TryGetValue(DemoRoster.AdminUserName, out var admin) ? admin : null,
                Description = i == 0 ? DemoRoster.Remark : null,
            }).ToList(),
            _smallTree.ToDictionary(static d => d.Code, d => d.Code == "hq" ? null : "hq", StringComparer.Ordinal)).ConfigureAwait(false);
        if (!departments.TryGetValue(out var departmentIds))
        {
            return departments.ToResult();
        }

        // 管理员归总部，其余成员轮流排进总部之下的两个部门
        var rows = new List<SysUserDepartment>();
        if (users.TryGetValue(DemoRoster.AdminUserName, out var adminId))
        {
            rows.Add(new SysUserDepartment { UserId = adminId, DepartmentId = departmentIds["hq"], IsPrimary = true, EmployeeNumber = "0001", HiredAt = now.AddDays(-400) });
        }

        for (var i = 0; i < tenant.Staff.Count; i++)
        {
            if (users.TryGetValue(tenant.Staff[i].UserName, out var userId))
            {
                rows.Add(new SysUserDepartment { UserId = userId, DepartmentId = departmentIds[_smallTree[1 + (i % 2)].Code], IsPrimary = true, EmployeeNumber = $"{i + 2:D4}", HiredAt = now.AddDays(-30 - (i * 45)) });
            }
        }

        return await EnsureMembershipsAsync(context, rows).ConfigureAwait(false);
    }

    /// <summary>
    /// 注册在这个租户的账号
    /// </summary>
    /// <remarks>
    /// 账号由演示租户种子在前一阶段写入；缺了的就不排任职、不当负责人
    /// </remarks>
    /// <param name="context">这个租户的调用上下文</param>
    /// <param name="tenantId">租户 ID</param>
    /// <returns>用户 ID，按登录名索引</returns>
    private static async Task<Dictionary<string, Guid>> UsersOfAsync(InvocationContext context, string tenantId)
    {
        var users = context.Services.GetRequiredService<IRepository<SysUser, Guid>>();
        var found = await users.ListAsync(EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == tenantId)), context.CancellationToken).ConfigureAwait(false);
        return found.ToDictionary(static u => u.UserName, static u => u.Id, StringComparer.Ordinal);
    }

    /// <summary>
    /// 写入还没有的部门
    /// </summary>
    /// <remarks>
    /// 按编码只首写，写过的（含已删除的）不再碰；父部门先于子部门写入，闭包行随即挂好
    /// </remarks>
    /// <param name="context">这个租户的调用上下文</param>
    /// <param name="tenantId">租户 ID，部门缓存按它失效</param>
    /// <param name="seeds">要写的部门，父部门排在前面</param>
    /// <param name="parents">部门编码对应的父部门编码，顶层部门为空</param>
    /// <returns>部门主键，按编码索引，含早已写过的；哪一步写入失败就返回那个失败</returns>
    private static async Task<Result<Dictionary<string, Guid>>> EnsureDepartmentsAsync(InvocationContext context, string tenantId, IReadOnlyList<SysDepartment> seeds, Dictionary<string, string?> parents)
    {
        var departments = context.Services.GetRequiredService<IRepository<SysDepartment, Guid>>();
        var service = context.Services.GetRequiredService<DepartmentService>();
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var existing = await departments.ListAsync(EntityQuery.All<SysDepartment>() with { IncludeDeleted = true }, context.CancellationToken).ConfigureAwait(false);
        var codes = existing.GroupBy(static d => d.Code, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.First().Id, StringComparer.Ordinal);
        var added = false;
        foreach (var department in seeds)
        {
            // 写过就不再碰：运营改过的保持原样，删掉的也不会再长回来
            if (codes.ContainsKey(department.Code))
            {
                continue;
            }

            department.Id = ids.NewId();
            if (parents.TryGetValue(department.Code, out var parent) && parent is not null)
            {
                // 父部门查不到就没处可挂，这个部门不写
                if (!codes.TryGetValue(parent, out var parentId))
                {
                    continue;
                }

                department.ParentId = parentId;
            }

            var written = await departments.AddAsync(department, context.CancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written.Error!;
            }

            // 部门落库后立刻挂进闭包表，后面的子部门要沿它的祖先链往上接
            var attached = await service.AttachAsync(department, context.CancellationToken).ConfigureAwait(false);
            if (attached.IsFailure)
            {
                return attached.Error!;
            }

            codes[department.Code] = department.Id;
            added = true;
        }

        if (added)
        {
            // 在调用里只记下，演示部门与任职一起提交之后才删
            await context.Services.GetRequiredService<DepartmentSnapshots>().InvalidateAsync(tenantId, context.CancellationToken).ConfigureAwait(false);
        }

        return codes;
    }

    /// <summary>
    /// 写入还没有的岗位
    /// </summary>
    /// <remarks>
    /// 按编码只首写，写过的（含已删除的）不再碰
    /// </remarks>
    /// <param name="context">这个租户的调用上下文</param>
    /// <param name="seeds">要写的岗位</param>
    /// <returns>岗位主键，按编码索引，含早已写过的；哪一行写入失败就返回那个失败</returns>
    private static async Task<Result<Dictionary<string, Guid>>> EnsurePositionsAsync(InvocationContext context, IReadOnlyList<SysPosition> seeds)
    {
        var positions = context.Services.GetRequiredService<IRepository<SysPosition, Guid>>();
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var existing = await positions.ListAsync(EntityQuery.All<SysPosition>() with { IncludeDeleted = true }, context.CancellationToken).ConfigureAwait(false);
        var codes = existing.GroupBy(static p => p.Code, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.First().Id, StringComparer.Ordinal);
        // 新岗位先分配主键、记进结果，再一批写入
        var fresh = seeds.Where(p => !codes.ContainsKey(p.Code)).ToList();
        foreach (var position in fresh)
        {
            position.Id = ids.NewId();
            codes[position.Code] = position.Id;
        }

        foreach (var outcome in fresh.Count == 0 ? [] : await positions.AddRangeAsync(fresh, context.CancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome.Error!;
            }
        }

        return codes;
    }

    /// <summary>
    /// 给还没有任职的成员写入任职
    /// </summary>
    /// <remarks>
    /// 成员已有任职（含已删除的）就不再给他排
    /// </remarks>
    /// <param name="context">这个租户的调用上下文</param>
    /// <param name="rows">要写的任职</param>
    /// <returns>哪一行写入失败就返回那个失败</returns>
    private static async Task<Result> EnsureMembershipsAsync(InvocationContext context, IReadOnlyList<SysUserDepartment> rows)
    {
        var memberships = context.Services.GetRequiredService<IRepository<SysUserDepartment, Guid>>();
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var existing = await memberships.ListAsync(EntityQuery.All<SysUserDepartment>() with { IncludeDeleted = true }, context.CancellationToken).ConfigureAwait(false);
        // 按人判断：有过任职的成员整个跳过，运营调整过的不会被改回去
        var assigned = existing.Select(static m => m.UserId).ToHashSet();
        var fresh = rows.Where(r => !assigned.Contains(r.UserId)).ToList();
        foreach (var row in fresh)
        {
            row.Id = ids.NewId();
        }

        foreach (var outcome in fresh.Count == 0 ? [] : await memberships.AddRangeAsync(fresh, context.CancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        return Result.Success();
    }
}
