// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Operations.ApiCredentials;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Queries;

/// <summary>
/// 凭证管理的查询
/// </summary>
/// <remarks>
/// 平台一侧看全部凭证；租户一侧只看归属人注册在本租户的凭证（签名调用落在归属人的注册地），再按数据范围收窄到看得到的用户
/// </remarks>
/// <param name="unitOfWork">当前调用的工作单元</param>
public sealed class ApiCredentialQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldIsEnabled = "isEnabled";
    private const string FieldUserId = "userId";
    private const string FieldCreatedAt = "createdAt";
    private const string FieldLastUsedAt = "lastUsedAt";

    /// <summary>
    /// 分页列出凭证
    /// </summary>
    /// <remarks>
    /// 关键字匹配凭证名、AppKey 与归属人的登录名、显示名；筛选接受 <c>isEnabled</c> 与 <c>userId</c> 的 <c>eq</c>；排序接受 <c>createdAt / lastUsedAt</c>，缺省按创建时间倒序
    /// </remarks>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页凭证，带归属人；筛选、排序的字段或取值不支持时为失败</returns>
    public async ValueTask<Result<PageResult<ApiCredentialAdminResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 从看得到的凭证起手，后面的关键字与筛选都只在这里面收窄
        var query = await VisibleAsync(context).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            // 归属人的名字在用户表，用子查询比
            query = query.Where(c => c.Name.Contains(keyword) || c.AppKey.Contains(keyword)
                || SqlFunc.Subqueryable<SysUser>().Where(u => u.Id == c.UserId && (u.UserName.Contains(keyword) || u.DisplayName.Contains(keyword))).Any());
        }

        // 认不出的字段、运算符或取值直接报错，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var value = filter.Value;
            switch (filter.Field, filter.Operator)
            {
                case (FieldIsEnabled, "eq") when bool.TryParse(value, out var enabled):
                    query = query.Where(c => c.IsEnabled == enabled);
                    break;
                case (FieldUserId, "eq") when Guid.TryParse(value, out var userId):
                    query = query.Where(c => c.UserId == userId);
                    break;
                default:
                    return Error.Validation(IdentityErrors.QueryUnsupported, IdentityMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }
        }

        // 没指定排序按创建时间倒序，指定了多个就依次生效
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(c => c.CreatedAt, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldCreatedAt => query.OrderBy(c => c.CreatedAt, direction),
                FieldLastUsedAt => query.OrderBy(c => c.LastUsedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(IdentityErrors.QueryUnsupported, IdentityMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        // 取出这一页，再按这一页批量补归属人，不逐行查
        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        var owners = await OwnersAsync(rows.Select(static c => c.UserId), context.CancellationToken).ConfigureAwait(false);
        return new PageResult<ApiCredentialAdminResponse>([.. rows.Select(c => ApiCredentialAdminResponse.From(c, owners.GetValueOrDefault(c.UserId)))], total.Value, request.Page);
    }

    /// <summary>
    /// 当前一侧看得到的凭证
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>查询，调用方接着收窄</returns>
    public async ValueTask<ISugarQueryable<SysUserApiCredential>> VisibleAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var query = await TenantScopedQuery.ForAsync<SysUserApiCredential>(unitOfWork.ConnectionFor(typeof(SysUserApiCredential)), context).ConfigureAwait(false);
        // 租户只看归属人注册在本租户的凭证，平台不限
        if (context.GetSecurity().Tenant?.Id is { } tenantId)
        {
            query = query.Where(c => SqlFunc.Subqueryable<SysUser>().Where(u => u.Id == c.UserId && u.HomeTenantId == tenantId).Any());
        }

        // 再按数据范围收窄到看得到的归属人
        return query.ApplyDataScope(await DataScopeQuery.ResolveAsync(context).ConfigureAwait(false), static c => c.UserId);
    }

    /// <summary>
    /// 取一批归属人
    /// </summary>
    /// <param name="userIds">归属人的用户 ID，可以重复</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按用户 ID 索引的归属人</returns>
    private async Task<Dictionary<Guid, SysUser>> OwnersAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        return ids.Count == 0
            ? []
            : (await unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(static u => u.Id);
    }
}
