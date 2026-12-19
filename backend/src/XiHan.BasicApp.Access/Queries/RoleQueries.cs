// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Operations.Roles;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Queries;

/// <summary>
/// 角色列表查询
/// </summary>
/// <remarks>
/// SqlSugar 直查，作用侧 = 当前租户或平台
/// 关键字匹配角色码与名称；筛选 <c>code</c>、<c>name</c>、<c>status</c>；排序 <c>code</c>、<c>name</c>、<c>order</c>、<c>createdAt</c>
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
public sealed class RoleQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldCode = "code";
    private const string FieldName = "name";
    private const string FieldStatus = "status";
    private const string FieldOrder = "order";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出当前作用侧的角色
    /// </summary>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文（定是哪一侧）</param>
    /// <returns>一页角色与总数。筛选或排序用了不支持的字段时失败</returns>
    public async ValueTask<Result<PageResult<RoleResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 起手就限定在当前一侧：租户看自己的，平台看平台的
        var query = (await TenantScopedQuery.ForAsync<SysRole>(unitOfWork.ConnectionFor(typeof(SysRole)), context).ConfigureAwait(false)).OwnedByCurrentTenant(context);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(r => r.Code.Contains(keyword) || r.Name.Contains(keyword));
        }

        // 逐个叠加筛选，遇到不支持的就整个失败，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没指定排序就按运营排的序号，同号再按角色码
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(r => r.Order, OrderByType.Asc).OrderBy(r => r.Code, OrderByType.Asc);
        }

        // 指定了排序就按给出的先后叠加，不支持的字段同样报错
        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldCode => query.OrderBy(r => r.Code, direction),
                FieldName => query.OrderBy(r => r.Name, direction),
                FieldOrder => query.OrderBy(r => r.Order, direction),
                FieldCreatedAt => query.OrderBy(r => r.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<RoleResponse>(rows.Select(RoleResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 当前作用侧启用的角色
    /// </summary>
    /// <remarks>
    /// 按排序号、角色码升序，不分页：一侧的角色由管理员维护，数量有限
    /// </remarks>
    /// <param name="context">调用上下文（定是哪一侧）</param>
    /// <returns>启用的角色，停用的不在内</returns>
    public async Task<IReadOnlyList<SysRole>> ActiveAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return await (await TenantScopedQuery.ForAsync<SysRole>(unitOfWork.ConnectionFor(typeof(SysRole)), context).ConfigureAwait(false)).OwnedByCurrentTenant(context)
            .Where(r => r.Status == RoleStatus.Active)
            .OrderBy(r => r.Order, OrderByType.Asc)
            .OrderBy(r => r.Code, OrderByType.Asc)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 叠加一个筛选条件
    /// </summary>
    /// <param name="query">已有条件的查询</param>
    /// <param name="filter">筛选条件</param>
    /// <returns>加上条件的查询。字段、运算符不支持或状态认不出时失败</returns>
    private static Result<ISugarQueryable<SysRole>> Apply(ISugarQueryable<SysRole> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldCode, "eq") => Result.Success(query.Where(r => r.Code == value)),
            (FieldCode, "contains") => Result.Success(query.Where(r => r.Code.Contains(value))),
            (FieldName, "contains") => Result.Success(query.Where(r => r.Name.Contains(value))),
            (FieldStatus, "eq") when Enum.TryParse<RoleStatus>(value, ignoreCase: true, out var status) && Enum.IsDefined(status) => Result.Success(query.Where(r => r.Status == status)),
            _ => Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
