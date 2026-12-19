// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Queries;

/// <summary>
/// 数据范围：取当前主体的判定并套到 SqlSugar 查询上
/// </summary>
/// <remarks>
/// 方案 5.6：判定按「归属人列」或「部门列」套到查询上
/// 平台侧与没有装 Access 的宿主一律不受限；受限时生成 <c>owner IN (...) [OR department IN (...)]</c>
/// </remarks>
public static class DataScopeQuery
{
    /// <summary>
    /// 当前主体的判定：有 <see cref="IDataScopeResolver"/> 就问它，没有即不受限
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>数据范围判定</returns>
    public static ValueTask<DataScopeDecision> ResolveAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var resolver = context.Services.GetService<IDataScopeResolver>();
        return resolver is null ? ValueTask.FromResult(DataScopeDecision.Everything) : resolver.ResolveAsync(context);
    }

    /// <summary>
    /// 把数据范围判定套到查询上
    /// </summary>
    /// <param name="query">查询</param>
    /// <param name="decision">数据范围判定</param>
    /// <param name="owner">行的归属人列</param>
    /// <param name="department">行的部门列（可选），命中可见部门的行也放行</param>
    /// <returns>套好范围的查询；不受限即原查询</returns>
    public static ISugarQueryable<TEntity> ApplyDataScope<TEntity>(this ISugarQueryable<TEntity> query, DataScopeDecision decision, Expression<Func<TEntity, Guid>> owner, Expression<Func<TEntity, Guid>>? department = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(owner);
        if (decision.Unrestricted)
        {
            return query;
        }

        // 归属人列与部门列各有自己的参数，都换成同一个才能拼进一个条件
        var entity = Expression.Parameter(typeof(TEntity), "entity");
        Expression body = In(decision.UserIds.ToList(), new ParameterReplacer(owner.Parameters[0], entity).Visit(owner.Body));
        // 部门命中的行也放行，与归属人之间是「或」
        if (department is not null && decision.DepartmentIds.Count > 0)
        {
            body = Expression.OrElse(body, In(decision.DepartmentIds.ToList(), new ParameterReplacer(department.Parameters[0], entity).Visit(department.Body)));
        }

        return query.Where(Expression.Lambda<Func<TEntity, bool>>(body, entity));
    }

    /// <summary>
    /// 按创建人把数据范围判定套到查询上
    /// </summary>
    /// <remarks>
    /// 给没有归属人主键列、只有审计列 <c>CreatedBy</c>（创建人的用户 ID，<c>D</c> 格式）的实体用，如文件与通知；
    /// 受限时生成 <c>created_by IN (...)</c>，没有创建人的行（系统写入）一并看不到
    /// </remarks>
    /// <param name="query">查询</param>
    /// <param name="decision">数据范围判定</param>
    /// <param name="creator">行的创建人列</param>
    /// <returns>套好范围的查询；不受限即原查询</returns>
    public static ISugarQueryable<TEntity> ApplyDataScopeByCreator<TEntity>(this ISugarQueryable<TEntity> query, DataScopeDecision decision, Expression<Func<TEntity, string?>> creator)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(creator);
        if (decision.Unrestricted)
        {
            return query;
        }

        // 创建人列存的是文本，用户 ID 转成同一格式再比
        var visible = decision.UserIds.Select(static id => id.ToString("D")).ToList();
        var contains = typeof(Enumerable).GetMethods().First(static m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2).MakeGenericMethod(typeof(string));
        return query.Where(Expression.Lambda<Func<TEntity, bool>>(Expression.Call(contains, Expression.Constant(visible), creator.Body), creator.Parameters[0]));
    }

    /// <summary>
    /// 建「集合里有这一列的值」的条件
    /// </summary>
    /// <param name="values">允许的主键</param>
    /// <param name="member">取列值的表达式</param>
    /// <returns>条件表达式</returns>
    private static MethodCallExpression In(List<Guid> values, Expression member)
    {
        var contains = typeof(Enumerable).GetMethods().First(static m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2).MakeGenericMethod(typeof(Guid));
        return Expression.Call(contains, Expression.Constant(values), member);
    }

    /// <summary>
    /// 把表达式里的参数换成另一个参数
    /// </summary>
    /// <param name="from">要换掉的参数</param>
    /// <param name="to">换成的参数</param>
    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        /// <inheritdoc />
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
