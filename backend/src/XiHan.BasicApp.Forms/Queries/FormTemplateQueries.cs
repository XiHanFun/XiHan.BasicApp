// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Forms.Domain.Entities;
using XiHan.BasicApp.Forms.Operations.FormTemplates;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Queries;

/// <summary>
/// 表单模板的列表查询
/// </summary>
/// <remarks>
/// 只看调用方一侧。关键字匹配编码、名称、分类与说明；筛选：状态（<c>eq</c> / <c>in</c>）、分类（<c>eq</c>）；
/// 排序：编码、名称、分类、状态、已发布版本、排序号、创建时间，没给即排序号升序再编码升序。别的筛选与排序是 <c>FORMS_VALIDATION_004</c>；列表不取草稿文档
/// </remarks>
/// <param name="rows">按侧读写</param>
public sealed class FormTemplateQueries(SideRows rows)
{
    private const string FieldTemplateCode = "templateCode";
    private const string FieldTemplateName = "templateName";
    private const string FieldCategory = "category";
    private const string FieldStatus = "status";
    private const string FieldPublishedVersion = "publishedVersion";
    private const string FieldOrder = "order";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出表单模板
    /// </summary>
    /// <param name="request">分页请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页模板，筛选或排序不支持即 <c>FORMS_VALIDATION_004</c></returns>
    public async ValueTask<Result<PageResult<FormTemplateResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var query = rows.Query<SysFormTemplate>(SideRows.SideOf(context)).IgnoreColumns(t => t.DraftSchema);
        // 关键字：编码、名称、分类、说明任一处包含即可
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(t => t.TemplateCode.Contains(keyword) || t.TemplateName.Contains(keyword)
                || (t.Category != null && t.Category.Contains(keyword)) || (t.Description != null && t.Description.Contains(keyword)));
        }

        // 筛选条件逐个叠加，有一个不支持就整次拒绝
        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没指定排序：按排序号，再按编码
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(t => t.Order, OrderByType.Asc).OrderBy(t => t.TemplateCode, OrderByType.Asc);
        }

        // 指定了排序：按给的先后叠加，不认识的字段拒绝
        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldTemplateCode => query.OrderBy(t => t.TemplateCode, direction),
                FieldTemplateName => query.OrderBy(t => t.TemplateName, direction),
                FieldCategory => query.OrderBy(t => t.Category, direction),
                FieldStatus => query.OrderBy(t => t.Status, direction),
                FieldPublishedVersion => query.OrderBy(t => t.PublishedVersion, direction),
                FieldOrder => query.OrderBy(t => t.Order, direction),
                FieldCreatedAt => query.OrderBy(t => t.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(FormsErrors.QueryUnsupported, FormsMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var items = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<FormTemplateResponse>(items.Select(FormTemplateResponse.From).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 叠加一个筛选条件
    /// </summary>
    /// <param name="query">当前的查询</param>
    /// <param name="filter">筛选条件</param>
    /// <returns>叠加后的查询，字段或比较方式不支持、状态值不认识即 <c>FORMS_VALIDATION_004</c></returns>
    private static Result<ISugarQueryable<SysFormTemplate>> Apply(ISugarQueryable<SysFormTemplate> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldStatus, "eq" or "in") when StatusesOf(value) is { } statuses => Result.Success(query.Where(t => statuses.Contains(t.Status))),
            (FieldCategory, "eq") => Result.Success(query.Where(t => t.Category == value)),
            _ => Error.Validation(FormsErrors.QueryUnsupported, FormsMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }

    /// <summary>
    /// 解析逗号分隔的状态筛选值
    /// </summary>
    /// <param name="value">筛选值</param>
    /// <returns>状态，有一个不认识或一个都没有时为空</returns>
    private static List<FormTemplateStatus>? StatusesOf(string value)
    {
        var parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var parsed = new List<FormTemplateStatus>(parts.Length);
        foreach (var part in parts)
        {
            // 有一个不认识就整条不认，不按剩下的筛，免得结果与条件对不上
            if (!Enum.TryParse<FormTemplateStatus>(part, ignoreCase: true, out var status) || !Enum.IsDefined(status))
            {
                return null;
            }

            parsed.Add(status);
        }

        return parsed.Count == 0 ? null : parsed;
    }
}
