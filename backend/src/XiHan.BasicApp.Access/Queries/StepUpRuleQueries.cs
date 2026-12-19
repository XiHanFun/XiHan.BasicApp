// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Operations.StepUpRules;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Queries;

/// <summary>
/// 二次验证规则列表查询
/// </summary>
/// <remarks>
/// SqlSugar 直查，平台目录、不分侧
/// 关键字匹配操作 ID 与备注；筛选 <c>operationId</c> 的 <c>eq / contains</c>；排序 <c>operationId / maxAge / createdAt</c>，缺省按操作 ID 升序
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
/// <param name="service">规则服务（补操作的显示名与代码声明的有效期）</param>
public sealed class StepUpRuleQueries(SqlSugarUnitOfWork unitOfWork, StepUpRuleService service)
{
    private const string FieldOperationId = "operationId";
    private const string FieldMaxAge = "maxAge";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出规则
    /// </summary>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文（操作的显示名取调用方的区域）</param>
    /// <returns>一页规则与总数。筛选或排序用了不支持的字段时失败</returns>
    public async ValueTask<Result<PageResult<StepUpRuleResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 规则是全平台一份，不按所属侧收窄
        var query = await TenantScopedQuery.ForAsync<SysStepUpRule>(unitOfWork.ConnectionFor(typeof(SysStepUpRule)), context).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(r => r.OperationId.Contains(keyword) || (r.Remark != null && r.Remark.Contains(keyword)));
        }

        // 逐个叠加筛选，只支持操作 ID，其余报错而不是悄悄忽略
        foreach (var filter in request.Filters)
        {
            var value = filter.Value ?? string.Empty;
            ISugarQueryable<SysStepUpRule>? filtered = (filter.Field, filter.Operator) switch
            {
                (FieldOperationId, "eq") => query.Where(r => r.OperationId == value),
                (FieldOperationId, "contains") => query.Where(r => r.OperationId.Contains(value)),
                _ => null,
            };
            if (filtered is null)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }

            query = filtered;
        }

        // 没指定排序就按操作 ID，同一资源的操作挨在一起
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(r => r.OperationId, OrderByType.Asc);
        }

        // 指定了排序就按给出的先后叠加，不支持的字段同样报错
        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldOperationId => query.OrderBy(r => r.OperationId, direction),
                FieldMaxAge => query.OrderBy(r => r.MaxAge, direction),
                FieldCreatedAt => query.OrderBy(r => r.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        // 取出这一页，操作的显示名与代码里声明的有效期取自文案与操作登记，不用再查库
        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<StepUpRuleResponse>(rows.Select(r => StepUpRuleProjection.From(r, service, context)).ToList(), total.Value, request.Page);
    }
}
