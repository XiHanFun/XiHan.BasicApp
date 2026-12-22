// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.BasicApp.Settings.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Operations.DictItems;

/// <summary>
/// 批量删除字典项
/// </summary>
/// <remarks>
/// <c>DELETE /api/dict-items?ids=...</c>。逐项：看不见的 <c>SETTINGS_NOTFOUND_003</c>，另一侧的 <c>SETTINGS_DENIED_001</c>，内建字典里登记的 <c>SETTINGS_CONFLICT_006</c>，还有下级的 <c>SETTINGS_CONFLICT_005</c>
/// 同一批里先删下级再删上级也按删除时的状态判（入参顺序即处理顺序）
/// </remarks>
/// <param name="items">字典项仓储</param>
/// <param name="service">字典域服务</param>
/// <param name="sets">字典选项缓存</param>
/// <param name="catalog">各包登记的内建字典</param>
[Operation(Id, Expose = Expose.Http, Permission = SettingsPermissions.DictItemsDelete)]
public sealed class DeleteDictItems(IRepository<SysDictItem, Guid> items, DictService service, DictOptionSets sets, DictCatalog catalog) : IOperation<DictItemIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "dict-items.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(DictItemIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var found = (await items.FindManyAsync(request.Ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static i => i.Id);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐项判断：不能删的记进失败、接着看下一项；写库失败才中断整批
        foreach (var id in request.Ids.Distinct())
        {
            if (!found.TryGetValue(id, out var item) || !SettingsScope.IsVisible(item, owner))
            {
                failed.Add(new BatchFailure(id, SettingsErrors.DictItemNotFound, SettingsMessages.DictItemNotFound.L(("id", id))));
                continue;
            }

            if (!SettingsScope.IsOwnedBy(item, owner))
            {
                failed.Add(new BatchFailure(id, SettingsErrors.OtherSide, SettingsMessages.OtherSide.L(("name", item.Name))));
                continue;
            }

            // 内建字典里登记的项由种子维护，删了下次播种又会建回来；运营往里加的项可以删
            var dictCode = await service.CodeOfAsync(item.DictId, context.CancellationToken).ConfigureAwait(false);
            if (dictCode is not null && catalog.IsBuiltInItem(dictCode, item))
            {
                failed.Add(new BatchFailure(id, SettingsErrors.BuiltInProtected, SettingsMessages.BuiltInProtected.L(("name", item.Name))));
                continue;
            }

            // 还有下级就不删，要先删下级
            var itemId = item.Id;
            if (await items.CountAsync(EntityQuery.All<SysDictItem>().Where(new Specification<SysDictItem>(i => i.ParentId == itemId)), context.CancellationToken).ConfigureAwait(false) > 0)
            {
                failed.Add(new BatchFailure(id, SettingsErrors.DictItemHasChildren, SettingsMessages.DictItemHasChildren.L(("name", item.Name))));
                continue;
            }

            var removed = await items.RemoveAsync(item, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            // 选项缓存按字典编码存，字典已经不在就没有缓存要清
            if (dictCode is not null)
            {
                await sets.InvalidateAsync(item.OwnerTenantId, dictCode, context.CancellationToken).ConfigureAwait(false);
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
