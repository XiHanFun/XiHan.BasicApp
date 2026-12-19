// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Identity.Seeds;

/// <summary>
/// 演示数据的时间回填
/// </summary>
/// <remarks>
/// 仓储新增时把创建时间写成此刻；演示数据要像用过一阵，新增之后在同一工作单元里逐行改回各自的时间
/// 只给演示种子用：业务写入一律以仓储写下的时间为准
/// </remarks>
public static class DemoTimeline
{
    /// <summary>
    /// 把刚写入的行的创建时间改回给定时间
    /// </summary>
    /// <typeparam name="T">实体类型</typeparam>
    /// <param name="unitOfWork">当前工作单元</param>
    /// <param name="rows">行 ID 与创建时间</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static async Task BackdateAsync<T>(SqlSugarUnitOfWork unitOfWork, IReadOnlyCollection<(Guid Id, DateTimeOffset CreatedAt)> rows, CancellationToken cancellationToken)
        where T : AppRecord, new()
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return;
        }

        // 不经仓储直接更新，要自己先开事务，改动才随工作单元提交或回滚
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var client = unitOfWork.ConnectionFor(typeof(T));
        // 各行的时间不同，逐行改，只动创建时间这一列
        foreach (var (id, createdAt) in rows)
        {
            await client.Updateable<T>().SetColumns(r => new T { CreatedAt = createdAt }).Where(r => r.Id == id).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 把刚写入的行的创建时间与最后修改时间改回给定时间
    /// </summary>
    /// <typeparam name="T">实体类型</typeparam>
    /// <param name="unitOfWork">当前工作单元</param>
    /// <param name="rows">行 ID、创建时间与最后修改时间（空即没改过）</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static async Task BackdateAuditedAsync<T>(SqlSugarUnitOfWork unitOfWork, IReadOnlyCollection<(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset? ModifiedAt)> rows, CancellationToken cancellationToken)
        where T : AppAuditedEntity, new()
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return;
        }

        // 不经仓储直接更新，要自己先开事务，改动才随工作单元提交或回滚
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var client = unitOfWork.ConnectionFor(typeof(T));
        // 各行的时间不同，逐行改，只动这两列
        foreach (var (id, createdAt, modifiedAt) in rows)
        {
            await client.Updateable<T>().SetColumns(r => new T { CreatedAt = createdAt, ModifiedAt = modifiedAt }).Where(r => r.Id == id).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
