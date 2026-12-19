// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Auditing.Abstractions.Pipeline;
using XiHan.Framework.Persistence.Abstractions.Filters;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Queries;

/// <summary>
/// 数据范围的实体过滤器
/// </summary>
/// <remarks>
/// 业务包用 <see cref="AddDataScopedEntity{TEntity, TKey}"/> 把实体的一列登记到一个维度：仓储读、改、删与 <see cref="TenantScopedQuery.ForAsync{TEntity}(InvocationContext)"/> 都只看键在当前主体范围内的行，范围外的行按不存在处理
/// 一个实体登记多列时各列都要满足；用户与部门两个内置维度也能这样登记（同一实体两个都登记是「且」，要「或」用 <see cref="DataScopeQuery.ApplyDataScope{TEntity}"/>）
/// 后台调用（没有当前调用）不受限；要在调用里看范围外的行用 <see cref="Suspend"/>，原因记进这次调用的审计细节
/// 键多到上千也照常：条件是集合的 <c>Contains</c>，SqlSugar 把值内联成转义的字面量、不占参数（SQL Server 至多 2100 个参数），在 Oracle 上把超过 999 项的 IN 列表分段以 OR 相连（Oracle 至多 1000 项）
/// </remarks>
public static class DataScopeFilter
{
    /// <summary>
    /// 过滤器名
    /// </summary>
    public const string Name = "basicapp.data-scope";

    /// <summary>
    /// 审计细节里记绕过原因的键
    /// </summary>
    public const string BypassDetailKey = "basicapp.data-scope.bypass";

    /// <summary>
    /// 把实体的一列登记到数据范围维度
    /// </summary>
    /// <remarks>
    /// 键类型支持字符串、<see cref="Guid"/>、<see cref="long"/>、<see cref="int"/> 及其可空形式；维度给的键转不成列的类型即视为不匹配
    /// </remarks>
    /// <typeparam name="TEntity">实体类型</typeparam>
    /// <typeparam name="TKey">列的类型</typeparam>
    /// <param name="services">服务集合</param>
    /// <param name="dimension">维度编码（业务维度或内置维度）</param>
    /// <param name="column">被过滤的列</param>
    /// <returns>同一服务集合</returns>
    public static IServiceCollection AddDataScopedEntity<TEntity, TKey>(this IServiceCollection services, string dimension, Expression<Func<TEntity, TKey>> column)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(dimension);
        ArgumentNullException.ThrowIfNull(column);
        // 只能登记到内置维度（用户、部门）或编码合乎格式的业务维度
        if (!DataScopeDimensionCodes.IsBuiltIn(dimension) && !DataScopeDimensionServiceCollectionExtensions.IsValidCode(dimension))
        {
            throw new ArgumentException($"Data scope dimension '{dimension}' is not a valid code.", nameof(dimension));
        }

