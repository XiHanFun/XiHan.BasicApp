// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using XiHan.Framework.Domain.Entities;

namespace XiHan.BasicApp.Runtime.Persistence;

/// <summary>
/// 按主键排序的键
/// </summary>
/// <remarks>
/// 按实体的实际类型取 <c>Id</c> 属性建表达式，与各处手写的 <c>OrderBy(e =&gt; e.Id)</c> 同形
/// </remarks>
/// <typeparam name="TEntity">实体类型</typeparam>
internal static class IdOrder<TEntity>
    where TEntity : class, IEntity<Guid>
{
    /// <summary>
    /// 取 <c>Id</c> 的表达式
    /// </summary>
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
