// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Operations.AiProviders;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.AI.Queries;

/// <summary>
/// 提供商的列表查询
/// </summary>
/// <remarks>
/// 关键字匹配编码、名称与聊天模型；筛选：状态（<c>eq</c> / <c>in</c>）、厂商与是否缺省（<c>eq</c>）；
/// 排序：名称、编码、厂商、聊天模型、是否缺省、状态、排序号、创建时间，没给即排序号再名称升序。别的筛选与排序是 <c>AI_VALIDATION_101</c>
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
public sealed class AiProviderQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldName = "name";
    private const string FieldCode = "code";
    private const string FieldVendor = "vendor";
    private const string FieldChatModel = "chatModel";
    private const string FieldIsDefault = "isDefault";
    private const string FieldStatus = "status";
    private const string FieldOrder = "order";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出提供商
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    public async ValueTask<Result<PageResult<AiProviderResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = await TenantScopedQuery.ForAsync<SysAiProvider>(unitOfWork.ConnectionFor(typeof(SysAiProvider)), context).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(p => p.Code.Contains(keyword) || p.Name.Contains(keyword) || p.ChatModel.Contains(keyword));
        }

        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(p => p.Order, OrderByType.Asc).OrderBy(p => p.Name, OrderByType.Asc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldName => query.OrderBy(p => p.Name, direction),
                FieldCode => query.OrderBy(p => p.Code, direction),
                FieldVendor => query.OrderBy(p => p.Vendor, direction),
                FieldChatModel => query.OrderBy(p => p.ChatModel, direction),
                FieldIsDefault => query.OrderBy(p => p.IsDefault, direction),
                FieldStatus => query.OrderBy(p => p.Status, direction),
                FieldOrder => query.OrderBy(p => p.Order, direction),
                FieldCreatedAt => query.OrderBy(p => p.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(AIErrors.QueryUnsupported, AIMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<AiProviderResponse>(rows.Select(AiProviderResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 逗号分隔的枚举值
    /// </summary>
    /// <returns>都认得为列表，否则为 <see langword="null"/></returns>
    internal static List<TEnum>? EnumsOf<TEnum>(string value)
        where TEnum : struct, Enum
    {
        var parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var parsed = new List<TEnum>(parts.Length);
        foreach (var part in parts)
        {
            if (!Enum.TryParse<TEnum>(part, ignoreCase: true, out var item) || !Enum.IsDefined(item))
            {
                return null;
            }

            parsed.Add(item);
        }

        return parsed.Count == 0 ? null : parsed;
    }

    private static Result<ISugarQueryable<SysAiProvider>> Apply(ISugarQueryable<SysAiProvider> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldStatus, "eq" or "in") when EnumsOf<AiStatus>(value) is { } statuses => Result.Success(query.Where(p => statuses.Contains(p.Status))),
            (FieldVendor, "eq") => Result.Success(query.Where(p => p.Vendor == value)),
            (FieldIsDefault, "eq") when bool.TryParse(value, out var isDefault) => Result.Success(query.Where(p => p.IsDefault == isDefault)),
            _ => Error.Validation(AIErrors.QueryUnsupported, AIMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
