// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.BasicApp.Settings.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Operations.Configs;

/// <summary>
/// 批量删除参数
/// </summary>
/// <remarks>
/// <c>DELETE /api/configs?ids=...</c>。逐项：看不见的 <c>SETTINGS_NOTFOUND_001</c>，另一侧的 <c>SETTINGS_DENIED_001</c>，内建的 <c>SETTINGS_CONFLICT_006</c>
/// </remarks>
/// <param name="configs">参数仓储</param>
/// <param name="entries">参数缓存</param>
[Operation(Id, Expose = Expose.Http, Permission = SettingsPermissions.ConfigsDelete)]
public sealed class DeleteConfigs(IRepository<SysConfig, Guid> configs, ConfigEntries entries) : IOperation<ConfigIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "configs.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(ConfigIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var found = (await configs.FindManyAsync(request.Ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static c => c.Id);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐项判断：不能删的记进失败、接着看下一项；写库失败才中断整批
        foreach (var id in request.Ids.Distinct())
        {
            if (!found.TryGetValue(id, out var config) || !SettingsScope.IsVisible(config, owner))
            {
                failed.Add(new BatchFailure(id, SettingsErrors.ConfigNotFound, SettingsMessages.ConfigNotFound.L(("id", id))));
                continue;
            }

            if (!SettingsScope.IsOwnedBy(config, owner))
            {
                failed.Add(new BatchFailure(id, SettingsErrors.OtherSide, SettingsMessages.OtherSide.L(("name", config.Key))));
                continue;
            }

            // 内建参数由种子维护，删了下次播种又会建回来
            if (config.IsBuiltIn)
            {
                failed.Add(new BatchFailure(id, SettingsErrors.BuiltInProtected, SettingsMessages.BuiltInProtected.L(("name", config.Key))));
                continue;
            }

            var removed = await configs.RemoveAsync(config, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            await entries.InvalidateAsync(config.OwnerTenantId, config.Key, context.CancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
