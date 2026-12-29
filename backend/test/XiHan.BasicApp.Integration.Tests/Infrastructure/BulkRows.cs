// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.Framework.Domain.Entities;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 直接往库里写一大批行
/// </summary>
/// <remarks>
/// 一次查询至多取 <see cref="PerQuery"/> 行，多出的不报错、只是读不到；用例把表写到超过这个数，读库漏翻页的地方会露出来
/// </remarks>
public static class BulkRows
{
    /// <summary>
    /// 一次查询至多取的行数
    /// </summary>
    public const int PerQuery = EntityQuery.DefaultMaxTake;

    /// <summary>
    /// 造一批行
    /// </summary>
    /// <param name="count">行数</param>
    /// <param name="create">按序号造一行</param>
    public static List<TEntity> Create<TEntity>(int count, Func<int, TEntity> create) => [.. Enumerable.Range(0, count).Select(create)];

    /// <summary>
    /// 经仓储写入：<paramref name="tenantId"/> 为空即平台上下文
    /// </summary>
    public static async Task AddAsync<TEntity>(BasicAppTestServer server, string? tenantId, IReadOnlyList<TEntity> rows)
        where TEntity : class, IEntity<Guid>
        => await SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
        {
            (await ctx.Services.GetRequiredService<IRepository<TEntity, Guid>>().AddRangeAsync(rows, ctx.CancellationToken)).FirstFailure().ThrowIfFailure();
            return true;
        });

    /// <summary>
    /// 一张表里符合条件的行数，由数据库数
    /// </summary>
    public static async Task<long> CountAsync<TEntity>(BasicAppTestServer server, string? tenantId, EntityQuery<TEntity> query)
        where TEntity : class, IEntity<Guid>
        => await SettingsTestHost.InvokeAsync(server, tenantId, async ctx => await ctx.Services.GetRequiredService<IRepository<TEntity, Guid>>().CountAsync(query, ctx.CancellationToken));
}
