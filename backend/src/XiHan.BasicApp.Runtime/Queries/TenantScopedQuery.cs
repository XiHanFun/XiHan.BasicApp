// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Entities;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Filters;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Queries;

/// <summary>
/// 包内直接查库的起手：按实体落点取连接并补条件
/// </summary>
/// <remarks>
/// 包内 <c>Queries/</c> 直接用 <c>ISqlSugarClient</c> 的分页、投影、联表必须以此起手：按实体落点取连接，补软删除、租户与实体过滤器（数据范围等）的条件，与仓储看到的行一致
/// </remarks>
public static class TenantScopedQuery
{
    /// <summary>
    /// 按实体落点（默认连接或 <c>shard</c>）取连接并补条件
    /// </summary>
    /// <remarks>
    /// 实现 <c>ISoftDeletable</c> 的只看未删除行；实现 <c>IMultiTenant</c> 的只看当前租户的行，无租户的调用看不到任何行；
    /// 实体登记了过滤器（如数据范围维度）的再按它过滤，过滤器给不出条件时抛出 <see cref="EntityFilterException"/>
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>补好条件的查询</returns>
    public static ValueTask<ISugarQueryable<TEntity>> ForAsync<TEntity>(InvocationContext context)
        where TEntity : class, new()
    {
        ArgumentNullException.ThrowIfNull(context);
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        return ForAsync<TEntity>(unitOfWork.ConnectionFor(typeof(TEntity)), context);
    }

    /// <summary>
    /// 在指定连接上起手并补软删除、租户与实体过滤器的条件
    /// </summary>
    /// <param name="client">指定的连接</param>
    /// <param name="context">调用上下文</param>
    /// <returns>补好条件的查询</returns>
    public static async ValueTask<ISugarQueryable<TEntity>> ForAsync<TEntity>(ISqlSugarClient client, InvocationContext context)
        where TEntity : class, new()
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(context);
        // 先补软删除与租户条件，再补实体登记的过滤器（数据范围等）
        var query = Visible<TEntity>(client, context);
        if (context.Services.GetService<EntityFilters>() is { } filters
            && await filters.CriteriaAsync<TEntity>(context.CancellationToken).ConfigureAwait(false) is { } criteria)
        {
            query = query.Where(criteria.Criteria);
        }

        return query;
    }

    /// <summary>
    /// 补软删除与租户条件
    /// </summary>
    /// <param name="client">连接</param>
    /// <param name="context">调用上下文</param>
    /// <returns>补好软删除与租户条件的查询</returns>
    private static ISugarQueryable<TEntity> Visible<TEntity>(ISqlSugarClient client, InvocationContext context)
        where TEntity : class, new()
    {
        var query = client.Queryable<TEntity>();
        if (typeof(ISoftDeletable).IsAssignableFrom(typeof(TEntity)))
        {
            query = query.Where(Equals<TEntity, bool>(nameof(ISoftDeletable.IsDeleted), false));
        }

        // 租户库实体只看当前租户的行；没有租户上下文时条件恒假，一行都看不到
        if (typeof(IMultiTenant).IsAssignableFrom(typeof(TEntity)))
        {
            var tenantId = context.GetSecurity().Tenant?.Id;
            query = tenantId is null
                ? query.Where("1 = 0", (object?)null)
                : query.Where(Equals<TEntity, string>(nameof(IMultiTenant.TenantId), tenantId));
        }

        return query;
    }

    /// <summary>
    /// 读共享：平台的记录加当前租户的记录
    /// </summary>
    /// <remarks>
    /// 没有当前租户时只有平台的
    /// </remarks>
    /// <param name="query">查询</param>
    /// <param name="context">调用上下文</param>
    /// <returns>补好归属条件的查询</returns>
    public static ISugarQueryable<TEntity> OwnedByCurrentTenantOrPlatform<TEntity>(this ISugarQueryable<TEntity> query, InvocationContext context)
        where TEntity : class, IOwnedByTenant, new()
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        // 没有当前租户就是平台一侧，只看平台的记录
        var tenantId = context.GetSecurity().Tenant?.Id;
        return tenantId is null
            ? query.Where(Equals<TEntity, string>(nameof(IOwnedByTenant.OwnerTenantId), TenantIds.Platform))
            : query.Where(In<TEntity>(nameof(IOwnedByTenant.OwnerTenantId), [TenantIds.Platform, tenantId]));
    }

    /// <summary>
    /// 写不共享：只有当前租户自己的记录
    /// </summary>
    /// <remarks>
    /// 没有当前租户时只有平台的
    /// </remarks>
    /// <param name="query">查询</param>
    /// <param name="context">调用上下文</param>
    /// <returns>补好归属条件的查询</returns>
    public static ISugarQueryable<TEntity> OwnedByCurrentTenant<TEntity>(this ISugarQueryable<TEntity> query, InvocationContext context)
        where TEntity : class, IOwnedByTenant, new()
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        return query.Where(Equals<TEntity, string>(nameof(IOwnedByTenant.OwnerTenantId), owner));
    }

    /// <summary>
    /// 建「属性等于某个值」的条件
    /// </summary>
    /// <param name="property">属性名</param>
    /// <param name="value">值</param>
    /// <returns>条件表达式</returns>
    private static Expression<Func<TEntity, bool>> Equals<TEntity, TValue>(string property, TValue value)
    {
        var entity = Expression.Parameter(typeof(TEntity), "entity");
        return Expression.Lambda<Func<TEntity, bool>>(Expression.Equal(Expression.Property(entity, property), Expression.Constant(value, typeof(TValue))), entity);
    }

    /// <summary>
    /// 建「属性在一组值里」的条件
    /// </summary>
    /// <param name="property">属性名</param>
    /// <param name="values">一组值</param>
    /// <returns>条件表达式</returns>
    private static Expression<Func<TEntity, bool>> In<TEntity>(string property, string[] values)
    {
        var entity = Expression.Parameter(typeof(TEntity), "entity");
        var contains = typeof(Enumerable).GetMethods().First(static m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2).MakeGenericMethod(typeof(string));
        return Expression.Lambda<Func<TEntity, bool>>(Expression.Call(contains, Expression.Constant(values), Expression.Property(entity, property)), entity);
    }
}
