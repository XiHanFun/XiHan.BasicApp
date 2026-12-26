// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;

namespace XiHan.BasicApp.Runtime.MultiTenancy;

/// <summary>
/// 一种租户库实体里哪些行算业务数据
/// </summary>
/// <remarks>
/// 没有登记的实体，未删除的行都算。由 <see cref="SharedTenantData"/> 使用
/// </remarks>
/// <param name="EntityType">实体类型；整类都不算时可以给基类，子类一并不算</param>
/// <param name="Counted">算业务数据的条件；为空即整类都不算</param>
public sealed record TenantDataRule(Type EntityType, LambdaExpression? Counted);

/// <summary>
/// 登记租户库实体里哪些行算业务数据
/// </summary>
public static class TenantDataRuleServiceCollectionExtensions
{
    /// <summary>
    /// 整类实体都不算业务数据
    /// </summary>
    /// <remarks>
    /// 给日志、收件箱这类系统自己写的实体用：租户还没录入什么，它们就已经有行了
    /// </remarks>
    /// <typeparam name="TEntity">实体类型或基类</typeparam>
    /// <param name="services">服务集合</param>
    /// <returns>同一服务集合</returns>
    public static IServiceCollection IgnoreTenantData<TEntity>(this IServiceCollection services)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton(new TenantDataRule(typeof(TEntity), null));
    }

    /// <summary>
    /// 只有符合条件的行才算业务数据
    /// </summary>
    /// <typeparam name="TEntity">实体类型</typeparam>
    /// <param name="services">服务集合</param>
    /// <param name="counted">算业务数据的条件</param>
    /// <returns>同一服务集合</returns>
    public static IServiceCollection CountTenantData<TEntity>(this IServiceCollection services, Expression<Func<TEntity, bool>> counted)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(counted);
        return services.AddSingleton(new TenantDataRule(typeof(TEntity), counted));
    }
}
