// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Organization.Operations.Positions;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Organization.Queries;

/// <summary>
/// 岗位列表查询（SqlSugar 直查，租户库）
/// </summary>
/// <remarks>
/// 关键字匹配编码与名称；筛选 <c>code</c>、<c>name</c>、<c>status</c>；排序 <c>code</c>、<c>name</c>、<c>order</c>、<c>createdAt</c>
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
public sealed class PositionQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldCode = "code";
    private const string FieldName = "name";
    private const string FieldStatus = "status";
    private const string FieldOrder = "order";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出岗位
    /// </summary>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页岗位；筛选或排序不支持是 <c>ORGANIZATION_VALIDATION_003</c></returns>
    public async ValueTask<Result<PageResult<PositionResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = await TenantScopedQuery.ForAsync<SysPosition>(unitOfWork.ConnectionFor(typeof(SysPosition)), context).ConfigureAwait(false);
        // 关键字匹配编码或名称
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(p => p.Code.Contains(keyword) || p.Name.Contains(keyword));
        }

        // 筛选条件逐个叠加，有一个不支持就整个请求失败
        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没指定排序时按排序号，再按编码
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(p => p.Order, OrderByType.Asc).OrderBy(p => p.Code, OrderByType.Asc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldCode => query.OrderBy(p => p.Code, direction),
                FieldName => query.OrderBy(p => p.Name, direction),
                FieldOrder => query.OrderBy(p => p.Order, direction),
                FieldCreatedAt => query.OrderBy(p => p.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(OrganizationErrors.QueryUnsupported, OrganizationMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<PositionResponse>(rows.Select(PositionResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 把一个筛选条件叠加到查询上
    /// </summary>
    /// <param name="query">岗位查询</param>
    /// <param name="filter">筛选条件</param>
    /// <returns>加了条件的查询；字段、运算符不支持或取值解析不了即失败</returns>
    private static Result<ISugarQueryable<SysPosition>> Apply(ISugarQueryable<SysPosition> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldCode, "eq") => Result.Success(query.Where(p => p.Code == value)),
            (FieldCode, "contains") => Result.Success(query.Where(p => p.Code.Contains(value))),
            (FieldName, "contains") => Result.Success(query.Where(p => p.Name.Contains(value))),
            (FieldStatus, "eq") when Enum.TryParse<OrganizationStatus>(value, ignoreCase: true, out var status) && Enum.IsDefined(status) => Result.Success(query.Where(p => p.Status == status)),
            _ => Error.Validation(OrganizationErrors.QueryUnsupported, OrganizationMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