        // 先取一次转换器：列的类型不支持时在装配期就抛出，不等到第一次查询
        _ = KeyParser<TKey>.Parse;
        services.AddSingleton(new DataScopedColumn<TEntity>(dimension, keys => Predicate(column, keys)));
        services.AddEntityFilter<TEntity, DataScopeEntityFilter<TEntity>>();
        services.AddEntityFilterBypassObserver<DataScopeBypassAudit>();
        return services;
    }

    /// <summary>
    /// 在这次调用里暂停数据范围
    /// </summary>
    /// <remarks>
    /// 释放返回值即恢复；原因写进日志与这次调用的审计细节。应用没有登记过滤器时什么也不做
    /// </remarks>
    /// <param name="context">当前调用</param>
    /// <param name="reason">绕过的原因</param>
    public static IDisposable Suspend(InvocationContext context, string reason)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return context.Services.GetService<EntityFilters>()?.Suspend(Name, reason) ?? NoSuspension.Instance;
    }

    /// <summary>
    /// 列的键落在集合里
    /// </summary>
    /// <param name="column">被过滤的列</param>
    /// <param name="keys">允许的键</param>
    /// <returns>一个键都转不成列的类型时为 <see langword="null"/></returns>
    private static Expression<Func<TEntity, bool>>? Predicate<TEntity, TKey>(Expression<Func<TEntity, TKey>> column, IReadOnlySet<string> keys)
    {
        var values = new List<TKey>(keys.Count);
        // 转不成列类型的键不可能匹配到行，丢掉
        foreach (var key in keys)
        {
            var (parsed, value) = KeyParser<TKey>.Parse(key);
            if (parsed)
            {
                values.Add(value);
            }
        }

        if (values.Count == 0)
        {
            return null;
        }

        // 先按单个值写出「集合里有它」，再把这个值换成实体的列
        Expression<Func<TKey, bool>> contains = value => values.Contains(value);
        var body = new ParameterReplacer(contains.Parameters[0], column.Body).Visit(contains.Body);
        return Expression.Lambda<Func<TEntity, bool>>(body, column.Parameters[0]);
    }

    /// <summary>
    /// 把维度的键转成列的类型
    /// </summary>
    private static class KeyParser<TKey>
    {
        /// <summary>
        /// 转换器，每种列类型只建一次
        /// </summary>
        public static readonly Func<string, (bool HasValue, TKey Value)> Parse = Create();

        /// <summary>
        /// 按列的类型建转换器
        /// </summary>
        /// <returns>转换器，键转不成时 <c>HasValue</c> 为假</returns>
        private static Func<string, (bool HasValue, TKey Value)> Create()
        {
            // 可空列按它的基础类型转
            var type = Nullable.GetUnderlyingType(typeof(TKey)) ?? typeof(TKey);
            if (type == typeof(string))
            {
                return static key => (true, (TKey)(object)key);
            }

            if (type == typeof(Guid))
            {
                return static key => Guid.TryParse(key, out var value) ? (true, (TKey)(object)value) : (false, default!);
            }

            if (type == typeof(long))
            {
                return static key => long.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? (true, (TKey)(object)value) : (false, default!);
            }

            if (type == typeof(int))
            {
                return static key => int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? (true, (TKey)(object)value) : (false, default!);
            }

            throw new NotSupportedException($"Data scope column type '{typeof(TKey)}' is not supported; use string, Guid, long or int.");
        }
    }

    /// <summary>
    /// 把表达式里的参数换成另一个表达式
    /// </summary>
    /// <param name="from">要换掉的参数</param>
    /// <param name="to">换成的表达式</param>
    private sealed class ParameterReplacer(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        /// <inheritdoc />
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    /// <summary>
    /// 没有过滤器可暂停时的空作用域
    /// </summary>
    private sealed class NoSuspension : IDisposable
    {
        /// <summary>
        /// 共用的实例
        /// </summary>
        public static readonly NoSuspension Instance = new();

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}

/// <summary>
/// 实体登记到维度的一列
/// </summary>
/// <typeparam name="TEntity">实体类型</typeparam>
/// <param name="Dimension">维度编码</param>
/// <param name="Predicate">按允许的键生成条件；一个键都转不成列的类型时为 <see langword="null"/></param>
public sealed record DataScopedColumn<TEntity>(string Dimension, Func<IReadOnlySet<string>, Expression<Func<TEntity, bool>>?> Predicate)
    where TEntity : class;

/// <summary>
/// 按当前主体的数据范围过滤实体
/// </summary>
/// <typeparam name="TEntity">实体类型</typeparam>
/// <param name="columns">实体登记的列</param>
public sealed class DataScopeEntityFilter<TEntity>(IEnumerable<DataScopedColumn<TEntity>> columns) : IEntityFilter<TEntity>
    where TEntity : class
{
    /// <inheritdoc />
    public string Name => DataScopeFilter.Name;

    /// <inheritdoc />
    public async ValueTask<Result<EntityFilterCriteria<TEntity>>> ResolveAsync(EntityFilterContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 后台调用没有当前主体，不受限
        if (!context.Invocation.TryGetValue(out var invocation))
        {
            return EntityFilterCriteria.Unrestricted<TEntity>();
        }

        // 取当前主体的判定，各列的条件以「且」相连
        var decision = await DataScopeQuery.ResolveAsync(invocation).ConfigureAwait(false);
        Expression<Func<TEntity, bool>>? combined = null;
        foreach (var column in columns)
        {
            // 这个维度不受限，不加条件
            if (!decision.KeysOf(column.Dimension).TryGetValue(out var keys))
            {
                continue;
            }

            // 受限却没有能匹配的键：这个实体一行都看不到
            if (keys.Count == 0 || column.Predicate(keys) is not { } predicate)
            {
                return EntityFilterCriteria.Nothing<TEntity>();
            }

            combined = combined is null ? predicate : And(combined, predicate);
        }

        return combined is null ? EntityFilterCriteria.Unrestricted<TEntity>() : EntityFilterCriteria.Where(combined);
    }

    /// <summary>
    /// 把两个条件以「且」相连
    /// </summary>
    /// <param name="left">左边的条件</param>
    /// <param name="right">右边的条件</param>
    /// <returns>合成的条件</returns>
    private static Expression<Func<TEntity, bool>> And(Expression<Func<TEntity, bool>> left, Expression<Func<TEntity, bool>> right)
    {
        // 两个条件各有自己的参数，先把右边的换成左边那个
        var parameter = left.Parameters[0];
        var rewritten = new Rebind(right.Parameters[0], parameter).Visit(right.Body);
        return Expression.Lambda<Func<TEntity, bool>>(Expression.AndAlso(left.Body, rewritten), parameter);
    }

    /// <summary>
    /// 把表达式里的参数换成另一个参数
    /// </summary>
    /// <param name="from">要换掉的参数</param>
    /// <param name="to">换成的参数</param>
    private sealed class Rebind(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        /// <inheritdoc />
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}

/// <summary>
/// 把数据范围的绕过原因记进调用的审计细节
/// </summary>
public sealed class DataScopeBypassAudit : IEntityFilterBypassObserver
{
    /// <inheritdoc />
    public void OnSuspended(EntityFilterBypass bypass)
    {
        ArgumentNullException.ThrowIfNull(bypass);
        // 只记数据范围的绕过；不在调用里就没有审计可记
        if (bypass.Filter == DataScopeFilter.Name && bypass.Invocation.TryGetValue(out var invocation))
        {
            invocation.AddAuditDetail(DataScopeFilter.BypassDetailKey, bypass.Reason);
        }
    }
}
