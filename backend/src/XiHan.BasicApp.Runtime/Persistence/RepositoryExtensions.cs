// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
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
    /// 一次查询至多取 <see cref="EntityQuery.DefaultMaxTake"/> 行，不写页长即取这个上限、多出的行读不到；
    /// 这里按主键排序逐页取到不足一页为止，给行数没有上限、少读一行结论就变的读取用（如数据范围的键集）
    /// </remarks>
    /// <typeparam name="TEntity">实体类型</typeparam>
    /// <param name="repository">仓储</param>
    /// <param name="filter">规约</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按主键排序的全部行</returns>
    public static async Task<IReadOnlyList<TEntity>> ListAllAsync<TEntity>(this IRepository<TEntity, Guid> repository, ISpecification<TEntity> filter, CancellationToken cancellationToken)
        where TEntity : class, IEntity<Guid>
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(filter);
        var all = new List<TEntity>();
        while (true)
        {
            // 从已取到的行数接着取下一页
            var page = await repository.ListAsync(EntityQuery.All<TEntity>().Where(filter).OrderBy(IdOrder<TEntity>.Key).Page(all.Count, EntityQuery.DefaultMaxTake), cancellationToken).ConfigureAwait(false);
            all.AddRange(page);
            // 不足一页就是最后一页
            if (page.Count < EntityQuery.DefaultMaxTake)
            {
                return all;
            }
        }
    }

    /// <summary>
    /// 按主键排序的键
    /// </summary>
    /// <remarks>
    /// 按实体的实际类型取 <c>Id</c> 属性建表达式，与各处手写的 <c>OrderBy(e =&gt; e.Id)</c> 同形
    /// </remarks>
    private static class IdOrder<TEntity>
    {
        public static readonly Expression<Func<TEntity, object?>> Key = Build();

        /// <summary>
        /// 建出取 <c>Id</c> 的表达式
        /// </summary>
        /// <returns>排序键</returns>
        private static Expression<Func<TEntity, object?>> Build()
        {
            var entity = Expression.Parameter(typeof(TEntity), "entity");
            return Expression.Lambda<Func<TEntity, object?>>(Expression.Convert(Expression.Property(entity, nameof(IEntity<Guid>.Id)), typeof(object)), entity);
        }
    }
}
