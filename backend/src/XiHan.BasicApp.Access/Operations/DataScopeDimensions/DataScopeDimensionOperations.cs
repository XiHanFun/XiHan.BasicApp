// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.DataScopeDimensions;

/// <summary>
/// 登记了的业务维度
/// </summary>
/// <param name="Items">维度，按编码排序</param>
public sealed record DataScopeDimensionsResponse(IReadOnlyList<DataScopeDimensionResponse> Items);

/// <summary>
/// 维度的取值
/// </summary>
/// <param name="Items">取值</param>
public sealed record DataScopeDimensionOptionsResponse(IReadOnlyList<DataScopeDimensionOptionResponse> Items);

/// <summary>
/// 列出业务维度
/// </summary>
/// <remarks>
/// <c>GET /api/data-scope-dimensions</c>。给角色与用户数据范围的维度取值选择器用；编码不合法或重复的维度不列出
/// </remarks>
/// <param name="dimensions">登记了的业务维度</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.DataScopeDimensionsRead)]
public sealed class ListDataScopeDimensions(IEnumerable<IDataScopeDimension> dimensions) : IOperation<ListDataScopeDimensionsRequest, DataScopeDimensionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "data-scope-dimensions.list";

    /// <inheritdoc />
    public ValueTask<Result<DataScopeDimensionsResponse>> HandleAsync(ListDataScopeDimensionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var items = DataScopeDimensionCatalog.Valid(dimensions)
            .Select(d => new DataScopeDimensionResponse(d.Code, context.Localize(d.LabelKey)))
            .ToList();
        return ValueTask.FromResult(Result.Success(new DataScopeDimensionsResponse(items)));
    }
}

/// <summary>
/// 查一个维度的取值
/// </summary>
/// <remarks>
/// <c>GET /api/data-scope-dimensions:options</c>。按关键字搜，或按已选的键回显；最多 50 条
/// </remarks>
/// <param name="dimensions">登记了的业务维度</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.DataScopeDimensionsRead)]
public sealed class SearchDataScopeDimensionOptions(IEnumerable<IDataScopeDimension> dimensions) : IOperation<SearchDataScopeDimensionOptionsRequest, DataScopeDimensionOptionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "data-scope-dimensions.options";

    /// <summary>
    /// 一次最多的条数
    /// </summary>
    public const int Limit = 50;

    /// <inheritdoc />
    public async ValueTask<Result<DataScopeDimensionOptionsResponse>> HandleAsync(SearchDataScopeDimensionOptionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只认编码合法且不重复的维度，与维度列表里给出的一致
        if (DataScopeDimensionCatalog.Valid(dimensions).FirstOrDefault(d => d.Code == request.Dimension) is not { } dimension)
        {
            return Error.NotFound(AccessErrors.DataScopeDimensionNotFound, AccessMessages.DataScopeDimensionUnknown, MessageArguments.Of(("dimension", request.Dimension)));
        }

        // 给了键就是回显已选的值，要几个取几个；没给键就是按关键字搜，最多 Limit 条
        var keys = request.Keys is { Count: > 0 } ? request.Keys : null;
        var found = await dimension.SearchAsync(new DataScopeDimensionQuery(request.Keyword?.Trim(), keys, keys?.Count ?? Limit), context).ConfigureAwait(false);
        if (!found.TryGetValue(out var options))
        {
            return found.Error!;
        }

        // 维度由各包实现，未必照上限返回，这里再截一次
        return new DataScopeDimensionOptionsResponse(options.Take(keys?.Count ?? Limit).Select(static o => new DataScopeDimensionOptionResponse(o.Key, o.Label)).ToList());
    }
}

/// <summary>
/// 登记了的业务维度里能用的那些
/// </summary>
internal static class DataScopeDimensionCatalog
{
    /// <summary>
    /// 编码合法且不重复的维度，按编码排序
    /// </summary>
    /// <param name="dimensions">登记了的全部业务维度</param>
    /// <returns>可用的维度。编码重复的分不清该用哪个，几个都不要</returns>
    public static IEnumerable<IDataScopeDimension> Valid(IEnumerable<IDataScopeDimension> dimensions)
        => dimensions.Where(static d => DataScopeDimensionServiceCollectionExtensions.IsValidCode(d.Code))
            .GroupBy(static d => d.Code, StringComparer.Ordinal)
            .Where(static g => g.Count() == 1)
            .Select(static g => g.First())
            .OrderBy(static d => d.Code, StringComparer.Ordinal);
}
