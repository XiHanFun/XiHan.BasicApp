// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Printing.Domain.Entities;
using XiHan.BasicApp.Printing.Domain.Services;
using XiHan.BasicApp.Printing.Operations.PrintTemplates;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Printing.Queries;

/// <summary>
/// 打印模板列表查询（SqlSugar 直查，平台库）
/// </summary>
/// <remarks>
/// 作用域筛选 <c>scope</c>（<c>eq</c>）：平台一侧只有全局模板（全部状态，<c>Tenant</c> 即 <c>PRINTING_VALIDATION_004</c>），租户一侧缺省本租户、<c>Global</c> 是启用且开放的全局模板；
/// 作用域条件在客户端筛选之后追加，客户端改不动边界。关键字匹配编码、名称、数据源与备注；
/// 筛选 <c>templateCode</c>（<c>eq</c> / <c>contains</c>）、<c>templateName</c>（<c>contains</c>）、<c>dataSourceCode</c>（<c>eq</c> / <c>contains</c>）、<c>status</c>、<c>allowTenantUse</c>；
/// 排序 <c>templateCode</c>、<c>templateName</c>、<c>dataSourceCode</c>、<c>status</c>、<c>order</c>、<c>createdAt</c>，缺省按排序号再按编码
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
public sealed class PrintTemplateQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldScope = "scope";
    private const string FieldTemplateCode = "templateCode";
    private const string FieldTemplateName = "templateName";
    private const string FieldDataSourceCode = "dataSourceCode";
    private const string FieldStatus = "status";
    private const string FieldAllowTenantUse = "allowTenantUse";
    private const string FieldOrder = "order";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出模板
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页模板；平台用 <c>Tenant</c> 即 <c>PRINTING_VALIDATION_004</c>，筛选或排序不支持 <c>PRINTING_VALIDATION_001</c></returns>
    public async ValueTask<Result<PageResult<PrintTemplateResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = PrintTemplateService.SideOf(context);
        var scoped = ScopeOf(request);
        if (!scoped.TryGetValue(out var scope))
        {
            return scoped.Error!;
        }

        // 平台一侧没有「本租户的模板」可看
        if (PrintTemplateService.IsPlatform(side) && scope == PrintTemplateScope.Tenant)
        {
            return Error.Validation(PrintingErrors.ScopeInvalid, PrintingMessages.ScopeInvalid);
        }

        var query = await TenantScopedQuery.ForAsync<SysPrintTemplate>(unitOfWork.ConnectionFor(typeof(SysPrintTemplate)), context).ConfigureAwait(false);
        // 关键字在编码、名称、数据源与备注里模糊匹配
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(t => t.TemplateCode.Contains(keyword) || t.TemplateName.Contains(keyword) || (t.DataSourceCode != null && t.DataSourceCode.Contains(keyword)) || (t.Remark != null && t.Remark.Contains(keyword)));
        }

        // 作用域上面已经单独读过，其余筛选逐项叠加，不支持的直接拒绝
        foreach (var filter in request.Filters.Where(static f => !string.Equals(f.Field, FieldScope, StringComparison.Ordinal)))
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 可见范围最后追加：平台看全部全局模板，租户看启用且开放的全局模板或自己的模板
        const string platform = TenantIds.Platform;
        if (PrintTemplateService.IsPlatform(side))
        {
            query = query.Where(t => t.OwnerTenantId == platform);
        }
        else if (scope == PrintTemplateScope.Global)
        {
            query = query.Where(t => t.OwnerTenantId == platform && t.AllowTenantUse && t.Status == PrintTemplateStatus.Active);
        }
        else
        {
            query = query.Where(t => t.OwnerTenantId == side);
        }

        // 没指定排序时按排序号再按编码，指定了就按给的先后排
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(t => t.Order, OrderByType.Asc).OrderBy(t => t.TemplateCode, OrderByType.Asc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldTemplateCode => query.OrderBy(t => t.TemplateCode, direction),
                FieldTemplateName => query.OrderBy(t => t.TemplateName, direction),
                FieldDataSourceCode => query.OrderBy(t => t.DataSourceCode, direction),
                FieldStatus => query.OrderBy(t => t.Status, direction),
                FieldOrder => query.OrderBy(t => t.Order, direction),
                FieldCreatedAt => query.OrderBy(t => t.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(PrintingErrors.QueryUnsupported, PrintingMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<PrintTemplateResponse>(rows.Select(PrintTemplateResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 请求里的作用域：没写即 <c>Auto</c>（平台是全局，租户是本租户）
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <returns>作用域；操作符或取值写错 <c>PRINTING_VALIDATION_001</c></returns>
    private static Result<PrintTemplateScope> ScopeOf(PageRequest request)
    {
        var scope = PrintTemplateScope.Auto;
        // 写了几条时每条都要合格，以最后一条为准
        foreach (var filter in request.Filters.Where(static f => string.Equals(f.Field, FieldScope, StringComparison.Ordinal)))
        {
            if (!string.Equals(filter.Operator, "eq", StringComparison.Ordinal) || !Enum.TryParse(filter.Value, ignoreCase: true, out scope) || !Enum.IsDefined(scope))
            {
                return Error.Validation(PrintingErrors.QueryUnsupported, PrintingMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }
        }

        return scope;
    }

    /// <summary>
    /// 套上一项筛选
    /// </summary>
    /// <param name="query">已套上前面条件的查询</param>
    /// <param name="filter">一项筛选</param>
    /// <returns>加了条件的查询；字段、操作符或取值不支持 <c>PRINTING_VALIDATION_001</c></returns>
    private static Result<ISugarQueryable<SysPrintTemplate>> Apply(ISugarQueryable<SysPrintTemplate> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldTemplateCode, "eq") => Result.Success(query.Where(t => t.TemplateCode == value)),
            (FieldTemplateCode, "contains") => Result.Success(query.Where(t => t.TemplateCode.Contains(value))),
            (FieldTemplateName, "contains") => Result.Success(query.Where(t => t.TemplateName.Contains(value))),
            (FieldDataSourceCode, "eq") => Result.Success(query.Where(t => t.DataSourceCode == value)),
            (FieldDataSourceCode, "contains") => Result.Success(query.Where(t => t.DataSourceCode != null && t.DataSourceCode.Contains(value))),
            (FieldStatus, "eq") when Enum.TryParse<PrintTemplateStatus>(value, ignoreCase: true, out var status) && Enum.IsDefined(status) => Result.Success(query.Where(t => t.Status == status)),
            (FieldAllowTenantUse, "eq") when bool.TryParse(value, out var open) => Result.Success(query.Where(t => t.AllowTenantUse == open)),
            _ => Error.Validation(PrintingErrors.QueryUnsupported, PrintingMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }
}
