// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using System.Reflection;
using SqlSugar;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.MultiTenancy;

/// <summary>
/// 查租户在共库里有没有业务数据
/// </summary>
/// <remarks>
/// 共库改独立库之前用：旧数据不会搬过去，有就不能改。逐个查落租户库的实体（<see cref="EntityTypeCatalog.TenantScoped"/>），已删除的行不算，
/// 日志、系统通知这类由各包按 <see cref="TenantDataRule"/> 登记不算。在平台一侧的调用里用，那时没有绑定租户的分片，取到的就是共库
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="entities">实体类型清单</param>
/// <param name="rules">哪些行不算业务数据</param>
public sealed class SharedTenantData(SqlSugarUnitOfWork unitOfWork, EntityTypeCatalog entities, IEnumerable<TenantDataRule> rules)
{
    /// <summary>
    /// 实体类型要到运行时才知道，按类型构造 <see cref="AnyAsync"/> 再调
    /// </summary>
    private static readonly MethodInfo _anyAsync = typeof(SharedTenantData).GetMethod(nameof(AnyAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// 找一张有这个租户业务数据的表
    /// </summary>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>第一张查到数据的表名；一行也没有为空值</returns>
    public async Task<Maybe<string>> FindAsync(string tenantId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        var registered = rules.ToList();
        foreach (var type in entities.TenantScoped)
        {
            // 登记了整类不算的（给的可以是基类）不用查
            if (registered.Any(r => r.Counted is null && r.EntityType.IsAssignableFrom(type)))
            {
                continue;
            }

            var client = unitOfWork.ConnectionFor(type);
            var counted = registered.Find(r => r.EntityType == type)?.Counted;
            // 查到一张就够拒绝了，后面的不用再查
            if (await ((Task<bool>)_anyAsync.MakeGenericMethod(type).Invoke(null, [client, tenantId, counted, cancellationToken])!).ConfigureAwait(false))
            {
                // 分表的表名带着「_{year}…」这样的占位，去掉它
                return Maybe.Some(client.EntityMaintenance.GetTableName(type).Split("_{", 2)[0]);
            }
        }

        return Maybe.None<string>();
    }

    /// <summary>
    /// 一种实体里有没有这个租户算业务数据的行
    /// </summary>
    /// <typeparam name="TEntity">实体类型</typeparam>
    /// <param name="client">连接</param>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="counted">算业务数据的条件；为空即未删除的都算</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>有即 <see langword="true"/></returns>
    private static Task<bool> AnyAsync<TEntity>(ISqlSugarClient client, string tenantId, Expression<Func<TEntity, bool>>? counted, CancellationToken cancellationToken)
        where TEntity : class, new()
    {
        var query = TenantScopedQuery.Visible<TEntity>(client, tenantId);
        if (counted is not null)
        {
            query = query.Where(counted);
        }

        // 分表的实体没有不带月份的那张表，要跨全部分表查
        if (typeof(TEntity).IsDefined(typeof(SplitTableAttribute), inherit: true))
        {
            query = query.SplitTable();
        }

        return query.AnyAsync(cancellationToken);
    }
}
