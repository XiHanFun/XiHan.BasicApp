// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// 当前主体的数据范围判定
/// </summary>
/// <remarks>
/// 方案 5.6：要么不受限，要么只看得到 <see cref="UserIds"/> 里的用户（含自己）与 <see cref="DepartmentIds"/> 里的部门
/// 列表按「归属人列」或「部门列」套用（<c>Runtime.DataScopeQuery.ApplyDataScope</c>）；按 ID 取单条时用 <see cref="Allows"/>
/// 业务维度（客户、合作方、门店等）放在 <see cref="Dimensions"/>：没有出现的维度不受限，<see cref="DimensionsDefaultToNothing"/> 时没有出现的维度一行都看不到；
/// 登记了维度的实体由仓储与 <c>TenantScopedQuery.ForAsync</c> 自动按 <see cref="KeysOf"/> 过滤。用户与部门是内置维度（<see cref="DataScopeDimensionCodes"/>），同样能按实体登记
/// </remarks>
/// <param name="Unrestricted">用户与部门两个内置维度不受限（平台侧、角色数据范围为全部、或没有应用角色）</param>
/// <param name="UserIds">可见的用户主键（受限时至少含自己）</param>
/// <param name="DepartmentIds">可见的部门主键（受限时可能为空）</param>
public sealed record DataScopeDecision(bool Unrestricted, IReadOnlySet<Guid> UserIds, IReadOnlySet<Guid> DepartmentIds)
{
    private static readonly HashSet<Guid> _none = [];

    private static readonly Dictionary<string, IReadOnlySet<string>> _noDimensions = new(StringComparer.Ordinal);

    private static readonly HashSet<string> _noKeys = new(StringComparer.Ordinal);

    /// <summary>
    /// 不受限
    /// </summary>
    public static DataScopeDecision Everything { get; } = new(true, _none, _none);

    /// <summary>
    /// 什么都看不到
    /// </summary>
    /// <remarks>
    /// 没有可见的用户与部门、业务维度也一个键都没有：受数据范围约束的查询查不到行（插件主体缺省如此）
    /// </remarks>
    public static DataScopeDecision Nothing { get; } = new(false, _none, _none) { DimensionsDefaultToNothing = true };

    /// <summary>
    /// 受限的业务维度
    /// </summary>
    /// <remarks>
    /// 维度编码 → 允许的键；没有出现的维度按 <see cref="DimensionsDefaultToNothing"/> 处理
    /// </remarks>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> Dimensions { get; init; } = _noDimensions;

    /// <summary>
    /// 没有出现的业务维度是否一行都看不到
    /// </summary>
    public bool DimensionsDefaultToNothing { get; init; }

    /// <summary>
    /// 某个用户是否在范围内
    /// </summary>
    /// <param name="userId">用户主键</param>
    /// <returns>不受限或在可见用户里为 <see langword="true"/></returns>
    public bool Allows(Guid userId) => Unrestricted || UserIds.Contains(userId);

    /// <summary>
    /// 某个维度允许的键
    /// </summary>
    /// <remarks>
    /// 不受限为空值；内置维度 <see cref="DataScopeDimensionCodes.User"/> 与 <see cref="DataScopeDimensionCodes.Department"/> 取用户与部门主键（<c>D</c> 格式）
    /// </remarks>
    /// <param name="dimension">维度编码</param>
    /// <returns>允许的键；空值即不受限</returns>
    public Maybe<IReadOnlySet<string>> KeysOf(string dimension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dimension);
        switch (dimension)
        {
            // 内置维度由可见的用户与部门得出，不受限时两个都没有限制
            case DataScopeDimensionCodes.User:
                return Unrestricted ? Maybe.None<IReadOnlySet<string>>() : Maybe.Some<IReadOnlySet<string>>(Format(UserIds));
            case DataScopeDimensionCodes.Department:
                return Unrestricted ? Maybe.None<IReadOnlySet<string>>() : Maybe.Some<IReadOnlySet<string>>(Format(DepartmentIds));
            default:
                // 业务维度：列出来的只看给定的键；没列出来的通常不受限，缺省收紧时一行都看不到
                if (Dimensions.TryGetValue(dimension, out var keys))
                {
                    return Maybe.Some(keys);
                }

                return DimensionsDefaultToNothing ? Maybe.Some<IReadOnlySet<string>>(_noKeys) : Maybe.None<IReadOnlySet<string>>();
        }
    }

    /// <summary>
    /// 主键写成维度的键
    /// </summary>
    /// <param name="ids">用户或部门主键</param>
    /// <returns>按 <c>D</c> 格式写出的键</returns>
    private static HashSet<string> Format(IReadOnlySet<Guid> ids) => ids.Select(static id => id.ToString("D", CultureInfo.InvariantCulture)).ToHashSet(StringComparer.Ordinal);
}
