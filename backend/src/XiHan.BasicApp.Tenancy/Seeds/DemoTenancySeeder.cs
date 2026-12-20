// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Seeds;

/// <summary>
/// 演示套餐与到期提醒种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 10 + 1，跟在 <c>tenancy.demo</c> 之后，<c>BasicApp:Seed:EnableDemoData</c> 打开才写
/// 套餐：在四档之外补一个停用的旧标准版（不能再分配，演示停用状态）与一个集团定制版（专业版之上加审批、表单、打印与报表）
/// 到期提醒：即将到期的 <c>trial</c> 已发过 7 天的提醒，已到期的 <c>edu</c> 发过 30、7、1 天三次（30 天那次租户侧没有收件人）；
/// 时刻按到期时间倒推到作业整点运行的那一刻，作业下一轮看到已发过的提醒点就不会重发
/// 运营数据只首写：套餐按编码（含已删除的）、提醒按租户（有过任何一条即不再写）
/// </remarks>
/// <param name="editions">套餐仓储</param>
/// <param name="reminders">到期提醒仓储</param>
/// <param name="editionService">套餐域服务</param>
/// <param name="tenants">租户域服务</param>
/// <param name="unitOfWork">工作单元（提醒按当时的时刻写创建时间）</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoTenancySeeder(
    IRepository<SysEdition, Guid> editions,
    IRepository<SysTenantExpiryReminder, Guid> reminders,
    EditionService editionService,
    TenantService tenants,
    SqlSugarUnitOfWork unitOfWork,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    /// <summary>
    /// 停用的旧标准版编码
    /// </summary>
    public const string Standard = "standard";

    /// <summary>
    /// 集团定制版编码
    /// </summary>
    public const string GroupCustom = "group-custom";

    /// <summary>
    /// 即将到期的租户
    /// </summary>
    public const string TrialTenant = "trial";

    /// <summary>
    /// 已到期的租户
    /// </summary>
    public const string ExpiredTenant = "edu";

    private static readonly string[] _customPackages = ["workflow", "forms", "printing", "reporting"];

    /// <inheritdoc />
    public string Name => "tenancy.demo-supplements";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + SeedOrders.ModuleOffset + 1;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 演示数据缺省不写，开关打开才往下走
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var seeded = await SeedEditionsAsync(context.CancellationToken).ConfigureAwait(false);
        return seeded.IsFailure ? seeded : await SeedRemindersAsync(context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 写停用的旧标准版与集团定制版
    /// </summary>
    /// <remarks>
    /// 编码写过的（含已删除的）整个跳过
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一行写入失败就返回那个失败</returns>
    private async Task<Result> SeedEditionsAsync(CancellationToken cancellationToken)
    {
        var catalog = editionService.BuiltInTenantEffective;
        // 只读的权限
        bool IsRead(PermissionDescriptor p) => string.Equals(p.Action, "read", StringComparison.Ordinal);
        // 旧标准版：只读之上加身份与组织的管理，不含模仿登录
        bool IsStandard(PermissionDescriptor p) => IsRead(p) || (p.Package is "identity" or "organization" && !string.Equals(p.Resource, "impersonation", StringComparison.Ordinal));
        // 集团定制版：只读之上加身份、组织、设置、文件与授权的管理，再加审批、表单、打印与报表，同样不含模仿登录
        bool IsCustom(PermissionDescriptor p) => IsRead(p) || ((p.Package is "identity" or "organization" or "settings" or "files" or "access" || _customPackages.Contains(p.Package)) && !string.Equals(p.Resource, "impersonation", StringComparison.Ordinal));
        (string Code, string Name, string Description, EditionStatus Status, int Order, Func<PermissionDescriptor, bool> Includes, int? Users, long? StorageMb, decimal? Price, int? Months)[] seeds =
        [
            (Standard, "标准版（旧）", "已下架的旧套餐：不能再分配给租户，已绑定的租户不受影响。", EditionStatus.Disabled, 15, IsStandard, 10, 5120, 59m, 1),
            (GroupCustom, "集团定制版", "为集团客户定制：专业版之上加审批流程、在线表单、打印与报表，按年计费。", EditionStatus.Active, 50, IsCustom, 500, 512000, 39800m, 12),
        ];
        // 连已删除的一起取，写过的不再写
        var codes = seeds.Select(static s => s.Code).ToList();
        var taken = (await editions.ListAsync(EntityQuery.All<SysEdition>().Where(new Specification<SysEdition>(e => codes.Contains(e.Code))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false))
            .Select(static e => e.Code)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var seed in seeds.Where(s => !taken.Contains(s.Code)))
        {
            var edition = new SysEdition { Id = ids.NewId(), Code = seed.Code, Name = seed.Name, Description = seed.Description, Status = seed.Status, Order = seed.Order, UserLimit = seed.Users, StorageLimitMb = seed.StorageMb, Price = seed.Price, BillingPeriodMonths = seed.Months };
            var added = await editions.AddAsync(edition, cancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
            {
                return added;
            }

            // 白名单按上面的规则从租户能生效的权限里挑
            var replaced = await editionService.ReplacePermissionsAsync(edition.Id, catalog.Where(seed.Includes).Select(static p => p.Code).ToList(), cancellationToken).ConfigureAwait(false);
            if (replaced.IsFailure)
            {
                return replaced;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 补写两个演示租户已经发过的提醒
    /// </summary>
    /// <remarks>
    /// 租户有过任何一条提醒就不再写
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>演示租户不在、或没有要补的也算成功</returns>
    private async Task<Result> SeedRemindersAsync(CancellationToken cancellationToken)
    {
        var tenantIds = new[] { TrialTenant, ExpiredTenant };
        var reminded = (await reminders.ListAsync(EntityQuery.All<SysTenantExpiryReminder>().Where(new Specification<SysTenantExpiryReminder>(r => tenantIds.Contains(r.TenantId))), cancellationToken).ConfigureAwait(false))
            .Select(static r => r.TenantId)
            .ToHashSet(StringComparer.Ordinal);
        var now = clock.GetUtcNow();
        var rows = new List<SysTenantExpiryReminder>();
        foreach (var tenantId in tenantIds.Where(t => !reminded.Contains(t)))
        {
            // 演示租户不在、或被改成了长期有效，就没有提醒可补
            if (!(await tenants.FindByTenantIdAsync(tenantId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var tenant) || tenant.ExpiresAt is not { } expiresAt)
            {
                continue;
            }

            // 跨过的提醒点：只写到现在为止已经跨过的，作业整点运行，发出时刻取跨过之后的第一个整点
            var points = tenantId == ExpiredTenant ? new[] { 30, 7, 1 } : [7];
            foreach (var days in points)
            {
                var crossed = expiresAt.AddDays(-days);
                var sentAt = new DateTimeOffset(crossed.Year, crossed.Month, crossed.Day, crossed.Hour, 0, 0, TimeSpan.Zero).AddHours(1);
                if (sentAt > now)
                {
                    continue;
                }

                // 已到期那个租户的 30 天提醒用来演示「没有收件人」，其余都算送达
                var undelivered = tenantId == ExpiredTenant && days == 30
                    ? Error.Validation(TenancyErrors.ExpiryReminderNoRecipients, TenancyMessages.ExpiryReminderNoRecipients, MessageArguments.Of(("tenantId", tenantId)))
                    : null;
                rows.Add(new SysTenantExpiryReminder
                {
                    Id = ids.NewId(),
                    ConcurrencyStamp = Guid.NewGuid().ToString("N"),
                    CreatedAt = sentAt,
                    TenantId = tenantId,
                    ExpiresAt = expiresAt,
                    Days = days,
                    RecipientCount = undelivered is null ? 1 : 0,
                    PlatformRecipientCount = 1,
                    ErrorCode = undelivered?.Code,
                    ErrorMessage = undelivered?.Message,
                    ErrorMessageKey = undelivered?.MessageKey,
                    ErrorArguments = undelivered is null ? null : StoredErrors.ArgumentsOf(undelivered),
                });
            }
        }

        if (rows.Count == 0)
        {
            return Result.Success();
        }

        // 仓储新增会把创建时间改成现在，这里按发出的时刻直接写
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        await unitOfWork.ConnectionFor(typeof(SysTenantExpiryReminder)).Insertable(rows).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
