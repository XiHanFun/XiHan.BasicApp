// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Domain.Services;

/// <summary>
/// 套餐域服务
/// </summary>
/// <remarks>
/// 按编码 / 缺省查找、白名单的校验与整体替换、缺省标记互斥、哪些租户在用
/// 白名单只能放租户能生效的权限（作用侧 Tenant / Both）：目录取 <see cref="RegisteredPermissions"/>（Tenancy 不引用 Access），含已加载插件的权限码
/// </remarks>
/// <param name="editions">套餐仓储</param>
/// <param name="permissions">白名单仓储</param>
/// <param name="tenants">租户仓储</param>
/// <param name="registered">已登记的全部权限描述</param>
/// <param name="ids">标识生成器</param>
public sealed class EditionService(
    IRepository<SysEdition, Guid> editions,
    IRepository<SysEditionGrant, Guid> permissions,
    IRepository<SysTenant, Guid> tenants,
    RegisteredPermissions registered,
    IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 套餐白名单最多的权限数
    /// </summary>
    public const int MaxPermissions = 500;

    private IReadOnlyList<PermissionDescriptor>? _tenantEffective;

    /// <summary>
    /// 租户能生效的全部权限（作用侧 Tenant / Both），按权限码排序
    /// </summary>
    /// <remarks>
    /// 本次调用里取一次：同一调用内插件加载或卸载不改变校验口径
    /// </remarks>
    public IReadOnlyList<PermissionDescriptor> TenantEffective => _tenantEffective ??= TenantSide(registered.All);

    /// <summary>
    /// 各包启动期登记的、租户能生效的权限，按权限码排序
    /// </summary>
    /// <remarks>
    /// 内置套餐的种子只取这些：插件的权限码缺省不进任何套餐，由平台显式加进去
    /// </remarks>
    public IReadOnlyList<PermissionDescriptor> BuiltInTenantEffective => TenantSide(registered.BuiltIn);

    /// <summary>
    /// 挑出租户能生效的权限
    /// </summary>
    /// <param name="all">权限描述</param>
    /// <returns>作用侧为 Tenant 或 Both 的，次序不变</returns>
    private static List<PermissionDescriptor> TenantSide(IEnumerable<PermissionDescriptor> all)
        => [.. all.Where(static p => p.Scope is PermissionScope.Tenant or PermissionScope.Both)];

    /// <summary>
    /// 按主键查找
    /// </summary>
    /// <param name="id">套餐主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>套餐；没有即空</returns>
    public ValueTask<Maybe<SysEdition>> FindAsync(Guid id, CancellationToken cancellationToken) => editions.FindAsync(id, cancellationToken);

    /// <summary>
    /// 按编码查找（区分大小写，编码本身只有小写）
    /// </summary>
    /// <param name="code">套餐编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>套餐；没有即空</returns>
    public async Task<Maybe<SysEdition>> FindByCodeAsync(string code, CancellationToken cancellationToken)
    {
        var rows = await editions.ListAsync(EntityQuery.All<SysEdition>().Where(new Specification<SysEdition>(e => e.Code == code)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? Maybe.None<SysEdition>() : Maybe.Some(rows[0]);
    }

    /// <summary>
    /// 查找缺省套餐
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>缺省套餐；没有即空</returns>
    public async Task<Maybe<SysEdition>> FindDefaultAsync(CancellationToken cancellationToken)
    {
        var rows = await editions.ListAsync(EntityQuery.All<SysEdition>().Where(new Specification<SysEdition>(e => e.IsDefault)).OrderBy(static e => e.Order).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? Maybe.None<SysEdition>() : Maybe.Some(rows[0]);
    }

    /// <summary>
    /// 套餐的白名单（权限码，排序）
    /// </summary>
    /// <param name="editionId">套餐主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>权限码；白名单为空即空列表</returns>
    public async Task<IReadOnlyList<string>> PermissionsOfAsync(Guid editionId, CancellationToken cancellationToken)
    {
        var rows = await permissions.ListAsync(EntityQuery.All<SysEditionGrant>().Where(new Specification<SysEditionGrant>(p => p.EditionId == editionId)), cancellationToken).ConfigureAwait(false);
        return rows.Select(static p => p.PermissionCode).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 校验白名单
    /// </summary>
    /// <remarks>
    /// 去重后每个码都须是租户能生效的权限；第一个不合格的码返回 <c>TENANCY_VALIDATION_002</c>
    /// </remarks>
    /// <param name="codes">要放进白名单的权限码</param>
    /// <returns>去空白、去重并排好序的权限码；有不合格的码即失败</returns>
    public Result<IReadOnlyList<string>> Normalize(IReadOnlyList<string> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var allowed = TenantEffective.Select(static p => p.Code).ToHashSet(StringComparer.Ordinal);
        var distinct = codes.Select(static c => c.Trim()).Distinct(StringComparer.Ordinal).ToList();
        // 没登记过的码、只在平台一侧生效的码都不收
        foreach (var code in distinct)
        {
            if (!allowed.Contains(code))
            {
                return Result.Failure<IReadOnlyList<string>>(Error.Validation(TenancyErrors.EditionPermissionInvalid, TenancyMessages.EditionPermissionInvalid, MessageArguments.Of(("code", code))));
            }
        }

        return Result.Success<IReadOnlyList<string>>(distinct.Order(StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// 把白名单整体替换为 <paramref name="codes"/>（已校验）：多的删、少的补，没变的行不动
    /// </summary>
    /// <param name="editionId">套餐主键</param>
    /// <param name="codes">新的白名单，空集合即清空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一行写入失败就返回那个失败</returns>
    public async Task<Result> ReplacePermissionsAsync(Guid editionId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var current = await permissions.ListAsync(EntityQuery.All<SysEditionGrant>().Where(new Specification<SysEditionGrant>(p => p.EditionId == editionId)), cancellationToken).ConfigureAwait(false);
        var wanted = codes.ToHashSet(StringComparer.Ordinal);
        // 新白名单里没有的先删
        var removing = current.Where(p => !wanted.Contains(p.PermissionCode)).ToList();
        if (removing.Count > 0)
        {
            foreach (var removed in await permissions.RemoveRangeAsync(removing, cancellationToken).ConfigureAwait(false))
            {
                if (removed.IsFailure)
                {
                    return removed;
                }
            }
        }

        // 再补上原来没有的
        var present = current.Select(static p => p.PermissionCode).ToHashSet(StringComparer.Ordinal);
        var adding = codes.Where(c => !present.Contains(c)).Select(c => new SysEditionGrant { Id = ids.NewId(), EditionId = editionId, PermissionCode = c }).ToList();
        if (adding.Count > 0)
        {
            foreach (var added in await permissions.AddRangeAsync(adding, cancellationToken).ConfigureAwait(false))
            {
                if (added.IsFailure)
                {
                    return added;
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 清掉 <paramref name="keepId"/> 之外的缺省标记（缺省套餐至多一个）
    /// </summary>
    /// <param name="keepId">保留缺省标记的套餐</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一行写入失败就返回那个失败</returns>
    public async Task<Result> ClearOtherDefaultsAsync(Guid keepId, CancellationToken cancellationToken)
    {
        var others = await editions.ListAsync(EntityQuery.All<SysEdition>().Where(new Specification<SysEdition>(e => e.IsDefault && e.Id != keepId)), cancellationToken).ConfigureAwait(false);
        // 没有别的缺省套餐，不用写库
        if (others.Count == 0)
        {
            return Result.Success();
        }

        foreach (var other in others)
        {
            other.IsDefault = false;
        }

        foreach (var updated in await editions.UpdateRangeAsync(others, cancellationToken).ConfigureAwait(false))
        {
            if (updated.IsFailure)
            {
                return updated;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 绑定该套餐的租户 ID（目录键）
    /// </summary>
    /// <param name="editionId">套餐主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>租户 ID；没有租户在用即空列表</returns>
    public async Task<IReadOnlyList<string>> TenantsUsingAsync(Guid editionId, CancellationToken cancellationToken)
    {
        var rows = await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => t.EditionId == editionId)), cancellationToken).ConfigureAwait(false);
        return rows.Select(static t => t.TenantId).ToList();
    }

    /// <summary>
    /// 各套餐的白名单条数与绑定租户数（列表用）
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按套餐主键索引的两份计数；一条都没有的套餐不在里面</returns>
    public async Task<(IReadOnlyDictionary<Guid, int> Permissions, IReadOnlyDictionary<Guid, int> Tenants)> CountsAsync(CancellationToken cancellationToken)
    {
        var allPermissions = await permissions.ListAsync(EntityQuery.All<SysEditionGrant>(), cancellationToken).ConfigureAwait(false);
        var bound = await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => t.EditionId.HasValue)), cancellationToken).ConfigureAwait(false);
        return (
            allPermissions.GroupBy(static p => p.EditionId).ToDictionary(static g => g.Key, static g => g.Count()),
            bound.GroupBy(static t => t.EditionId!.Value).ToDictionary(static g => g.Key, static g => g.Count()));
    }
}
