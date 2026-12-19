// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Operations.SessionRoles;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Queries;

/// <summary>
/// 会话角色列表查询
/// </summary>
/// <remarks>
/// SqlSugar 直查，作用侧 = 当前租户或平台
/// 筛选 <c>sessionId / userId / roleId</c> 的 <c>eq</c> 与 <c>status</c> 的 <c>eq / in</c>；
/// 排序 <c>activatedAt / deactivatedAt / status</c>，缺省按激活时间倒序。用户与角色补上名称
/// </remarks>
/// <param name="unitOfWork">SqlSugar 工作单元</param>
/// <param name="rows">会话角色仓储</param>
/// <param name="users">用户仓储</param>
/// <param name="roles">角色仓储</param>
public sealed class SessionRoleQueries(SqlSugarUnitOfWork unitOfWork, IRepository<SysSessionRole, Guid> rows, IRepository<SysUser, Guid> users, IRepository<SysRole, Guid> roles)
{
    private const string FieldSessionId = "sessionId";
    private const string FieldUserId = "userId";
    private const string FieldRoleId = "roleId";
    private const string FieldStatus = "status";
    private const string FieldActivatedAt = "activatedAt";
    private const string FieldDeactivatedAt = "deactivatedAt";

    /// <summary>
    /// 分页列出
    /// </summary>
    /// <param name="request">分页、筛选与排序</param>
    /// <param name="context">调用上下文（定是哪一侧）</param>
    /// <returns>一页会话角色与总数。筛选或排序用了不支持的字段时失败</returns>
    public async ValueTask<Result<PageResult<SessionRoleResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 起手就限定在当前一侧：租户看自己的，平台看平台的
        var query = (await TenantScopedQuery.ForAsync<SysSessionRole>(unitOfWork.ConnectionFor(typeof(SysSessionRole)), context).ConfigureAwait(false)).OwnedByCurrentTenant(context);
        // 逐个叠加筛选，遇到不支持的就整个失败，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var filtered = Apply(query, filter);
            if (!filtered.TryGetValue(out query))
            {
                return filtered.Error!;
            }
        }

        // 没指定排序就把最近激活的排在前面
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(r => r.ActivatedAt, OrderByType.Desc);
        }

        // 指定了排序就按给出的先后叠加，不支持的字段同样报错
        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldActivatedAt => query.OrderBy(r => r.ActivatedAt, direction),
                FieldDeactivatedAt => query.OrderBy(r => r.DeactivatedAt, direction),
                FieldStatus => query.OrderBy(r => r.Status, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var page = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        return new PageResult<SessionRoleResponse>(await ProjectAsync(page, context.CancellationToken).ConfigureAwait(false), total.Value, request.Page);
    }

    /// <summary>
    /// 按 ID 取这一侧的一行会话角色
    /// </summary>
    /// <param name="id">记录 ID</param>
    /// <param name="owner">所属侧：平台为 <c>platform</c>，否则是租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>会话角色；没有为空</returns>
    public async Task<SessionRoleResponse?> GetAsync(Guid id, string owner, CancellationToken cancellationToken)
    {
        // 别的侧的也按没有处理，不透露它存在
        if (!(await rows.FindAsync(id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var row) || !string.Equals(row.OwnerTenantId, owner, StringComparison.Ordinal))
        {
            return null;
        }

        return (await ProjectAsync([row], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>
    /// 补上用户与角色的名称
    /// </summary>
    /// <param name="page">要投影的会话角色</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>与入参同序的响应。用户或角色已不存在时名称为空</returns>
    private async Task<IReadOnlyList<SessionRoleResponse>> ProjectAsync(List<SysSessionRole> page, CancellationToken cancellationToken)
    {
        if (page.Count == 0)
        {
            return [];
        }

        // 用户与角色各一次批量取回，不逐条查库
        var userNames = (await users.FindManyAsync([.. page.Select(static r => r.UserId).Distinct()], cancellationToken).ConfigureAwait(false)).ToDictionary(static u => u.Id, static u => u.UserName);
        var roleRows = (await roles.FindManyAsync([.. page.Select(static r => r.RoleId).Distinct()], cancellationToken).ConfigureAwait(false)).ToDictionary(static r => r.Id);
        return [.. page.Select(r => new SessionRoleResponse(
            r.Id, r.SessionId, r.UserId, userNames.GetValueOrDefault(r.UserId), r.RoleId,
            roleRows.TryGetValue(r.RoleId, out var role) ? role.Name : null,
            roleRows.TryGetValue(r.RoleId, out var found) ? found.Code : null,
            r.Status, r.ActivatedAt, r.DeactivatedAt, r.Reason))];
    }

    /// <summary>
    /// 叠加一个筛选条件
    /// </summary>
    /// <param name="query">已有条件的查询</param>
    /// <param name="filter">筛选条件，状态可用逗号列出几个</param>
    /// <returns>加上条件的查询。字段、运算符不支持或值认不出时失败</returns>
    private static Result<ISugarQueryable<SysSessionRole>> Apply(ISugarQueryable<SysSessionRole> query, PageFilter filter)
    {
        var value = filter.Value ?? string.Empty;
        return (filter.Field, filter.Operator) switch
        {
            (FieldSessionId, "eq") when Guid.TryParse(value, out var sessionId) => Result.Success(query.Where(r => r.SessionId == sessionId)),
            (FieldUserId, "eq") when Guid.TryParse(value, out var userId) => Result.Success(query.Where(r => r.UserId == userId)),
            (FieldRoleId, "eq") when Guid.TryParse(value, out var roleId) => Result.Success(query.Where(r => r.RoleId == roleId)),
            (FieldStatus, "eq" or "in") when StatusesOf(value) is { } statuses => Result.Success(query.Where(r => statuses.Contains(r.Status))),
            _ => Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator))),
        };
    }

    /// <summary>
    /// 解析逗号分隔的会话角色状态
    /// </summary>
    /// <param name="value">逗号分隔的状态名</param>
    /// <returns>状态。有一个认不出或一个都没给时为空，交给不支持的筛选报错</returns>
    private static List<SessionRoleStatus>? StatusesOf(string value)
    {
        var parsed = new List<SessionRoleStatus>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // 数字也能解析成枚举，所以再核对是定义过的值
            if (!Enum.TryParse<SessionRoleStatus>(part, ignoreCase: true, out var status) || !Enum.IsDefined(status))
            {
                return null;
            }

            parsed.Add(status);
        }

        return parsed.Count == 0 ? null : parsed;
    }
}
