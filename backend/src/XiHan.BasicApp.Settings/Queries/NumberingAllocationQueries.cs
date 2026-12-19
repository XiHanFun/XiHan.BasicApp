// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Operations.NumberingRules;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Queries;

/// <summary>
/// 发号记录查询（SqlSugar 直查，平台库）
/// </summary>
/// <remarks>
/// 一条规则的记录按发号时刻倒序；关键字匹配幂等键、业务类型与业务单据
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
public sealed class NumberingAllocationQueries(SqlSugarUnitOfWork unitOfWork)
{
    /// <summary>
    /// 分页列出一条规则的发号记录
    /// </summary>
    /// <remarks>
    /// <paramref name="requester"/> 不为空时只列这一侧发起的
    /// </remarks>
    /// <param name="ruleId">规则主键</param>
    /// <param name="requester">只看这一侧发起的：平台或租户 ID，为空看全部</param>
    /// <param name="keyword">关键字，为空不筛</param>
    /// <param name="page">页码与每页条数</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页发号记录，新的在前</returns>
    public async ValueTask<Result<PageResult<NumberingAllocationResponse>>> ListAsync(Guid ruleId, string? requester, string? keyword, PageInfo page, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        var query = (await TenantScopedQuery.ForAsync<SysNumberingAllocation>(unitOfWork.ConnectionFor(typeof(SysNumberingAllocation)), context).ConfigureAwait(false)).Where(a => a.RuleId == ruleId);
        // 租户看平台规则时只看自己发起的
        if (requester is not null)
        {
            query = query.Where(a => a.RequestTenantId == requester);
        }

        // 关键字命中幂等键、业务类型或业务单据
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var text = keyword.Trim();
            query = query.Where(a => a.IdempotencyKey.Contains(text) || (a.BusinessType != null && a.BusinessType.Contains(text)) || (a.BusinessId != null && a.BusinessId.Contains(text)));
        }

        var total = new RefAsync<int>();
        var rows = await query.OrderBy(a => a.GeneratedAt, OrderByType.Desc).ToPageListAsync(page.Index, page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<NumberingAllocationResponse>(rows.Select(NumberingAllocationResponse.From).ToList(), total.Value, page);
    }
}
