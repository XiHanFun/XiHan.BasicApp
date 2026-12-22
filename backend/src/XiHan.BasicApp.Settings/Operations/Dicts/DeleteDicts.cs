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

namespace XiHan.BasicApp.Settings.Operations.Dicts;

/// <summary>
/// 批量删除字典
/// </summary>
/// <remarks>
/// <c>DELETE /api/dicts?ids=...</c>。逐项：看不见的 <c>SETTINGS_NOTFOUND_002</c>，另一侧的 <c>SETTINGS_DENIED_001</c>，
/// 内建的 <c>SETTINGS_CONFLICT_006</c>，还有字典项的 <c>SETTINGS_CONFLICT_004</c>（先删项，不级联）
/// </remarks>
/// <param name="dicts">字典仓储</param>
/// <param name="items">字典项仓储</param>
/// <param name="sets">字典选项缓存</param>
[Operation(Id, Expose = Expose.Http, Permission = SettingsPermissions.DictsDelete)]
public sealed class DeleteDicts(IRepository<SysDict, Guid> dicts, IRepository<SysDictItem, Guid> items, DictOptionSets sets) : IOperation<DictIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "dicts.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(DictIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var found = (await dicts.FindManyAsync(request.Ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static d => d.Id);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐项判断：不能删的记进失败、接着看下一项；写库失败才中断整批
        foreach (var id in request.Ids.Distinct())
        {
            if (!found.TryGetValue(id, out var dict) || !SettingsScope.IsVisible(dict, owner))
            {
                failed.Add(new BatchFailure(id, SettingsErrors.DictNotFound, SettingsMessages.DictNotFound.L(("id", id))));
                continue;
            }

            if (!SettingsScope.IsOwnedBy(dict, owner))
            {
                failed.Add(new BatchFailure(id, SettingsErrors.OtherSide, SettingsMessages.OtherSide.L(("name", dict.Name))));
                continue;
            }

            // 内建字典由种子维护，删了下次播种又会建回来
            if (dict.IsBuiltIn)
            {
                failed.Add(new BatchFailure(id, SettingsErrors.BuiltInProtected, SettingsMessages.BuiltInProtected.L(("name", dict.Name))));
                continue;
            }

            // 不级联删除：还有字典项的要先把项删完
            var dictId = dict.Id;
            if (await items.CountAsync(EntityQuery.All<SysDictItem>().Where(new Specification<SysDictItem>(i => i.DictId == dictId)), context.CancellationToken).ConfigureAwait(false) > 0)
            {
                failed.Add(new BatchFailure(id, SettingsErrors.DictHasItems, SettingsMessages.DictHasItems.L(("name", dict.Name))));
                continue;
            }

            var removed = await dicts.RemoveAsync(dict, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            await sets.InvalidateAsync(dict.OwnerTenantId, dict.Code, context.CancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
