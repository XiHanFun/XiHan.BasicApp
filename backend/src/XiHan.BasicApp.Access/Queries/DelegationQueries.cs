// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using SqlSugar;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Operations.Delegations;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Queries;

/// <summary>
/// 委托列表查询（当前一侧）
/// </summary>
/// <remarks>
/// 关键字匹配权限码与原因；筛选状态（按撤销时间与有效期换算成条件）、委托人、被委托人、权限码与角色；排序创建、生效与到期时间
/// </remarks>
/// <param name="unitOfWork">工作单元（取委托所在的连接）</param>
/// <param name="service">委托服务（显示名）</param>
/// <param name="clock">时间源</param>
public sealed class DelegationQueries(SqlSugarUnitOfWork unitOfWork, DelegationService service, TimeProvider clock)
{
    private const string FieldStatus = "status";
    private const string FieldDelegatorId = "delegatorId";
    private const string FieldDelegateeId = "delegateeId";
    private const string FieldPermission = "permission";
    private const string FieldRoleId = "roleId";
    private const string FieldEffectiveAt = "effectiveAt";
    private const string FieldExpiresAt = "expiresAt";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出
    /// </summary>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文（定是哪一侧）</param>
    /// <returns>一页委托与总数。筛选或排序用了不支持的字段时失败</returns>
    public async ValueTask<Result<PageResult<DelegationResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 状态按时间推出，筛选与返回的状态都用同一时刻，前后对得上
        var now = clock.GetUtcNow();
        // 起手就限定在当前一侧：租户看自己的，平台看平台的
        var query = (await TenantScopedQuery.ForAsync<SysPermissionDelegation>(unitOfWork.ConnectionFor(typeof(SysPermissionDelegation)), context).ConfigureAwait(false)).OwnedByCurrentTenant(context);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(d => (d.Permission != null && d.Permission.Contains(keyword)) || (d.Reason != null && d.Reason.Contains(keyword)));
        }

        // 逐个叠加筛选，遇到不支持的就整个失败，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter, now);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没指定排序就把新建的排在前面
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(d => d.CreatedAt, OrderByType.Desc);
        }

        // 指定了排序就按给出的先后叠加，不支持的字段同样报错
        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldEffectiveAt => query.OrderBy(d => d.EffectiveAt, direction),
                FieldExpiresAt => query.OrderBy(d => d.ExpiresAt, direction),
                FieldCreatedAt => query.OrderBy(d => d.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        // 取出这一页，再按页批量取用户与角色的显示名
        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        var (users, roles) = await service.NamesAsync(rows, RoleService.OwnerOf(context), context.CancellationToken).ConfigureAwait(false);
        return new PageResult<DelegationResponse>(rows.Select(d => DelegationResponse.From(d, now, users, roles)).ToList(), total.Value, request.Page);
    }

    /// <summary>
    /// 叠加一个筛选条件
    /// </summary>
    /// <param name="query">已有条件的查询</param>
    /// <param name="filter">筛选条件，状态可用逗号列出几个</param>
    /// <param name="now">当前时间（状态按它换算）</param>
    /// <returns>加上条件的查询。字段、运算符不支持或值认不出时失败</returns>
    private static Result<ISugarQueryable<SysPermissionDelegation>> Apply(ISugarQueryable<SysPermissionDelegation> query, PageFilter filter, DateTimeOffset now)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldStatus, "eq" or "in") when StatusesOf(value) is { } statuses => Result.Success(query.Where(StatusPredicate(statuses, now))),
            (FieldDelegatorId, "eq") when Guid.TryParse(value, out var delegatorId) => Result.Success(query.Where(d => d.DelegatorId == delegatorId)),
            (FieldDelegateeId, "eq") when Guid.TryParse(value, out var delegateeId) => Result.Success(query.Where(d => d.DelegateeId == delegateeId)),
            (FieldPermission, "eq") => Result.Success(query.Where(d => d.Permission == value)),
            (FieldPermission, "contains") => Result.Success(query.Where(d => d.Permission != null && d.Permission.Contains(value))),
            (FieldRoleId, "eq") when Guid.TryParse(value, out var roleId) => Result.Success(query.Where(d => d.RoleId == roleId)),
            _ => Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }

    /// <summary>
    /// 把状态筛选换算成时间上的条件
    /// </summary>
    /// <remarks>
    /// 状态不落库：各状态换算成撤销时间与有效期上的条件，多个状态取或（照 Runtime 数据范围的写法拼表达式树）
    /// SqlSugar 把「!可空.HasValue || …」译丢 OR，生效中写成 !(HasValue &amp;&amp; 生效时间 &gt; now)；可空时间不取 .Value，否则绕过列转换器
    /// </remarks>
    /// <param name="statuses">要匹配的状态，至少一个</param>
    /// <param name="now">当前时间</param>
    /// <returns>满足其中任一状态的条件</returns>
    private static Expression<Func<SysPermissionDelegation, bool>> StatusPredicate(IReadOnlyCollection<DelegationStatus> statuses, DateTimeOffset now)
    {
        Expression<Func<SysPermissionDelegation, bool>>? combined = null;
        foreach (var status in statuses.OrderByDescending(static s => s))
        {
            // 口径同实体按时刻推状态：撤销优先，其次到期，没到期的再看是否到了生效时间
            Expression<Func<SysPermissionDelegation, bool>> next = status switch
            {
                DelegationStatus.Revoked => d => d.RevokedAt.HasValue,
                DelegationStatus.Expired => d => !d.RevokedAt.HasValue && d.ExpiresAt <= now,
                DelegationStatus.Pending => d => !d.RevokedAt.HasValue && d.ExpiresAt > now && d.EffectiveAt.HasValue && d.EffectiveAt > now,
                _ => d => !d.RevokedAt.HasValue && d.ExpiresAt > now && !(d.EffectiveAt.HasValue && d.EffectiveAt > now),
            };
            // 各条件自带一个参数，后一个的参数换成第一个的，才能并进同一个「或」
            combined = combined is null
                ? next
                : Expression.Lambda<Func<SysPermissionDelegation, bool>>(Expression.OrElse(combined.Body, new ParameterReplacer(next.Parameters[0], combined.Parameters[0]).Visit(next.Body)), combined.Parameters[0]);
        }

        return combined!;
    }

    /// <summary>
    /// 解析逗号分隔的委托状态
    /// </summary>
    /// <param name="value">逗号分隔的状态名</param>
    /// <returns>去重后的状态。有一个认不出或一个都没给时为空，交给不支持的筛选报错</returns>
    private static List<DelegationStatus>? StatusesOf(string value)
    {
        var parsed = new List<DelegationStatus>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // 数字也能解析成枚举，所以再核对是定义过的值
            if (!Enum.TryParse<DelegationStatus>(part, ignoreCase: true, out var status) || !Enum.IsDefined(status))
            {
                return null;
            }

            parsed.Add(status);
        }

        return parsed.Count == 0 ? null : parsed.Distinct().ToList();
    }

    /// <summary>
    /// 把表达式里的一个参数换成另一个
    /// </summary>
    /// <param name="from">要换掉的参数</param>
    /// <param name="to">换成的参数</param>
    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        /// <inheritdoc />
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
