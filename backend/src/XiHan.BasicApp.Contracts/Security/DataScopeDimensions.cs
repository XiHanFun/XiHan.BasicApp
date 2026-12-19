// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// 内置的数据范围维度
/// </summary>
/// <remarks>
/// 取值来自角色与用户的数据范围（本人、本部门、自定义部门等），不能单独赋值
/// </remarks>
public static class DataScopeDimensionCodes
{
    /// <summary>
    /// 可见的用户
    /// </summary>
    public const string User = "user";

    /// <summary>
    /// 可见的部门
    /// </summary>
    public const string Department = "department";

    /// <summary>
    /// 是否内置维度
    /// </summary>
    /// <param name="code">维度编码</param>
    /// <returns>是可见用户或可见部门维度为 <see langword="true"/></returns>
    public static bool IsBuiltIn(string code) => code is User or Department;
}

/// <summary>
/// 一个业务维度的数据范围
/// </summary>
/// <remarks>
/// 业务包在 Feature 里用 <see cref="DataScopeDimensionServiceCollectionExtensions.AddDataScopeDimension{TDimension}"/> 登记（作用域服务）
/// 管理员在角色与用户的数据范围里给维度挑取值，选项由 <see cref="SearchAsync"/> 给出；<see cref="RestrictAsync"/> 还能按当前主体直接给出范围（如外部主体只看自己），与管理员挑的取交集
/// </remarks>
public interface IDataScopeDimension
{
    /// <summary>
    /// 维度编码
    /// </summary>
    /// <remarks>
    /// 小写字母开头，由小写字母、数字、点与连字符组成，最长 64；不能是内置维度
    /// </remarks>
    string Code { get; }

    /// <summary>
    /// 维度名称的消息键
    /// </summary>
    string LabelKey { get; }

    /// <summary>
    /// 给选择器的取值
    /// </summary>
    /// <remarks>
    /// 按关键字搜索，或按 <see cref="DataScopeDimensionQuery.Keys"/> 回显已选的键；只返回当前调用一侧看得到的取值
    /// </remarks>
    /// <param name="query">关键字、已选的键与条数上限</param>
    /// <param name="context">当前调用</param>
    /// <returns>符合条件的取值</returns>
    ValueTask<Result<IReadOnlyList<DataScopeDimensionOption>>> SearchAsync(DataScopeDimensionQuery query, InvocationContext context);

    /// <summary>
    /// 按当前主体直接给出的范围
    /// </summary>
    /// <remarks>
    /// 空值即由管理员挑的取值决定；有值时与管理员挑的取交集（没挑过即取它）
    /// </remarks>
    /// <param name="context">当前调用</param>
    /// <returns>允许的键；空值即不按主体限制</returns>
    ValueTask<Maybe<IReadOnlySet<string>>> RestrictAsync(InvocationContext context) => ValueTask.FromResult(Maybe.None<IReadOnlySet<string>>());
}

/// <summary>
/// 维度取值的查询
/// </summary>
/// <param name="Keyword">关键字</param>
/// <param name="Keys">要回显的键；给了即只按它查</param>
/// <param name="Limit">条数上限</param>
public sealed record DataScopeDimensionQuery(string? Keyword, IReadOnlyList<string>? Keys, int Limit);

/// <summary>
/// 维度的一个取值
/// </summary>
/// <param name="Key">键（实体上被过滤那一列的值）</param>
/// <param name="Label">显示名</param>
public sealed record DataScopeDimensionOption(string Key, string Label);

/// <summary>
/// 登记数据范围维度
/// </summary>
public static partial class DataScopeDimensionServiceCollectionExtensions
{
    /// <summary>
    /// 维度编码的上限
    /// </summary>
    public const int MaxCodeLength = 64;

    /// <summary>
    /// 维度键的上限
    /// </summary>
    public const int MaxKeyLength = 128;

    /// <summary>
    /// 登记一个业务维度
    /// </summary>
    /// <remarks>
    /// 同一个实现只登记一次；编码是否合法、是否重复在列出维度时核对
    /// </remarks>
    /// <typeparam name="TDimension">维度实现</typeparam>
    /// <param name="services">服务集合</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddDataScopeDimension<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TDimension>(this IServiceCollection services)
        where TDimension : class, IDataScopeDimension
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IDataScopeDimension, TDimension>());
        return services;
    }

    /// <summary>
    /// 维度编码是否合法
    /// </summary>
    /// <param name="code">维度编码</param>
    /// <returns>合文法、不超长且不是内置维度为 <see langword="true"/></returns>
    public static bool IsValidCode(string? code) => code is { Length: > 0 and <= MaxCodeLength } && !DataScopeDimensionCodes.IsBuiltIn(code) && CodePattern().IsMatch(code);

    /// <summary>
    /// 维度编码的文法
    /// </summary>
    /// <remarks>
    /// 小写字母开头，点与连字符只能夹在字母、数字之间
    /// </remarks>
    /// <returns>编译期生成的正则</returns>
    [GeneratedRegex(@"^[a-z][a-z0-9]*([.-][a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
