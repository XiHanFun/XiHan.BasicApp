// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Seeds;

/// <summary>
/// 套餐种子（阶段 <see cref="SeedOrders.Editions"/>）
/// </summary>
/// <remarks>
/// 四档：免费版（新租户缺省）、基础版、专业版、企业版及各自的白名单
/// 运营数据只首写：编码已存在的套餐（含运营改过或自建的同码套餐）整个跳过，之后新增的权限进哪些套餐由运营在套餐页授予
/// 白名单按规则从租户能生效的权限目录里取（Tenancy 不引用后面的包，不能写它们的权限常量）：
/// 免费版只读（动作 <c>read</c>）；基础版再加身份、组织、设置与文件四包的管理（不含模仿登录）；专业版再加授权包；企业版是创建时的全部
/// </remarks>
/// <param name="editions">套餐仓储</param>
/// <param name="service">套餐域服务</param>
/// <param name="ids">标识生成器</param>
public sealed class EditionSeeder(IRepository<SysEdition, Guid> editions, EditionService service, IIdGenerator<Guid> ids) : ISeeder
{
    /// <summary>
    /// 免费版编码（新租户缺省）
    /// </summary>
    public const string Free = "free";

    /// <summary>
    /// 基础版编码
    /// </summary>
    public const string Basic = "basic";

    /// <summary>
    /// 专业版编码
    /// </summary>
    public const string Pro = "pro";

    /// <summary>
    /// 企业版编码
    /// </summary>
    public const string Enterprise = "enterprise";

    /// <inheritdoc />
    public string Name => "tenancy.editions";

    /// <inheritdoc />
    public int Order => SeedOrders.Editions;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var catalog = service.BuiltInTenantEffective;
        // 免费版：只读的权限
        bool IsRead(PermissionDescriptor p) => string.Equals(p.Action, "read", StringComparison.Ordinal);
        // 基础版：再加身份、组织、设置与文件的管理，不含模仿登录
        bool IsBasic(PermissionDescriptor p) => IsRead(p) || ((p.Package is "identity" or "organization" or "settings" or "files") && !string.Equals(p.Resource, "impersonation", StringComparison.Ordinal));
        // 专业版：再加授权（角色、指派与规则）
        bool IsPro(PermissionDescriptor p) => IsBasic(p) || string.Equals(p.Package, "access", StringComparison.Ordinal);

        // 四档的价格、周期、配额（存储按 MB）与启停；企业版不限
        (string Code, string Name, string Description, bool IsDefault, int Order, Func<PermissionDescriptor, bool> Includes, int? Users, long? StorageMb, decimal? Price, int? Months, bool IsFree, EditionStatus Status)[] seeds =
        [
            (Free, "免费版", "只读查看成员、组织与角色。", true, 10, IsRead, 5, 1024, 0m, 1, true, EditionStatus.Active),
            (Basic, "基础版", "在免费版之上，可日常管理用户、组织、设置与文件。", false, 20, IsBasic, 20, 10240, 99m, 1, false, EditionStatus.Active),
            (Pro, "专业版", "在基础版之上，可管理角色、授权与指派。", false, 30, IsPro, 100, 102400, 299m, 1, false, EditionStatus.Active),
            (Enterprise, "企业版", "创建套餐时已有的全部租户侧权限。", false, 40, static _ => true, null, null, null, 12, false, EditionStatus.Active),
        ];

        foreach (var seed in seeds)
        {
            // 编码已在就整个跳过，运营改过的不覆盖
            if ((await service.FindByCodeAsync(seed.Code, context.CancellationToken).ConfigureAwait(false)).HasValue)
            {
                continue;
            }

            var edition = new SysEdition { Id = ids.NewId(), Code = seed.Code, Name = seed.Name, Description = seed.Description, IsDefault = seed.IsDefault, Status = seed.Status, Order = seed.Order, UserLimit = seed.Users, StorageLimitMb = seed.StorageMb, Price = seed.Price, BillingPeriodMonths = seed.Months, IsFree = seed.IsFree };
            var added = await editions.AddAsync(edition, context.CancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
            {
                return added;
            }

            // 白名单按档位的规则从租户能生效的权限里挑
            var replaced = await service.ReplacePermissionsAsync(edition.Id, catalog.Where(seed.Includes).Select(static p => p.Code).ToList(), context.CancellationToken).ConfigureAwait(false);
            if (replaced.IsFailure)
            {
                return replaced;
            }

            // 缺省套餐至多一个，清掉别的缺省标记
            if (edition.IsDefault)
            {
                var cleared = await service.ClearOtherDefaultsAsync(edition.Id, context.CancellationToken).ConfigureAwait(false);
                if (cleared.IsFailure)
                {
                    return cleared;
                }
            }
        }

        return Result.Success();
    }
}
