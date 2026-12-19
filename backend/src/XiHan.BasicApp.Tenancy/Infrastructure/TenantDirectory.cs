// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Infrastructure;

/// <summary>
/// <see cref="ITenantDirectory"/> 的实现（作用域，用调用方的工作单元）
/// </summary>
/// <param name="tenants">租户仓储</param>
/// <param name="editions">套餐仓储</param>
/// <param name="admins">租户管理员</param>
public sealed class TenantDirectory(IRepository<SysTenant, Guid> tenants, IRepository<SysEdition, Guid> editions, TenantAdmins admins) : ITenantDirectory
{
    /// <inheritdoc />
    public async Task<TenantSelectionResult> SelectAsync(InvocationContext context, TenantSelection selection, IReadOnlyCollection<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(ids);
        var cancellationToken = context.CancellationToken;
        var wanted = ids.Distinct().ToList();
        List<Guid> unknown = [];
        IReadOnlyList<SysTenant> rows;
        switch (selection)
        {
            // 按套餐：选这些套餐下生效的租户；认不出的套餐 ID 另外报出来
            case TenantSelection.Editions:
                var known = await editions.ListAsync(EntityQuery.All<SysEdition>().Where(new Specification<SysEdition>(e => wanted.Contains(e.Id))), cancellationToken).ConfigureAwait(false);
                unknown = [.. wanted.Except(known.Select(static e => e.Id))];
                rows = await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => t.Status == TenantStatus.Active && t.EditionId.HasValue && wanted.Contains(t.EditionId.Value))), cancellationToken).ConfigureAwait(false);
                break;
            // 指定租户：停用、到期的也照选，能不能进由调用方进入时再看
            case TenantSelection.Tenants:
                rows = await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => wanted.Contains(t.Id))), cancellationToken).ConfigureAwait(false);
                unknown = [.. wanted.Except(rows.Select(static t => t.Id))];
                break;
            // 全部生效的租户，不看 ids
            default:
                rows = await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => t.Status == TenantStatus.Active)), cancellationToken).ConfigureAwait(false);
                break;
        }

        var entries = rows.OrderBy(static t => t.TenantId, StringComparer.Ordinal).Select(static t => new TenantEntry(t.Id, t.TenantId, t.Name, t.EditionId)).ToList();
        return new TenantSelectionResult(entries, unknown);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> AdminsAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 平台一侧的调用没有「本租户」，没有管理员可取
        if (context.GetSecurity().Tenant?.Id is not { } tenantId)
        {
            return [];
        }

        // 所有者加上内建管理员角色的成员，与到期提醒用同一个定义
        var rows = await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => t.TenantId == tenantId)), context.CancellationToken).ConfigureAwait(false);
        return await admins.ResolveAsync(context, rows.Count > 0 ? rows[0].AdminUserId : null, [TenantAdmins.AdminRoleCode]).ConfigureAwait(false);
    }
}
