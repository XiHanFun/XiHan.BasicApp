// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Runtime.Persistence;

/// <summary>
/// 仓储的整批读取
/// </summary>
public static class RepositoryExtensions
{
    /// <summary>
    /// 逐页读完符合规约的全部行
    /// </summary>
    /// <remarks>
    /// 不含已删除的；要连已删除的一起读，用收 <see cref="EntityQuery{T}"/> 的重载
    /// </remarks>
    /// <typeparam name="TEntity">实体类型</typeparam>
    /// <param name="repository">仓储</param>
    /// <param name="filter">规约</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按主键排序的全部行</returns>
    public static Task<IReadOnlyList<TEntity>> ListAllAsync<TEntity>(this IRepository<TEntity, Guid> repository, ISpecification<TEntity> filter, CancellationToken cancellationToken)
        where TEntity : class, IEntity<Guid>
    {
        ArgumentNullException.ThrowIfNull(filter);
        return repository.ListAllAsync(EntityQuery.All<TEntity>().Where(filter), cancellationToken);
    }

    /// <summary>
    /// 逐页读完一个查询的全部行
    /// </summary>
    /// <remarks>
    /// 一次查询至多取 <see cref="EntityQuery.DefaultMaxTake"/> 行，不写页长即取这个上限、多出的行读不到；
    /// 这里逐页取到不足一页为止，给行数没有上限、少读一行结论就变的读取用（如数据范围的键集、种子比对已有的行）
    /// </remarks>
    /// <typeparam name="TEntity">实体类型</typeparam>
    /// <param name="repository">仓储</param>
    /// <param name="query">过滤、排序与是否含已删除的；分页由这里接管，查询自己写的不算</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>全部行，先按查询自己的排序，再按主键</returns>
    public static async Task<IReadOnlyList<TEntity>> ListAllAsync<TEntity>(this IRepository<TEntity, Guid> repository, EntityQuery<TEntity> query, CancellationToken cancellationToken)
        where TEntity : class, IEntity<Guid>
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(query);
        // 末尾总按主键排：前面的排序有并列时，翻页才不会漏行或重复
        var ordered = query.OrderBy(IdOrder<TEntity>.Key);
        var all = new List<TEntity>();
        while (true)
        {
            // 从已取到的行数接着取下一页
            var page = await repository.ListAsync(ordered.Page(all.Count, EntityQuery.DefaultMaxTake), cancellationToken).ConfigureAwait(false);
            all.AddRange(page);
            // 不足一页就是最后一页
            if (page.Count < EntityQuery.DefaultMaxTake)
            {
                return all;
            }
        }
    }
}
