// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Settings.Infrastructure;

/// <summary>
/// 按编码读字典的项
/// </summary>
/// <param name="sets">字典项缓存</param>
/// <param name="scopes">作用域工厂（列字典时用只读工作单元查主库）</param>
public sealed class DictItemReader(DictOptionSets sets, IServiceScopeFactory scopes) : IDictItemReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DictItemValue>> PlatformItemsAsync(string code, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return await sets.ItemsOfAsync(TenantIds.Platform, code, cancellationToken).ConfigureAwait(false) ?? [];
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DictSummary>> DictsAsync(string side, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        return StoreScope.ReadPrimaryAsync<IReadOnlyList<DictSummary>>(scopes, async (services, ct) =>
        {
            // 平台主体两个条件是同一侧，租户读到自己的与平台的
            var dicts = await services.GetRequiredService<IRepository<SysDict, Guid>>()
                .ListAsync(EntityQuery.All<SysDict>().Where(new Specification<SysDict>(d => (d.OwnerTenantId == side || d.OwnerTenantId == TenantIds.Platform) && d.Status == SettingStatus.Active)), ct)
                .ConfigureAwait(false);
            return dicts.OrderBy(static d => d.Order).ThenBy(static d => d.Code, StringComparer.Ordinal).Select(static d => new DictSummary(d.Code, d.Name)).ToList();
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<DictContent?> FindAsync(string side, string code, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        // 先看本侧，没有这个编码再看平台的；平台主体只有平台这一侧
        return (TenantIds.IsPlatform(side) ? null : await sets.ContentOfAsync(side, code, cancellationToken).ConfigureAwait(false))
            ?? await sets.ContentOfAsync(TenantIds.Platform, code, cancellationToken).ConfigureAwait(false);
    }
}
