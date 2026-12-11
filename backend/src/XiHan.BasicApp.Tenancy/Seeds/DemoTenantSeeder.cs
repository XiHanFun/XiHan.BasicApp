// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Seeds;

/// <summary>
/// 演示租户种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 10，<c>BasicApp:Seed:EnableDemoData</c> 打开才写。按 <see cref="DemoRoster"/> 写入：
/// 主演示租户 <c>demo</c>（企业版）与它的管理员、全部成员；另外五个租户覆盖各套餐与正常、即将到期、已到期、已停用四种状态，各有管理员与几名成员；
/// 平台一侧的演示人员；平台超级管理员与客户支持在若干租户的运维支持成员身份，以及跨租户的普通成员（一个在生效期内、一个已过期）
/// 账号密码都是 <see cref="DemoRoster.Password"/>，标记为由他人设置；散列只算一次、各账号共用（与批量导入同一做法）
/// 运营数据只首写：租户按租户 ID、账号按注册地与登录名（含已删除的）、成员按租户与用户，写过就不再碰
/// </remarks>
/// <param name="tenants">租户仓储</param>
/// <param name="members">成员仓储</param>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="initializers">租户初始化扩展（Access 实现：内建角色与指派）</param>
/// <param name="service">租户域服务</param>
/// <param name="editions">套餐域服务</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoTenantSeeder(
    IRepository<SysTenant, Guid> tenants,
    IRepository<SysTenantMember, Guid> members,
    IRepository<SysUser, Guid> users,
    UserAccountService accounts,
    IEnumerable<ITenantInitializer> initializers,
    TenantService service,
    EditionService editions,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    private static readonly string[] _ips = ["10.20.1.15", "10.20.3.42", "192.168.31.8", "172.16.8.21", "116.228.10.66", "183.62.14.200", "58.33.104.12"];

    // 演示手机号按写入次序编号，同一次种子里不重复
    private int _phones;

    /// <inheritdoc />
    public string Name => "tenancy.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + SeedOrders.ModuleOffset;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var now = clock.GetUtcNow();
        var demo = new DemoTenant(DemoRoster.TenantId, "演示租户", EditionSeeder.Enterprise, DemoTenantState.Active, null, null, [], DemoRoster.Remark);
        var admin = Admin("演示管理员", "林思远", DemoRoster.TenantId, now);
        var people = DemoRoster.People.Where(static p => p.UserName != DemoRoster.AdminUserName).Select((p, i) => Person(p, i + 1, DemoRoster.TenantId, now)).ToList();
        var seeded = await EnsureTenantAsync(demo, 900, admin, people, context).ConfigureAwait(false);
        if (seeded.IsFailure)
        {
            return seeded;
        }

        var order = 910;
        foreach (var other in DemoRoster.OtherTenants)
        {
            var otherAdmin = Admin($"{other.Name}管理员", null, other.TenantId, now);
            var staff = other.Staff.Select((s, i) => Simple(s.UserName, s.DisplayName, other.TenantId, (i % 2) == 0 ? UserGender.Female : UserGender.Male, UserStatus.Active, 1 + (i * 3), i, now)).ToList();
            var outcome = await EnsureTenantAsync(other, order, otherAdmin, staff, context).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                return outcome;
            }

            order += 10;
        }

        var platform = DemoRoster.PlatformStaff
            .Select((p, i) => Simple(p.UserName, p.DisplayName, TenantIds.Platform, p.Gender == "F" ? UserGender.Female : UserGender.Male, StatusOf(p.State), p.LastLoginDaysAgo, i, now))
            .ToList();
        var platformAdded = await AddMissingAsync(TenantIds.Platform, platform, context).ConfigureAwait(false);
        if (platformAdded.IsFailure)
        {
            return platformAdded;
        }

        return await EnsureMembersAsync(now, context).ConfigureAwait(false);
    }

    private static UserStatus StatusOf(DemoPersonState state) => state switch
    {
        DemoPersonState.Disabled => UserStatus.Disabled,
        DemoPersonState.Locked => UserStatus.Locked,
        _ => UserStatus.Active,
    };

    private SysUser Admin(string displayName, string? realName, string tenantId, DateTimeOffset now) => new()
    {
        Id = ids.NewId(),
        UserName = DemoRoster.AdminUserName,
        DisplayName = displayName,
        RealName = realName,
        Email = DemoRoster.EmailOf(DemoRoster.AdminUserName, tenantId),
        EmailVerified = true,
        PhoneNumber = DemoRoster.PhoneOf(++_phones),
        PhoneVerified = true,
        Gender = UserGender.Male,
        Country = "CN",
        IsSystemAccount = true,
        HomeTenantId = tenantId,
        Status = UserStatus.Active,
        LastLoginAt = now.AddHours(-3),
        LastLoginIp = _ips[0],
    };

    private SysUser Person(DemoPerson person, int index, string tenantId, DateTimeOffset now) => new()
    {
        Id = ids.NewId(),
        UserName = person.UserName,
        DisplayName = person.DisplayName,
        RealName = person.RealName,
        Email = DemoRoster.EmailOf(person.UserName, tenantId),
        EmailVerified = person.State != DemoPersonState.Disabled,
        PhoneNumber = DemoRoster.PhoneOf(++_phones),
        PhoneVerified = (index % 3) != 0,
        Gender = person.Gender == "F" ? UserGender.Female : UserGender.Male,
        Birthday = new DateTimeOffset(now.UtcDateTime.Date.AddDays(-((24 * 365) + (index * 197 % 5000))), TimeSpan.Zero),
        Country = "CN",
        HomeTenantId = tenantId,
        Status = StatusOf(person.State),
        LastLoginAt = person.LastLoginDaysAgo is { } days ? now.AddDays(-days).AddMinutes(-(index * 37 % 600)) : null,
        LastLoginIp = person.LastLoginDaysAgo is null ? null : _ips[index % _ips.Length],
        Remark = person.State switch
        {
            DemoPersonState.Disabled => "已离职，账号停用。",
            DemoPersonState.Locked => "连续输错密码，管理员已锁定。",
            _ => null,
        },
    };

    private SysUser Simple(string userName, string displayName, string tenantId, UserGender gender, UserStatus status, int? lastLoginDaysAgo, int index, DateTimeOffset now) => new()
    {
        Id = ids.NewId(),
        UserName = userName,
        DisplayName = displayName,
        Email = DemoRoster.EmailOf(userName, tenantId),
        EmailVerified = status == UserStatus.Active,
        PhoneNumber = DemoRoster.PhoneOf(++_phones),
        Gender = gender,
        Country = "CN",
        HomeTenantId = tenantId,
        Status = status,
        LastLoginAt = lastLoginDaysAgo is { } days ? now.AddDays(-days).AddMinutes(-(index * 53 % 600)) : null,
        LastLoginIp = lastLoginDaysAgo is null ? null : _ips[index % _ips.Length],
    };

    private async Task<Result> EnsureTenantAsync(DemoTenant seed, int order, SysUser admin, IReadOnlyList<SysUser> staff, InvocationContext context)
    {
        var cancellationToken = context.CancellationToken;
        SysTenant tenant;
        if ((await service.FindByTenantIdAsync(seed.TenantId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var found))
        {
            tenant = found;
        }
        else
        {
            var edition = await editions.FindByCodeAsync(seed.Edition, cancellationToken).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            tenant = new SysTenant
            {
                Id = ids.NewId(),
                TenantId = seed.TenantId,
                Name = seed.Name,
                Description = seed.TenantId == DemoRoster.TenantId ? seed.Description : $"{DemoRoster.Remark}{seed.Description}",
                Domain = seed.Domain,
                Status = seed.State switch
                {
                    DemoTenantState.Suspended => TenantStatus.Suspended,
                    DemoTenantState.Expired => TenantStatus.Expired,
                    _ => TenantStatus.Active,
                },
                ExpiresAt = seed.ExpiresInDays is { } days ? now.AddDays(days) : null,
                Order = order,
                EditionId = edition.TryGetValue(out var chosen) ? chosen.Id : null,
            };
            var added = await tenants.AddAsync(tenant, cancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
            {
                return added;
            }

            var synced = await service.SyncDirectoryAsync(tenant, cancellationToken).ConfigureAwait(false);
            if (synced.IsFailure)
            {
                return synced;
            }
        }

        var staffAdded = await AddMissingAsync(seed.TenantId, staff, context).ConfigureAwait(false);
        if (staffAdded.IsFailure)
        {
            return staffAdded;
        }

        if (tenant.AdminUserId is not null)
        {
            return Result.Success();
        }

        var adminAdded = await AddMissingAsync(seed.TenantId, [admin], context).ConfigureAwait(false);
        if (adminAdded.IsFailure)
        {
            return adminAdded;
        }

        if (!(await accounts.FindByNameAsync(seed.TenantId, DemoRoster.AdminUserName, cancellationToken).ConfigureAwait(false)).TryGetValue(out var adminUser))
        {
            // 管理员账号写过又被删了：不补，租户就没有管理员
            return Result.Success();
        }

        var ran = false;
        foreach (var initializer in initializers)
        {
            ran = true;
            var initialized = await initializer.InitializeAsync(seed.TenantId, adminUser.Id, context).ConfigureAwait(false);
            if (initialized.IsFailure)
            {
                return initialized;
            }
        }

        if (!ran)
        {
            return Error.Unavailable(TenancyErrors.NoInitializer, TenancyMessages.NoInitializer);
        }

        tenant.AdminUserId = adminUser.Id;
        return await tenants.UpdateAsync(tenant, cancellationToken).ConfigureAwait(false);
    }

    // 只写注册地里还没有这个登录名（含已删除）的账号，新账号共用一次算出的密码散列
    private async Task<Result> AddMissingAsync(string homeTenantId, IReadOnlyList<SysUser> candidates, InvocationContext context)
    {
        var cancellationToken = context.CancellationToken;
        var names = candidates.Select(static u => u.UserName).ToList();
        var existing = EntityQuery.All<SysUser>().Where(new Specification<SysUser>(u => u.HomeTenantId == homeTenantId && names.Contains(u.UserName))) with { IncludeDeleted = true };
        var taken = (await users.ListAsync(existing, cancellationToken).ConfigureAwait(false)).Select(static u => u.UserName).ToHashSet(StringComparer.Ordinal);
        var fresh = candidates.Where(u => !taken.Contains(u.UserName)).ToList();
        if (fresh.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await users.AddRangeAsync(fresh, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        return await accounts.AddInitialPasswordsAsync([.. fresh.Select(static u => u.Id)], DemoRoster.Password, mustChange: true, cancellationToken).ConfigureAwait(false);
    }

    // 运维支持成员只能是平台账号；跨租户的普通成员一个在生效期内、一个已过期
    private async Task<Result> EnsureMembersAsync(DateTimeOffset now, InvocationContext context)
    {
        var cancellationToken = context.CancellationToken;
        var rows = new List<(string TenantId, string HomeTenantId, string UserName, TenantMemberType Type, DateTimeOffset? EffectiveAt, DateTimeOffset? ExpiresAt)>
        {
            (DemoRoster.TenantId, TenantIds.Platform, SeedOptions.SuperAdminUserName, TenantMemberType.Support, null, null),
            (DemoRoster.TenantId, TenantIds.Platform, "platform.ops", TenantMemberType.Support, null, null),
            ("sample-tech", TenantIds.Platform, "platform.support", TenantMemberType.Support, now.AddDays(-60), null),
            ("retail", TenantIds.Platform, "platform.support", TenantMemberType.Support, now.AddDays(-60), now.AddDays(30)),
        };
        var crossExpiry = new[] { now.AddDays(90), now.AddDays(-5) };
        for (var i = 0; i < DemoRoster.CrossTenantMembers.Count; i++)
        {
            var (userName, tenantId) = DemoRoster.CrossTenantMembers[i];
            rows.Add((tenantId, DemoRoster.TenantId, userName, TenantMemberType.Member, now.AddDays(-30 - (i * 40)), crossExpiry[i % crossExpiry.Length]));
        }

        foreach (var row in rows)
        {
            if (!(await accounts.FindByNameAsync(row.HomeTenantId, row.UserName, cancellationToken).ConfigureAwait(false)).TryGetValue(out var user)
                || !(await service.FindByTenantIdAsync(row.TenantId, cancellationToken).ConfigureAwait(false)).HasValue)
            {
                continue;
            }

            var userId = user.Id;
            var tenantId = row.TenantId;
            var existing = await members.CountAsync(EntityQuery.All<SysTenantMember>().Where(new Specification<SysTenantMember>(m => m.TenantId == tenantId && m.UserId == userId)), cancellationToken).ConfigureAwait(false);
            if (existing > 0)
            {
                continue;
            }

            var joined = await members.AddAsync(new SysTenantMember { Id = ids.NewId(), TenantId = tenantId, UserId = userId, MemberType = row.Type, EffectiveAt = row.EffectiveAt, ExpiresAt = row.ExpiresAt }, cancellationToken).ConfigureAwait(false);
            if (joined.IsFailure)
            {
                return joined;
            }
        }

        return Result.Success();
    }
}
