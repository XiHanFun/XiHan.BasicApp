// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.BasicApp.Reporting.Operations.Reports;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Queries;

/// <summary>
/// 报表查询（SqlSugar 直查，平台库）
/// </summary>
/// <remarks>
/// 管理列表的作用域筛选 <c>scope</c>（<c>eq</c>）：平台一侧只有全局报表（全部状态，<c>Tenant</c> 即 <c>REPORTING_VALIDATION_004</c>），租户一侧缺省本租户、<c>Global</c> 是启用、发布过且开放的全局报表；
/// 作用域条件在客户端筛选之后追加，客户端改不动边界。关键字匹配编码、名称与备注；
/// 筛选 <c>reportCode</c>（<c>eq</c> / <c>contains</c>）、<c>reportName</c>（<c>contains</c>）、<c>categoryCode</c>、<c>bodyType</c>、<c>status</c>、<c>allowTenantUse</c>、<c>draftDirty</c>；
/// 排序 <c>reportCode</c>、<c>reportName</c>、<c>categoryCode</c>、<c>bodyType</c>、<c>status</c>、<c>order</c>、<c>publishedVersion</c>、<c>createdAt</c>、<c>modifiedAt</c>，缺省按排序号再按编码
/// 目录（报表中心与大屏）只列启用且发布过的：本侧的，加上租户一侧开放的全局报表（同编码以本租户的为准）
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
public sealed class ReportQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldScope = "scope";
    private const string FieldReportCode = "reportCode";
    private const string FieldReportName = "reportName";
    private const string FieldCategoryCode = "categoryCode";
    private const string FieldBodyType = "bodyType";
    private const string FieldStatus = "status";
    private const string FieldAllowTenantUse = "allowTenantUse";
    private const string FieldDraftDirty = "draftDirty";
    private const string FieldOrder = "order";
    private const string FieldPublishedVersion = "publishedVersion";
    private const string FieldCreatedAt = "createdAt";
    private const string FieldModifiedAt = "modifiedAt";

    /// <summary>
    /// 分页列出报表
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页报表；作用域、筛选或排序不支持即失败</returns>
    public async ValueTask<Result<PageResult<ReportResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = ReportService.SideOf(context);
        // 先定作用域：平台一侧没有本租户的报表，要 Tenant 就报错
        var scoped = ScopeOf(request);
        if (!scoped.TryGetValue(out var scope))
        {
            return scoped.Error!;
        }

        if (ReportService.IsPlatform(side) && scope == ReportScope.Tenant)
        {
            return Error.Validation(ReportingErrors.ScopeInvalid, ReportingMessages.ScopeInvalid);
        }

        var query = await TenantScopedQuery.ForAsync<SysReport>(unitOfWork.ConnectionFor(typeof(SysReport)), context).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(r => r.ReportCode.Contains(keyword) || r.ReportName.Contains(keyword) || (r.Remark != null && r.Remark.Contains(keyword)));
        }

        // 作用域已经取走，其余筛选逐个套上，不支持的字段或运算符即报错
        foreach (var filter in request.Filters.Where(static f => !string.Equals(f.Field, FieldScope, StringComparison.Ordinal)))
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 归属条件放在客户端筛选之后，客户端改不动边界：平台看全局的，租户看自己的或开放的全局报表
        const string platform = TenantIds.Platform;
        if (ReportService.IsPlatform(side))
        {
            query = query.Where(r => r.OwnerTenantId == platform);
        }
        else if (scope == ReportScope.Global)
        {
            query = query.Where(r => r.OwnerTenantId == platform && r.AllowTenantUse && r.Status == ReportStatus.Active && r.PublishedVersion > 0);
        }
        else
        {
            query = query.Where(r => r.OwnerTenantId == side);
        }

        // 没指定排序就按排序号再按编码；指定了就逐个套上，不支持的字段即报错
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(r => r.Order, OrderByType.Asc).OrderBy(r => r.ReportCode, OrderByType.Asc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldReportCode => query.OrderBy(r => r.ReportCode, direction),
                FieldReportName => query.OrderBy(r => r.ReportName, direction),
                FieldCategoryCode => query.OrderBy(r => r.CategoryCode, direction),
                FieldBodyType => query.OrderBy(r => r.BodyType, direction),
                FieldStatus => query.OrderBy(r => r.Status, direction),
                FieldOrder => query.OrderBy(r => r.Order, direction),
                FieldPublishedVersion => query.OrderBy(r => r.PublishedVersion, direction),
                FieldCreatedAt => query.OrderBy(r => r.CreatedAt, direction),
                FieldModifiedAt => query.OrderBy(r => r.ModifiedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(ReportingErrors.QueryUnsupported, ReportingMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<ReportResponse>(rows.Select(ReportResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 调用方这一侧可查看的已发布报表
    /// </summary>
    /// <remarks>
    /// 还没按数据集权限筛：调用方再按能取的数据集去掉取不了数的
    /// </remarks>
    /// <param name="categoryCode">只要这个分类的</param>
    /// <param name="bodyType">只要这种主体的（按最新版本）</param>
    /// <param name="context">调用上下文</param>
    /// <returns>按排序号再按名称</returns>
    public async ValueTask<IReadOnlyList<SysReport>> PublishedAsync(string? categoryCode, ReportBodyType? bodyType, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var side = ReportService.SideOf(context);
        const string platform = TenantIds.Platform;
        var query = await TenantScopedQuery.ForAsync<SysReport>(unitOfWork.ConnectionFor(typeof(SysReport)), context).ConfigureAwait(false);
        query = query.Where(r => r.Status == ReportStatus.Active && r.PublishedVersion > 0);
        query = ReportService.IsPlatform(side)
            ? query.Where(r => r.OwnerTenantId == platform)
            : query.Where(r => r.OwnerTenantId == side || (r.OwnerTenantId == platform && r.AllowTenantUse));
        if (!string.IsNullOrWhiteSpace(categoryCode))
        {
            var category = categoryCode.Trim();
            query = query.Where(r => r.CategoryCode == category);
        }

        if (bodyType is { } type)
        {
            query = query.Where(r => r.PublishedBodyType == type);
        }

        var rows = await query.ToListAsync(context.CancellationToken).ConfigureAwait(false);

        // 同编码的全局报表被本租户的覆盖，与按编码解析一致
        var own = rows.Where(r => string.Equals(r.OwnerTenantId, side, StringComparison.Ordinal)).Select(static r => r.ReportCode).ToHashSet(StringComparer.Ordinal);
        return [.. rows
            .Where(r => string.Equals(r.OwnerTenantId, side, StringComparison.Ordinal) || !own.Contains(r.ReportCode))
            .OrderBy(static r => r.Order)
            .ThenBy(static r => r.ReportName, StringComparer.CurrentCulture)];
    }

    /// <summary>
    /// 请求里的作用域：没写即 <c>Auto</c>（平台是全局，租户是本租户）
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <returns>作用域；运算符不是 <c>eq</c> 或取值不认识即失败</returns>
    private static Result<ReportScope> ScopeOf(PageRequest request)
    {
        var scope = ReportScope.Auto;
        // 写了几个以最后一个为准，有一个写错即报错
        foreach (var filter in request.Filters.Where(static f => string.Equals(f.Field, FieldScope, StringComparison.Ordinal)))
        {
            if (!string.Equals(filter.Operator, "eq", StringComparison.Ordinal) || !Enum.TryParse(filter.Value, ignoreCase: true, out scope) || !Enum.IsDefined(scope))
            {
                return Error.Validation(ReportingErrors.QueryUnsupported, ReportingMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }
        }

        return scope;
    }

    /// <summary>
    /// 给查询套上一个筛选
    /// </summary>
    /// <param name="query">查询</param>
    /// <param name="filter">筛选</param>
    /// <returns>套好的查询；字段、运算符或取值不支持即失败</returns>
    private static Result<ISugarQueryable<SysReport>> Apply(ISugarQueryable<SysReport> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldReportCode, "eq") => Result.Success(query.Where(r => r.ReportCode == value)),
            (FieldReportCode, "contains") => Result.Success(query.Where(r => r.ReportCode.Contains(value))),
            (FieldReportName, "contains") => Result.Success(query.Where(r => r.ReportName.Contains(value))),
            (FieldCategoryCode, "eq") => Result.Success(query.Where(r => r.CategoryCode == value)),
            (FieldBodyType, "eq") when Enum.TryParse<ReportBodyType>(value, ignoreCase: true, out var type) && Enum.IsDefined(type) => Result.Success(query.Where(r => r.BodyType == type)),
            (FieldStatus, "eq") when Enum.TryParse<ReportStatus>(value, ignoreCase: true, out var status) && Enum.IsDefined(status) => Result.Success(query.Where(r => r.Status == status)),
            (FieldAllowTenantUse, "eq") when bool.TryParse(value, out var open) => Result.Success(query.Where(r => r.AllowTenantUse == open)),
            (FieldDraftDirty, "eq") when bool.TryParse(value, out var dirty) => Result.Success(query.Where(r => r.DraftDirty == dirty)),
            _ => Error.Validation(ReportingErrors.QueryUnsupported, ReportingMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
