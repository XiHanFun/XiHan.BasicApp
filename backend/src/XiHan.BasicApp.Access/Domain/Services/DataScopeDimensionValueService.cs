// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Operations.DataScopeDimensions;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 角色与用户在业务维度上允许的键
/// </summary>
/// <remarks>
/// 维度必须是登记了的业务维度；每个维度最多 <see cref="MaxKeysPerDimension"/> 个键，键 1 到 128 个字符。整体替换：没给的维度清空即不受限
/// </remarks>
/// <param name="values">取值仓储</param>
/// <param name="dimensions">登记了的业务维度</param>
/// <param name="ids">主键生成器</param>
public sealed class DataScopeDimensionValueService(IRepository<SysDataScopeDimensionValue, Guid> values, IEnumerable<IDataScopeDimension> dimensions, IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 每个维度最多的键数
    /// </summary>
    public const int MaxKeysPerDimension = 200;

    /// <summary>
    /// 主体各维度的键
    /// </summary>
    /// <remarks>
    /// 按维度编码排序；没有行的维度不出现
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="kind">主体类别（角色或用户）</param>
    /// <param name="subjectId">主体 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>各维度允许的键；哪个维度都没限制为空列表</returns>
    public async Task<IReadOnlyList<DataScopeDimensionValuesRequest>> ListAsync(string owner, DataScopeSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
        => Group(await ListManyAsync(owner, kind, [subjectId], cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// 一批主体的全部取值行
    /// </summary>
    /// <remarks>
    /// 几个角色的取值合起来常超过一次查询的上限：逐页读完，少读一个角色的行，这个维度就会被当作不受限
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="kind">主体类别（角色或用户）</param>
    /// <param name="subjectIds">主体 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>取值行，一行一个键</returns>
    public async Task<IReadOnlyList<SysDataScopeDimensionValue>> ListManyAsync(string owner, DataScopeSubjectKind kind, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subjectIds);
        if (subjectIds.Count == 0)
        {
            return [];
        }

        var list = subjectIds.ToList();
        return await values.ListAllAsync(new Specification<SysDataScopeDimensionValue>(v => v.OwnerTenantId == owner && v.SubjectKind == kind && list.Contains(v.SubjectId)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 校验请求的维度取值
    /// </summary>
    /// <param name="requested">各维度允许的键</param>
    /// <returns>维度没登记、键数超限或键不合法即失败</returns>
    public Result Validate(IReadOnlyList<DataScopeDimensionValuesRequest> requested)
    {
        ArgumentNullException.ThrowIfNull(requested);
        var known = dimensions.Select(static d => d.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var item in requested)
        {
            // 只收能力包登记过的业务维度
            if (!known.Contains(item.Dimension))
            {
                return Error.Validation(AccessErrors.DataScopeDimensionUnknown, AccessMessages.DataScopeDimensionUnknown, MessageArguments.Of(("dimension", item.Dimension)));
            }

            var keys = item.Keys ?? [];
            // 键数有上限，单个键不能是空白、去掉首尾空白后不能超长
            if (keys.Count > MaxKeysPerDimension || keys.Any(static k => string.IsNullOrWhiteSpace(k) || k.Trim().Length > DataScopeDimensionServiceCollectionExtensions.MaxKeyLength))
            {
                return Error.Validation(AccessErrors.DataScopeDimensionKeysInvalid, AccessMessages.DataScopeDimensionKeysInvalid, MessageArguments.Of(("dimension", item.Dimension), ("max", MaxKeysPerDimension)));
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 整体替换主体的取值
    /// </summary>
    /// <remarks>
    /// 先校验；同一维度出现多次时取最后一次，键去重
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="kind">主体类别（角色或用户）</param>
    /// <param name="subjectId">主体 ID</param>
    /// <param name="requested">各维度允许的键；没给的维度清空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>校验不过或写入失败即失败</returns>
    public async Task<Result> ReplaceAsync(string owner, DataScopeSubjectKind kind, Guid subjectId, IReadOnlyList<DataScopeDimensionValuesRequest> requested, CancellationToken cancellationToken)
    {
        var validated = Validate(requested);
        if (validated.IsFailure)
        {
            return validated;
        }

        // 旧行全部换掉，不逐个键比对
        var existing = await ListManyAsync(owner, kind, [subjectId], cancellationToken).ConfigureAwait(false);
        var rows = requested
            .GroupBy(static r => r.Dimension, StringComparer.Ordinal)
            .SelectMany(g => (g.Last().Keys ?? []).Select(static k => k.Trim()).Distinct(StringComparer.Ordinal).Select(k => new SysDataScopeDimensionValue { Id = ids.NewId(), OwnerTenantId = owner, SubjectKind = kind, SubjectId = subjectId, Dimension = g.Key, ValueKey = k }))
            .ToList();
        // 先删旧行再插新行，两步做完逐行看结果，有一行失败就返回那个失败
        foreach (var outcomes in new[]
        {
            existing.Count > 0 ? await values.RemoveRangeAsync(existing, cancellationToken).ConfigureAwait(false) : [],
            rows.Count > 0 ? await values.AddRangeAsync(rows, cancellationToken).ConfigureAwait(false) : [],
        })
        {
            foreach (var outcome in outcomes)
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 清空主体的取值
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="kind">主体类别（角色或用户）</param>
    /// <param name="subjectId">主体 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入失败即失败</returns>
    public Task<Result> ClearAsync(string owner, DataScopeSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
        => ReplaceAsync(owner, kind, subjectId, [], cancellationToken);

    /// <summary>
    /// 取值行按维度归并
    /// </summary>
    /// <param name="rows">取值行</param>
    /// <returns>一个维度一项，维度按编码排序、维度里的键按文本排序</returns>
    public static IReadOnlyList<DataScopeDimensionValuesRequest> Group(IEnumerable<SysDataScopeDimensionValue> rows)
        => rows.GroupBy(static v => v.Dimension, StringComparer.Ordinal)
            .OrderBy(static g => g.Key, StringComparer.Ordinal)
            .Select(static g => new DataScopeDimensionValuesRequest(g.Key, g.Select(static v => v.ValueKey).Order(StringComparer.Ordinal).ToList()))
            .ToList();
}
