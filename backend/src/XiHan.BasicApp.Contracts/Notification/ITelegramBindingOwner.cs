// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Notification;

/// <summary>
/// 一类能绑定 Telegram 群的主体
/// </summary>
/// <remarks>
/// 业务包在 Feature 里用 <see cref="TelegramBindingOwnerServiceCollectionExtensions.AddTelegramBindingOwner{TOwner}"/> 登记（作用域服务）
/// 管理员给主体生成绑定码时由 <see cref="SearchAsync"/> 给出可选的主体，生成时也用它按键核对；群绑定按所属侧存「类型 + 键」，命令处理器从绑定上下文拿到它们
/// 类型写错或重复登记，Notification 启动即失败
/// </remarks>
public interface ITelegramBindingOwner
{
    /// <summary>
    /// 主体类型
    /// </summary>
    /// <remarks>
    /// 小写字母开头，由小写字母、数字、点与连字符组成，最长 64，习惯写成「包.资源」
    /// </remarks>
    string Kind { get; }

    /// <summary>
    /// 类型名称的消息键
    /// </summary>
    string LabelKey { get; }

    /// <summary>
    /// 给选择器与核对用的主体
    /// </summary>
    /// <remarks>
    /// 按关键字搜，或按 <see cref="TelegramBindingOwnerQuery.Keys"/> 只取这些键；只返回当前调用一侧看得到的主体
    /// </remarks>
    /// <param name="query">关键字、要取的键与条数上限</param>
    /// <param name="context">当前调用</param>
    /// <returns>主体</returns>
    ValueTask<Result<IReadOnlyList<TelegramBindingOwnerOption>>> SearchAsync(TelegramBindingOwnerQuery query, InvocationContext context);
}

/// <summary>
/// 绑定主体的查询
/// </summary>
/// <param name="Keyword">关键字</param>
/// <param name="Keys">要取的键；给了即只按它查</param>
/// <param name="Limit">条数上限</param>
public sealed record TelegramBindingOwnerQuery(string? Keyword, IReadOnlyList<string>? Keys, int Limit);

/// <summary>
/// 一个绑定主体
/// </summary>
/// <param name="Key">键</param>
/// <param name="Label">显示名</param>
public sealed record TelegramBindingOwnerOption(string Key, string Label);

/// <summary>
/// 登记绑定主体
/// </summary>
public static partial class TelegramBindingOwnerServiceCollectionExtensions
{
    /// <summary>
    /// 主体类型的上限
    /// </summary>
    public const int MaxKindLength = 64;

    /// <summary>
    /// 主体键的上限
    /// </summary>
    public const int MaxKeyLength = 128;

    /// <summary>
    /// 登记一类绑定主体
    /// </summary>
    /// <remarks>
    /// 同一个实现只登记一次；类型是否合法、是否重复由 Notification 启动时核对
    /// </remarks>
    /// <typeparam name="TOwner">主体实现</typeparam>
    /// <param name="services">服务集合</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddTelegramBindingOwner<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TOwner>(this IServiceCollection services)
        where TOwner : class, ITelegramBindingOwner
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramBindingOwner, TOwner>());
        return services;
    }

    /// <summary>
    /// 主体类型是否合法
    /// </summary>
    /// <param name="kind">主体类型</param>
    /// <returns>是否合法</returns>
    public static bool IsValidKind(string? kind) => kind is { Length: > 0 and <= MaxKindLength } && KindPattern().IsMatch(kind);

    /// <summary>
    /// 主体类型的文法
    /// </summary>
    /// <remarks>
    /// 小写字母开头，点与连字符只能夹在字母、数字之间
    /// </remarks>
    /// <returns>编译期生成的正则</returns>
    [GeneratedRegex(@"^[a-z][a-z0-9]*([.-][a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex KindPattern();
}
