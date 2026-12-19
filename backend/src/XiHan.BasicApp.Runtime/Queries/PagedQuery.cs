// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Entities;

namespace XiHan.BasicApp.Runtime.Queries;

/// <summary>
/// 列表的分页取数
/// </summary>
public static class PagedQuery
{
    /// <summary>
    /// 按已有的排序取一页，并列的行再按主键排
    /// </summary>
    /// <remarks>
    /// 排序列的值相同时数据库不保证先后，两次翻页的次序可能不同，行就会重复或漏掉；补上主键后次序唯一
    /// 主键倒序，并列的行里新建的在前；调用方不要自己再排主键，SQL Server 不接受同一列排两次
    /// </remarks>
    /// <typeparam name="TEntity">实体类型</typeparam>
    /// <param name="query">已加好条件与排序的查询</param>
    /// <param name="page">页码与页大小</param>
    /// <param name="total">写入满足条件的总行数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这一页的行</returns>
    public static Task<List<TEntity>> ToStablePageAsync<TEntity>(this ISugarQueryable<TEntity> query, PageInfo page, RefAsync<int> total, CancellationToken cancellationToken)
        where TEntity : class, IEntity<Guid>
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);
        return query.OrderBy(IdOrder<TEntity>.Key!, OrderByType.Desc).ToPageListAsync(page.Index, page.Size, total, cancellationToken);
    }
}
